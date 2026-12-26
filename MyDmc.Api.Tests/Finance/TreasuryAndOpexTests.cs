using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;
using Xunit;

namespace MyDmc.Api.Tests.Finance
{
    public class TreasuryAndOpexTests
    {
        private static MyDmcDbContext CreateInMemoryDb()
        {
            var options = new DbContextOptionsBuilder<MyDmcDbContext>()
                .UseInMemoryDatabase(databaseName: $"Sprint10_TreasuryOpex_{Guid.NewGuid()}")
                .Options;
            return new MyDmcDbContext(options);
        }

        [Fact]
        [Trait("Suite", "Sprint10Finance")]
        public async Task GuideCashHandover_CrossContextExcursionSalesToSafe_EnforcesCashOnlyAndDuplicateGuard()
        {
            using var db = CreateInMemoryDb();

            var client = new Client { Id = 1, Name = "Baltic Voyages" };
            var project = new Project { Id = 1, ClientId = 1, ProjectCode = "PRJ-S10" };
            var tour = new Tour
            {
                Id = 101,
                ProjectId = 1,
                TourCode = "TUR-S10",
                Destination = "Prague Golden Loop",
                Pax = 10,
                Adults = 10,
                GuideCommission = 10.00m,
                ArrivalDate = DateTime.UtcNow.AddDays(5),
                EndDate = DateTime.UtcNow.AddDays(10)
            };
            var guide = new Guide { Id = 7, Name = "Karel Svoboda" };
            var p1 = new Passenger { Id = 1, TourId = 101, FirstName = "A", LastName = "One" };
            var p2 = new Passenger { Id = 2, TourId = 101, FirstName = "B", LastName = "Two" };
            var exc = new Excursion { Id = 5, Name = "Karlovy Vary", Price = 30m, SalePrice = 100m };

            db.Clients.Add(client);
            db.Projects.Add(project);
            db.Tours.Add(tour);
            db.Guides.Add(guide);
            db.Passengers.AddRange(p1, p2);
            db.Excursions.Add(exc);
            db.ServiceCategories.AddRange(
                new ServiceCategory { Id = 3, Name = "Guide", Type = "Expense" },
                new ServiceCategory { Id = 4, Name = "Excursion", Type = "Income" }
            );
            db.TourServices.Add(new TourService
            {
                Id = 10,
                TourId = 101,
                ServiceCategoryId = 3,
                GuideId = 7,
                Description = "Guide Karel",
                Quantity = 5,
                UnitPrice = 120m,
                TotalAmount = 600m,
                IsRevenue = false
            });
            db.TourExcursionSales.AddRange(
                new TourExcursionSale { Id = 1, TourId = 101, PassengerId = 1, ExcursionId = 5, UnitPrice = 200m, PaymentMethod = "Cash EUR" },
                new TourExcursionSale { Id = 2, TourId = 101, PassengerId = 2, ExcursionId = 5, UnitPrice = 150m, PaymentMethod = "Credit Card" },
                new TourExcursionSale { Id = 3, TourId = 101, PassengerId = 2, ExcursionId = 5, UnitPrice = 50m, PaymentMethod = "Agency Office" }
            );
            await db.SaveChangesAsync();

            var ledgerSvc = new TourFinancialLedgerService(db);
            var treasurySvc = new TreasuryAccountService(db, ledgerSvc);

            var queue = await treasurySvc.GetGuideCashQueueAsync();
            var tourRow = Assert.Single(queue);
            Assert.Equal("InCustody", tourRow.Status);
            Assert.Equal(200.00m, tourRow.GrossCashEur);
            Assert.Equal(150.00m, tourRow.ExcludedCreditCardEur);
            Assert.Equal(50.00m, tourRow.ExcludedAgencyOfficeEur);
            // Total optional rev = 400 -> 10% comm = 40 -> Expected net cash handover = 200 - 40 = 160
            Assert.Equal(40.00m, tourRow.GuideCommissionEur);
            Assert.Equal(160.00m, tourRow.ExpectedNetHandoverEur);

            var beforeSafe = (await treasurySvc.GetSummaryAsync()).SafeLiquidityEur;
            var handover = await treasurySvc.SettleGuideCashHandoverAsync(101, new SettleGuideCashHandoverRequest(), "accountant@uno-dmc.cz", "Accountant");

            Assert.Equal(160.00m, handover.ExpectedNetHandoverEur);
            Assert.Equal("Settled", handover.Status);

            var afterSafe = (await treasurySvc.GetSummaryAsync()).SafeLiquidityEur;
            Assert.Equal(beforeSafe + 160.00m, afterSafe);

            var settledSale = await db.TourExcursionSales.FindAsync(1);
            var cardSale = await db.TourExcursionSales.FindAsync(2);
            Assert.True(settledSale!.IsSettled);
            Assert.False(cardSale!.IsSettled);

            var dupEx = await Assert.ThrowsAsync<TreasuryDomainException>(() =>
                treasurySvc.SettleGuideCashHandoverAsync(101, new SettleGuideCashHandoverRequest(), "accountant@uno-dmc.cz", "Accountant"));
            Assert.Equal(409, dupEx.StatusCode);
        }

