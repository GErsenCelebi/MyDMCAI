using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;
using Xunit;

namespace MyDmc.Api.Tests.Finance
{
    public class PaymentPlanAndAllocationTests
    {
        private static MyDmcDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: $"Sprint09_Plans_{Guid.NewGuid()}")
                .Options;
            return new MyDmcDbContext(options);
        }

        [Fact]
        [Trait("Suite", "Sprint09Finance")]
        public void SplitWithExactCentResidual_PreservesExactTotalAcrossOddThirds()
        {
            var splits = PaymentPlanEngineService.SplitWithExactCentResidual(100.00m, new List<decimal> { 33.33m, 33.33m, 33.34m });
            Assert.Equal(3, splits.Count);
            Assert.Equal(100.00m, splits.Sum());
            Assert.Equal(33.33m, splits[0]);
            Assert.Equal(33.33m, splits[1]);
            Assert.Equal(33.34m, splits[2]);

            var threeEqual = PaymentPlanEngineService.SplitWithExactCentResidual(1000.00m, new List<decimal> { 33.333m, 33.333m, 33.334m });
            Assert.Equal(1000.00m, threeEqual.Sum());
        }

        [Fact]
        [Trait("Suite", "Sprint09Finance")]
        public async Task EndToEnd_TourServiceLedgerToPaymentPlans_UnscheduledDelta_Rebalance_And_Allocations()
        {
            using var db = CreateInMemoryDb();

            db.Clients.Add(new Client
            {
                Id = 10,
                Name = "Nordic Star Travel",
                DefaultCurrency = "EUR",
                DepositPct = 30m,
                DepositDueDaysBeforeArrival = 30,
                BalanceDueDaysBeforeArrival = 7,
                CreditLimitEur = 12000m
            });
            db.Hotels.Add(new Hotel
            {
                Id = 20,
                Name = "Hotel Ambassador Prague",
                DefaultCurrency = "EUR",
                DepositPct = 40m,
                DepositDueDaysBeforeArrival = 45,
                BalanceDueDaysBeforeArrival = 10
            });
            db.Projects.Add(new Project
            {
                Id = 100,
                ProjectCode = "PRJ-S09-01",
                ClientId = 10,
                ApproxBudget = 25000m
            });
            db.Tours.Add(new Tour
            {
                Id = 200,
                ProjectId = 100,
                TourCode = "S09-PRG-200",
                Destination = "Prague",
                ArrivalDate = DateTime.UtcNow.Date.AddDays(60),
                EndDate = DateTime.UtcNow.Date.AddDays(65),
                Pax = 25,
                Adults = 25,
                BaseFee = 10000m,
                TotalFee = 10000m
            });
            db.TourServices.AddRange(
                new TourService
                {
                    Id = 301,
                    TourId = 200,
                    ServiceCategoryId = 8,
                    Description = "Base Tour Fee (25 Pax)",
                    TotalAmount = 10000m,
                    UnitPrice = 400m,
                    Quantity = 25,
                    IsRevenue = true
                },
                new TourService
                {
                    Id = 302,
                    TourId = 200,
                    ServiceCategoryId = 1,
                    HotelId = 20,
                    Description = "Ambassador 5 Nights Block",
                    TotalAmount = 6000m,
                    UnitPrice = 6000m,
                    Quantity = 1,
                    IsRevenue = false
                }
            );
            await db.SaveChangesAsync();

            var ledgerSvc = new TourFinancialLedgerService(db);
            await ledgerSvc.RecalculateLedgerAsync(200, "Sprint09Test");

            var engine = new PaymentPlanEngineService(db, ledgerSvc);

            // 1. Generate AR (default 30/40/30 -> €3,000 / €4,000 / €3,000) & AP plans from canonical Tour ledger + TourServices
            var arMilestones = await engine.GenerateArPlanAsync(200, new GenerateArPlanRequest());
            var apMilestones = await engine.GenerateApPlanFromServicesAsync(200);

            Assert.Equal(3, arMilestones.Count);
            Assert.Equal(10000m, arMilestones.Sum(m => m.Amount));
            Assert.Equal(3000m, arMilestones[0].Amount);
            Assert.Equal(4000m, arMilestones[1].Amount);
            Assert.Equal(3000m, arMilestones[2].Amount);
            Assert.Equal("CLIENT:10", arMilestones[0].UnifiedCounterpartyKey);

            Assert.Equal(2, apMilestones.Count);
            Assert.Equal(6000m, apMilestones.Sum(m => m.Amount));
            Assert.Equal(2400m, apMilestones[0].Amount);
            Assert.Equal(3600m, apMilestones[1].Amount);
            Assert.Equal("HOTEL:20", apMilestones[0].UnifiedCounterpartyKey);

            // 2. Partial + Over-Allocation Guard (422 OVER_ALLOCATION)
            var allocSvc = new PaymentAllocationService(db);
            var partialRes = await allocSvc.AllocatePaymentAsync(new AllocatePaymentRequest
            {
                CashflowMilestoneId = arMilestones[0].Id,
                Amount = 1200m,
                PaymentMethod = "Bank Transfer",
                ReferenceNo = "WIRE-1200"
            }, "accountant@uno-dmc.cz");

            Assert.Equal(1200m, partialRes.Milestone!.SettledAmount);
            Assert.Equal(MilestoneStatus.PartiallySettled, partialRes.Milestone.Status);
            Assert.False(partialRes.Milestone.IsSettled);

            var overEx = await Assert.ThrowsAsync<AllocationValidationException>(() => allocSvc.AllocatePaymentAsync(new AllocatePaymentRequest
            {
                CashflowMilestoneId = arMilestones[0].Id,
                Amount = 2500m, // Only 1800 left!
                AllowOverpayment = false
            }, "accountant@uno-dmc.cz"));
            Assert.Equal(422, overEx.StatusCode);
            Assert.Equal("OVER_ALLOCATION", overEx.Code);

            // 3. Rebalance when Contracted Revenue increases (Pax added -> €12,000)
            var baseSvc = await db.TourServices.FirstAsync(s => s.Id == 301);
            baseSvc.TotalAmount = 12000m;
            await db.SaveChangesAsync();
            await ledgerSvc.RecalculateLedgerAsync(200, "PaxIncreaseTest");

            var preRebalanceSummary = await engine.GetTourCashflowSummaryAsync(200);
            Assert.NotNull(preRebalanceSummary);
            Assert.Equal(12000m, preRebalanceSummary!.ContractedGrossRevenue);
            Assert.Equal(10000m, preRebalanceSummary.ScheduledArTotal);
            Assert.Equal(2000m, preRebalanceSummary.UnscheduledArDelta);

            var rebalanced = await engine.RebalanceFinalArInstallmentAsync(200);
            Assert.NotNull(rebalanced);
            var postSummary = await engine.GetTourCashflowSummaryAsync(200);
            Assert.Equal(0m, postSummary!.UnscheduledArDelta);
            Assert.Equal(12000m, postSummary.ScheduledArTotal);
        }

        [Fact]
        [Trait("Suite", "Sprint09Finance")]
        public async Task UmbrellaDepositPoolDrawdown_UpdatesPoolAndTourInvoice_AndGuardsAccountingClosed()
        {
            using var db = CreateInMemoryDb();

            db.Clients.Add(new Client { Id = 1, Name = "Vanguard Congresses" });
            db.Projects.Add(new Project { Id = 55, ProjectCode = "PRJ-CORP-55", ClientId = 1, ApproxBudget = 30000m });
            db.Tours.Add(new Tour
            {
                Id = 551,
                ProjectId = 55,
                TourCode = "CORP-551",
                Destination = "Vienna",
                ArrivalDate = DateTime.UtcNow.Date.AddDays(30),
                EndDate = DateTime.UtcNow.Date.AddDays(34),
                TotalFee = 8000m,
                AccountingClosed = false
            });
            var arMilestone = new CashflowMilestone
            {
                Id = 9001,
                TourId = 551,
                ProjectId = 55,
                Direction = CashflowDirection.Inflow,
                Title = "Prepayment 50%",
                Counterparty = "Vanguard Congresses",
                UnifiedCounterpartyKey = "CLIENT:1",
                CounterpartyType = "Client",
                CounterpartyId = 1,
                Amount = 4000m,
                DueDate = DateTime.UtcNow.Date.AddDays(10)
            };
            var arInvoice = new Invoice
            {
                Id = 9501,
                TourId = 551,
                ProjectId = 55,
                Name = "Vanguard Deposit Invoice",
                InvoiceNo = "INV-9501",
                Type = InvoiceType.ClientSalesAR,
                TotalAmount = 4000m
            };
            db.CashflowMilestones.Add(arMilestone);
            db.Invoices.Add(arInvoice);
            await db.SaveChangesAsync();

            var allocSvc = new PaymentAllocationService(db);

            // 1. Record €10,000 Master Project Umbrella Deposit
            var pool = await allocSvc.RecordUmbrellaDepositAsync(55, new RecordUmbrellaDepositRequest
            {
                ClientId = 1,
                Title = "Q3 Corporate Umbrella Retainer",
                Amount = 10000m,
                Currency = "EUR",
                ReferenceNo = "UMB-10000"
            }, "accountant@uno-dmc.cz");

            // 2. Drawdown €4,000 into Tour 551 AR Milestone + Invoice
            var drawdown = await allocSvc.DrawdownProjectDepositAsync(new DrawdownProjectDepositRequest
            {
                ProjectId = 55,
                SourceUmbrellaMilestoneId = pool.Id,
                TargetMilestoneId = 9001,
                TargetInvoiceId = 9501,
                Amount = 4000m,
                ReferenceNo = "DD-551"
            }, "accountant@uno-dmc.cz");

            Assert.True(drawdown.Milestone!.IsSettled);
            Assert.Equal(4000m, drawdown.Milestone.SettledAmount);
            Assert.Equal(4000m, drawdown.Invoice!.PaidAmount);
            Assert.Equal(InvoicePaymentStatus.Paid, drawdown.Invoice.PaymentStatus);

            var projAgg = new ProjectFinanceAggregationService(db);
            var projSummary = await projAgg.BuildProjectFinanceSummaryAsync(55);
            Assert.NotNull(projSummary);
            Assert.Equal(4000m, projSummary!.AllocatedMasterDepositPool);
            Assert.Equal(6000m, projSummary.UnallocatedMasterDepositPool);
            Assert.Equal(10000m, projSummary.TotalArCollected); // €6k unallocated pool + €4k drawn down to Tour AR

            // 3. AccountingClosed guard -> 409 TOUR_ACCOUNTING_CLOSED
            var tour = await db.Tours.FirstAsync(t => t.Id == 551);
            tour.AccountingClosed = true;
            await db.SaveChangesAsync();

            var closedEx = await Assert.ThrowsAsync<AllocationValidationException>(() => allocSvc.AllocatePaymentAsync(new AllocatePaymentRequest
            {
                CashflowMilestoneId = 9001,
                Amount = 100m,
                AllowOverpayment = true
            }, "accountant@uno-dmc.cz"));
            Assert.Equal(409, closedEx.StatusCode);
            Assert.Equal("TOUR_ACCOUNTING_CLOSED", closedEx.Code);
        }
    }
}
