using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Controllers;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;
using Xunit;

namespace MyDmc.Api.Tests.Finance
{
    public class CashFlowPhase1ReportsTests
    {
        private static MyDmcDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: $"Sprint09_Reports_{Guid.NewGuid()}")
                .Options;
            return new MyDmcDbContext(options);
        }

        private static ControllerContext BuildContextWithRole(string email, string name, string role)
        {
            var http = new DefaultHttpContext();
            http.Request.Headers["X-User-Email"] = email;
            http.Request.Headers["X-User-Name"] = Uri.EscapeDataString(name);
            http.Request.Headers["X-User-Role"] = role;
            return new ControllerContext { HttpContext = http };
        }

        [Fact]
        [Trait("Suite", "Sprint09Finance")]
        public async Task ReportsR1R2R3_ComputeAgingBuckets_CreditLimitFlag_DepartureRisk_And_XlsxTotals()
        {
            using var db = CreateInMemoryDb();
            var today = DateTime.UtcNow.Date;

            db.Clients.Add(new Client
            {
                Id = 1,
                Name = "Overlimit Tours GmbH",
                CreditLimitEur = 3000m
            });
            db.Hotels.Add(new Hotel { Id = 2, Name = "Grand Hotel Wien" });
            db.Projects.Add(new Project { Id = 10, ProjectCode = "PRJ-RPT-10", ClientId = 1 });
            db.Tours.Add(new Tour
            {
                Id = 101,
                ProjectId = 10,
                TourCode = "WIE-101",
                Destination = "Vienna",
                ArrivalDate = today.AddDays(10), // < 14 days from today!
                EndDate = today.AddDays(15),
                TotalFee = 5000m
            });

            // R1 AR milestones across buckets (Client exposure €4,500 > €3,000 credit limit)
            db.CashflowMilestones.AddRange(
                new CashflowMilestone
                {
                    Id = 1,
                    ProjectId = 10,
                    TourId = 101,
                    Direction = CashflowDirection.Inflow,
                    Title = "Deposit 10d Overdue",
                    Counterparty = "Overlimit Tours GmbH",
                    UnifiedCounterpartyKey = "CLIENT:1",
                    CounterpartyType = "Client",
                    CounterpartyId = 1,
                    MilestoneStage = "Prepayment",
                    Amount = 2000m,
                    SettledAmount = 500m,
                    Status = MilestoneStatus.PartiallySettled,
                    DueDate = today.AddDays(-10)
                },
                new CashflowMilestone
                {
                    Id = 2,
                    ProjectId = 10,
                    TourId = 101,
                    Direction = CashflowDirection.Inflow,
                    Title = "Final Balance Current",
                    Counterparty = "Overlimit Tours GmbH",
                    UnifiedCounterpartyKey = "CLIENT:1",
                    CounterpartyType = "Client",
                    CounterpartyId = 1,
                    MilestoneStage = "FinalBalance",
                    Amount = 3000m,
                    SettledAmount = 0m,
                    Status = MilestoneStatus.Pending,
                    DueDate = today.AddDays(5)
                },
                // R2 AP milestone with Tour arrival < 14 days -> PrepaymentDepartureRisk = true
                new CashflowMilestone
                {
                    Id = 3,
                    ProjectId = 10,
                    TourId = 101,
                    Direction = CashflowDirection.Outflow,
                    Title = "Grand Hotel Wien Prepayment",
                    Counterparty = "Grand Hotel Wien",
                    UnifiedCounterpartyKey = "HOTEL:2",
                    CounterpartyType = "Hotel",
                    CounterpartyId = 2,
                    MilestoneStage = "Prepayment",
                    Amount = 2200m,
                    SettledAmount = 0m,
                    Status = MilestoneStatus.Pending,
                    DueDate = today.AddDays(4)
                },
                // R3 Settled milestone with 3d timing variance & -100 amount variance
                new CashflowMilestone
                {
                    Id = 4,
                    ProjectId = 10,
                    TourId = 101,
                    Direction = CashflowDirection.Outflow,
                    Title = "Guide Advance Settled",
                    Counterparty = "Guide Karel",
                    UnifiedCounterpartyKey = "GUIDE:5",
                    CounterpartyType = "Guide",
                    CounterpartyId = 5,
                    Amount = 500m,
                    SettledAmount = 400m,
                    IsSettled = true,
                    Status = MilestoneStatus.Settled,
                    DueDate = today.AddDays(-5),
                    SettledAtUtc = today.AddDays(-2)
                }
            );
            await db.SaveChangesAsync();

            var acctCtrl = new ReportsController(db)
            {
                ControllerContext = BuildContextWithRole("accountant@uno-dmc.cz", "Petra Accountant", "Accountant")
            };

            // R1 AR Aging
            var r1Ok = await acctCtrl.GetArAging(asOf: today) as OkObjectResult;
            Assert.NotNull(r1Ok);
            var r1 = Assert.IsType<ArAgingReportDto>(r1Ok!.Value);
            Assert.Equal(4500m, r1.TotalOpenArEur);
            Assert.Equal(1500m, r1.Bucket1To15d);
            Assert.Equal(3000m, r1.CurrentNotDue);
            Assert.Equal(1, r1.ExceededCreditLimitClientsCount);
            Assert.All(r1.Rows, row => Assert.True(row.CreditLimitExceeded));
            Assert.All(r1.Rows, row => Assert.Equal("Red", row.RagStatus));

            // R2 AP Maturity
            var r2Ok = await acctCtrl.GetApMaturity() as OkObjectResult;
            Assert.NotNull(r2Ok);
            var r2 = Assert.IsType<ApMaturityReportDto>(r2Ok!.Value);
            Assert.Equal(2200m, r2.TotalOpenApEur);
            Assert.Equal(2200m, r2.DueNext7d);
            Assert.Equal(1, r2.DepartureRiskCount);
            Assert.True(r2.Rows[0].PrepaymentDepartureRisk);
            Assert.Equal("Red", r2.Rows[0].RagStatus);

            // R3 Cash Variance
            var r3Ok = await acctCtrl.GetCashVariance() as OkObjectResult;
            Assert.NotNull(r3Ok);
            var r3 = Assert.IsType<CashVarianceReportDto>(r3Ok!.Value);
            var row4 = Assert.Single(r3.Rows, r => r.MilestoneId == 4);
            Assert.Equal(3, row4.TimingVarianceDays);
            Assert.Equal(-100m, row4.AmountVarianceEur);

            // XLSX Exports have matching GRAND TOTAL
            var r1Xlsx = await acctCtrl.ExportArAging(asOf: today) as FileContentResult;
            Assert.NotNull(r1Xlsx);
            using var wb1 = new XLWorkbook(new MemoryStream(r1Xlsx!.FileContents));
            var ws1 = wb1.Worksheet("R1_AR_Aging");
            Assert.Contains("GRAND TOTAL", ws1.RowsUsed().Select(r => r.Cell(1).GetString()));
        }

        [Fact]
        [Trait("Suite", "Sprint09Finance")]
        public async Task ReportsR1R2R3_EnforcesRbac_AllowsAccountant_BlocksGuideAndTourAdmin()
        {
            using var db = CreateInMemoryDb();

            var guideCtrl = new ReportsController(db) { ControllerContext = BuildContextWithRole("guideersen@uno-dmc.cz", "Guide", "Guide") };
            var tourAdminCtrl = new ReportsController(db) { ControllerContext = BuildContextWithRole("tuana@uno-dmc.cz", "TourAdmin", "TourAdmin") };
            var acctCtrl = new ReportsController(db) { ControllerContext = BuildContextWithRole("accountant@uno-dmc.cz", "Accountant", "Accountant") };

            var gRes = await guideCtrl.GetArAging() as ObjectResult;
            var tRes = await tourAdminCtrl.GetApMaturity() as ObjectResult;
            var aRes = await acctCtrl.GetCashVariance() as OkObjectResult;

            Assert.NotNull(gRes);
            Assert.Equal(403, gRes!.StatusCode);
            Assert.NotNull(tRes);
            Assert.Equal(403, tRes!.StatusCode);
            Assert.NotNull(aRes);
            Assert.Equal(200, aRes!.StatusCode);
        }
    }
}