        [Fact]
        [Trait("Suite", "Sprint10Finance")]
        public async Task PhysicalSafeOverdraftGuard_And_InternalFxTransfer_BehaveDeterministically()
        {
            using var db = CreateInMemoryDb();
            var treasurySvc = new TreasuryAccountService(db);
            var summary = await treasurySvc.GetSummaryAsync();

            var safeEur = summary.Accounts.Single(a => a.Code == "SAFE-EUR");
            var bankEur = summary.Accounts.Single(a => a.Code == "CSOB-EUR");
            var bankCzk = summary.Accounts.Single(a => a.Code == "CSOB-CZK");

            var overdraftEx = await Assert.ThrowsAsync<TreasuryDomainException>(() =>
                treasurySvc.RecordTransactionAsync(new CreateTreasuryTransactionRequest
                {
                    TreasuryAccountId = safeEur.Id,
                    Direction = TreasuryTransactionDirection.Outflow,
                    Amount = safeEur.CurrentBalance + 500m,
                    CounterpartyName = "Illegal withdrawal"
                }, "accountant@uno-dmc.cz", "Accountant"));
            Assert.Equal(422, overdraftEx.StatusCode);

            var (outTx, inTx) = await treasurySvc.TransferBetweenAccountsAsync(new TransferBetweenAccountsRequest
            {
                FromAccountId = bankEur.Id,
                ToAccountId = bankCzk.Id,
                Amount = 1000m,
                FxRate = 25.15m,
                Notes = "Monthly CZK payroll funding"
            }, "accountant@uno-dmc.cz", "Accountant");

            Assert.Equal(1000.00m, outTx.Amount);
            Assert.Equal(25150.00m, inTx.Amount);

            var updated = await treasurySvc.GetSummaryAsync();
            Assert.Equal(bankEur.CurrentBalance - 1000m, updated.Accounts.Single(a => a.Id == bankEur.Id).CurrentBalance);
            Assert.Equal(bankCzk.CurrentBalance + 25150m, updated.Accounts.Single(a => a.Id == bankCzk.Id).CurrentBalance);
        }

        [Fact]
        [Trait("Suite", "Sprint10Finance")]
        public async Task BankImport_CsvAndAboGpc_DeduplicatesViaHashAndSuggestsMatches()
        {
            using var db = CreateInMemoryDb();
            db.Tours.Add(new Tour { Id = 200, ProjectId = 1, TourCode = "TUR-IMP", Destination = "Import Tour" });
            db.Invoices.Add(new Invoice
            {
                Id = 55,
                Name = "INV-2026-8841",
                TourId = 200,
                InvoiceNo = "INV-2026-8841",
                Type = InvoiceType.ClientSalesAR,
                ToCompany = "Nordic Partner",
                TotalAmount = 5000m,
                PaidAmount = 0m,
                PaymentStatus = InvoicePaymentStatus.Unpaid,
                DueDate = DateTime.UtcNow.AddDays(10)
            });
            db.CashflowMilestones.Add(new CashflowMilestone
            {
                Id = 77,
                TourId = 200,
                ProjectId = 1,
                Direction = CashflowDirection.Inflow,
                Title = "Deposit",
                Counterparty = "Nordic Partner",
                LinkedInvoiceId = 55,
                Amount = 5000m,
                DueDate = DateTime.UtcNow.AddDays(10)
            });
            await db.SaveChangesAsync();

            var treasurySvc = new TreasuryAccountService(db);
            var csobEur = (await treasurySvc.GetSummaryAsync()).Accounts.Single(a => a.Code == "CSOB-EUR");
            var importSvc = new BankStatementImportService(db);

            string csv =
                "Date,Amount,Currency,Counterparty,VariableSymbol,Note\n" +
                "2026-10-05,5000.00,EUR,Nordic Partner,INV-2026-8841,Deposit payment\n" +
                "2026-10-06,-320.00,EUR,Prague Bus s.r.o.,BUS991,Coach advance\n";

            var firstImport = await importSvc.ImportStatementAsync(csobEur.Id, "csob_oct.csv", csv, "accountant@uno-dmc.cz", "Accountant");
            Assert.Equal("CSV", firstImport.Format);
            Assert.Equal(2, firstImport.ImportedRows);
            Assert.Equal(0, firstImport.SkippedDuplicates);
            Assert.Equal(1, firstImport.AutoMatchedCount);
            Assert.Equal(55, firstImport.Transactions[0].SuggestedInvoiceId);
            Assert.Equal(77, firstImport.Transactions[0].SuggestedMilestoneId);

            // Re-importing same CSV skips 100% duplicates
            var dupImport = await importSvc.ImportStatementAsync(csobEur.Id, "csob_oct.csv", csv, "accountant@uno-dmc.cz", "Accountant");
            Assert.Equal(0, dupImport.ImportedRows);
            Assert.Equal(2, dupImport.SkippedDuplicates);

            // Czech ABO .gpc statement (record 075: >= 117 chars, pos 48..60=000000125000 (1250.00 EUR), pos 60='2' credit, pos 61..71='0000009911', pos 91..97='121026', pos 97..117='BOHEMIA HOTELS      ')
            string aboLine = new string('0', 48) + "000000125000" + "2" + "0000009911" + new string('0', 20) + "121026" + "BOHEMIA HOTELS      ";
            aboLine = "075" + aboLine.Substring(3);
            string aboContent = "0740000000019000123456\n" + aboLine + "\n";

            var aboImport = await importSvc.ImportStatementAsync(csobEur.Id, "csob_extract.gpc", aboContent, "accountant@uno-dmc.cz", "Accountant");
            Assert.Equal("ABO_GPC", aboImport.Format);
            Assert.Equal(1, aboImport.ImportedRows);
            Assert.Equal(1250.00m, aboImport.Transactions[0].Amount);
            Assert.Equal("9911", aboImport.Transactions[0].VariableSymbol);
            Assert.Contains("BOHEMIA HOTELS", aboImport.Transactions[0].CounterpartyName);
        }

