using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.RoutePlanning;
using Xunit;

namespace MyDmc.Api.Tests.RoutePlanning
{
    public class RouteGuideAndMatcherTests
    {
        private static MyDmcDbContext CreateInMemoryDb()
        {
            var opts = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase($"UnoRoutePlanTests_{Guid.NewGuid():N}")
                .Options;
            return new MyDmcDbContext(opts);
        }

        [Fact]
        public async Task PosterCatalog_Extracts21Routes_AndFlags17Gece8GunAnomaly()
        {
            await using var db = CreateInMemoryDb();
            var extractor = new RouteGuideExtractorService(db, llm: null);

            var result = await extractor.ExtractAndPersistAsync("TourRoutes.jpeg", Array.Empty<byte>(), persistTemplates: true);

            Assert.Equal(21, result.RoutesCount);
            Assert.Equal(21, await db.RoutePlanTemplates.CountAsync());

            var budPrg = result.Routes.FirstOrDefault(r => r.RouteCode == "BUDPRG");
            Assert.NotNull(budPrg);
            Assert.Equal(17, budPrg!.Nights);
            Assert.Equal(8, budPrg.Days);
            Assert.Equal(8, budPrg.DaysList.Count);
            Assert.True(budPrg.HasAnomalyFlag);
            Assert.Equal(7, budPrg.AnomalySuggestedNights);

            var fraMuc = result.Routes.FirstOrDefault(r => r.RouteCode == "FRAMUC");
            Assert.NotNull(fraMuc);
            Assert.True(fraMuc!.HasAnomalyFlag);
            Assert.Equal(6, fraMuc.AnomalySuggestedNights);
        }

        [Fact]
        public void Matcher_RepairsMojibake_OverridesWithExplicitIataPair_AndNormalizesMunzrh()
        {
            Assert.Equal("Büyük Avrupa", TourRouteMatcherService.RepairMojibake("BÃ¼yÃ¼k Avrupa"));
            Assert.Equal("Viyana Şehir Dönüş", TourRouteMatcherService.RepairMojibake("Viyana Åžehir DÃ¶nÃ¼ÅŸ"));

            var tourVieBer = new Tour
            {
                Id = 101,
                TourCode = "GRP-VIEBER-01",
                Destination = "BÃ¼yÃ¼k Avrupa (VIE-BER)",
                ArrivalDate = new DateTime(2027, 5, 10),
                EndDate = new DateTime(2027, 5, 17) // 7 nights
            };
            var (o1, d1, _) = TourRouteMatcherService.ResolveTourCorridor(tourVieBer);
            Assert.Equal("VIE", o1);
            Assert.Equal("BER", d1);

            var tourMunZrh = new Tour
            {
                Id = 102,
                TourCode = "MUNZRH-27",
                Destination = "Bavyera & Alpler MUNZRH",
                ArrivalDate = new DateTime(2027, 6, 1),
                EndDate = new DateTime(2027, 6, 8)
            };
            var (o2, d2, _) = TourRouteMatcherService.ResolveTourCorridor(tourMunZrh);
            Assert.Equal("MUC", o2);
            Assert.Equal("ZRH", d2);
        }

