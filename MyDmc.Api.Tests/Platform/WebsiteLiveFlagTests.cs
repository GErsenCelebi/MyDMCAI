using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.Platform
{
    public class WebsiteLiveFlagTests
    {
        private static (MyDmcDbContext Db, TenantContext TenantCtx, PublicLandingController Ctrl, Mock<ITenantCapabilityService> Caps, IMemoryCache Cache) CreateHarness()
        {
            var tenantCtx = new TenantContext();
            tenantCtx.SetTenant(1, "alpha-dmc", "Alpha DMC", "Test", true, false);
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>()
                    .UseInMemoryDatabase("M11C_" + Guid.NewGuid().ToString("N"))
                    .Options,
                null,
                tenantCtx);
            db.PlatformTenants.Add(new PlatformTenant
            {
                Id = 1,
                Slug = "alpha-dmc",
                DisplayName = "Alpha DMC",
                PlanTier = "Enterprise",
                Status = "Active",
                IsPrimaryDefault = true,
                BrandingJson = "{\"brandName\":\"Alpha Travel\",\"primaryColor\":\"#0F766E\",\"accentColor\":\"#14B8A6\"}"
            });
            db.SaveChanges();

            var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 200 });
            var caps = new Mock<ITenantCapabilityService>();
            caps.Setup(c => c.IsEnabledAsync(1, PublicLandingController.CapabilityKey, null, default)).ReturnsAsync(false);
            var ff = new Mock<IFeatureFlagService>();
            ff.Setup(f => f.IsEnabledAsync(FeatureFlagKeys.WebsiteLive)).ReturnsAsync(false);

            var ctrl = new PublicLandingController(db, tenantCtx, caps.Object, ff.Object, cache)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            return (db, tenantCtx, ctrl, caps, cache);
        }

        [Fact]
        public async Task TC_M11C_01_Default_WebsiteLive_Is_False_And_Payload_Exposes_Only_Public_Fields()
        {
            var (_, _, ctrl, _, _) = CreateHarness();
            var res = Assert.IsType<OkObjectResult>(await ctrl.GetPublicLandingConfig("alpha-dmc"));
            var json = JsonSerializer.Serialize(res.Value);
            using var doc = JsonDocument.Parse(json);
            Assert.False(doc.RootElement.GetProperty("websiteLive").GetBoolean());
            Assert.Equal("Alpha Travel", doc.RootElement.GetProperty("brandName").GetString());
            Assert.Equal("/alpha-dmc/login", doc.RootElement.GetProperty("loginPath").GetString());
            Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("email", json, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task TC_M11C_02_Non_Admin_Cannot_Toggle_WebsiteLive()
        {
            var (_, _, ctrl, _, _) = CreateHarness();
            ctrl.HttpContext.Request.Headers["X-User-Role"] = "Manager";
            var res = Assert.IsType<ObjectResult>(await ctrl.SetWebsiteLive(new UpdateWebsiteLiveRequest(true), default));
            Assert.Equal(StatusCodes.Status403Forbidden, res.StatusCode);
        }

        [Fact]
        public async Task TC_M11C_03_Admin_Toggle_Invalidates_Cache_Immediately()
        {
            var (_, _, ctrl, caps, cache) = CreateHarness();

            // Prime cache with OFF
            var before = Assert.IsType<OkObjectResult>(await ctrl.GetPublicLandingConfig("alpha-dmc"));
            Assert.False(JsonDocument.Parse(JsonSerializer.Serialize(before.Value)).RootElement.GetProperty("websiteLive").GetBoolean());

            // Admin flips ON and capability mock reflects new DB state
            ctrl.HttpContext.Request.Headers["X-User-Role"] = "Administrator";
            caps.Setup(c => c.IsEnabledAsync(1, PublicLandingController.CapabilityKey, null, default)).ReturnsAsync(true);
            var toggleRes = Assert.IsType<OkObjectResult>(await ctrl.SetWebsiteLive(new UpdateWebsiteLiveRequest(true), default));
            Assert.True(JsonDocument.Parse(JsonSerializer.Serialize(toggleRes.Value)).RootElement.GetProperty("websiteLive").GetBoolean());

            // Next anonymous read reflects ON immediately (cache invalidated)
            var after = Assert.IsType<OkObjectResult>(await ctrl.GetPublicLandingConfig("alpha-dmc"));
            Assert.True(JsonDocument.Parse(JsonSerializer.Serialize(after.Value)).RootElement.GetProperty("websiteLive").GetBoolean());
        }
    }
}