        [Fact]
        [Trait("Suite", "Sprint10Finance")]
        public async Task OpexAndPayrollConfidentiality_EnforcedAcrossApiJsonAndR5XlsxForEveryRole()
        {
            using var db = CreateInMemoryDb();
            var opexSvc = new OpexManagementService(db);

            // Seed + materialize idempotency check
            var firstMat = await opexSvc.MaterializeHorizonAsync(180, "accountant@uno-dmc.cz", "Accountant");
            var secondMat = await opexSvc.MaterializeHorizonAsync(180, "accountant@uno-dmc.cz", "Accountant");
            Assert.Equal(0, secondMat.CreatedCount);
            Assert.True(secondMat.ExistingCount >= firstMat.CreatedCount);

            // Manager sees aggregate payroll total, ZERO employee names in /api/opex workspace
            var mgrWorkspace = await opexSvc.GetWorkspaceAsync("Manager");
            Assert.False(mgrWorkspace.CanViewPayrollDetail);
            Assert.True(mgrWorkspace.PayrollAggregatedTotalEur > 0m);
            Assert.DoesNotContain(mgrWorkspace.Items, i => i.IsPayrollConfidential || i.PayeeName.Contains("Novak", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(mgrWorkspace.Templates, t => t.IsPayrollConfidential);
            Assert.Contains(mgrWorkspace.Categories, c => c.Code == "PAYROLL" && c.IsMaskedForRole);

            // Manager blocked (403) on strict /payroll-items endpoint
            var mgrEx = await Assert.ThrowsAsync<OpexDomainException>(() => opexSvc.GetPayrollItemsStrictAsync("Manager"));
            Assert.Equal(403, mgrEx.StatusCode);

            // TourAdmin & Guide blocked (403) on /api/opex altogether
            var taEx = await Assert.ThrowsAsync<OpexDomainException>(() => opexSvc.GetWorkspaceAsync("TourAdmin"));
            Assert.Equal(403, taEx.StatusCode);
            var gEx = await Assert.ThrowsAsync<OpexDomainException>(() => opexSvc.GetWorkspaceAsync("Guide"));
            Assert.Equal(403, gEx.StatusCode);

            // Accountant sees full payroll detail
            var accPayroll = await opexSvc.GetPayrollItemsStrictAsync("Accountant");
            Assert.NotEmpty(accPayroll);
            Assert.Contains(accPayroll, p => p.PayeeName.Contains("Jan Novak", StringComparison.OrdinalIgnoreCase));

            // R5 Report JSON & XLSX zero-leakage check for Manager
            var reportsSvc = new CashFlowPhase2ReportsService(db);
            var mgrR5 = await reportsSvc.BuildCorporateCashFlowReportAsync(DateTime.UtcNow.AddDays(-30), DateTime.UtcNow.AddDays(180), "Manager");
            Assert.False(mgrR5.CanViewPayrollDetail);
            Assert.DoesNotContain(mgrR5.Details, d => d.CategoryCode == "PAYROLL" || d.PayeeName.Contains("Novak", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(mgrR5.Categories, c => c.CategoryCode == "PAYROLL" && c.IsMasked && c.PlannedEur > 0m);

            byte[] mgrXlsx = reportsSvc.ExportCorporateCashFlowXlsx(mgrR5);
            using var ms = new MemoryStream(mgrXlsx);
            using var wb = new XLWorkbook(ms);
            string allWorkbookText = string.Join(" ", wb.Worksheets.SelectMany(ws => ws.CellsUsed().Select(c => c.GetString())));
            Assert.DoesNotContain("Jan Novak", allWorkbookText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Operations Lead Salary", allWorkbookText, StringComparison.OrdinalIgnoreCase);
        }
    }
}
