using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MyDmc.Api.Data;
using MyDmc.Api.Middleware;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class TenantResolutionMiddlewareTests
    {
        private static (ServiceProvider Provider, MyDmcDbContext Db) BuildTestServices()
        {
            var services = new ServiceCollection();
            var dbName = "TenantRes_" + Guid.NewGuid().ToString("N");
            services.AddScoped<ITenantContext, TenantContext>();
            services.AddDbContext<MyDmcDbContext>(o => o.UseInMemoryDatabase(dbName));
            services.AddMemoryCache(o => o.SizeLimit = 200);
            var sp = services.BuildServiceProvider();

            var db = sp.GetRequiredService<MyDmcDbContext>();
            db.PlatformTenants.AddRange(
                new PlatformTenant { Id = 1, Slug = "uno-dmc", DisplayName = "Uno DMC Czechia", IsPrimaryDefault = true, LegacyStorageFallbackEnabled = true, Status = "Active" },
                new PlatformTenant { Id = 2, Slug = "nordic-dmc", DisplayName = "Nordic & UK DMC", IsPrimaryDefault = false, LegacyStorageFallbackEnabled = false, Status = "Active", PlanTier = "Growth" }
            );
            db.PlatformTenantDomains.AddRange(
                new PlatformTenantDomain { TenantId = 1, Hostname = "uno-dmc.cz", DomainType = "CustomDomain", IsPrimary = true, IsVerified = true },
                new PlatformTenantDomain { TenantId = 1, Hostname = "site84253.siteasp.net", DomainType = "LegacyAlias", IsVerified = true },
                new PlatformTenantDomain { TenantId = 2, Hostname = "ops.nordic-dmc.co.uk", DomainType = "CustomDomain", IsPrimary = true, IsVerified = true }
            );
            db.SaveChanges();
            return (sp, db);
        }

        private static IWebHostEnvironment MockEnv(string envName = "Development")
        {
            var mock = new Mock<IWebHostEnvironment>();
            mock.SetupGet(e => e.EnvironmentName).Returns(envName);
            mock.SetupGet(e => e.ContentRootPath).Returns(Path.GetTempPath());
            return mock.Object;
        }

        [Theory]
        [InlineData("uno-dmc.cz", 1, "uno-dmc", "CustomDomain", false)]
        [InlineData("site84253.siteasp.net", 1, "uno-dmc", "CustomDomain", false)]
        [InlineData("ops.nordic-dmc.co.uk", 2, "nordic-dmc", "CustomDomain", false)]
        [InlineData("nordic-dmc.mydmc.ai", 2, "nordic-dmc", "Subdomain", false)]
        [InlineData("admin.mydmc.ai", 1, "uno-dmc", "ControlPlane", true)]
        [InlineData("localhost", 1, "uno-dmc", "PrimaryHostFallback", false)]
        public async Task Resolves_Host_Deterministically(
            string host, int expectedId, string expectedSlug, string expectedSource, bool expectedControlPlane)
        {
            var (sp, _) = BuildTestServices();
            using var scope = sp.CreateScope();
            var tenantCtx = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            var cache = scope.ServiceProvider.GetRequiredService<IMemoryCache>();

            var mw = new TenantResolutionMiddleware(_ => Task.CompletedTask, NullLogger<TenantResolutionMiddleware>.Instance);
            var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            http.Request.Host = new HostString(host);
            http.Request.Path = "/api/projects";

            await mw.InvokeAsync(http, tenantCtx, cache, MockEnv());

            Assert.True(tenantCtx.IsResolved);
            Assert.Equal(expectedId, tenantCtx.TenantId);
            Assert.Equal(expectedSlug, tenantCtx.TenantSlug);
            Assert.Equal(expectedSource, tenantCtx.ResolutionSource);
            Assert.Equal(expectedControlPlane, tenantCtx.IsControlPlane);
        }

        [Fact]
        public async Task Unknown_Subdomain_Returns_404_TenantNotFound()
        {
            var (sp, _) = BuildTestServices();
            using var scope = sp.CreateScope();
            var tenantCtx = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            var cache = scope.ServiceProvider.GetRequiredService<IMemoryCache>();

            var mw = new TenantResolutionMiddleware(_ => Task.CompletedTask, NullLogger<TenantResolutionMiddleware>.Instance);
            var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            http.Request.Host = new HostString("does-not-exist.mydmc.ai");
            http.Request.Path = "/api/projects";
            http.Response.Body = new MemoryStream();

            await mw.InvokeAsync(http, tenantCtx, cache, MockEnv());

            Assert.Equal(StatusCodes.Status404NotFound, http.Response.StatusCode);
            http.Response.Body.Position = 0;
            var body = await new StreamReader(http.Response.Body).ReadToEndAsync();
            Assert.Contains("TenantNotFound", body);
        }

        [Fact]
        public async Task Jwt_Tid_Mismatch_Returns_403_TenantBoundaryViolation()
        {
            var validator = new MyDmcHmacTokenValidator("test-signing-key-1234567890", "test-cluster-secret");
            var configMock = new Mock<Microsoft.Extensions.Configuration.IConfiguration>();
            var tokenService = new TokenService(configMock.Object, validator);

            // Issue token for Tenant #1 (uno-dmc)
            var t1Token = tokenService.GenerateToken(1, "evren@uno-dmc.cz", "Evren", "Administrator", null, tenantNumericId: 1, tenantSlug: "uno-dmc");

            var tenantCtx = new TenantContext();
            tenantCtx.SetTenant(2, "nordic-dmc", "Nordic & UK DMC", "Subdomain", false, false);

            var mw = new MyDmcApiAuthMiddleware(_ => Task.CompletedTask, NullLogger<MyDmcApiAuthMiddleware>.Instance);
            var http = new DefaultHttpContext();
            http.Request.Path = "/api/projects";
            http.Request.Headers["Authorization"] = $"Bearer {t1Token}";
            http.Response.Body = new MemoryStream();

            await mw.InvokeAsync(http, tokenService, MockEnv("Production"), validator, new CurrentUserContext(), tenantCtx);

            Assert.Equal(StatusCodes.Status403Forbidden, http.Response.StatusCode);
            http.Response.Body.Position = 0;
            var body = await new StreamReader(http.Response.Body).ReadToEndAsync();
            Assert.Contains("TenantBoundaryViolation", body);
        }

        [Fact]
        public async Task SuperAdmin_With_Audited_ImpersonationSessionId_Bypasses_Tid_Guard()
        {
            var validator = new MyDmcHmacTokenValidator("test-signing-key-1234567890", "test-cluster-secret");
            var configMock = new Mock<Microsoft.Extensions.Configuration.IConfiguration>();
            var tokenService = new TokenService(configMock.Object, validator);

            var superToken = tokenService.GenerateToken(
                99, "ops@mydmc.ai", "Platform SuperAdmin", "SuperAdmin", null,
                tenantNumericId: 1, tenantSlug: "uno-dmc", impersonationSessionId: "imp-sess-2026-001");

            var tenantCtx = new TenantContext();
            tenantCtx.SetTenant(2, "nordic-dmc", "Nordic & UK DMC", "Subdomain", false, false);

            bool nextCalled = false;
            var mw = new MyDmcApiAuthMiddleware(_ => { nextCalled = true; return Task.CompletedTask; }, NullLogger<MyDmcApiAuthMiddleware>.Instance);
            var http = new DefaultHttpContext();
            http.Request.Path = "/api/projects";
            http.Request.Headers["Authorization"] = $"Bearer {superToken}";

            await mw.InvokeAsync(http, tokenService, MockEnv("Production"), validator, new CurrentUserContext(), tenantCtx);

            Assert.True(nextCalled);
            Assert.True(tenantCtx.IsSuperAdminBypass);
            Assert.Equal("imp-sess-2026-001", tenantCtx.ImpersonationSessionId);
        }
    }
}
