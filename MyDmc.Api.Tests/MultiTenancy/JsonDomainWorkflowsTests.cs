using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Platform;
using MyDmc.Api.Services.Workflows;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class JsonDomainWorkflowsTests
    {
        private static (MyDmcDbContext Db, TenantConfigurationComposer Composer, ServiceMapAndItineraryEngine Engine, MetadataDynamicSchemaEngine Meta) Build()
        {
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>().UseInMemoryDatabase("M4_" + Guid.NewGuid().ToString("N")).Options,
                null, new TenantContext());
            var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 200 });
            var env = new Mock<IWebHostEnvironment>();
            env.SetupGet(e => e.ContentRootPath).Returns(FindApiRoot());
            var composer = new TenantConfigurationComposer(db, cache, env.Object);
            return (db, composer, new ServiceMapAndItineraryEngine(composer), new MetadataDynamicSchemaEngine(composer));
        }

        [Fact]
        public async Task ServiceMap_Calculates_PerRoomNight_And_Custom_Tenant_Category()
        {
            var (_, composer, engine, _) = Build();
            var acc = await engine.CalculateServicePriceAsync(1, "ACCOMMODATION", pax: 40, rooms: 20, nights: 3, days: 4, unitRate: 110m);
            Assert.Equal("PER_ROOM_NIGHT", acc.PricingFormula);
            Assert.Equal(6600m, acc.TotalAmount);
            Assert.True(acc.IncludeGuideRoom);

            // Tenant #2 adds custom FERRY_CROSSING category
            var d = await composer.SaveDraftAsync(2, "ServiceMap",
                "{\"categories\":[{\"code\":\"FERRY_CROSSING\",\"label\":\"Ferry Crossing\",\"pricingFormula\":\"PER_PAX_NIGHT\",\"vatBucket\":\"EXEMPT\",\"glAccount\":\"519100\"}]}",
                "admin@t2.com");
            await composer.PublishDraftAsync(2, "ServiceMap", d.Version, "admin@t2.com");

            var ferry = await engine.CalculateServicePriceAsync(2, "FERRY_CROSSING", pax: 30, rooms: 15, nights: 2, days: 2, unitRate: 25m);
            Assert.Equal(1500m, ferry.TotalAmount);
            Assert.Equal("519100", ferry.GlAccount);
        }

        [Fact]
        public async Task Itinerary_Engine_Computes_RoomMix_Vehicle_And_FreeTourLeaders()
        {
            var (_, _, engine, _) = Build();
            var prev = await engine.PreviewItineraryRulesAsync(1, pax: 40, nights: 4, starTier: 4);
            Assert.Equal("Coach 50", prev.RecommendedVehicle);
            Assert.Equal(1, prev.FreeTourLeaders);
            Assert.Equal(18.0m, prev.MarginFloorPct);
            Assert.True(prev.DblRooms > 0 && prev.SglRooms > 0);
        }

        [Fact]
        public async Task Metadata_Engine_Validates_Required_CustomFields_And_Excel_Aliases()
        {
            var (_, composer, _, meta) = Build();
            var d = await composer.SaveDraftAsync(2, "Metadata",
                "{\"customFields\":{\"Hotel\":[{\"key\":\"CoachParkingBay\",\"label\":\"Coach Parking Bay\",\"dataType\":\"string\",\"required\":true}]},\"excelImportHeaderAliases\":{\"Otel\":\"HotelName\"}}",
                "admin@t2.com");
            await composer.PublishDraftAsync(2, "Metadata", d.Version, "admin@t2.com");

            var bad = await meta.ValidateCustomFieldsAsync(2, "Hotel", "{}");
            Assert.False(bad.Valid);
            Assert.Contains(bad.Errors, e => e.Contains("CoachParkingBay"));

            var good = await meta.ValidateCustomFieldsAsync(2, "Hotel", "{\"CoachParkingBay\":\"BAY-4\"}");
            Assert.True(good.Valid);

            // Tenant #1 unaffected
            var t1 = await meta.ValidateCustomFieldsAsync(1, "Hotel", "{}");
            Assert.True(t1.Valid);

            var aliases = await meta.ResolveExcelHeaderAliasesAsync(2);
            Assert.Equal("HotelName", aliases["Otel"]);
        }

        private static string FindApiRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var c = Path.Combine(dir.FullName, "MyDmc.Api");
                if (Directory.Exists(c)) return c;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("MyDmc.Api root not found.");
        }
    }
}
