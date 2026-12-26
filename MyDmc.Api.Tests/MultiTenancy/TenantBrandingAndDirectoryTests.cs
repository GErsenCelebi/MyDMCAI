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
using MyDmc.Api.Middleware;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services.Platform;
using MyDmc.Api.Services.Storage;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class TenantBrandingAndDirectoryTests
    {
        private static string FindApiRoot()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "MyDmc.Api"));

        [Fact]
        public async Task Directory_Returns_Only_Active_NonArchived_Tenants_And_SlugHeader_Resolves_Correctly()
        {
            var dbName = $"dir_{Guid.NewGuid():N}";
            var services = new ServiceCollection();
            services.AddDbContext<MyDmcDbContext>(o => o.UseInMemoryDatabase(dbName));
            var sp = services.BuildServiceProvider();

            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MyDmcDbContext>();
                db.PlatformTenants.AddRange(
                    new PlatformTenant { Id = 1, Slug = "uno-dmc", DisplayName = "Uno DMC Czechia", Status = "Active", IsPrimaryDefault = true, BrandingJson = "{\"logoUrl\":\"/logo.png\",\"primaryColor\":\"#2563eb\"}" },
                    new PlatformTenant { Id = 2, Slug = "nordic-dmc", DisplayName = "Nordic DMC", Status = "Active", IsPrimaryDefault = false, BrandingJson = "{\"logoUrl\":\"/mydmc-logo.svg\",\"primaryColor\":\"#0d9488\"}" },
                    new PlatformTenant { Id = 3, Slug = "archived-dmc", DisplayName = "Old DMC", Status = "Archived", IsPrimaryDefault = false });
                await db.SaveChangesAsync();

                var tc = new TenantContext();
                var env = new Mock<IWebHostEnvironment>();
                env.SetupGet(e => e.ContentRootPath).Returns(FindApiRoot());
                env.SetupGet(e => e.EnvironmentName).Returns("Development");

                var bootstrapCtrl = new TenantBootstrapController(db, tc, env.Object);
                var ok = Assert.IsType<OkObjectResult>(await bootstrapCtrl.GetDirectory(default));
                var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
                Assert.Contains("uno-dmc", json);
                Assert.Contains("nordic-dmc", json);
                Assert.DoesNotContain("archived-dmc", json);

                // X-Tenant-Slug resolution on shared localhost host
                var mw = new TenantResolutionMiddleware(_ => Task.CompletedTask, NullLogger<TenantResolutionMiddleware>.Instance);
                var ctx = new DefaultHttpContext { RequestServices = sp };
                ctx.Request.Host = new HostString("localhost", 8011);
                ctx.Request.Path = "/api/tenant/bootstrap";
                ctx.Request.Headers[TenantResolutionMiddleware.TenantSlugHeader] = "nordic-dmc";

                var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 100 });
                await mw.InvokeAsync(ctx, tc, cache, env.Object);
                Assert.Equal(2, tc.TenantId);
                Assert.Equal("nordic-dmc", tc.TenantSlug);
                Assert.Equal("SlugHeader", tc.ResolutionSource);

                // Unknown slug fails closed with 404 TenantNotFound
                var badCtx = new DefaultHttpContext { RequestServices = sp };
                badCtx.Request.Host = new HostString("localhost", 8011);
                badCtx.Request.Path = "/api/auth/login";
                badCtx.Request.Headers[TenantResolutionMiddleware.TenantSlugHeader] = "does-not-exist";
                await mw.InvokeAsync(badCtx, new TenantContext(), cache, env.Object);
                Assert.Equal(404, badCtx.Response.StatusCode);
            }
        }

        [Fact]
        public async Task LogoUpload_Stores_In_TenantJail_And_Serves_Isolated_Per_Tenant()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), $"mydmc_logo_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempRoot);
            try
            {
                var tc = new TenantContext();
                tc.SetTenant(2, "alpine-dmc", "Alpine DMC", "Test", false, false);
                var db = new MyDmcDbContext(
                    new DbContextOptionsBuilder<MyDmcDbContext>().UseInMemoryDatabase($"logo_{Guid.NewGuid():N}").Options,
                    null, tc);
                db.PlatformTenants.Add(new PlatformTenant { Id = 2, Slug = "alpine-dmc", DisplayName = "Alpine DMC", Status = "Active" });
                await db.SaveChangesAsync();

                var env = new Mock<IWebHostEnvironment>();
                env.SetupGet(e => e.ContentRootPath).Returns(tempRoot);
                var cfg = new ConfigurationBuilder().Build();
                var storage = new TenantStorageAdapter(tc, env.Object, cfg);
                var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 100 });
                var composer = new TenantConfigurationComposer(db, cache, env.Object);

                var orgCtrl = new TenantOrganizationController(db, tc, composer, storage, cache);
                orgCtrl.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
                orgCtrl.Request.Headers["X-User-Role"] = "Administrator";

                var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg'><circle cx='8' cy='8' r='8'/></svg>");
                var formFile = new FormFile(new MemoryStream(svgBytes), 0, svgBytes.Length, "file", "alpine.svg");

                var uploadRes = Assert.IsType<OkObjectResult>(await orgCtrl.UploadLogo(formFile, default));
                var uploadJson = System.Text.Json.JsonSerializer.Serialize(uploadRes.Value);
                Assert.Contains("/api/tenant/logo/alpine-dmc?v=", uploadJson);

                var bootstrapCtrl = new TenantBootstrapController(db, tc, env.Object);
                var fileRes = Assert.IsType<FileContentResult>(await bootstrapCtrl.GetTenantLogo("alpine-dmc", default));
                Assert.Equal("image/svg+xml", fileRes.ContentType);
                Assert.Contains("<circle", Encoding.UTF8.GetString(fileRes.FileContents));

                // Path traversal slug rejected cleanly
                var badRes = await bootstrapCtrl.GetTenantLogo("../uno-dmc", default);
                Assert.IsType<BadRequestObjectResult>(badRes);
            }
            finally
            {
                try { Directory.Delete(tempRoot, recursive: true); } catch { }
            }
        }
    }
}