        [Fact]
        public async Task Matcher_HandlesExactReversedAdaptedAndUnmatchedCorridors()
        {
            await using var db = CreateInMemoryDb();
            var extractor = new RouteGuideExtractorService(db);
            await extractor.ExtractAndPersistAsync("TourRoutes.jpeg", Array.Empty<byte>(), persistTemplates: true);

            db.Projects.Add(new Project { Id = 1, ProjectCode = "EU-2027", Description = "EU 2027 Season", ProjectStatusId = 1, BaseCurrency = "EUR" });
            db.Tours.AddRange(
                new Tour
                {
                    Id = 201,
                    ProjectId = 1,
                    TourCode = "EXACT-VIEBER",
                    Destination = "BÃ¼yÃ¼k Avrupa (VIE-BER)",
                    ArrivalDate = new DateTime(2027, 5, 1),
                    EndDate = new DateTime(2027, 5, 8) // 7N Exact
                },
                new Tour
                {
                    Id = 202,
                    ProjectId = 1,
                    TourCode = "REV-BERVIE",
                    Destination = "Berlin -> Viyana (BER-VIE)",
                    ArrivalDate = new DateTime(2027, 5, 10),
                    EndDate = new DateTime(2027, 5, 17) // Reversed VIE->BER (7N)
                },
                new Tour
                {
                    Id = 203,
                    ProjectId = 1,
                    TourCode = "ADAPT-MUCZRH-8N",
                    Destination = "MUNZRH Plus",
                    ArrivalDate = new DateTime(2027, 6, 1),
                    EndDate = new DateTime(2027, 6, 9) // 8N (+1N over 7N MUCZRH)
                },
                new Tour
                {
                    Id = 204,
                    ProjectId = 1,
                    TourCode = "UNMATCHED-TYO",
                    Destination = "Tokyo Kyoto Osaka",
                    ArrivalDate = new DateTime(2027, 7, 1),
                    EndDate = new DateTime(2027, 7, 8)
                }
            );
            await db.SaveChangesAsync();

            var matcher = new TourRouteMatcherService(db);
            var matches = await matcher.MatchToursAsync(projectId: 1);

            var exact = matches.First(m => m.TourId == 201);
            Assert.Equal("Exact", exact.MatchMode);
            Assert.Equal("VIEBER", exact.MatchedRouteCode);
            Assert.Equal(8, exact.PreviewDays.Count);

            var rev = matches.First(m => m.TourId == 202);
            Assert.Equal("Reversed", rev.MatchMode);
            Assert.Equal("VIEBER", rev.MatchedRouteCode);
            Assert.StartsWith("Berlin", rev.PreviewDays.First().FromCity, StringComparison.OrdinalIgnoreCase);

            var adapted = matches.First(m => m.TourId == 203);
            Assert.Equal("Adapted", adapted.MatchMode);
            Assert.Equal("MUCZRH", adapted.MatchedRouteCode);
            Assert.Equal(9, adapted.PreviewDays.Count); // Adapted 7N -> 8N = 9 days!

            var unmatched = matches.First(m => m.TourId == 204);
            Assert.Equal("Unmatched", unmatched.MatchMode);
            Assert.Null(unmatched.MatchedTemplateId);
        }

        [Fact]
        public async Task ApplyPlans_CreatesDailyPlans_PreservesManualEdits_AndLeavesTourServicesZeroMutations()
        {
            await using var db = CreateInMemoryDb();
            var extractor = new RouteGuideExtractorService(db);
            await extractor.ExtractAndPersistAsync("TourRoutes.jpeg", Array.Empty<byte>(), persistTemplates: true);

            var vieBer = await db.RoutePlanTemplates.FirstAsync(t => t.RouteCode == "VIEBER");
            db.Projects.Add(new Project { Id = 2, ProjectCode = "INV-2027", Description = "Invariant Check", ProjectStatusId = 1, BaseCurrency = "EUR" });
            db.Tours.Add(new Tour
            {
                Id = 301,
                ProjectId = 2,
                TourCode = "INV-VIEBER-301",
                Destination = "VIE-BER",
                ArrivalDate = new DateTime(2027, 5, 1),
                EndDate = new DateTime(2027, 5, 8)
            });
            db.TourServices.Add(new TourService
            {
                Id = 9001,
                TourId = 301,
                ServiceCategoryId = 1,
                Description = "Contracted Vienna Hotel",
                UnitPrice = 110m,
                Quantity = 10,
                TotalAmount = 1100m
            });
            db.TourDailyPlans.Add(new TourDailyPlan
            {
                TourId = 301,
                DayNumber = 2,
                PlanDate = new DateTime(2027, 5, 2),
                RouteSegment = "Custom Operator Vienna Museum Slot",
                FromCity = "Vienna",
                ToCity = "Vienna",
                OvernightCity = "Vienna",
                ProgramContent = "Manually customized Albertina + Opera backstage program",
                IsManuallyEdited = true,
                MatchMode = "Manual"
            });
            await db.SaveChangesAsync();

            var matcher = new TourRouteMatcherService(db);
            var outcomes = await matcher.ApplyPlansAsync(new ApplyTourPlansRequest
            {
                Assignments = new List<ApplyTourPlanAssignmentDto>
                {
                    new() { TourId = 301, TemplateId = vieBer.Id, ForceOverwriteManualEdits = false }
                }
            }, "ops@uno-dmc.cz");

            var o = Assert.Single(outcomes);
            Assert.True(o.ZeroFinanceMutationVerified);
            Assert.Equal(1, o.TourServicesCountBefore);
            Assert.Equal(1, o.TourServicesCountAfter);
            Assert.Equal(1, o.PreservedManualDaysCount);
            Assert.Equal(7, o.CreatedOrUpdatedDaysCount);

            var storedPlans = await matcher.GetTourDailyPlanAsync(301);
            Assert.Equal(8, storedPlans.Count);
            var day2 = storedPlans.First(p => p.DayNumber == 2);
            Assert.True(day2.IsManuallyEdited);
            Assert.Contains("Albertina", day2.ProgramContent);
        }

