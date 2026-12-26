using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using Xunit;

namespace MyDmc.Api.Tests
{
    public class TourExcursionSalesCatalogSelectionTests
    {
        private static MyDmcDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: $"UnoCatalogSelTest_{Guid.NewGuid():N}")
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;
            return new MyDmcDbContext(options);
        }

        private static TourExcursionSalesController CreateController(MyDmcDbContext db)
        {
            var ctrl = new TourExcursionSalesController(db);
            ctrl.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            };
            return ctrl;
        }

        private static async Task<(Tour tour, List<Excursion> excursions, List<ExcursionPackage> packages, Passenger pax)> SeedTourAndCatalogAsync(
            MyDmcDbContext db,
            bool accountingClosed = false)
        {
            var project = new Project
            {
                ProjectCode = "PRJ-CAT-01",
                Description = "Catalog Test Series"
            };
            db.Projects.Add(project);
            await db.SaveChangesAsync();

            var status = new TourStatus { Name = "Confirmed" };
            db.TourStatuses.Add(status);
            await db.SaveChangesAsync();

            var tour = new Tour
            {
                ProjectId = project.Id,
                TourCode = "EXC-CAT-TEST-01",
                Destination = "Prague / Vienna / Budapest",
                ArrivalDate = new DateTime(2026, 7, 10),
                EndDate = new DateTime(2026, 7, 16),
                Pax = 1,
                TourStatusId = status.Id,
                AccountingClosed = accountingClosed
            };
            db.Tours.Add(tour);
            await db.SaveChangesAsync();

            var pax = new Passenger
            {
                TourId = tour.Id,
                FirstName = "Alice",
                LastName = "Tester",
                RoomType = "Double",
                RoomNumber = 101
            };
            db.Passengers.Add(pax);

            var excursions = new List<Excursion>
            {
                new() { Name = "Danube Bend Cruise", TourCode = "BDP-Boat", Type = "Boat", Price = 45m, SalePrice = 45m },
                new() { Name = "Karlovy Vary Day Trip", TourCode = "PRG-KV", Type = "Tour", Price = 65m, SalePrice = 65m },
                new() { Name = "Hallstatt Lake Excursion", TourCode = "VN-Hallst", Type = "Tour", Price = 75m, SalePrice = 75m },
                new() { Name = "Czech Folklore Dinner", TourCode = "PRG-Folk", Type = "Dinner", Price = 55m, SalePrice = 55m },
                new() { Name = "Vltava Jazz Cruise", TourCode = "PRG-Jazz", Type = "Boat", Price = 50m, SalePrice = 50m }
            };
            db.Excursions.AddRange(excursions);

            var pkg1 = new ExcursionPackage
            {
                Code = "PACK-GOLD",
                Name = "Central Europe Gold Pack",
                SalePrice = 160m,
                Currency = "EUR",
                Destination = "Prague",
                IsActive = true
            };
            var pkg2 = new ExcursionPackage
            {
                Code = "PACK-SILVER",
                Name = "Danube Silver Pack",
                SalePrice = 95m,
                Currency = "EUR",
                Destination = "Budapest",
                IsActive = true
            };
            db.ExcursionPackages.AddRange(pkg1, pkg2);
            await db.SaveChangesAsync();

            return (tour, excursions, new List<ExcursionPackage> { pkg1, pkg2 }, pax);
        }

        private static JsonElement ToJsonElement(object value)
        {
            var json = JsonSerializer.Serialize(value);
            return JsonDocument.Parse(json).RootElement;
        }

        [Fact]
        [Trait("Suite", "ExcursionCatalogPersistence")]
        public async Task GetExcursionSales_UntouchedTour_ReturnsDefaultTop4AndAllPackagesWithCustomFlagFalse()
        {
            await using var db = CreateInMemoryDb();
            var (tour, excursions, packages, _) = await SeedTourAndCatalogAsync(db);
            var ctrl = CreateController(db);

            var res = await ctrl.GetExcursionSales(tour.Id) as OkObjectResult;
            Assert.NotNull(res);

            var root = ToJsonElement(res!.Value!);
            Assert.False(root.GetProperty("hasCustomCatalogSelection").GetBoolean());

            var selectedExcIds = root.GetProperty("selectedExcursionIds").EnumerateArray().Select(x => x.GetInt32()).ToList();
            var selectedPkgIds = root.GetProperty("selectedPackageIds").EnumerateArray().Select(x => x.GetInt32()).ToList();

            Assert.Equal(4, selectedExcIds.Count);
            Assert.DoesNotContain(excursions.Last().Id, selectedExcIds);
            Assert.Equal(packages.Select(p => p.Id).OrderBy(x => x), selectedPkgIds.OrderBy(x => x));
        }

        [Fact]
        [Trait("Suite", "ExcursionCatalogPersistence")]
        public async Task SaveCatalogSelection_DeselectDefaultExcursionAndPackage_PersistsAcrossSubsequentGet()
        {
            await using var db = CreateInMemoryDb();
            var (tour, excursions, packages, _) = await SeedTourAndCatalogAsync(db);
            var ctrl = CreateController(db);

            // Deselect BDP-Boat & PACK-GOLD, keep PRG-KV + PRG-Folk and PACK-SILVER
            var keptExcIds = new List<int> { excursions[1].Id, excursions[3].Id };
            var keptPkgIds = new List<int> { packages[1].Id };

            var putRes = await ctrl.SaveCatalogSelection(tour.Id, new CatalogSelectionRequest
            {
                SelectedExcursionIds = keptExcIds,
                SelectedPackageIds = keptPkgIds
            }) as OkObjectResult;
            Assert.NotNull(putRes);

            // Simulate page reload via fresh GET
            var getRes = await ctrl.GetExcursionSales(tour.Id) as OkObjectResult;
            Assert.NotNull(getRes);
            var root = ToJsonElement(getRes!.Value!);

            Assert.True(root.GetProperty("hasCustomCatalogSelection").GetBoolean());
            Assert.Equal(
                keptExcIds.OrderBy(x => x),
                root.GetProperty("selectedExcursionIds").EnumerateArray().Select(x => x.GetInt32()).OrderBy(x => x));
            Assert.Equal(
                keptPkgIds.OrderBy(x => x),
                root.GetProperty("selectedPackageIds").EnumerateArray().Select(x => x.GetInt32()).OrderBy(x => x));

            var excItems = root.GetProperty("excursions").EnumerateArray().ToList();
            Assert.False(excItems.First(e => e.GetProperty("id").GetInt32() == excursions[0].Id).GetProperty("isSelected").GetBoolean());
            Assert.True(excItems.First(e => e.GetProperty("id").GetInt32() == excursions[1].Id).GetProperty("isSelected").GetBoolean());

            var pkgItems = root.GetProperty("packages").EnumerateArray().ToList();
            Assert.False(pkgItems.First(p => p.GetProperty("id").GetInt32() == packages[0].Id).GetProperty("isSelected").GetBoolean());
            Assert.True(pkgItems.First(p => p.GetProperty("id").GetInt32() == packages[1].Id).GetProperty("isSelected").GetBoolean());
        }

        [Fact]
        [Trait("Suite", "ExcursionCatalogPersistence")]
        public async Task SaveCatalogSelection_ClearAllToEmptyArrays_DoesNotFallbackToDefaultsOrAllPackages()
        {
            await using var db = CreateInMemoryDb();
            var (tour, _, _, _) = await SeedTourAndCatalogAsync(db);
            var ctrl = CreateController(db);

            await ctrl.SaveCatalogSelection(tour.Id, new CatalogSelectionRequest
            {
                SelectedExcursionIds = new List<int>(),
                SelectedPackageIds = new List<int>()
            });

            var getRes = await ctrl.GetExcursionSales(tour.Id) as OkObjectResult;
            Assert.NotNull(getRes);
            var root = ToJsonElement(getRes!.Value!);

            Assert.True(root.GetProperty("hasCustomCatalogSelection").GetBoolean());
            Assert.Empty(root.GetProperty("selectedExcursionIds").EnumerateArray());
            Assert.Empty(root.GetProperty("selectedPackageIds").EnumerateArray());
        }

        [Fact]
        [Trait("Suite", "ExcursionCatalogPersistence")]
        public async Task SaveCatalogSelection_ReAddFromCatalog_PersistsExactSelectedSet()
        {
            await using var db = CreateInMemoryDb();
            var (tour, excursions, packages, _) = await SeedTourAndCatalogAsync(db);
            var ctrl = CreateController(db);

            // First clear all
            await ctrl.SaveCatalogSelection(tour.Id, new CatalogSelectionRequest
            {
                SelectedExcursionIds = new List<int>(),
                SelectedPackageIds = new List<int>()
            });

            // Re-add non-default PRG-Jazz excursion and PACK-GOLD
            var reAddedExc = new List<int> { excursions[4].Id };
            var reAddedPkg = new List<int> { packages[0].Id };
            await ctrl.SaveCatalogSelection(tour.Id, new CatalogSelectionRequest
            {
                SelectedExcursionIds = reAddedExc,
                SelectedPackageIds = reAddedPkg
            });

            var getRes = await ctrl.GetExcursionSales(tour.Id) as OkObjectResult;
            Assert.NotNull(getRes);
            var root = ToJsonElement(getRes!.Value!);

            Assert.Equal(reAddedExc, root.GetProperty("selectedExcursionIds").EnumerateArray().Select(x => x.GetInt32()).ToList());
            Assert.Equal(reAddedPkg, root.GetProperty("selectedPackageIds").EnumerateArray().Select(x => x.GetInt32()).ToList());
        }

        [Fact]
        [Trait("Suite", "ExcursionCatalogPersistence")]
        public async Task SaveCatalogSelection_WhenAccountingClosed_Returns409Conflict()
        {
            await using var db = CreateInMemoryDb();
            var (tour, excursions, _, _) = await SeedTourAndCatalogAsync(db, accountingClosed: true);
            var ctrl = CreateController(db);

            var res = await ctrl.SaveCatalogSelection(tour.Id, new CatalogSelectionRequest
            {
                SelectedExcursionIds = new List<int> { excursions[0].Id },
                SelectedPackageIds = new List<int>()
            });

            var conflict = Assert.IsType<ConflictObjectResult>(res);
            var root = ToJsonElement(conflict.Value!);
            Assert.Equal("TOUR_ACCOUNTING_CLOSED", root.GetProperty("code").GetString());
        }

        [Fact]
        [Trait("Suite", "ExcursionCatalogPersistence")]
        public async Task BulkSettlement_PersistsSelectedExcursionAndPackageIds()
        {
            await using var db = CreateInMemoryDb();
            var (tour, excursions, packages, pax) = await SeedTourAndCatalogAsync(db);
            var ctrl = CreateController(db);

            var settledExc = new List<int> { excursions[4].Id };
            var settledPkg = new List<int> { packages[0].Id };

            var res = await ctrl.BulkSettlement(tour.Id, new BulkSettlementRequest
            {
                SettledBy = "Test Guide",
                SelectedExcursionIds = settledExc,
                SelectedPackageIds = settledPkg,
                Sales = new List<ExcursionSaleItemDto>
                {
                    new()
                    {
                        PassengerId = pax.Id,
                        ExcursionId = excursions[4].Id,
                        UnitPrice = 50m,
                        PaymentMethod = "Cash EUR"
                    }
                }
            });

            var ok = Assert.IsType<OkObjectResult>(res);
            Assert.NotNull(ok.Value);

            var getRes = await ctrl.GetExcursionSales(tour.Id) as OkObjectResult;
            var root = ToJsonElement(getRes!.Value!);
            Assert.True(root.GetProperty("hasCustomCatalogSelection").GetBoolean());
            Assert.Equal(settledExc, root.GetProperty("selectedExcursionIds").EnumerateArray().Select(x => x.GetInt32()).ToList());
            Assert.Equal(settledPkg, root.GetProperty("selectedPackageIds").EnumerateArray().Select(x => x.GetInt32()).ToList());
        }
    }
}
