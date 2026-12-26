using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.CashFlowCopilot;
using MyDmc.Api.Services.Finance;
using Xunit;

namespace MyDmc.Api.Tests.Finance
{
    public class ForecastAndCashFlowCopilotTests
    {
        private static MyDmcDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: $"Sprint12_ForecastCopilot_{Guid.NewGuid()}")
                .Options;
            return new MyDmcDbContext(options);
        }

        [Fact]
        [Trait("Suite", "Sprint12Forecast")]
        public async Task RollingForecastAndDeficitRadar_MaintainsOpeningClosingContinuityAndDetectsCurrencyDeficits()
        {
            using var db = CreateInMemoryDb();
            var fxSvc = new FxRateService(db);
            await fxSvc.UpsertOverrideAsync(new UpsertFxRateRequest { BaseCurrency = "EUR", QuoteCurrency = "CZK", Rate = 24.50m }, "admin@uno-dmc.cz", "Administrator");

            var treasurySvc = new TreasuryAccountService(db);
            await treasurySvc.EnsureSeedAccountsAsync(); // CSOB-EUR=120k, CSOB-CZK=1.25M, SAFE-EUR=15k, SAFE-USD=8k

            // Add large CZK supplier outflow exceeding 1.25M CZK in 15 days to trigger CZK Critical deficit alert
            db.CashflowMilestones.Add(new CashflowMilestone
            {
                Id = 901,
                Direction = CashflowDirection.Outflow,
                Title = "Prague Charter Prepayment CZK",
                Counterparty = "Czech Rail Charter",
                Amount = 1500000m,
                Currency = "CZK",
                ExchangeRateToEur = 0.04m,
                DueDate = DateTime.UtcNow.Date.AddDays(15),
                IsSettled = false
            });

            // Add a Proposal tour to verify weighted pipeline impact
            db.Tours.Add(new Tour
            {
                Id = 902,
                ProjectId = 1,
                TourCode = "PROP-S12",
                Destination = "Budapest-Prague Proposal",
                Pax = 20,
                Adults = 20,
                AdultRate = 1000m,
                TourStatusId = 2, // Proposal
                ArrivalDate = DateTime.UtcNow.Date.AddDays(25),
                EndDate = DateTime.UtcNow.Date.AddDays(30)
            });
            await db.SaveChangesAsync();

            var forecastSvc = new CashFlowForecastService(db);
            var fcWithProp = await forecastSvc.BuildRollingForecastAsync(60, includeProposals: true, proposalProbabilityPct: 50m);
            var fcNoProp = await forecastSvc.BuildRollingForecastAsync(60, includeProposals: false, proposalProbabilityPct: 0m);

            // Continuity: Opening[i] == Closing[i-1]
            for (int i = 1; i < fcWithProp.Series.Count; i++)
            {
                Assert.Equal(fcWithProp.Series[i - 1].ClosingBalanceEur, fcWithProp.Series[i].OpeningBalanceEur);
            }

            // Proposal 50% of 20k EUR = +10,000 EUR delta
            Assert.Equal(fcNoProp.ProjectedEndingLiquidityEur + 10000.00m, fcWithProp.ProjectedEndingLiquidityEur);

            // Deficit Radar detects native CZK shortfall
            var czkAlert = fcWithProp.DeficitAlerts.FirstOrDefault(a => a.Currency == "CZK");
            Assert.NotNull(czkAlert);
            Assert.Equal("Critical", czkAlert!.Severity);
            Assert.Equal(250000.00m, czkAlert.ShortfallAmount);
        }

        [Fact]
        [Trait("Suite", "Sprint12Forecast")]
        public async Task Forecast_ExcludesDraftAndCancelledTourMilestones_NetsUmbrellaDeposits_AndDefaultsProposal50Pct()
        {
            using var db = CreateInMemoryDb();
            var treasurySvc = new TreasuryAccountService(db);
            await treasurySvc.EnsureSeedAccountsAsync();

            var today = DateTime.UtcNow.Date;
            db.Tours.AddRange(
                new Tour { Id = 1001, ProjectId = 77, TourCode = "DRAFT-1", Destination = "Prague", TourStatusId = 1, ArrivalDate = today.AddDays(10), EndDate = today.AddDays(13) },
                new Tour { Id = 1002, ProjectId = 77, TourCode = "CANC-1", Destination = "Vienna", TourStatusId = 6, ArrivalDate = today.AddDays(12), EndDate = today.AddDays(15) },
                new Tour { Id = 1003, ProjectId = 77, TourCode = "CONF-1", Destination = "Budapest", TourStatusId = 3, ArrivalDate = today.AddDays(14), EndDate = today.AddDays(17) },
                new Tour { Id = 1004, ProjectId = 77, TourCode = "PROP-50", Destination = "Salzburg", TourStatusId = 2, Pax = 10, Adults = 10, AdultRate = 1000m, ArrivalDate = today.AddDays(20), EndDate = today.AddDays(23) }
            );

            // Held settled Umbrella Deposit on Project 77 (5,000 EUR unallocated)
            db.CashflowMilestones.AddRange(
                new CashflowMilestone
                {
                    Id = 2001, ProjectId = 77, TourId = null, Direction = CashflowDirection.Inflow,
                    SourceType = "UmbrellaDeposit", MilestoneStage = "UmbrellaDeposit", Title = "Held Agency Deposit",
                    Amount = 5000m, SettledAmount = 5000m, IsSettled = true, Status = MilestoneStatus.Settled,
                    Currency = "EUR", DueDate = today.AddDays(-2)
                },
                new CashflowMilestone
                {
                    Id = 2002, ProjectId = 77, TourId = 1001, Direction = CashflowDirection.Inflow,
                    Title = "Draft Tour AR (Must Exclude)", Amount = 9999m, Currency = "EUR", DueDate = today.AddDays(5)
                },
                new CashflowMilestone
                {
                    Id = 2003, ProjectId = 77, TourId = 1002, Direction = CashflowDirection.Inflow,
                    Title = "Cancelled Tour AR (Must Exclude)", Amount = 8888m, Currency = "EUR", DueDate = today.AddDays(6)
                },
                new CashflowMilestone
                {
                    Id = 2004, ProjectId = 77, TourId = 1003, Direction = CashflowDirection.Inflow,
                    Title = "Confirmed Tour AR Netted By Umbrella", Amount = 7000m, Currency = "EUR", DueDate = today.AddDays(10)
                }
            );
            await db.SaveChangesAsync();

            var svc = new CashFlowForecastService(db);
            // Using default parameters -> proposalProbabilityPct must default to 50m
            var fc = await svc.BuildRollingForecastAsync(horizonDays: 60);
            Assert.Equal(50m, fc.ProposalProbabilityPct);

            // Confirmed AR 7,000 EUR - 5,000 EUR unallocated Umbrella = 2,000 EUR; Proposal 10,000 * 50% = 5,000 EUR -> Total inflows = 7,000 EUR (Draft/Cancelled excluded!)
            Assert.Equal(7000.00m, fc.TotalScheduledInflowsEur);
        }

        [Fact]
        [Trait("Suite", "Sprint12Forecast")]
        public async Task CashFlowCopilot_MultilingualRouting_ZeroLeakageRbac_And_60ItemKbSeedIdempotency()
        {
            using var db = CreateInMemoryDb();

            int seededFirst = await CashFlowCopilotService.EnsureCashFlowKnowledgeItemsAsync(db);
            int seededSecond = await CashFlowCopilotService.EnsureCashFlowKnowledgeItemsAsync(db);
            Assert.True(seededFirst >= 60);
            Assert.Equal(0, seededSecond);

            var copilot = new CashFlowCopilotService(db);

            // Guide / TourAdmin blocked
            var guideResp = await copilot.QueryAsync("What is total liquidity?", "Guide");
            Assert.False(guideResp.Allowed);

            // Manager querying payroll in Turkish -> masked aggregate only, zero employee names
            var mgrPayroll = await copilot.QueryAsync("Bu ay maaş ve payroll tutarı nedir?", "Manager");
            Assert.True(mgrPayroll.Allowed);
            Assert.Equal("tr", mgrPayroll.Language);
            Assert.DoesNotContain("Novak", mgrPayroll.AnswerMarkdown, StringComparison.OrdinalIgnoreCase);

            // Accountant asking in German/Czech/English returns grounded liquidity & R1-R8 links
            var acctResp = await copilot.QueryAsync("Analyze 90-day deficit radar forecast", "Accountant");
            Assert.True(acctResp.Allowed);
            Assert.Equal("RollingForecast_DeficitRadar", acctResp.IntentDomain);
            Assert.Contains(acctResp.RecommendedReports, r => r.Code == "R7");
        }
    }
}