        [Fact]
        public async Task MatchTours_ExcludesAlreadyImportedDailyPlans_ByDefault_AndOnlyReturnsDefaultLeisureTours()
        {
            await using var db = CreateInMemoryDb();
            var extractor = new RouteGuideExtractorService(db);
            await extractor.ExtractAndPersistAsync("TourRoutes.jpeg", Array.Empty<byte>(), persistTemplates: true);

            db.Projects.Add(new Project { Id = 3, ProjectCode = "LEISURE-ONLY", Description = "Filter Check", ProjectStatusId = 1, BaseCurrency = "EUR" });
            db.Tours.AddRange(
                new Tour
                {
                    Id = 401,
                    ProjectId = 3,
                    TourCode = "PLANNED-AUTO",
                    Destination = "VIE-BER",
                    ArrivalDate = new DateTime(2027, 5, 1),
                    EndDate = new DateTime(2027, 5, 8)
                },
                new Tour
                {
                    Id = 402,
                    ProjectId = 3,
                    TourCode = "PLANNED-MANUAL",
                    Destination = "PRG-BUD",
                    ArrivalDate = new DateTime(2027, 5, 10),
                    EndDate = new DateTime(2027, 5, 17)
                },
                new Tour
                {
                    Id = 403,
                    ProjectId = 3,
                    TourCode = "UNPLANNED-LEISURE",
                    Destination = "MUNZRH",
                    ArrivalDate = new DateTime(2027, 6, 1),
                    EndDate = new DateTime(2027, 6, 8)
                }
            );
            db.TourDailyPlans.AddRange(
                new TourDailyPlan
                {
                    TourId = 401,
                    DayNumber = 1,
                    PlanDate = new DateTime(2027, 5, 1),
                    RouteSegment = "Vienna Arrival",
                    ProgramContent = "Already imported auto program",
                    MatchMode = "Exact"
                },
                new TourDailyPlan
                {
                    TourId = 402,
                    DayNumber = 1,
                    PlanDate = new DateTime(2027, 5, 10),
                    RouteSegment = "Prague Manual Slot",
                    ProgramContent = "Manually customized day 1",
                    IsManuallyEdited = true,
                    MatchMode = "Manual"
                }
            );
            await db.SaveChangesAsync();

            var matcher = new TourRouteMatcherService(db);

            var defaultQueue = await matcher.MatchToursAsync(projectId: 3);
            var only = Assert.Single(defaultQueue);
            Assert.Equal(403, only.TourId);
            Assert.Equal("UNPLANNED-LEISURE", only.TourCode);

            int skippedCount = await matcher.CountAlreadyPlannedToursAsync(projectId: 3);
            Assert.Equal(2, skippedCount);

            var allIfIncluded = await matcher.MatchToursAsync(projectId: 3, onlyWithoutDailyPlan: false);
            Assert.Equal(3, allIfIncluded.Count);
        }

