using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Integrations;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.Integrations
{
    public class MetadataHotelCatalogSyncTests
    {
        private static (MyDmcDbContext Db, TenantContext TenantCtx, MetadataHotelCatalogSyncService Svc) CreateHarness(int tenantId = 1, string slug = "t-alpha")
        {
            var tenantCtx = new TenantContext();
            tenantCtx.SetTenant(tenantId, slug, $"Tenant {tenantId}", "Test", true, false);
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>()
                    .UseInMemoryDatabase("M11A_" + Guid.NewGuid().ToString("N"))
                    .Options,
                null,
                tenantCtx);
            return (db, tenantCtx, new MetadataHotelCatalogSyncService(db, tenantCtx));
        }

        [Fact]
        public async Task TC_M11A_01_Tier1_Exact_Supplier_Id_Deduplication_Updates_In_Place()
        {
            var (db, _, svc) = CreateHarness(10);
            db.Hotels.Add(new Hotel
            {
                TenantId = 10,
                Name = "Grand Praha",
                Location = "Prague",
                StarRating = 4,
                RateHawkHid = 777001,
                IsRateHawkSynced = true,
                SupplierSource = "RATEHAWK",
                DoubleRoomRate = 120m
            });
            await db.SaveChangesAsync();

            var outcome = await svc.UpsertSupplierHotelAsync(10, new SupplierHotelInput(
                Name: "Grand Praha Renamed",
                City: "Prague",
                CountryCode: "CZ",
                RegionCode: "CENTRAL_EUROPE",
                StarRating: 4,
                Provider: "RH",
                RateHawkHid: 777001,
                ReviewScore: 8.9m,
                BenchmarkDblRateEur: 145m));

            Assert.False(outcome.Inserted);
            Assert.Single(await db.Hotels.Where(h => h.TenantId == 10).ToListAsync());
            Assert.Equal(145m, outcome.Hotel.LastBenchmarkDblRateEur);
            Assert.Equal(8.9m, outcome.Hotel.ReviewScore);
        }

        [Fact]
        public async Task TC_M11A_02_Contract_Rate_Shield_Protects_Direct_Contract_Pricing()
        {
            var (db, _, svc) = CreateHarness(10);
            db.Hotels.Add(new Hotel
            {
                TenantId = 10,
                Name = "Ambassador Zlata Husa",
                Location = "Prague",
                StarRating = 5,
                HasDirectContract = true,
                DoubleRoomRate = 110m,
                DoublePaxRate = 55m,
                RateHawkHid = 999111,
                SupplierSource = "CONTRACTED"
            });
            await db.SaveChangesAsync();

            var outcome = await svc.UpsertSupplierHotelAsync(10, new SupplierHotelInput(
                Name: "Ambassador Zlata Husa",
                City: "Prague",
                CountryCode: "CZ",
                RegionCode: "CENTRAL_EUROPE",
                StarRating: 5,
                Provider: "RH",
                RateHawkHid: 999111,
                BenchmarkDblRateEur: 260m));

            Assert.False(outcome.Inserted);
            Assert.True(outcome.ShieldedContract);
            Assert.Equal(110m, outcome.Hotel.DoubleRoomRate); // Shielded!
            Assert.Equal(55m, outcome.Hotel.DoublePaxRate);   // Shielded!
            Assert.Equal(260m, outcome.Hotel.LastBenchmarkDblRateEur); // Benchmark updated
        }

        [Fact]
        public async Task TC_M11A_03_Cross_Provider_Fuzzy_Link_Merges_RH_And_DFS()
        {
            var (db, _, svc) = CreateHarness(10);
            db.Hotels.Add(new Hotel
            {
                TenantId = 10,
                Name = "Hotel Černý Slon",
                Location = "Prague",
                StarRating = 4,
                HasDirectContract = false,
                IsRateHawkSynced = true,
                RateHawkHid = 555001,
                SupplierSource = "RATEHAWK",
                CityNormalized = "prague",
                DoubleRoomRate = 130m
            });
            await db.SaveChangesAsync();

            var outcome = await svc.UpsertSupplierHotelAsync(10, new SupplierHotelInput(
                Name: "Cerny Slon Hotel",
                City: "Prague",
                CountryCode: "CZ",
                RegionCode: "CENTRAL_EUROPE",
                StarRating: 4,
                Provider: "DFS",
                DataForSeoHotelId: "dfs-prague-slon",
                BenchmarkDblRateEur: 138m));

            Assert.False(outcome.Inserted);
            Assert.True(outcome.Hotel.IsRateHawkSynced);
            Assert.True(outcome.Hotel.IsDataForSeoSynced);
            Assert.Equal("dfs-prague-slon", outcome.Hotel.DataForSeoHotelId);
            Assert.Equal("RH_DFS", outcome.Hotel.SupplierSource);
        }

        [Fact]
        public async Task TC_M11A_04_Tenant_Isolation_Never_Matches_Across_Tenants()
        {
            var (db, tCtx, svc) = CreateHarness(10, "tenant-a");
            db.Hotels.Add(new Hotel
            {
                TenantId = 20,
                Name = "Shared Name Plaza",
                Location = "Vienna",
                StarRating = 4,
                RateHawkHid = 888222,
                IsRateHawkSynced = true
            });
            await db.SaveChangesAsync();

            var outcome = await svc.UpsertSupplierHotelAsync(10, new SupplierHotelInput(
                Name: "Shared Name Plaza",
                City: "Vienna",
                CountryCode: "AT",
                RegionCode: "CENTRAL_EUROPE",
                StarRating: 4,
                Provider: "RH",
                RateHawkHid: 888222,
                BenchmarkDblRateEur: 160m));

            Assert.True(outcome.Inserted);
            Assert.Equal(10, outcome.Hotel.TenantId);
            Assert.Equal(1, await db.Hotels.Where(h => h.TenantId == 10).CountAsync());
        }

        [Fact]
        public async Task TC_M11A_05_Regional_Sync_And_SoftBooking_Harvest_Persist_Cleanly()
        {
            var (db, _, svc) = CreateHarness(10);
            var syncRes = await svc.SyncRegionalHotelsAsync(10, new RegionalHotelSyncRequest(
                RegionCode: "CENTRAL_EUROPE",
                Cities: new List<string> { "Prague", "Vienna" },
                StarRatings: new List<int> { 4 },
                Provider: "ALL"));

            Assert.Equal(4, syncRes.TotalProcessed);
            Assert.Equal(2, syncRes.InsertedCount);
            Assert.Equal(2, syncRes.UpdatedCount);

            var harvested = await svc.HarvestSoftBookingCandidatesAsync(10, new[]
            {
                new SupplierHotelInput("Bohemia Boutique", "Prague", "CZ", "CENTRAL_EUROPE", 4, "DFS", DataForSeoHotelId: "dfs-boh-1", BenchmarkDblRateEur: 142m)
            });
            Assert.Equal(1, harvested);
        }
    }
}
