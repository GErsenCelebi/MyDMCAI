using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Finance;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;
using Xunit;

namespace MyDmc.Api.Tests.Finance
{
    public class StrictFinancialCloseGateTests
    {
        private static (MyDmcDbContext Db, TenantContext TenantCtx, Mock<ITenantCapabilityService> Caps, Mock<IFeatureFlagService> Flags) CreateHarness(int tenantId = 10)
        {
            var tenantCtx = new TenantContext();
            tenantCtx.SetTenant(tenantId, $"t-{tenantId}", $"Tenant {tenantId}", "Test", true, false);
            var db = new MyDmcDbContext(
                new DbContextOptionsBuilder<MyDmcDbContext>()
                    .UseInMemoryDatabase("M12Fin_" + Guid.NewGuid().ToString("N"))
                    .Options,
                null,
                tenantCtx);

            db.TourStatuses.AddRange(
                new TourStatus { Id = 1, TenantId = tenantId, Name = "Draft", OrderIndex = 1 },
                new TourStatus { Id = 3, TenantId = tenantId, Name = "Confirmed", OrderIndex = 3 },
                new TourStatus { Id = 4, TenantId = tenantId, Name = "In Progress", OrderIndex = 4 },
                new TourStatus { Id = 5, TenantId = tenantId, Name = "Completed", OrderIndex = 5 });
            db.ServiceCategories.AddRange(
                new ServiceCategory { Id = 1, TenantId = tenantId, Name = "Hotel", IsCost = true },
                new ServiceCategory { Id = 2, TenantId = tenantId, Name = "Transport", IsCost = true },
                new ServiceCategory { Id = 4, TenantId = tenantId, Name = "Guide", IsCost = true },
                new ServiceCategory { Id = 6, TenantId = tenantId, Name = "Excursion", IsCost = true });
            db.SaveChanges();

            var caps = new Mock<ITenantCapabilityService>();
            caps.Setup(c => c.IsEnabledAsync(It.IsAny<int>(), TourFinancialClosureController.CapabilityKey, null, default))
                .ReturnsAsync(false);
            var flags = new Mock<IFeatureFlagService>();
            flags.Setup(f => f.IsEnabled(FeatureFlagKeys.CashFlow_StrictFinancialCloseGate)).Returns(false);
            flags.Setup(f => f.IsEnabledAsync(FeatureFlagKeys.CashFlow_StrictFinancialCloseGate)).ReturnsAsync(false);
            return (db, tenantCtx, caps, flags);
        }

        private static Tour SeedReadyTour(MyDmcDbContext db, int tenantId, int id = 100)
        {
            var tour = new Tour
            {
                Id = id, TenantId = tenantId, TourCode = $"T-{id}", Destination = "Prague",
                ArrivalDate = DateTime.UtcNow.AddDays(-5), EndDate = DateTime.UtcNow.AddDays(-1),
                TourStatusId = 4, ArrivalFlight = "OK123", DepartureFlight = "OK456", Pax = 20
            };
            db.Tours.Add(tour);
            db.TourServices.AddRange(
                new TourService { Id = id * 10 + 1, TenantId = tenantId, TourId = id, ServiceCategoryId = 1, HotelId = 1, Description = "Hotel Prague", TotalAmount = 4000m, IsRevenue = false },
                new TourService { Id = id * 10 + 2, TenantId = tenantId, TourId = id, ServiceCategoryId = 2, TransportCompanyId = 1, Description = "Coach Transfer", TotalAmount = 800m, IsRevenue = false },
                new TourService { Id = id * 10 + 3, TenantId = tenantId, TourId = id, ServiceCategoryId = 4, GuideId = 1, Description = "Guide Martin", TotalAmount = 500m, IsRevenue = false },
                new TourService { Id = id * 10 + 4, TenantId = tenantId, TourId = id, ServiceCategoryId = 6, Description = "Czech Night", TotalAmount = 1400m, IsRevenue = false });
            db.SaveChanges();
            return tour;
        }

