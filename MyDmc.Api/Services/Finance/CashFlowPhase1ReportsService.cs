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
    public class ArAgingRowDto
    {
        public int? MilestoneId { get; set; }
        public int? InvoiceId { get; set; }
        public int? ProjectId { get; set; }
        public string ProjectCode { get; set; } = string.Empty;
        public int? TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public int ClientId { get; set; }
        public string ClientName { get; set; } = string.Empty;
        public string UnifiedKey { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string MilestoneStage { get; set; } = string.Empty;
        public DateTime DueDate { get; set; }
        public decimal TotalExposureEur { get; set; }
        public decimal SettledAmountEur { get; set; }
        public decimal OpenBalanceEur { get; set; }
        public int DaysOverdue { get; set; }
        public string AgingBucket { get; set; } = "Current";
        public decimal? CreditLimitEur { get; set; }
        public bool CreditLimitExceeded { get; set; }
        public string RagStatus { get; set; } = "Green";
    }

    public class ArAgingReportDto
    {
        public DateTime AsOfDate { get; set; }
        public decimal CurrentNotDue { get; set; }
        public decimal Bucket1To15d { get; set; }
        public decimal Bucket16To30d { get; set; }
        public decimal Bucket31To60d { get; set; }
        public decimal Bucket61To90d { get; set; }
        public decimal Bucket90Plus { get; set; }
        public decimal TotalOpenArEur { get; set; }
        public int ExceededCreditLimitClientsCount { get; set; }
        public List<ArAgingRowDto> Rows { get; set; } = new();
    }

    public class ApMaturityRowDto
    {
        public int MilestoneId { get; set; }
        public int? TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public DateTime? TourArrivalDate { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public string SupplierType { get; set; } = string.Empty;
        public string UnifiedKey { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public DateTime DueDate { get; set; }
        public int DaysUntilDue { get; set; }
        public string MaturityBucket { get; set; } = "Due 31d+";
        public decimal PlannedAmountEur { get; set; }
        public decimal PaidAmountEur { get; set; }
        public decimal OpenPayableEur { get; set; }
        public bool PrepaymentDepartureRisk { get; set; }
        public string RagStatus { get; set; } = "Green";
    }

    public class ApMaturityReportDto
    {
        public decimal Overdue { get; set; }
        public decimal DueNext7d { get; set; }
        public decimal Due8To14d { get; set; }
        public decimal Due15To30d { get; set; }
        public decimal Due31Plus { get; set; }
        public decimal TotalOpenApEur { get; set; }
        public int DepartureRiskCount { get; set; }
        public List<ApMaturityRowDto> Rows { get; set; } = new();
    }

    public class CashVarianceRowDto
    {
        public int MilestoneId { get; set; }
        public int? TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public int? ProjectId { get; set; }
        public string Direction { get; set; } = "Inflow";
        public string Title { get; set; } = string.Empty;
        public string Counterparty { get; set; } = string.Empty;
        public DateTime PlannedDate { get; set; }
        public DateTime? ActualDate { get; set; }
        public int TimingVarianceDays { get; set; }
        public decimal PlannedAmountEur { get; set; }
        public decimal ActualSettledEur { get; set; }
        public decimal AmountVarianceEur { get; set; }
        public decimal AmountVariancePct { get; set; }
        public string RagStatus { get; set; } = "Green";
    }

    public class CashVarianceReportDto
    {
        public decimal TotalPlannedEur { get; set; }
        public decimal TotalActualSettledEur { get; set; }
        public decimal TotalAmountVarianceEur { get; set; }
        public double AvgTimingVarianceDays { get; set; }
        public List<CashVarianceRowDto> Rows { get; set; } = new();
    }

    public class CashFlowPhase1ReportsService
    {
        private readonly MyDmcDbContext _context;

        public CashFlowPhase1ReportsService(MyDmcDbContext context)
        {
            _context = context;
        }

        public async Task<ArAgingReportDto> BuildArAgingReportAsync(
            DateTime? asOf = null,
            int? clientId = null,
            int? projectId = null,
            CancellationToken ct = default)
        {
            DateTime asOfDate = (asOf ?? DateTime.UtcNow).Date;

            var clients = await _context.Clients.AsNoTracking().ToDictionaryAsync(c => c.Id, ct);
            var projects = await _context.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, ct);
            var tours = await _context.Tours.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);

            var milestones = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => m.Direction == CashflowDirection.Inflow
                         && m.Status != MilestoneStatus.Cancelled
                         && m.SourceType != "UmbrellaDeposit"
                         && !m.IsSettled)
                .ToListAsync(ct);

            var rows = new List<ArAgingRowDto>();
            foreach (var m in milestones)
            {
                Tour? tour = m.TourId.HasValue && tours.TryGetValue(m.TourId.Value, out var tObj) ? tObj : null;
                int? effProjId = m.ProjectId ?? tour?.ProjectId;
                Project? proj = effProjId.HasValue && projects.TryGetValue(effProjId.Value, out var pObj) ? pObj : null;
                int effClientId = m.CounterpartyId ?? proj?.ClientId ?? 0;

                if (clientId.HasValue && effClientId != clientId.Value) continue;
                if (projectId.HasValue && effProjId != projectId.Value) continue;

                decimal settled = Math.Round(m.SettledAmount, 2);
                decimal open = Math.Max(0m, Math.Round(m.Amount - settled, 2));
                if (open <= 0m) continue;

                decimal rate = m.ExchangeRateToEur > 0m ? m.ExchangeRateToEur : 1.0m;
                decimal openEur = Math.Round(open * rate, 2);
                decimal amtEur = Math.Round(m.Amount * rate, 2);
                decimal settledEur = Math.Round(settled * rate, 2);

                int daysOver = (asOfDate - m.DueDate.Date).Days;
                string bucket = daysOver <= 0 ? "Current (Not Due)"
                    : daysOver <= 15 ? "1–15d"
                    : daysOver <= 30 ? "16–30d"
                    : daysOver <= 60 ? "31–60d"
                    : daysOver <= 90 ? "61–90d"
                    : "90d+ Overdue";

                clients.TryGetValue(effClientId, out var cli);
                rows.Add(new ArAgingRowDto
                {
                    MilestoneId = m.Id,
                    InvoiceId = m.LinkedInvoiceId,
                    ProjectId = effProjId,
                    ProjectCode = proj?.ProjectCode ?? string.Empty,
                    TourId = m.TourId,
                    TourCode = tour?.TourCode ?? string.Empty,
                    ClientId = effClientId,
                    ClientName = cli?.Name ?? m.Counterparty ?? "Client",
                    UnifiedKey = m.UnifiedCounterpartyKey ?? UnifiedCounterpartyResolver.BuildKey("Client", effClientId),
                    Title = m.Title,
                    MilestoneStage = m.MilestoneStage,
                    DueDate = m.DueDate,
                    TotalExposureEur = amtEur,
                    SettledAmountEur = settledEur,
                    OpenBalanceEur = openEur,
                    DaysOverdue = Math.Max(0, daysOver),
                    AgingBucket = bucket,
                    CreditLimitEur = cli?.CreditLimitEur
                });
            }

            // Evaluate client-level CreditLimitExceeded + RAG
            var exposureByClient = rows
                .GroupBy(r => r.ClientId)
                .ToDictionary(g => g.Key, g => g.Sum(r => r.OpenBalanceEur));

            int exceededCount = 0;
            foreach (var kv in exposureByClient)
            {
                if (clients.TryGetValue(kv.Key, out var cli) && cli.CreditLimitEur.HasValue && cli.CreditLimitEur.Value > 0m && kv.Value > cli.CreditLimitEur.Value)
                {
                    exceededCount++;
                }
            }

            foreach (var r in rows)
            {
                bool creditExceeded = r.CreditLimitEur.HasValue && r.CreditLimitEur.Value > 0m
                    && exposureByClient.TryGetValue(r.ClientId, out var exp)
                    && exp > r.CreditLimitEur.Value;
                r.CreditLimitExceeded = creditExceeded;
                r.RagStatus = (r.DaysOverdue > 15 || creditExceeded) ? "Red"
                    : r.DaysOverdue > 0 ? "Amber"
                    : "Green";
            }

            return new ArAgingReportDto
            {
                AsOfDate = asOfDate,
                CurrentNotDue = Math.Round(rows.Where(r => r.AgingBucket == "Current (Not Due)").Sum(r => r.OpenBalanceEur), 2),
                Bucket1To15d = Math.Round(rows.Where(r => r.AgingBucket == "1–15d").Sum(r => r.OpenBalanceEur), 2),
                Bucket16To30d = Math.Round(rows.Where(r => r.AgingBucket == "16–30d").Sum(r => r.OpenBalanceEur), 2),
                Bucket31To60d = Math.Round(rows.Where(r => r.AgingBucket == "31–60d").Sum(r => r.OpenBalanceEur), 2),
                Bucket61To90d = Math.Round(rows.Where(r => r.AgingBucket == "61–90d").Sum(r => r.OpenBalanceEur), 2),
                Bucket90Plus = Math.Round(rows.Where(r => r.AgingBucket == "90d+ Overdue").Sum(r => r.OpenBalanceEur), 2),
                TotalOpenArEur = Math.Round(rows.Sum(r => r.OpenBalanceEur), 2),
                ExceededCreditLimitClientsCount = exceededCount,
                Rows = rows.OrderByDescending(r => r.DaysOverdue).ThenByDescending(r => r.OpenBalanceEur).ToList()
            };
        }

        public async Task<ApMaturityReportDto> BuildApMaturityReportAsync(
            DateTime? from = null,
            DateTime? to = null,
            string? supplierType = null,
            CancellationToken ct = default)
        {
            var today = DateTime.UtcNow.Date;
            var tours = await _context.Tours.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);

            var milestones = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => m.Direction == CashflowDirection.Outflow
                         && m.Status != MilestoneStatus.Cancelled
                         && !m.IsSettled)
                .ToListAsync(ct);

            var rows = new List<ApMaturityRowDto>();
            foreach (var m in milestones)
            {
                if (from.HasValue && m.DueDate.Date < from.Value.Date) continue;
                if (to.HasValue && m.DueDate.Date > to.Value.Date) continue;

                string sType = string.IsNullOrWhiteSpace(m.CounterpartyType) ? "Vendor" : m.CounterpartyType;
                if (!string.IsNullOrWhiteSpace(supplierType) && !sType.Contains(supplierType.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                decimal rate = m.ExchangeRateToEur > 0m ? m.ExchangeRateToEur : 1.0m;
                decimal openEur = Math.Max(0m, Math.Round((m.Amount - m.SettledAmount) * rate, 2));
                if (openEur <= 0m) continue;

                int daysUntil = (m.DueDate.Date - today).Days;
                string bucket = daysUntil < 0 ? "Overdue"
                    : daysUntil <= 7 ? "Due Next 7d"
                    : daysUntil <= 14 ? "Due 8–14d"
                    : daysUntil <= 30 ? "Due 15–30d"
                    : "Due 31d+";

                Tour? tour = m.TourId.HasValue && tours.TryGetValue(m.TourId.Value, out var tObj) ? tObj : null;
                bool depRisk = tour != null && (tour.ArrivalDate.Date - today).Days <= 14 && (tour.ArrivalDate.Date - today).Days >= -2;

                string rag = daysUntil < 0 || depRisk ? "Red"
                    : daysUntil <= 7 ? "Amber"
                    : "Green";

                rows.Add(new ApMaturityRowDto
                {
                    MilestoneId = m.Id,
                    TourId = m.TourId,
                    TourCode = tour?.TourCode ?? string.Empty,
                    TourArrivalDate = tour?.ArrivalDate,
                    SupplierName = m.Counterparty ?? "Supplier",
                    SupplierType = sType,
                    UnifiedKey = m.UnifiedCounterpartyKey ?? "VENDOR:0",
                    Title = m.Title,
                    DueDate = m.DueDate,
                    DaysUntilDue = daysUntil,
                    MaturityBucket = bucket,
                    PlannedAmountEur = Math.Round(m.Amount * rate, 2),
                    PaidAmountEur = Math.Round(m.SettledAmount * rate, 2),
                    OpenPayableEur = openEur,
                    PrepaymentDepartureRisk = depRisk,
                    RagStatus = rag
                });
            }

            return new ApMaturityReportDto
            {
                Overdue = Math.Round(rows.Where(r => r.MaturityBucket == "Overdue").Sum(r => r.OpenPayableEur), 2),
                DueNext7d = Math.Round(rows.Where(r => r.MaturityBucket == "Due Next 7d").Sum(r => r.OpenPayableEur), 2),
                Due8To14d = Math.Round(rows.Where(r => r.MaturityBucket == "Due 8–14d").Sum(r => r.OpenPayableEur), 2),
                Due15To30d = Math.Round(rows.Where(r => r.MaturityBucket == "Due 15–30d").Sum(r => r.OpenPayableEur), 2),
                Due31Plus = Math.Round(rows.Where(r => r.MaturityBucket == "Due 31d+").Sum(r => r.OpenPayableEur), 2),
                TotalOpenApEur = Math.Round(rows.Sum(r => r.OpenPayableEur), 2),
                DepartureRiskCount = rows.Count(r => r.PrepaymentDepartureRisk),
                Rows = rows.OrderBy(r => r.DueDate).ThenByDescending(r => r.OpenPayableEur).ToList()
            };
        }

        public async Task<CashVarianceReportDto> BuildCashVarianceReportAsync(
            int? projectId = null,
            DateTime? from = null,
            DateTime? to = null,
            CancellationToken ct = default)
        {
            var tours = await _context.Tours.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);

            var milestones = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => m.Status != MilestoneStatus.Cancelled && m.SourceType != "UmbrellaDeposit")
                .ToListAsync(ct);

            var rows = new List<CashVarianceRowDto>();
            foreach (var m in milestones)
            {
                Tour? tour = m.TourId.HasValue && tours.TryGetValue(m.TourId.Value, out var tObj) ? tObj : null;
                int? effProj = m.ProjectId ?? tour?.ProjectId;
                if (projectId.HasValue && effProj != projectId.Value) continue;
                if (from.HasValue && m.DueDate.Date < from.Value.Date) continue;
                if (to.HasValue && m.DueDate.Date > to.Value.Date) continue;

                decimal rate = m.ExchangeRateToEur > 0m ? m.ExchangeRateToEur : 1.0m;
                decimal planned = Math.Round(m.Amount * rate, 2);
                decimal actual = Math.Round((m.IsSettled && m.SettledAmount == 0m ? m.Amount : m.SettledAmount) * rate, 2);
                decimal varAmt = Math.Round(actual - planned, 2);
                decimal varPct = planned > 0m ? Math.Round((varAmt / planned) * 100m, 2) : 0m;

                DateTime? actDate = m.SettledAtUtc;
                int timingDays = actDate.HasValue
                    ? (actDate.Value.Date - m.DueDate.Date).Days
                    : (!m.IsSettled && DateTime.UtcNow.Date > m.DueDate.Date ? (DateTime.UtcNow.Date - m.DueDate.Date).Days : 0);

                string rag = timingDays > 14 || Math.Abs(varPct) > 5m ? "Red"
                    : timingDays > 3 || Math.Abs(varPct) > 1m ? "Amber"
                    : "Green";

                rows.Add(new CashVarianceRowDto
                {
                    MilestoneId = m.Id,
                    TourId = m.TourId,
                    TourCode = tour?.TourCode ?? string.Empty,
                    ProjectId = effProj,
                    Direction = m.Direction.ToString(),
                    Title = m.Title,
                    Counterparty = m.Counterparty ?? string.Empty,
                    PlannedDate = m.DueDate,
                    ActualDate = actDate,
                    TimingVarianceDays = timingDays,
                    PlannedAmountEur = planned,
                    ActualSettledEur = actual,
                    AmountVarianceEur = varAmt,
                    AmountVariancePct = varPct,
                    RagStatus = rag
                });
            }

            return new CashVarianceReportDto
            {
                TotalPlannedEur = Math.Round(rows.Sum(r => r.PlannedAmountEur), 2),
                TotalActualSettledEur = Math.Round(rows.Sum(r => r.ActualSettledEur), 2),
                TotalAmountVarianceEur = Math.Round(rows.Sum(r => r.AmountVarianceEur), 2),
                AvgTimingVarianceDays = rows.Count > 0 ? Math.Round(rows.Average(r => r.TimingVarianceDays), 1) : 0.0,
                Rows = rows.OrderByDescending(r => Math.Abs(r.TimingVarianceDays)).ThenByDescending(r => Math.Abs(r.AmountVarianceEur)).ToList()
            };
        }

        public byte[] ExportArAgingXlsx(ArAgingReportDto report)
        {
            using var wb = new XLWorkbook();
            var s = wb.Worksheets.Add("R1_AR_Aging");
            string[] hdrs = { "Client", "Project", "Tour", "Title", "DueDate", "DaysOverdue", "Bucket", "OpenEUR", "CreditLimitEUR", "RAG" };
            for (int c = 0; c < hdrs.Length; c++) s.Cell(1, c + 1).Value = hdrs[c];
            s.Row(1).Style.Font.Bold = true;

            int row = 2;
            foreach (var r in report.Rows)
            {
                s.Cell(row, 1).Value = r.ClientName;
                s.Cell(row, 2).Value = r.ProjectCode;
                s.Cell(row, 3).Value = r.TourCode;
                s.Cell(row, 4).Value = r.Title;
                s.Cell(row, 5).Value = r.DueDate.ToString("yyyy-MM-dd");
                s.Cell(row, 6).Value = r.DaysOverdue;
                s.Cell(row, 7).Value = r.AgingBucket;
                s.Cell(row, 8).Value = r.OpenBalanceEur;
                s.Cell(row, 9).Value = r.CreditLimitEur ?? 0m;
                s.Cell(row, 10).Value = r.RagStatus;
                row++;
            }
            s.Cell(row, 1).Value = "GRAND TOTAL";
            s.Cell(row, 8).Value = report.TotalOpenArEur;
            s.Row(row).Style.Font.Bold = true;

            var summary = wb.Worksheets.Add("Summary_Buckets");
            summary.Cell(1, 1).Value = "Bucket"; summary.Cell(1, 2).Value = "OpenEUR";
            summary.Cell(2, 1).Value = "Current (Not Due)"; summary.Cell(2, 2).Value = report.CurrentNotDue;
            summary.Cell(3, 1).Value = "1–15d"; summary.Cell(3, 2).Value = report.Bucket1To15d;
            summary.Cell(4, 1).Value = "16–30d"; summary.Cell(4, 2).Value = report.Bucket16To30d;
            summary.Cell(5, 1).Value = "31–60d"; summary.Cell(5, 2).Value = report.Bucket31To60d;
            summary.Cell(6, 1).Value = "61–90d"; summary.Cell(6, 2).Value = report.Bucket61To90d;
            summary.Cell(7, 1).Value = "90d+ Overdue"; summary.Cell(7, 2).Value = report.Bucket90Plus;
            summary.Cell(8, 1).Value = "TOTAL"; summary.Cell(8, 2).Value = report.TotalOpenArEur;
            summary.Row(8).Style.Font.Bold = true;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        public byte[] ExportApMaturityXlsx(ApMaturityReportDto report)
        {
            using var wb = new XLWorkbook();
            var s = wb.Worksheets.Add("R2_AP_Maturity");
            string[] hdrs = { "Supplier", "Type", "Tour", "Title", "DueDate", "DaysUntilDue", "Bucket", "OpenEUR", "DepartureRisk", "RAG" };
            for (int c = 0; c < hdrs.Length; c++) s.Cell(1, c + 1).Value = hdrs[c];
            s.Row(1).Style.Font.Bold = true;

            int row = 2;
            foreach (var r in report.Rows)
            {
                s.Cell(row, 1).Value = r.SupplierName;
                s.Cell(row, 2).Value = r.SupplierType;
                s.Cell(row, 3).Value = r.TourCode;
                s.Cell(row, 4).Value = r.Title;
                s.Cell(row, 5).Value = r.DueDate.ToString("yyyy-MM-dd");
                s.Cell(row, 6).Value = r.DaysUntilDue;
                s.Cell(row, 7).Value = r.MaturityBucket;
                s.Cell(row, 8).Value = r.OpenPayableEur;
                s.Cell(row, 9).Value = r.PrepaymentDepartureRisk ? "YES" : "NO";
                s.Cell(row, 10).Value = r.RagStatus;
                row++;
            }
            s.Cell(row, 1).Value = "GRAND TOTAL";
            s.Cell(row, 8).Value = report.TotalOpenApEur;
            s.Row(row).Style.Font.Bold = true;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        public byte[] ExportCashVarianceXlsx(CashVarianceReportDto report)
        {
            using var wb = new XLWorkbook();
            var s = wb.Worksheets.Add("R3_Cash_Variance");
            string[] hdrs = { "Tour", "Direction", "Counterparty", "Title", "PlannedDate", "ActualDate", "TimingVarDays", "PlannedEUR", "ActualEUR", "AmountVarEUR", "RAG" };
            for (int c = 0; c < hdrs.Length; c++) s.Cell(1, c + 1).Value = hdrs[c];
            s.Row(1).Style.Font.Bold = true;

            int row = 2;
            foreach (var r in report.Rows)
            {
                s.Cell(row, 1).Value = r.TourCode;
                s.Cell(row, 2).Value = r.Direction;
                s.Cell(row, 3).Value = r.Counterparty;
                s.Cell(row, 4).Value = r.Title;
                s.Cell(row, 5).Value = r.PlannedDate.ToString("yyyy-MM-dd");
                s.Cell(row, 6).Value = r.ActualDate?.ToString("yyyy-MM-dd") ?? "";
                s.Cell(row, 7).Value = r.TimingVarianceDays;
                s.Cell(row, 8).Value = r.PlannedAmountEur;
                s.Cell(row, 9).Value = r.ActualSettledEur;
                s.Cell(row, 10).Value = r.AmountVarianceEur;
                s.Cell(row, 11).Value = r.RagStatus;
                row++;
            }
            s.Cell(row, 1).Value = "GRAND TOTAL";
            s.Cell(row, 8).Value = report.TotalPlannedEur;
            s.Cell(row, 9).Value = report.TotalActualSettledEur;
            s.Cell(row, 10).Value = report.TotalAmountVarianceEur;
            s.Row(row).Style.Font.Bold = true;

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }
    }
}
