using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Middleware;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Platform;
using MyDmc.Api.Services.Storage;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class TenantOnboardingAndImpersonationTests
    {
        private static (ServiceProvider Sp, MyDmcDbContext Db, string TempRoot) BuildEnv()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "MyDmcM2_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            var envMock = new Mock<IWebHostEnvironment>();
            envMock.SetupGet(e => e.ContentRootPath).Returns(tempRoot);
            envMock.SetupGet(e => e.WebRootPath).Returns(Path.Combine(tempRoot, "wwwroot"));
            envMock.SetupGet(e => e.EnvironmentName).Returns("Development");

            var cfg = new ConfigurationBuilder().Build();
            var services = new ServiceCollection();
            var dbName = "M2_" + Guid.NewGuid().ToString("N");
            services.AddLogging();
            services.AddScoped<ITenantContext, TenantContext>();
            services.AddDbContext<MyDmcDbContext>(o => o.UseInMemoryDatabase(dbName));
            services.AddMemoryCache(o => o.SizeLimit = 200);
            services.AddSingleton<IWebHostEnvironment>(envMock.Object);
            services.AddSingleton<IConfiguration>(cfg);
            services.AddScoped<ITenantStorageAdapter, TenantStorageAdapter>();
            services.AddScoped<ITenantOnboardingOrchestrator, TenantOnboardingOrchestrator>();
            services.AddSingleton<IMyDmcTokenValidator>(new MyDmcHmacTokenValidator("test-key-1234567890123456", "cluster"));
            services.AddSingleton<ITokenService, TokenService>();
            var sp = services.BuildServiceProvider();
            return (sp, sp.GetRequiredService<MyDmcDbContext>(), tempRoot);
        }

        [Fact]
        public async Task ProvisionTenant_Is_Idempotent_Seeds_Catalogs_Rbac_And_Completes_Under_60s()
        {
            var (sp, db, tempRoot) = BuildEnv();
            try
            {
                var orch = sp.GetRequiredService<ITenantOnboardingOrchestrator>();
                var req = new ProvisionTenantRequest
                {
                    Slug = "iberia-sun",
                    DisplayName = "Iberia Sun DMC",
                    PlanTier = "Growth",
                    DefaultCurrency = "EUR",
                    AdminEmail = "admin@iberia-sun.es",
                    AccountingAdapter = "DatevDe"
                };

                var r1 = await orch.ProvisionTenantAsync(req, "superadmin@mydmc.ai");
                var r2 = await orch.ProvisionTenantAsync(req, "superadmin@mydmc.ai");

                Assert.False(r1.WasAlreadyExistent);
                Assert.True(r2.WasAlreadyExistent);
                Assert.Equal(r1.TenantId, r2.TenantId);
                Assert.True(r1.ElapsedMs < 60_000);
                Assert.Equal(5, r1.CompletedSteps.Count);

                Assert.Equal(6, await db.ProjectStatuses.IgnoreQueryFilters().CountAsync(x => x.TenantId == r1.TenantId));
                Assert.Equal(6, await db.TourStatuses.IgnoreQueryFilters().CountAsync(x => x.TenantId == r1.TenantId));
                Assert.Equal(11, await db.ServiceCategories.IgnoreQueryFilters().CountAsync(x => x.TenantId == r1.TenantId));
                Assert.True(await db.PlatformTenantRolePermissions.CountAsync(x => x.TenantId == r1.TenantId) >= 15);
                Assert.True(await db.Users.IgnoreQueryFilters().AnyAsync(u => u.TenantId == r1.TenantId && u.Email == "admin@iberia-sun.es"));
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task NonSuperAdmin_Gets_403_On_Platform_Apis_And_Impersonation_Requires_Reason()
        {
            var (sp, db, tempRoot) = BuildEnv();
            try
            {
                var ctrl = new PlatformTenantsController(
                    db,
                    sp.GetRequiredService<ITenantContext>(),
                    sp.GetRequiredService<ITenantOnboardingOrchestrator>(),
                    sp.GetRequiredService<ITokenService>(),
                    sp.GetRequiredService<IMemoryCache>())
                {
                    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
                };

                // Regular tenant Administrator rejected with 403
                ctrl.HttpContext.Request.Headers["X-User-Role"] = "Administrator";
                ctrl.HttpContext.Request.Headers["X-User-Email"] = "evren@uno-dmc.cz";
                var denied = await ctrl.ListTenants(default);
                var obj = Assert.IsType<ObjectResult>(denied);
                Assert.Equal(403, obj.StatusCode);

                // SuperAdmin provisions and impersonates with mandatory reason
                ctrl.HttpContext.Request.Headers["X-User-Role"] = "SuperAdmin";
                ctrl.HttpContext.Request.Headers["X-User-Email"] = "superadmin@mydmc.ai";
                var provRes = Assert.IsType<OkObjectResult>(await ctrl.ProvisionTenant(new ProvisionTenantRequest
                {
                    Slug = "alpine-dmc", DisplayName = "Alpine DMC", AdminEmail = "admin@alpine.at"
                }, default));
                var tid = ((ProvisionTenantResult)provRes.Value!).TenantId;

                var badImp = await ctrl.ImpersonateTenant(tid, new ImpersonateTenantRequest("", 30), default);
                Assert.IsType<BadRequestObjectResult>(badImp);

                var okImp = Assert.IsType<OkObjectResult>(await ctrl.ImpersonateTenant(tid, new ImpersonateTenantRequest("SUP-2048", 30), default));
                Assert.NotNull(okImp.Value);
                Assert.True(await db.PlatformAuditLogs.AnyAsync(a => a.Action == "TENANT_IMPERSONATION_STARTED" && a.Reason == "SUP-2048"));
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task Suspended_Tenant_Returns_423_Locked_On_Operational_Mutations()
        {
            var (sp, db, tempRoot) = BuildEnv();
            try
            {
                db.PlatformTenants.Add(new PlatformTenant
                {
                    Id = 7, Slug = "paused-dmc", DisplayName = "Paused DMC", Status = "Suspended", PlanTier = "Growth"
                });
                db.PlatformTenantDomains.Add(new PlatformTenantDomain
                {
                    TenantId = 7, Hostname = "paused-dmc.mydmc.ai", DomainType = "Subdomain", IsVerified = true
                });
                await db.SaveChangesAsync();

                var mw = new TenantResolutionMiddleware(_ => Task.CompletedTask, NullLogger<TenantResolutionMiddleware>.Instance);
                var http = new DefaultHttpContext { RequestServices = sp };
                http.Request.Host = new HostString("paused-dmc.mydmc.ai");
                http.Request.Method = HttpMethods.Post;
                http.Request.Path = "/api/projects";
                http.Response.Body = new MemoryStream();

                await mw.InvokeAsync(http, sp.GetRequiredService<ITenantContext>(), sp.GetRequiredService<IMemoryCache>(), sp.GetRequiredService<IWebHostEnvironment>());
                Assert.Equal(StatusCodes.Status423Locked, http.Response.StatusCode);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }
    }
}
