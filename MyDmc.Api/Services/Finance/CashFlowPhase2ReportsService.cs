using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Finance
{
    public class TreasuryLedgerReportRowDto
    {
        public int TransactionId { get; set; }
        public DateTime TransactionDate { get; set; }
        public string AccountCode { get; set; } = string.Empty;
        public string AccountName { get; set; } = string.Empty;
        public string AccountType { get; set; } = string.Empty;
        public string Direction { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "EUR";
        public decimal AmountEur { get; set; }
        public string CounterpartyName { get; set; } = string.Empty;
        public string? VariableSymbol { get; set; }
        public string? VoucherNo { get; set; }
        public string ReconciliationState { get; set; } = string.Empty;
    }

    public class TreasuryPositionReportDto
    {
        public DateTime AsOfUtc { get; set; } = DateTime.UtcNow;
        public decimal TotalLiquidityEur { get; set; }
        public decimal BankLiquidityEur { get; set; }
        public decimal PhysicalSafeLiquidityEur { get; set; }
        public decimal GuideCashInTransitEur { get; set; }
        public int UnreconciledCount { get; set; }
        public List<TreasuryAccountDto> Accounts { get; set; } = new();
        public List<TreasuryLedgerReportRowDto> Transactions { get; set; } = new();
    }

    public class CorporateCashFlowCategoryRowDto
    {
        public string CategoryCode { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public bool IsPayrollConfidential { get; set; }
        public bool IsMasked { get; set; }
        public decimal PlannedEur { get; set; }
        public decimal PaidEur { get; set; }
        public decimal UnpaidEur { get; set; }
    }

    public class CorporateCashFlowDetailRowDto
    {
        public int Id { get; set; }
        public string PeriodMonth { get; set; } = string.Empty;
        public string CategoryCode { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string PayeeName { get; set; } = string.Empty;
        public decimal AmountEur { get; set; }
        public DateTime DueDate { get; set; }
        public bool IsPaid { get; set; }
    }

    public class CorporateCashFlowReportDto
    {
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public bool CanViewPayrollDetail { get; set; }
        public decimal TourGrossRevenueEur { get; set; }
        public decimal TourDirectCostsEur { get; set; }
        public decimal TourGrossProfitEur { get; set; }
        public decimal TotalOpexEur { get; set; }
        public decimal PaidOpexEur { get; set; }
        public decimal UnpaidOpexEur { get; set; }
        public decimal CompanyNetOperatingProfitEur { get; set; }
        public decimal MonthlyBurnRateEur { get; set; }
        public List<CorporateCashFlowCategoryRowDto> Categories { get; set; } = new();
        public List<CorporateCashFlowDetailRowDto> Details { get; set; } = new();
    }

    public class CashFlowPhase2ReportsService
    {
        private readonly MyDmcDbContext _context;

        public CashFlowPhase2ReportsService(MyDmcDbContext context)
        {
            _context = context;
        }

        public async Task<TreasuryPositionReportDto> BuildTreasuryPositionReportAsync(
            DateTime? from = null,
            DateTime? to = null,
            int? accountId = null,
            CancellationToken ct = default)
        {
            var treasurySvc = new TreasuryAccountService(_context);
            var summary = await treasurySvc.GetSummaryAsync(ct);

            var txQuery = _context.TreasuryTransactions
                .Include(t => t.TreasuryAccount)
                .AsNoTracking()
                .AsQueryable();

            if (accountId.HasValue) txQuery = txQuery.Where(t => t.TreasuryAccountId == accountId.Value);
            if (from.HasValue) txQuery = txQuery.Where(t => t.TransactionDate >= from.Value);
            if (to.HasValue) txQuery = txQuery.Where(t => t.TransactionDate <= to.Value);

            var txs = await txQuery.OrderByDescending(t => t.TransactionDate).ThenByDescending(t => t.Id).Take(500).ToListAsync(ct);

            return new TreasuryPositionReportDto
            {
                AsOfUtc = DateTime.UtcNow,
                TotalLiquidityEur = summary.TotalLiquidityEur,
                BankLiquidityEur = summary.BankLiquidityEur,
                PhysicalSafeLiquidityEur = summary.SafeLiquidityEur,
                GuideCashInTransitEur = summary.GuideCashInTransitEur,
                UnreconciledCount = summary.UnreconciledBankLinesCount,
                Accounts = summary.Accounts,
                Transactions = txs.Select(t => new TreasuryLedgerReportRowDto
                {
                    TransactionId = t.Id,
                    TransactionDate = t.TransactionDate,
                    AccountCode = t.TreasuryAccount?.Code ?? $"ACC-{t.TreasuryAccountId}",
                    AccountName = t.TreasuryAccount?.Name ?? "Treasury Account",
                    AccountType = t.TreasuryAccount?.AccountType.ToString() ?? "BankAccount",
                    Direction = t.Direction.ToString(),
                    Amount = t.Amount,
                    Currency = t.Currency,
                    AmountEur = Math.Round(t.Amount * t.ExchangeRateToEur, 2),
                    CounterpartyName = t.CounterpartyName,
                    VariableSymbol = t.VariableSymbol,
                    VoucherNo = t.InternalVoucherNo,
                    ReconciliationState = t.ReconciliationState.ToString()
                }).ToList()
            };
        }

        public async Task<CorporateCashFlowReportDto> BuildCorporateCashFlowReportAsync(
            DateTime? from = null,
            DateTime? to = null,
            string userRole = "Manager",
            CancellationToken ct = default)
        {
            var opexSvc = new OpexManagementService(_context);
            await opexSvc.EnsureSeedOpexAsync(ct);

            bool canViewPayroll = OpexManagementService.CanAccessPayrollDetail(userRole);
            DateTime fromDate = (from ?? DateTime.UtcNow.AddDays(-90)).Date;
            DateTime toDate = (to ?? DateTime.UtcNow.AddDays(90)).Date;

            var ledgers = await _context.TourFinancialLedgers
                .AsNoTracking()
                .Include(l => l.Tour)
                .ToListAsync(ct);

            var periodLedgers = ledgers
                .Where(l => l.Tour == null || (l.Tour.ArrivalDate.Date >= fromDate && l.Tour.ArrivalDate.Date <= toDate))
                .ToList();

            decimal tourRevEur = Math.Round(periodLedgers.Sum(l => l.TotalGrossRevenue), 2);
            decimal tourCostEur = Math.Round(periodLedgers.Sum(l => l.TotalDirectCosts), 2);
            decimal tourGrossProfit = Math.Round(tourRevEur - tourCostEur, 2);

            var categories = await _context.OpexCategories.AsNoTracking().OrderBy(c => c.Id).ToListAsync(ct);
            var opexItems = await _context.OpexExpenseItems
                .Include(i => i.Category)
                .AsNoTracking()
                .Where(i => i.DueDate >= fromDate && i.DueDate <= toDate)
                .OrderBy(i => i.DueDate)
                .ToListAsync(ct);

            decimal ItemEur(OpexExpenseItem i) => Math.Round(i.Amount * i.ExchangeRateToEur, 2);

            var catRows = categories.Select(c =>
            {
                var rows = opexItems.Where(i => i.CategoryId == c.Id).ToList();
                bool masked = c.IsPayrollConfidential && !canViewPayroll;
                return new CorporateCashFlowCategoryRowDto
                {
                    CategoryCode = c.Code,
                    CategoryName = masked ? $"{c.Name} (Confidential Aggregate)" : c.Name,
                    IsPayrollConfidential = c.IsPayrollConfidential,
                    IsMasked = masked,
                    PlannedEur = Math.Round(rows.Sum(ItemEur), 2),
                    PaidEur = Math.Round(rows.Where(x => x.IsPaid).Sum(ItemEur), 2),
                    UnpaidEur = Math.Round(rows.Where(x => !x.IsPaid).Sum(ItemEur), 2)
                };
            }).ToList();

            // Strict RBAC masking: Managers never receive individual payroll item names/payees/notes
            var detailRows = opexItems
                .Where(i => canViewPayroll || !(i.IsPayrollConfidential || (i.Category?.IsPayrollConfidential ?? false)))
                .Select(i => new CorporateCashFlowDetailRowDto
                {
                    Id = i.Id,
                    PeriodMonth = i.PeriodMonth,
                    CategoryCode = i.Category?.Code ?? "GENERAL",
                    Title = i.Title,
                    PayeeName = i.PayeeName,
                    AmountEur = ItemEur(i),
                    DueDate = i.DueDate,
                    IsPaid = i.IsPaid
                })
                .ToList();

            decimal totalOpexEur = Math.Round(opexItems.Sum(ItemEur), 2);
            decimal paidOpexEur = Math.Round(opexItems.Where(i => i.IsPaid).Sum(ItemEur), 2);
            decimal unpaidOpexEur = Math.Round(opexItems.Where(i => !i.IsPaid).Sum(ItemEur), 2);
            int monthSpan = Math.Max(1, ((toDate.Year - fromDate.Year) * 12) + toDate.Month - fromDate.Month + 1);

            return new CorporateCashFlowReportDto
            {
                FromDate = fromDate,
                ToDate = toDate,
                CanViewPayrollDetail = canViewPayroll,
                TourGrossRevenueEur = tourRevEur,
                TourDirectCostsEur = tourCostEur,
                TourGrossProfitEur = tourGrossProfit,
                TotalOpexEur = totalOpexEur,
                PaidOpexEur = paidOpexEur,
                UnpaidOpexEur = unpaidOpexEur,
                CompanyNetOperatingProfitEur = Math.Round(tourGrossProfit - totalOpexEur, 2),
                MonthlyBurnRateEur = Math.Round(totalOpexEur / monthSpan, 2),
                Categories = catRows,
                Details = detailRows
            };
        }

        public byte[] ExportTreasuryPositionXlsx(TreasuryPositionReportDto report)
        {
            using var wb = new XLWorkbook();
            var wsAcc = wb.Worksheets.Add("Treasury Accounts");
            wsAcc.Cell(1, 1).Value = "Code";
            wsAcc.Cell(1, 2).Value = "Account Name";
            wsAcc.Cell(1, 3).Value = "Type";
            wsAcc.Cell(1, 4).Value = "Currency";
            wsAcc.Cell(1, 5).Value = "Current Balance";
            wsAcc.Cell(1, 6).Value = "Balance (EUR)";
            wsAcc.Cell(1, 7).Value = "Buffer Threshold";
            wsAcc.Row(1).Style.Font.Bold = true;

            for (int i = 0; i < report.Accounts.Count; i++)
            {
                var a = report.Accounts[i];
                int r = i + 2;
                wsAcc.Cell(r, 1).Value = a.Code;
                wsAcc.Cell(r, 2).Value = a.Name;
                wsAcc.Cell(r, 3).Value = a.AccountTypeLabel;
                wsAcc.Cell(r, 4).Value = a.Currency;
                wsAcc.Cell(r, 5).Value = a.CurrentBalance;
                wsAcc.Cell(r, 6).Value = a.BalanceEur;
                wsAcc.Cell(r, 7).Value = a.MinimumBufferThreshold;
            }
            wsAcc.Columns().AdjustToContents();

            var wsTx = wb.Worksheets.Add("Treasury Ledger");
            wsTx.Cell(1, 1).Value = "Date";
            wsTx.Cell(1, 2).Value = "Account";
            wsTx.Cell(1, 3).Value = "Direction";
            wsTx.Cell(1, 4).Value = "Amount";
            wsTx.Cell(1, 5).Value = "Currency";
            wsTx.Cell(1, 6).Value = "EUR Equivalent";
            wsTx.Cell(1, 7).Value = "Counterparty";
            wsTx.Cell(1, 8).Value = "VS / Voucher";
            wsTx.Cell(1, 9).Value = "Reconciliation";
            wsTx.Row(1).Style.Font.Bold = true;

            for (int i = 0; i < report.Transactions.Count; i++)
            {
                var t = report.Transactions[i];
                int r = i + 2;
                wsTx.Cell(r, 1).Value = t.TransactionDate.ToString("yyyy-MM-dd");
                wsTx.Cell(r, 2).Value = t.AccountCode;
                wsTx.Cell(r, 3).Value = t.Direction;
                wsTx.Cell(r, 4).Value = t.Amount;
                wsTx.Cell(r, 5).Value = t.Currency;
                wsTx.Cell(r, 6).Value = t.AmountEur;
                wsTx.Cell(r, 7).Value = t.CounterpartyName;
                wsTx.Cell(r, 8).Value = t.VariableSymbol ?? t.VoucherNo ?? "";
                wsTx.Cell(r, 9).Value = t.ReconciliationState;
            }
            wsTx.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            wb.SaveAs(stream);
            return stream.ToArray();
        }

        public byte[] ExportCorporateCashFlowXlsx(CorporateCashFlowReportDto report)
        {
            using var wb = new XLWorkbook();
            var wsSum = wb.Worksheets.Add("Corporate Operating Summary");
            wsSum.Cell(1, 1).Value = "Metric";
            wsSum.Cell(1, 2).Value = "Value (EUR)";
            wsSum.Row(1).Style.Font.Bold = true;

            wsSum.Cell(2, 1).Value = "Tour Gross Revenue";
            wsSum.Cell(2, 2).Value = report.TourGrossRevenueEur;
            wsSum.Cell(3, 1).Value = "Tour Direct Costs";
            wsSum.Cell(3, 2).Value = report.TourDirectCostsEur;
            wsSum.Cell(4, 1).Value = "Tour Gross Profit";
            wsSum.Cell(4, 2).Value = report.TourGrossProfitEur;
            wsSum.Cell(5, 1).Value = "Total Corporate OPEX";
            wsSum.Cell(5, 2).Value = report.TotalOpexEur;
            wsSum.Cell(6, 1).Value = "Company Net Operating Profit (EBITDA Proxy)";
            wsSum.Cell(6, 2).Value = report.CompanyNetOperatingProfitEur;

            int r = 8;
            wsSum.Cell(r, 1).Value = "Category Code";
            wsSum.Cell(r, 2).Value = "Category Name";
            wsSum.Cell(r, 3).Value = "Planned (EUR)";
            wsSum.Cell(r, 4).Value = "Paid (EUR)";
            wsSum.Cell(r, 5).Value = "Unpaid (EUR)";
            wsSum.Row(r).Style.Font.Bold = true;

            foreach (var cat in report.Categories)
            {
                r++;
                wsSum.Cell(r, 1).Value = cat.CategoryCode;
                wsSum.Cell(r, 2).Value = cat.CategoryName;
                wsSum.Cell(r, 3).Value = cat.PlannedEur;
                wsSum.Cell(r, 4).Value = cat.PaidEur;
                wsSum.Cell(r, 5).Value = cat.UnpaidEur;
            }
            wsSum.Columns().AdjustToContents();

            // Non-confidential OPEX details sheet (Payroll confidential items already excluded by BuildCorporateCashFlowReportAsync when role lacks permission)
            var wsDet = wb.Worksheets.Add("OPEX Non-Confidential Details");
            wsDet.Cell(1, 1).Value = "Month";
            wsDet.Cell(1, 2).Value = "Category";
            wsDet.Cell(1, 3).Value = "Title";
            wsDet.Cell(1, 4).Value = "Payee";
            wsDet.Cell(1, 5).Value = "Amount (EUR)";
            wsDet.Cell(1, 6).Value = "Due Date";
            wsDet.Cell(1, 7).Value = "Paid";
            wsDet.Row(1).Style.Font.Bold = true;

            for (int i = 0; i < report.Details.Count; i++)
            {
                var d = report.Details[i];
                int dr = i + 2;
                wsDet.Cell(dr, 1).Value = d.PeriodMonth;
                wsDet.Cell(dr, 2).Value = d.CategoryCode;
                wsDet.Cell(dr, 3).Value = d.Title;
                wsDet.Cell(dr, 4).Value = d.PayeeName;
                wsDet.Cell(dr, 5).Value = d.AmountEur;
                wsDet.Cell(dr, 6).Value = d.DueDate.ToString("yyyy-MM-dd");
                wsDet.Cell(dr, 7).Value = d.IsPaid ? "Yes" : "No";
            }
            wsDet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            wb.SaveAs(stream);
            return stream.ToArray();
        }
    }
}