        [Fact]
        public async Task ExcelWorkbook_MultiSheet_And_MultiDurationBlocks_ExtractsTrueCorridors_FlagsAnomalies_AndMatchesSheetNamesToTourCodes()
        {
            await using var db = CreateInMemoryDb();

            byte[] workbookBytes;
            using (var wb = new ClosedXML.Excel.XLWorkbook())
            {
                void AddBlock(ClosedXML.Excel.IXLWorksheet ws, ref int r, string title, string arrow, string duration, string corridor, int rowsCount)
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
                        ws.Cell(r, 3).Value = d == 1 ? "İstanbul – Prag" : (d == rowsCount ? "Budapeşte – İstanbul" : $"Gün {d} Parkur");
                        ws.Cell(r++, 4).Value = $"Gün {d} programı";
                    }
                }

                // Sheet PVB: copy-pasted "BUD-->PRG" header, but Ana Parkur is İstanbul → Prag → Viyana → Budapeşte → İstanbul (PRG -> BUD)
                // Contains BOTH 6 Gece / 7 Gün and 7 Gece / 8 Gün stacked blocks
                var wsPvb = wb.Worksheets.Add("PVB");
                int row = 1;
                AddBlock(wsPvb, ref row, "Budapeşte → Prag — 2027", "BUD-->PRG", "6 Gece / 7 Gün", "İstanbul → Prag → Viyana → Budapeşte → İstanbul", 7);
                AddBlock(wsPvb, ref row, "Budapeşte → Prag — 2027", "BUD-->PRG", "7 Gece / 8 Gün", "İstanbul → Prag → Viyana → Budapeşte → İstanbul", 8);

                // Sheet BVP: Budapeşte → Viyana → Prag (BUD -> PRG)
                var wsBvp = wb.Worksheets.Add("BVP");
                row = 1;
                AddBlock(wsBvp, ref row, "Budapeşte → Prag — 2027", "BUD-->PRG", "6 Gece / 7 Gün", "İstanbul → Budapeşte → Viyana → Prag → İstanbul", 7);

                // Sheet BGYBSL
                var wsBgy = wb.Worksheets.Add("BGYBSL");
                row = 1;
                AddBlock(wsBgy, ref row, "Bergamo → Basel — 2027", "BGY-->BSL", "5 Gece / 6 Gün", "İstanbul → Bergamo → İsviçre → Basel → İstanbul", 6);

                // Sheet MUCZRH
                var wsMuc = wb.Worksheets.Add("MUCZRH");
                row = 1;
                AddBlock(wsMuc, ref row, "Münih → Zürih — 2027", "MUC-->ZRH", "6 Gece / 7 Gün", "İstanbul → Münih → Zürih → İstanbul", 7);

                // Sheet FRAMUC with duration anomaly (7 Gece / 8 Gün header, only 7 day rows + footnote row)
                var wsFra = wb.Worksheets.Add("FRAMUC");
                row = 1;
                AddBlock(wsFra, ref row, "Frankfurt → Münih — 2027", "FRA-->MUC", "7 Gece / 8 Gün", "İstanbul → Frankfurt → Münih → İstanbul", 7);
                wsFra.Cell(row++, 2).Value = "Kaynak başlığında “7 Gece / 8 Gün” yazıyor, ancak tabloda yalnızca 7 gün bulunuyor.";