        [Fact]
        public async Task TC_M12_01_Flag_Off_Allows_Completed_With_Zero_Regression()
        {
            var (db, tCtx, caps, flags) = CreateHarness(10);
            var tour = SeedReadyTour(db, 10, 101);
            var storage = new Mock<IStorageService>();
            var ctrl = new ToursController(db, storage.Object, flags.Object, null, null, tCtx, caps.Object);

            var res = await ctrl.PutTour(101, new Tour
            {
                Id = 101, TourCode = tour.TourCode, Destination = tour.Destination,
                ArrivalDate = tour.ArrivalDate, EndDate = tour.EndDate,
                ArrivalFlight = tour.ArrivalFlight, DepartureFlight = tour.DepartureFlight,
                TourStatusId = 5, Pax = 20
            });
            Assert.IsType<NoContentResult>(res);
        }

        [Fact]
        public async Task TC_M12_02_Flag_On_Blocks_Completed_When_Any_Line_Is_Open()
        {
            var (db, tCtx, caps, flags) = CreateHarness(10);
            caps.Setup(c => c.IsEnabledAsync(10, TourFinancialClosureController.CapabilityKey, null, default)).ReturnsAsync(true);
            var tour = SeedReadyTour(db, 10, 102);
            var storage = new Mock<IStorageService>();
            var ctrl = new ToursController(db, storage.Object, flags.Object, null, null, tCtx, caps.Object);

            var res = await ctrl.PutTour(102, new Tour
            {
                Id = 102, TourCode = tour.TourCode, Destination = tour.Destination,
                ArrivalDate = tour.ArrivalDate, EndDate = tour.EndDate,
                ArrivalFlight = tour.ArrivalFlight, DepartureFlight = tour.DepartureFlight,
                TourStatusId = 5, Pax = 20
            });
            var bad = Assert.IsType<BadRequestObjectResult>(res);
            Assert.Contains("UNSETTLED_FINANCIAL_ITEMS", System.Text.Json.JsonSerializer.Serialize(bad.Value));
        }

        [Fact]
        public async Task TC_M12_03_Any_Tour_User_Can_Mark_Done_And_Undo_With_Attribution_And_Audit()
        {
            var (db, tCtx, caps, flags) = CreateHarness(10);
            SeedReadyTour(db, 10, 103);
            var ctrl = new TourFinancialClosureController(db, tCtx, caps.Object, flags.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            ctrl.HttpContext.Request.Headers["X-User-Name"] = "Deniz Evren";
            ctrl.HttpContext.Request.Headers["X-User-Role"] = "Manager";
            ctrl.HttpContext.Request.Headers["X-User-Email"] = "deniz@example.com";

            var doneRes = Assert.IsType<OkObjectResult>(await ctrl.UpdateFinancialDone(1031, new UpdateFinancialDoneRequest("Done", "Checked bank slip"), default));
            var svc = await db.TourServices.FindAsync(1031);
            Assert.Equal("Done", svc!.FinancialCloseStatus);
            Assert.Equal("Manual", svc.DoneMethod);
            Assert.Equal("Deniz Evren", svc.MarkedDoneByName);
            Assert.Equal("Manager", svc.MarkedDoneByRole);
            Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityName == "TourServiceFinancialClose"));

            // Undo back to Open
            await ctrl.UpdateFinancialDone(1031, new UpdateFinancialDoneRequest("Open"), default);
            Assert.Equal("Open", (await db.TourServices.FindAsync(1031))!.FinancialCloseStatus);
        }

        [Fact]
        public async Task TC_M12_04_Invoice_Defaults_Done_On_Upload_With_Uploader_Attribution()
        {
            var (db, _, _, _) = CreateHarness(10);
            var ctrl = new InvoicesController(db)
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            ctrl.HttpContext.Request.Headers["X-User-Name"] = "Tuana";
            ctrl.HttpContext.Request.Headers["X-User-Role"] = "TourAdmin";
            ctrl.HttpContext.Request.Headers["X-User-Id"] = "7";

            var inv = new Invoice { InvoiceNo = "INV-100", FromCompany = "Folklore Garden s.r.o.", TotalAmount = 1440m, Currency = "EUR" };
            var res = await ctrl.PostInvoice(inv);
            var created = Assert.IsType<CreatedAtActionResult>(res.Result);
            var saved = Assert.IsType<Invoice>(created.Value);
            Assert.True(saved.IsFinanciallyDone);
            Assert.Equal("Tuana", saved.UploadedByName);
            Assert.Equal("TourAdmin", saved.UploadedByRole);
            Assert.Equal(7, saved.UploadedByUserId);
        }

