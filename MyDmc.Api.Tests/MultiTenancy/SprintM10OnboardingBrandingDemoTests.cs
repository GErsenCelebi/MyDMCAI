using System;
using System.IO;
using System.Linq;
using System.Text;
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
using MyDmc.Api.Data.Bootstrap;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Ai;
using MyDmc.Api.Services.Platform;
using MyDmc.Api.Services.Storage;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class SprintM10OnboardingBrandingDemoTests
    {
        private static (ServiceProvider Sp, MyDmcDbContext Db, string TempRoot, IWebHostEnvironment Env) BuildEnv(string environmentName = "Development")
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "MyDmcM10_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);

            var envMock = new Mock<IWebHostEnvironment>();
            envMock.SetupGet(e => e.ContentRootPath).Returns(tempRoot);
            envMock.SetupGet(e => e.WebRootPath).Returns(Path.Combine(tempRoot, "wwwroot"));
            envMock.SetupGet(e => e.EnvironmentName).Returns(environmentName);

            var cfg = new ConfigurationBuilder().Build();
            var services = new ServiceCollection();
            var dbName = "M10_" + Guid.NewGuid().ToString("N");
            services.AddLogging();
            services.AddScoped<ITenantContext, TenantContext>();
            services.AddDbContext<MyDmcDbContext>(o => o.UseInMemoryDatabase(dbName));
            services.AddMemoryCache(o => o.SizeLimit = 500);
            services.AddSingleton<IWebHostEnvironment>(envMock.Object);
            services.AddSingleton<IConfiguration>(cfg);
            services.AddScoped<ITenantStorageAdapter, TenantStorageAdapter>();
            services.AddScoped<ITenantConfigurationComposer, TenantConfigurationComposer>();
            services.AddScoped<ITenantSchemaPromptHydrator, TenantSchemaPromptHydrator>();
            services.AddScoped<ITenantLogoService, TenantLogoService>();
            services.AddScoped<ITenantOnboardingOrchestrator, TenantOnboardingOrchestrator>();
            services.AddScoped<ITenantVectorIndexService, TenantVectorIndexService>();
            services.AddSingleton<IMyDmcTokenValidator>(new MyDmcHmacTokenValidator("m10-test-secret-key-1234567890", "cluster"));
            services.AddSingleton<ITokenService, TokenService>();

            var sp = services.BuildServiceProvider();
            return (sp, sp.GetRequiredService<MyDmcDbContext>(), tempRoot, envMock.Object);
        }

        [Theory]
        [InlineData("ABC Travel DMC", "ABC Smart Agent")]
        [InlineData("Uno DMC Czechia", "Uno Smart Agent")]
        [InlineData("Demo DMC", "Demo Smart Agent")]
        [InlineData("Iberia Sun Tours s.r.o.", "Iberia Sun Smart Agent")]
        [InlineData("Alpine International Group Ltd.", "Alpine Smart Agent")]
        [InlineData("", "Workspace Smart Agent")]
        public void DeriveDefaultSmartAgentName_Strips_Trailing_Suffixes(string displayName, string expected)
        {
            Assert.Equal(expected, TenantLogoService.DeriveDefaultSmartAgentName(displayName));
        }

        [Fact]
        public async Task LogoService_Rejects_Svg_Xss_And_Supports_Upload_And_Delete()
        {
            var (sp, db, tempRoot, _) = BuildEnv();
            try
            {
                var orch = sp.GetRequiredService<ITenantOnboardingOrchestrator>();
                var prov = await orch.ProvisionTenantAsync(new ProvisionTenantRequest
                {
                    Slug = "abc",
                    DisplayName = "ABC Travel DMC",
                    AdminEmail = "admin@abc.com"
                }, "superadmin@mydmc.ai");

                Assert.Equal("/abc/login", prov.LoginUrl);
                Assert.Equal("ABC Smart Agent", prov.SmartAgentName);

                var logoSvc = sp.GetRequiredService<ITenantLogoService>();

                // Malicious SVG with <script> rejected
                var xssBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>");
                var xssFile = new FormFile(new MemoryStream(xssBytes), 0, xssBytes.Length, "file", "bad.svg");
                var xssRes = await logoSvc.UploadTenantLogoAsync(prov.TenantId, xssFile, "superadmin@mydmc.ai");
                Assert.False(xssRes.Ok);

                // Malicious SVG with onerror attribute rejected
                var onErrBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'></svg>");
                var onErrFile = new FormFile(new MemoryStream(onErrBytes), 0, onErrBytes.Length, "file", "bad2.svg");
                var onErrRes = await logoSvc.UploadTenantLogoAsync(prov.TenantId, onErrFile, "superadmin@mydmc.ai");
                Assert.False(onErrRes.Ok);

                // Valid SVG upload succeeds
                var okBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><title>ABC</title><rect width='20' height='20'/></svg>");
                var okFile = new FormFile(new MemoryStream(okBytes), 0, okBytes.Length, "file", "abc.svg");
                var okRes = await logoSvc.UploadTenantLogoAsync(prov.TenantId, okFile, "superadmin@mydmc.ai");
                Assert.True(okRes.Ok);
                Assert.Contains("/api/tenant/logo/abc?v=", okRes.LogoUrl);

                // Delete reverts to default fallback
                var delRes = await logoSvc.DeleteTenantLogoAsync(prov.TenantId, "superadmin@mydmc.ai");
                Assert.True(delRes.Ok);
                Assert.Equal(TenantLogoService.DefaultFallbackLogoUrl, delRes.LogoUrl);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task BootstrapBySlug_Returns_SmartAgent_And_404_For_Unknown_And_Directory_Gated_In_Prod()
        {
            var (sp, db, tempRoot, prodEnv) = BuildEnv("Production");
            try
            {
                db.PlatformTenants.Add(new PlatformTenant
                {
                    Id = 2,
                    Slug = "alpine",
                    DisplayName = "Alpine Travel DMC",
                    Status = "Active",
                    BrandingJson = "{\"brandName\":\"Alpine Travel DMC\",\"logoUrl\":\"/api/tenant/logo/alpine?v=1\",\"primaryColor\":\"#0d9488\"}"
                });
                await db.SaveChangesAsync();

                var ctrl = new TenantBootstrapController(db, sp.GetRequiredService<ITenantContext>(), prodEnv)
                {
                    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
                };

                // Known slug -> 200 with derived smartAgentName
                var ok = Assert.IsType<OkObjectResult>(await ctrl.GetBootstrapBySlug("alpine", default));
                var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
                Assert.Contains("Alpine Smart Agent", json);
                Assert.Contains("/alpine/login", json);

                // Unknown slug -> 404
                var missing = await ctrl.GetBootstrapBySlug("nonexistent-xyz", default);
                Assert.IsType<NotFoundObjectResult>(missing);

                // Directory restricted in Production for anonymous callers
                var restricted = Assert.IsType<ObjectResult>(await ctrl.GetDirectory(default));
                Assert.Equal(403, restricted.StatusCode);

                // Directory allowed in Production for SuperAdmin
                ctrl.HttpContext.Request.Headers["X-User-Role"] = "SuperAdmin";
                var saOk = Assert.IsType<OkObjectResult>(await ctrl.GetDirectory(default));
                Assert.Contains("alpine", System.Text.Json.JsonSerializer.Serialize(saOk.Value));
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task AuthController_Enforces_TenantSlug_Lock_And_PlatformLogin_SuperAdmin_Only()
        {
            var (sp, db, tempRoot, _) = BuildEnv();
            try
            {
                db.PlatformTenants.AddRange(
                    new PlatformTenant { Id = 1, Slug = "uno-dmc", DisplayName = "Uno DMC Czechia", Status = "Active", IsPrimaryDefault = true },
                    new PlatformTenant { Id = 2, Slug = "abc", DisplayName = "ABC Travel DMC", Status = "Active" });
                db.Users.AddRange(
                    new User { Id = 10, TenantId = 1, Email = "evren@uno-dmc.cz", Password = "UnoPass123!", Name = "Evren", Role = "Administrator", IsActive = true },
                    new User { Id = 11, TenantId = 1, Email = "boss@mydmc.ai", Password = "SuperPass123!", Name = "Boss", Role = "SuperAdmin", IsActive = true },
                    new User { Id = 20, TenantId = 2, Email = "admin@abc.com", Password = "AbcPass123!", Name = "ABC Admin", Role = "Administrator", IsActive = true });
                await db.SaveChangesAsync();

                var auth = new AuthController(db, sp.GetRequiredService<ITokenService>(), sp.GetRequiredService<ITenantContext>());

                // Cross-tenant attempt: UNO user on ABC slug -> 401
                var crossTenant = await auth.Login(new LoginRequest { Email = "evren@uno-dmc.cz", Password = "UnoPass123!", TenantSlug = "abc" });
                Assert.IsType<UnauthorizedObjectResult>(crossTenant.Result);

                // Valid ABC login on ABC slug -> 200 with ABC Smart Agent
                var abcOk = await auth.Login(new LoginRequest { Email = "admin@abc.com", Password = "AbcPass123!", TenantSlug = "abc" });
                var okObj = Assert.IsType<OkObjectResult>(abcOk.Result);
                var abcResp = Assert.IsType<LoginResponse>(okObj.Value);
                Assert.True(abcResp.Success);
                Assert.Equal("abc", abcResp.User!.TenantSlug);
                Assert.Equal("ABC Smart Agent", abcResp.User.SmartAgentName);

                // Platform login rejects regular Administrator
                var nonSa = await auth.Login(new LoginRequest { Email = "evren@uno-dmc.cz", Password = "UnoPass123!", IsPlatformLogin = true });
                Assert.IsType<UnauthorizedObjectResult>(nonSa.Result);

                // Platform login accepts SuperAdmin
                var saOk = await auth.Login(new LoginRequest { Email = "boss@mydmc.ai", Password = "SuperPass123!", IsPlatformLogin = true });
                var saResp = Assert.IsType<LoginResponse>(Assert.IsType<OkObjectResult>(saOk.Result).Value);
                Assert.True(saResp.User!.IsPlatformLogin);
                Assert.Equal("SuperAdmin", saResp.User.Role);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task PromptHydrator_Emits_Dynamic_AssistantName_Under_260_Tokens_With_Zero_Uno_Bleed()
        {
            var (sp, _, tempRoot, _) = BuildEnv();
            try
            {
                var orch = sp.GetRequiredService<ITenantOnboardingOrchestrator>();
                var prov = await orch.ProvisionTenantAsync(new ProvisionTenantRequest
                {
                    Slug = "abc",
                    DisplayName = "ABC Travel DMC",
                    AdminEmail = "admin@abc.com"
                }, "superadmin@mydmc.ai");

                var hydrator = sp.GetRequiredService<ITenantSchemaPromptHydrator>();
                var ctx = await hydrator.BuildHydratedContextAsync(prov.TenantId);

                Assert.Equal("ABC Smart Agent", ctx.SmartAgentName);
                Assert.Contains("assistant_name: \"ABC Smart Agent\"", ctx.YamlBlock);
                Assert.DoesNotContain("uno", ctx.YamlBlock, StringComparison.OrdinalIgnoreCase);
                Assert.True(ctx.EstimatedTokenCount < 260, $"Expected <260 tokens, got {ctx.EstimatedTokenCount}");
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        [Fact]
        public async Task DemoTenantSeeder_Is_Idempotent_With_4_Projects_22_Tours_5_Users_And_8_KbDocs()
        {
            var (sp, db, tempRoot, _) = BuildEnv();
            try
            {
                var tc = sp.GetRequiredService<ITenantContext>();
                var orch = sp.GetRequiredService<ITenantOnboardingOrchestrator>();
                var vectors = sp.GetRequiredService<ITenantVectorIndexService>();
                var cfg = sp.GetRequiredService<IConfiguration>();

                var s1 = await DemoTenantSeeder.SeedCanonicalDemoTenantAsync(
                    db, tc, orch, vectors, tempRoot, cfg, NullLogger.Instance);
                var s2 = await DemoTenantSeeder.SeedCanonicalDemoTenantAsync(
                    db, tc, orch, vectors, tempRoot, cfg, NullLogger.Instance);

                Assert.False(s1.WasAlreadySeeded);
                Assert.True(s2.WasAlreadySeeded);
                Assert.Equal(s1.TenantId, s2.TenantId);
                Assert.Equal("/demo-dmc/login", s1.LoginUrl);

                Assert.Equal(4, await db.Projects.IgnoreQueryFilters().CountAsync(p => p.TenantId == s1.TenantId));
                Assert.Equal(22, await db.Tours.IgnoreQueryFilters().CountAsync(t => t.TenantId == s1.TenantId));
                Assert.Equal(5, await db.Users.IgnoreQueryFilters().CountAsync(u => u.TenantId == s1.TenantId));
                Assert.Equal(8, await db.AiVectorIndex.IgnoreQueryFilters().CountAsync(v => v.TenantId == s1.TenantId && v.VisibilityScope == "TenantPrivate"));

                // All 8 KB docs have populated fp16 embedding vectors
                var docs = await db.AiVectorIndex.IgnoreQueryFilters().Where(v => v.TenantId == s1.TenantId && v.VisibilityScope == "TenantPrivate").ToListAsync();
                Assert.All(docs, d => Assert.True(d.VectorFp16.Length > 0));

                // Demo SVG logo exists on disk
                var logoPath = Path.Combine(tempRoot, "App_Data", "Tenants", "demo-dmc", "branding", "logo.svg");
                Assert.True(File.Exists(logoPath));
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }
    }
}
