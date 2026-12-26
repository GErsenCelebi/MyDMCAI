using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.RoutePlanning;
using Xunit;

namespace MyDmc.Api.Tests.RoutePlanning
{
    public class ProjectItineraryRouteTests
    {
        private static MyDmcDbContext CreateInMemoryDb()
        {
            var opts = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase($"UnoProjectItineraryRouteTests_{Guid.NewGuid():N}")
                .Options;
            return new MyDmcDbContext(opts);
        }

        private static byte[] BuildSampleRouteWorkbookBytes()
        {
            using var wb = new XLWorkbook();

            void AddBlock(IXLWorksheet ws, ref int r, string title, string arrow, string duration, string corridor, int rowsCount)
            {
                ws.Cell(r++, 2).Value = title;
                ws.Cell(r++, 2).Value = arrow;
                ws.Cell(r++, 2).Value = "Kaynak: UNO DMC, Tur Rotaları 2027, TourRoutes.jpeg";
                ws.Cell(r++, 2).Value = duration;
                ws.Cell(r, 2).Value = "Ana Parkur";
                ws.Cell(r++, 3).Value = corridor;
                ws.Cell(r, 2).Value = "Gün";
                ws.Cell(r, 3).Value = "Parkur";
                ws.Cell(r++, 4).Value = "Program / Operasyonel İçerik";
                for (int d = 1; d <= rowsCount; d++)
                {
                    ws.Cell(r, 2).Value = d;
                    ws.Cell(r, 3).Value = d == 1 ? "İstanbul – Prag" : (d == rowsCount ? "Budapeşte – İstanbul" : $"Gün {d} Şehir");
                    ws.Cell(r++, 4).Value = $"Gün {d} içeriği";
                }
            }

            var wsPvb = wb.Worksheets.Add("PVB");
            int r = 1;
            AddBlock(wsPvb, ref r, "Prag → Budapeşte — 2027", "BUD-->PRG", "6 Gece / 7 Gün", "İstanbul → Prag → Viyana → Budapeşte → İstanbul", 7);

            var wsFra = wb.Worksheets.Add("FRAMUC");
            r = 1;
            AddBlock(wsFra, ref r, "Frankfurt → Münih — 2027", "FRA-->MUC", "7 Gece / 8 Gün", "İstanbul → Frankfurt → Münih → İstanbul", 7);

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        [Fact]
        public async Task PreviewAndCommit_ExcelWorkbook_RecommendsProjectMatchingRoutes_FlagsAnomalies_AndCreatesVersionedItineraries()
        {
            await using var db = CreateInMemoryDb();
            db.Projects.Add(new Project { Id = 1, ProjectCode = "OA-PRG-BUD", Description = "Orta Avrupa Prag Budapeşte", ProjectStatusId = 1, BaseCurrency = "EUR" });
            db.Tours.Add(new Tour
            {
                Id = 101,
                ProjectId = 1,
                TourCode = "PVB10012027",
                Destination = "Prag Viyana Budapeşte",
                ArrivalDate = new DateTime(2027, 1, 10),
                EndDate = new DateTime(2027, 1, 16)
            });
            await db.SaveChangesAsync();

            var extractor = new RouteGuideExtractorService(db);
            var svc = new ProjectItineraryRouteService(db, extractor);
            var xlsxBytes = BuildSampleRouteWorkbookBytes();

            var preview = await svc.PreviewImportFromRouteGuideAsync(1, "TourRoutes_2027.xlsx", xlsxBytes);
            Assert.Equal("ExcelWorkbookParser(xlsx)", preview.ExtractionSource);
            Assert.Equal(2, preview.RoutesCount);
            Assert.Equal(1, preview.AnomalyCount);
            Assert.Equal(1, preview.RecommendedCount);

            var pvbItem = Assert.Single(preview.Items, i => i.Route.SheetName == "PVB");
            Assert.True(pvbItem.RecommendedForProject);
            Assert.Contains("PVB10012027", pvbItem.MatchedProjectTourCodes);
            Assert.False(pvbItem.AlreadyExistsInProject);

            var fraItem = Assert.Single(preview.Items, i => i.Route.SheetName == "FRAMUC");
            Assert.False(fraItem.RecommendedForProject);
            Assert.True(fraItem.Route.HasAnomalyFlag);

            // Commit first time
            var commit1 = await svc.CommitImportedRoutesAsync(1, new List<ExtractedRouteDto> { pvbItem.Route }, createNewVersionIfExists: true);
            Assert.Equal(1, commit1.CreatedCount);
            var firstItn = Assert.Single(commit1.Itineraries);
            Assert.Equal("PVB", firstItn.ItineraryCode);
            Assert.Equal(7, firstItn.DurationDays);
            Assert.Equal(6, firstItn.DurationNights);

            // Re-commit with createNewVersionIfExists=true -> creates PVB-V2 instead of overwriting PVB
            var preview2 = await svc.PreviewImportFromRouteGuideAsync(1, "TourRoutes_2027.xlsx", xlsxBytes);
            var pvbItem2 = Assert.Single(preview2.Items, i => i.Route.SheetName == "PVB");
            Assert.True(pvbItem2.AlreadyExistsInProject);
            Assert.Equal(firstItn.Id, pvbItem2.ExistingItineraryId);

            var commit2 = await svc.CommitImportedRoutesAsync(1, new List<ExtractedRouteDto> { pvbItem2.Route }, createNewVersionIfExists: true);
            Assert.Equal(1, commit2.CreatedCount);
            var secondItn = Assert.Single(commit2.Itineraries);
            Assert.Equal("PVB-V2", secondItn.ItineraryCode);
            Assert.Equal(2, await db.ProjectItineraries.CountAsync(i => i.ProjectId == 1));
        }

        [Fact]
        public async Task GetItineraryCandidates_ScopesToProjectByDefault_AndExtendsToAllProjectsWhenRequested()
        {
            await using var db = CreateInMemoryDb();
            db.Projects.AddRange(
                new Project { Id = 1, ProjectCode = "PRJ-A", Description = "Project A", ProjectStatusId = 1, BaseCurrency = "EUR" },
                new Project { Id = 2, ProjectCode = "PRJ-B", Description = "Project B", ProjectStatusId = 1, BaseCurrency = "EUR" }
            );
            db.Tours.Add(new Tour
            {
                Id = 201,
                ProjectId = 1,
                TourCode = "PVB15022027",
                Destination = "Prag Viyana Budapeşte",
                ArrivalDate = new DateTime(2027, 2, 15),
                EndDate = new DateTime(2027, 2, 21)
            });

            var daysJson = JsonSerializer.Serialize(new[]
            {
                new ItineraryDayScheduleEntry { DayNumber = 1, Title = "İstanbul - Prag", City = "Prag", OvernightCity = "Prag", Description = "Varış" },
                new ItineraryDayScheduleEntry { DayNumber = 2, Title = "Budapeşte - İstanbul", City = "Budapeşte", OvernightCity = "-", Description = "Dönüş" }
            });

            db.ProjectItineraries.AddRange(
                new ProjectItinerary { Id = 11, ProjectId = 1, ItineraryCode = "ITN-OWN", Title = "Same Project Itinerary", Destination = "Viyana", DurationDays = 7, DurationNights = 6, DaysJson = daysJson },
                new ProjectItinerary { Id = 12, ProjectId = 2, ItineraryCode = "PVB-7D", Title = "Other Project PVB", Destination = "İstanbul → Prag → Budapeşte → İstanbul", DurationDays = 7, DurationNights = 6, DaysJson = daysJson }
            );
            await db.SaveChangesAsync();

            var svc = new ProjectItineraryRouteService(db, new RouteGuideExtractorService(db));

            var scoped = await svc.GetItineraryCandidatesForTourAsync(201, includeAllProjects: false);
            Assert.False(scoped.IncludeAllProjects);
            Assert.Equal(1, scoped.SameProjectItinerariesCount);
            Assert.Equal(2, scoped.TotalAvailableCount);
            var onlyOwn = Assert.Single(scoped.Candidates);
            Assert.Equal(11, onlyOwn.ItineraryId);
            Assert.True(onlyOwn.IsFromSameProject);

            var extended = await svc.GetItineraryCandidatesForTourAsync(201, includeAllProjects: true);
            Assert.True(extended.IncludeAllProjects);
            Assert.Equal(2, extended.Candidates.Count);
            Assert.Equal(12, extended.Candidates[0].ItineraryId); // PVB matches PVB15022027 at highest confidence
            Assert.False(extended.Candidates[0].IsFromSameProject);
            Assert.Equal("PRJ-B", extended.Candidates[0].ProjectCode);
        }

        [Fact]
        public async Task ApplyItineraryToTour_PopulatesDailyPlans_LinksOriginItinerary_PreservesManualEdits_ZeroTourServicesMutation_AndEditingItineraryDoesNotRegressLinkedTour()
        {
            await using var db = CreateInMemoryDb();
            db.Projects.Add(new Project { Id = 3, ProjectCode = "OA-SNAP", Description = "Snapshot Isolation", ProjectStatusId = 1, BaseCurrency = "EUR" });
            db.Tours.AddRange(
                new Tour
                {
                    Id = 301,
                    ProjectId = 3,
                    TourCode = "BVP01032027",
                    Destination = "Budapeşte Viyana Prag",
                    ArrivalDate = new DateTime(2027, 3, 1),
                    EndDate = new DateTime(2027, 3, 4) // 3N / 4D
                },
                new Tour
                {
                    Id = 302,
                    ProjectId = 3,
                    TourCode = "BVP10032027",
                    Destination = "Budapeşte Viyana Prag",
                    ArrivalDate = new DateTime(2027, 3, 10),
                    EndDate = new DateTime(2027, 3, 13) // 3N / 4D
                }
            );
            db.TourServices.Add(new TourService
            {
                Id = 7001,
                TourId = 301,
                ServiceCategoryId = 1,
                Description = "Budapest 4-Star Contracted Hotel",
                UnitPrice = 95m,
                Quantity = 10,
                TotalAmount = 950m
            });
            db.TourDailyPlans.Add(new TourDailyPlan
            {
                TourId = 301,
                DayNumber = 2,
                PlanDate = new DateTime(2027, 3, 2),
                RouteSegment = "Operator Manual Day 2",
                FromCity = "Budapest",
                ToCity = "Budapest",
                OvernightCity = "Budapest",
                ProgramContent = "Custom Thermal Spa Afternoon",
                IsManuallyEdited = true,
                MatchMode = "Manual"
            });

            var v1Days = new List<ItineraryDayScheduleEntry>
            {
                new() { DayNumber = 1, Title = "İstanbul - Budapeşte", City = "Budapeşte", OvernightCity = "Budapeşte", TransitLeg = "İstanbul → Budapeşte", Description = "Original Day 1 v1" },
                new() { DayNumber = 2, Title = "Budapeşte Şehir Turu", City = "Budapeşte", OvernightCity = "Budapeşte", TransitLeg = "Budapeşte", Description = "Original Day 2 v1" },
                new() { DayNumber = 3, Title = "Budapeşte - Viyana - Prag", City = "Prag", OvernightCity = "Prag", TransitLeg = "Budapeşte → Prag", Description = "Original Day 3 v1" },
                new() { DayNumber = 4, Title = "Prag - İstanbul", City = "Prag", OvernightCity = "-", TransitLeg = "Prag → İstanbul", Description = "Original Day 4 v1" }
            };
            var itn = new ProjectItinerary
            {
                Id = 51,
                ProjectId = 3,
                ItineraryCode = "BVP-4D",
                Title = "BVP Short Circuit",
                Destination = "İstanbul → Budapeşte → Prag → İstanbul",
                DurationDays = 4,
                DurationNights = 3,
                DaysJson = JsonSerializer.Serialize(v1Days)
            };
            db.ProjectItineraries.Add(itn);
            await db.SaveChangesAsync();

            var svc = new ProjectItineraryRouteService(db, new RouteGuideExtractorService(db));
            var res1 = await svc.ApplyItineraryToTourDailyPlanAsync(301, 51, "Auto", forceOverwriteManualEdits: false, updatedBy: "tester");

            Assert.Equal(0, res1.TourServicesMutatedCount);
            Assert.Equal(1, res1.PreservedManualDaysCount);
            Assert.Equal(3, res1.AppliedDaysCount);

            var tour301 = await db.Tours.FirstAsync(t => t.Id == 301);
            Assert.Equal(51, tour301.OriginItineraryId);

            // TourServices untouched
            var svcRow = await db.TourServices.SingleAsync(s => s.Id == 7001);
            Assert.Equal(950m, svcRow.TotalAmount);

            // Day 2 manual edit preserved; Day 1 came from v1
            var plans301 = await db.TourDailyPlans.Where(p => p.TourId == 301).OrderBy(p => p.DayNumber).ToListAsync();
            Assert.Equal(4, plans301.Count);
            Assert.Equal("Original Day 1 v1", plans301[0].ProgramContent);
            Assert.True(plans301[1].IsManuallyEdited);
            Assert.Equal("Custom Thermal Spa Afternoon", plans301[1].ProgramContent);

            // Now operator edits the itinerary in Project -> must NOT regress Tour 301, only apply to next Tour 302!
            v1Days[0].Description = "Updated Day 1 v2 Program";
            itn.DaysJson = JsonSerializer.Serialize(v1Days);
            await db.SaveChangesAsync();

            var tour301Day1AfterEdit = await db.TourDailyPlans.FirstAsync(p => p.TourId == 301 && p.DayNumber == 1);
            Assert.Equal("Original Day 1 v1", tour301Day1AfterEdit.ProgramContent);

            var res2 = await svc.ApplyItineraryToTourDailyPlanAsync(302, 51, "Auto", forceOverwriteManualEdits: false, updatedBy: "tester");
            Assert.Equal(4, res2.AppliedDaysCount);
            var tour302Day1 = await db.TourDailyPlans.FirstAsync(p => p.TourId == 302 && p.DayNumber == 1);
            Assert.Equal("Updated Day 1 v2 Program", tour302Day1.ProgramContent);
        }

        [Fact]
        public async Task InstantiateTourFromItinerary_AutoPopulatesTourDailyPlans()
        {
            await using var db = CreateInMemoryDb();
            db.Projects.Add(new Project { Id = 4, ProjectCode = "INST-PRJ", Description = "Instantiate DailyPlan", ProjectStatusId = 1, BaseCurrency = "EUR" });
            var days = new List<ItineraryDayScheduleEntry>
            {
                new() { DayNumber = 1, Title = "İstanbul – Zürih", City = "Zürih", OvernightCity = "Zürih", TransitLeg = "İstanbul → Zürih", Description = "Zürih şehir turu" },
                new() { DayNumber = 2, Title = "Zürih – Basel", City = "Basel", OvernightCity = "Basel", TransitLeg = "Zürih → Basel", Description = "Basel gezisi" },
                new() { DayNumber = 3, Title = "Basel – İstanbul", City = "Basel", OvernightCity = "-", TransitLeg = "Basel → İstanbul", Description = "Dönüş uçuşu" }
            };
            db.ProjectItineraries.Add(new ProjectItinerary
            {
                Id = 61,
                ProjectId = 4,
                ItineraryCode = "ZRHBSL",
                Title = "Zurich Basel 3D",
                Destination = "İstanbul → Zürih → Basel → İstanbul",
                DurationDays = 3,
                DurationNights = 2,
                TargetPax = 25,
                EstimatedSellPricePerPax = 500m,
                DaysJson = JsonSerializer.Serialize(days)
            });
            await db.SaveChangesAsync();

            var routeSvc = new ProjectItineraryRouteService(db, new RouteGuideExtractorService(db));
            var ctrl = new ProjectItinerariesController(db, storageService: null, mediator: null, itineraryRouteService: routeSvc);

            var action = await ctrl.InstantiateTour(61, new InstantiateTourFromItineraryRequest
            {
                TourCode = "ZRHBSL-TEST-1",
                ArrivalDate = new DateTime(2027, 6, 1),
                Pax = 25,
                BaseFee = 500m
            });

            var created = Assert.IsType<CreatedResult>(action.Result);
            var createdTour = Assert.IsType<Tour>(created.Value);
            Assert.Equal(61, createdTour.OriginItineraryId);

            var dailyPlans = await db.TourDailyPlans
                .Where(d => d.TourId == createdTour.Id)
                .OrderBy(d => d.DayNumber)
                .ToListAsync();
            Assert.Equal(3, dailyPlans.Count);
            Assert.Equal("Zürih şehir turu", dailyPlans[0].ProgramContent);
            Assert.Equal("Return Flight", dailyPlans[2].OvernightCity);
        }

        [Fact]
        public async Task AiInspectExcel_DetectsMultiSheetRouteGuideWorkbook_AndCsv_WithoutMisclassifyingRoomingOrMasterData()
        {
            await using var db = CreateInMemoryDb();
            var ctrl = new AIChatController(db, null!, null!, null!, null!, null!, null);

            // 1. Multi-sheet Excel route-guide workbook
            var xlsxBytes = BuildSampleRouteWorkbookBytes();
            await using (var ms = new MemoryStream(xlsxBytes))
            {
                var formFile = new FormFile(ms, 0, xlsxBytes.Length, "file", "TourRoutes_2027.xlsx");
                var action = await ctrl.InspectExcel(formFile);
                var ok = Assert.IsType<OkObjectResult>(action.Result);
                var dto = Assert.IsType<ExcelInspectionResultDto>(ok.Value);
                Assert.True(dto.IsRouteGuideItineraryFile);
                Assert.False(dto.IsMetadataFile);
                Assert.False(dto.IsSalesFile);
                Assert.Equal(2, dto.ExtractedRoutesCount);
                Assert.Equal(1, dto.RouteAnomalyCount);
                Assert.Contains("PVB", dto.RouteSheetsDetected);
                Assert.Contains("FRAMUC", dto.RouteSheetsDetected);
            }

            // 2. Stacked CSV route guide
            string csv =
                ",Bergamo → Basel — 2027,,\n" +
                ",BGY-->BSL,,\n" +
                ",5 Gece / 6 Gün,,\n" +
                ",Ana Parkur,İstanbul → Bergamo → İsviçre → Basel → İstanbul,\n" +
                ",Gün,Parkur,Program / Operasyonel İçerik\n" +
                ",1,İstanbul – Bergamo,Varış\n" +
                ",2,Basel – İstanbul,Dönüş\n";
            var csvBytes = Encoding.UTF8.GetBytes(csv);
            await using (var csvMs = new MemoryStream(csvBytes))
            {
                var csvFile = new FormFile(csvMs, 0, csvBytes.Length, "file", "routes.csv");
                var csvAction = await ctrl.InspectExcel(csvFile);
                var csvOk = Assert.IsType<OkObjectResult>(csvAction.Result);
                var csvDto = Assert.IsType<ExcelInspectionResultDto>(csvOk.Value);
                Assert.True(csvDto.IsRouteGuideItineraryFile);
                Assert.Equal(1, csvDto.ExtractedRoutesCount);
            }

            // 3. Regular MasterData workbook must NOT be misclassified as Route-Guide
            using var mdWb = new XLWorkbook();
            var mdWs = mdWb.Worksheets.Add("Hotels");
            mdWs.Cell(1, 1).Value = "HotelName";
            mdWs.Cell(1, 2).Value = "Location";
            mdWs.Cell(2, 1).Value = "Hilton Budapest";
            mdWs.Cell(2, 2).Value = "Budapest";
            using var mdMs = new MemoryStream();
            mdWb.SaveAs(mdMs);
            var mdBytes = mdMs.ToArray();
            await using (var mdReadMs = new MemoryStream(mdBytes))
            {
                var mdFile = new FormFile(mdReadMs, 0, mdBytes.Length, "file", "MasterData.xlsx");
                var mdAction = await ctrl.InspectExcel(mdFile);
                var mdOk = Assert.IsType<OkObjectResult>(mdAction.Result);
                var mdDto = Assert.IsType<ExcelInspectionResultDto>(mdOk.Value);
                Assert.True(mdDto.IsMetadataFile);
                Assert.False(mdDto.IsRouteGuideItineraryFile);
            }
        }
    }
}