        [Fact]
        public async Task TC_M12_05_Cashflow_Settlement_Auto_Marks_Linked_TourService_Done()
        {
            var (db, _, _, _) = CreateHarness(10);
            SeedReadyTour(db, 10, 105);
            var ms = new CashflowMilestone
            {
                TenantId = 10, TourId = 105, LinkedTourServiceId = 1051,
                Direction = CashflowDirection.Outflow, Title = "Hotel Final", Amount = 4000m, SettledAmount = 0m
            };
            db.CashflowMilestones.Add(ms);
            await db.SaveChangesAsync();

            var allocSvc = new PaymentAllocationService(db);
            await allocSvc.AllocatePaymentAsync(new AllocatePaymentRequest
            {
                CashflowMilestoneId = ms.Id, Amount = 4000m, Currency = "EUR"
            }, "accountant@example.com");

            var hotelSvc = await db.TourServices.FindAsync(1051);
            Assert.Equal("Done", hotelSvc!.FinancialCloseStatus);
            Assert.Equal("CashflowAutoSettled", hotelSvc.DoneMethod);
            Assert.True(hotelSvc.IsPaid);
        }

        [Fact]
        public async Task TC_M12_06_FolkloreGarden_To_CzechNight_Learns_Tier2_Alias_At_Zero_Ai_Tokens()
        {
            var (db, _, _, _) = CreateHarness(10);
            SeedReadyTour(db, 10, 106); // has "Czech Night" (1064)
            var inv1 = new Invoice { TenantId = 10, TourId = 106, InvoiceNo = "INV-FG-1", FromCompany = "Folklore Garden s.r.o.", TotalAmount = 1440m };
            db.Invoices.Add(inv1);
            await db.SaveChangesAsync();

            var matcher = new InvoiceExpenseMatcherService(db);
            var actor = new FinanceActorInfo(3, "Deniz Evren", "deniz@example.com", "Manager");
            var linkRes = await matcher.CreateLinkAsync(10, 106, new CreateInvoiceServiceLinkRequest(
                InvoiceId: inv1.Id, TourServiceId: 1064, AllocatedAmount: 1440m,
                MatchMethod: "Manual", LearnAlias: true, SupplierName: "Folklore Garden s.r.o."), actor);

            Assert.True(linkRes.Success);
            Assert.NotNull(linkRes.LearnedAlias);
            Assert.Equal("Done", (await db.TourServices.FindAsync(1064))!.FinancialCloseStatus);
            Assert.Equal("InvoiceAutoLinked", (await db.TourServices.FindAsync(1064))!.DoneMethod);

            // Second tour with "Czech Night" -> Tier-2 AliasMemory suggests it with 0 AI tokens!
            SeedReadyTour(db, 10, 107);
            var suggestions = await matcher.SuggestMatchesAsync(10, 107, new MatchCandidatesRequest(
                SupplierName: "Folklore Garden s.r.o.", Amount: 1420m));

            var top = suggestions.FirstOrDefault();
            Assert.NotNull(top);
            Assert.Equal(2, top!.Tier);
            Assert.Equal("AliasMemory", top.MatchMethod);
            Assert.Equal(0, top.AiTokensUsed);
            Assert.Contains("Czech Night", top.Description);
        }

        [Fact]
        public async Task TC_M12_07_Aliases_Are_Strictly_Tenant_Isolated()
        {
            var (db, _, _, _) = CreateHarness(10);
            db.FinanceInvoiceServiceAliases.Add(new MyDmc.Api.Models.Finance.FinanceInvoiceServiceAlias
            {
                TenantId = 20, NormalizedSupplierName = "folklore garden", TargetServiceKeyword = "czech night", HitCount = 5
            });
            await db.SaveChangesAsync();

            var matcher = new InvoiceExpenseMatcherService(db);
            var tenant10Aliases = await matcher.ListAliasesAsync(10);
            Assert.Empty(tenant10Aliases);
        }
    }
}