                // Legend sheet (must be ignored because < 2 day rows)
                var wsLegend = wb.Worksheets.Add("Açıklamalar");
                wsLegend.Cell(1, 2).Value = "Açıklamalar (Operasyonel Akış)";
                wsLegend.Cell(2, 2).Value = "Başlık";
                wsLegend.Cell(2, 4).Value = "Açıklama";
                wsLegend.Cell(3, 2).Value = "Uçuş & Transfer";
                wsLegend.Cell(3, 4).Value = "Operasyon detayı";

                using var ms = new MemoryStream();
                wb.SaveAs(ms);
                workbookBytes = ms.ToArray();
            }

            var extractor = new RouteGuideExtractorService(db);
            var extraction = await extractor.ExtractAndPersistAsync("TourRoutes_2027.xlsx", workbookBytes, persistTemplates: true);

            Assert.StartsWith("ExcelWorkbookParser", extraction.ExtractionSource);
            Assert.Equal(6, extraction.RoutesCount); // 2 PVB + 1 BVP + 1 BGYBSL + 1 MUCZRH + 1 FRAMUC (Açıklamalar skipped)
            Assert.Equal(1, extraction.AnomalyCount);

            var pvbBlocks = extraction.Routes.Where(r => r.SheetName == "PVB").ToList();
            Assert.Equal(2, pvbBlocks.Count);
            Assert.All(pvbBlocks, b =>
            {
                Assert.Equal("PRG", b.OriginIata); // Authoritative Ana Parkur overrode BUD-->PRG typo
                Assert.Equal("BUD", b.DestinationIata);
                Assert.Equal("Sheet:PVB", b.VariantKey);
            });

            var fraBlock = Assert.Single(extraction.Routes, r => r.SheetName == "FRAMUC");
            Assert.True(fraBlock.HasAnomalyFlag);
            Assert.Equal(6, fraBlock.AnomalySuggestedNights);
            Assert.Equal(7, fraBlock.DaysList.Count); // Footnote was NOT parsed as day 8

            db.Projects.Add(new Project { Id = 10, ProjectCode = "XLS-2027", Description = "Excel Sheet Matching", ProjectStatusId = 1, BaseCurrency = "EUR" });
            db.Tours.AddRange(
                new Tour { Id = 501, ProjectId = 10, TourCode = "PVB10012027", Destination = "Orta Avrupa", ArrivalDate = new DateTime(2027, 1, 10), EndDate = new DateTime(2027, 1, 16) },
                new Tour { Id = 502, ProjectId = 10, TourCode = "PVB17012027-8D", Destination = "Orta Avrupa", ArrivalDate = new DateTime(2027, 1, 17), EndDate = new DateTime(2027, 1, 24) },
                new Tour { Id = 503, ProjectId = 10, TourCode = "BVP17012027-11187", Destination = "Orta Avrupa", ArrivalDate = new DateTime(2027, 1, 17), EndDate = new DateTime(2027, 1, 23) },
                new Tour { Id = 504, ProjectId = 10, TourCode = "BerninaBGYBSL2027", Destination = "İsviçre Express", ArrivalDate = new DateTime(2027, 4, 1), EndDate = new DateTime(2027, 4, 7) },
                new Tour { Id = 505, ProjectId = 10, TourCode = "MUNZRH07032027", Destination = "Almanya İsviçre", ArrivalDate = new DateTime(2027, 3, 7), EndDate = new DateTime(2027, 3, 14) }
            );
            await db.SaveChangesAsync();

            var matcher = new TourRouteMatcherService(db);
            var matches = await matcher.MatchToursAsync(projectId: 10);

            var m501 = Assert.Single(matches, m => m.TourId == 501);
            Assert.Equal("PVB", m501.MatchedSheetName);
            Assert.Equal("PVB-6N", m501.MatchedRouteCode);
            Assert.Equal("Exact", m501.MatchMode);
            Assert.Equal(7, m501.PreviewDays.Count);

            var m502 = Assert.Single(matches, m => m.TourId == 502);
            Assert.Equal("PVB", m502.MatchedSheetName);
            Assert.Equal("PVB-7N", m502.MatchedRouteCode);
            Assert.Equal(8, m502.PreviewDays.Count);

            var m503 = Assert.Single(matches, m => m.TourId == 503);
            Assert.Equal("BVP", m503.MatchedSheetName);
            Assert.Equal("Exact", m503.MatchMode);

            var m504 = Assert.Single(matches, m => m.TourId == 504);
            Assert.Equal("BGYBSL", m504.MatchedSheetName);

            var m505 = Assert.Single(matches, m => m.TourId == 505);
            Assert.Equal("MUCZRH", m505.MatchedSheetName);
        }

        [Fact]
        public async Task CsvAndFlatExcelTable_ExtractsStackedAndRowPerDayRoutesCleanly()
        {
            await using var db = CreateInMemoryDb();
            var extractor = new RouteGuideExtractorService(db);

            string csv =
                ",Bergamo → Basel — 2027,,\n" +
                ",BGY-->BSL,,\n" +
                ",\"Kaynak: UNO DMC, Tur Rotaları 2027, TourRoutes.jpeg\",,\n" +
                ",5 Gece / 6 Gün,,\n" +
                ",Ana Parkur,İstanbul → Bergamo → İsviçre → Basel → İstanbul,\n" +
                ",Gün,Parkur,Program / Operasyonel İçerik\n" +
                ",1,İstanbul – Bergamo,\"Varış, havalimanı transferi\"\n" +
                ",2,Bergamo – Zürih,\"Alpler geçişi, Zürih\"\n" +
                ",3,Zürih,Serbest zaman\n" +
                ",4,Zürih – Basel,Basel turu\n" +
                ",5,Basel,Şehir turu\n" +
                ",6,Basel – İstanbul,Dönüş uçuşu\n";

            var csvResult = await extractor.ExtractAndPersistAsync("routes.csv", Encoding.UTF8.GetBytes(csv), persistTemplates: true);
            Assert.Equal("CsvRouteParser", csvResult.ExtractionSource);
            var bgyRoute = Assert.Single(csvResult.Routes);
            Assert.Equal("BGY", bgyRoute.OriginIata);
            Assert.Equal("BSL", bgyRoute.DestinationIata);
            Assert.Equal(6, bgyRoute.DaysList.Count);
            Assert.Equal("Varış, havalimanı transferi", bgyRoute.DaysList[0].ProgramContent);

            // Layout B: Flat Excel table (TourCode | Day | Parkur | Program)
            byte[] flatBytes;
            using (var wb = new ClosedXML.Excel.XLWorkbook())
            {
                var ws = wb.Worksheets.Add("AllRoutes");
                ws.Cell(1, 1).Value = "TourCode";
                ws.Cell(1, 2).Value = "Day";
                ws.Cell(1, 3).Value = "Parkur";
                ws.Cell(1, 4).Value = "Program";
                ws.Cell(2, 1).Value = "STRSTR";
                ws.Cell(2, 2).Value = 1;
                ws.Cell(2, 3).Value = "İstanbul – Stuttgart";
                ws.Cell(2, 4).Value = "Stuttgart varış";
                ws.Cell(3, 1).Value = "STRSTR";
                ws.Cell(3, 2).Value = 2;
                ws.Cell(3, 3).Value = "Stuttgart – İstanbul";
                ws.Cell(3, 4).Value = "Stuttgart dönüş";
                using var ms = new MemoryStream();
                wb.SaveAs(ms);
                flatBytes = ms.ToArray();
            }

            var flatResult = await extractor.ExtractAndPersistAsync("flat_routes.xlsx", flatBytes, persistTemplates: true);
            var strRoute = Assert.Single(flatResult.Routes);
            Assert.Equal("STRSTR", strRoute.SheetName);
            Assert.Equal("STR", strRoute.OriginIata);
            Assert.Equal("STR", strRoute.DestinationIata);
            Assert.Equal(2, strRoute.DaysList.Count);
        }
    }
}
