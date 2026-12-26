using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Finance
{
    public class GenerateArPlanRequest
    {
        public int? TemplateId { get; set; }
        public List<CustomInstallmentSplitDto>? CustomSplits { get; set; }
        public DateTime? ConfirmationDate { get; set; }
        public decimal? OverrideTotalAmount { get; set; }
        public bool ReplacePending { get; set; } = true;
    }

    public class CustomInstallmentSplitDto
    {
        public string Label { get; set; } = "Installment";
        public string MilestoneStage { get; set; } = "Deposit";
        public decimal Percentage { get; set; }
        public PlanAnchorType AnchorType { get; set; } = PlanAnchorType.ArrivalDate;
        public int OffsetDays { get; set; } = -30;
    }

    public class GenerateApPlanRequest
    {
        public int? TemplateId { get; set; }
        public bool ReplacePending { get; set; } = true;
    }

    public class TourCashflowSummaryDto
    {
        public int TourId { get; set; }
        public decimal ContractedGrossRevenue { get; set; }
        public decimal ScheduledArTotal { get; set; }
        public decimal UnscheduledArDelta { get; set; }
        public decimal CollectedArTotal { get; set; }
        public decimal OverdueArTotal { get; set; }
        public decimal ContractedSupplierCost { get; set; }
        public decimal ScheduledApTotal { get; set; }
        public decimal PaidApTotal { get; set; }
        public decimal NetTourCashPosition { get; set; }
        public List<CashflowMilestone> Milestones { get; set; } = new();
    }

    public class PaymentPlanEngineService
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService _ledgerService;

        public PaymentPlanEngineService(MyDmcDbContext context, ITourFinancialLedgerService? ledgerService = null)
        {
            _context = context;
            _ledgerService = ledgerService ?? new TourFinancialLedgerService(context);
        }

        public static List<decimal> SplitWithExactCentResidual(decimal totalAmount, IReadOnlyList<decimal> percentages)
        {
            var results = new List<decimal>();
            if (percentages.Count == 0) return results;

            decimal total = Math.Round(totalAmount, 2);
            decimal pctSum = percentages.Sum();
            decimal running = 0m;

            for (int i = 0; i < percentages.Count; i++)
            {
                if (i == percentages.Count - 1)
                {
                    results.Add(Math.Round(total - running, 2));
                }
                else
                {
                    decimal ratio = pctSum > 0m ? percentages[i] / pctSum : (1m / percentages.Count);
                    decimal part = Math.Round(total * ratio, 2, MidpointRounding.AwayFromZero);
                    running += part;
                    results.Add(part);
                }
            }
            return results;
        }

        public static DateTime ComputeDueDate(PlanAnchorType anchorType, int offsetDays, DateTime confirmationDate, DateTime arrivalDate, DateTime departureDate)
        {
            DateTime anchor = anchorType switch
            {
                PlanAnchorType.ConfirmationDate => confirmationDate.Date,
                PlanAnchorType.DepartureDate => departureDate.Date,
                PlanAnchorType.InvoiceDate => confirmationDate.Date,
                _ => arrivalDate.Date
            };
            return anchor.AddDays(offsetDays);
        }

        public async Task EnsureDefaultTemplatesSeededAsync(CancellationToken ct = default)
        {
            if (await _context.PaymentPlanTemplates.AnyAsync(ct)) return;

            var arStd = new PaymentPlanTemplate
            {
                Name = "Standard B2B Agency 30/40/30",
                Direction = CashflowDirection.Inflow,
                CounterpartyType = "Client",
                IsDefault = true,
                IsActive = true,
                Rules = new List<PaymentPlanInstallmentRule>
                {
                    new() { SequenceNo = 1, Label = "Deposit (30%)", MilestoneStage = "Deposit", Percentage = 30m, AnchorType = PlanAnchorType.ConfirmationDate, OffsetDays = 0 },
                    new() { SequenceNo = 2, Label = "Interim Installment (40%)", MilestoneStage = "Interim", Percentage = 40m, AnchorType = PlanAnchorType.ArrivalDate, OffsetDays = -30 },
                    new() { SequenceNo = 3, Label = "Final Balance (30%)", MilestoneStage = "FinalBalance", Percentage = 30m, AnchorType = PlanAnchorType.ArrivalDate, OffsetDays = -7 }
                }
            };

            var ar30_70 = new PaymentPlanTemplate
            {
                Name = "Agency Standard 30/70",
                Direction = CashflowDirection.Inflow,
                CounterpartyType = "Client",
                IsDefault = false,
                IsActive = true,
                Rules = new List<PaymentPlanInstallmentRule>
                {
                    new() { SequenceNo = 1, Label = "Booking Deposit (30%)", MilestoneStage = "Deposit", Percentage = 30m, AnchorType = PlanAnchorType.ArrivalDate, OffsetDays = -30 },
                    new() { SequenceNo = 2, Label = "Final Balance (70%)", MilestoneStage = "FinalBalance", Percentage = 70m, AnchorType = PlanAnchorType.ArrivalDate, OffsetDays = -7 }
                }
            };

            var apHotel20_80 = new PaymentPlanTemplate
            {
                Name = "20/80 Hotel Prepayment",
                Direction = CashflowDirection.Outflow,
                CounterpartyType = "Hotel",
                IsDefault = true,
                IsActive = true,
                Rules = new List<PaymentPlanInstallmentRule>
                {
                    new() { SequenceNo = 1, Label = "Hotel Prepayment Deposit (20%)", MilestoneStage = "Prepayment", Percentage = 20m, AnchorType = PlanAnchorType.ArrivalDate, OffsetDays = -45 },
                    new() { SequenceNo = 2, Label = "Hotel Final Settlement (80%)", MilestoneStage = "FinalBalance", Percentage = 80m, AnchorType = PlanAnchorType.ArrivalDate, OffsetDays = -14 }
                }
            };

            _context.PaymentPlanTemplates.AddRange(arStd, ar30_70, apHotel20_80);
            await _context.SaveChangesAsync(ct);
        }

        public async Task<List<CashflowMilestone>> GenerateArPlanAsync(int tourId, GenerateArPlanRequest request, CancellationToken ct = default)
        {
            await EnsureDefaultTemplatesSeededAsync(ct);

            var tour = await _context.Tours
                .Include(t => t.Project)
                    .ThenInclude(p => p!.Client)
                .FirstOrDefaultAsync(t => t.Id == tourId, ct);

            if (tour == null) throw new KeyNotFoundException($"Tour #{tourId} not found.");
            if (tour.AccountingClosed) throw new InvalidOperationException("TOUR_ACCOUNTING_CLOSED");

            var ledger = await _ledgerService.GetLedgerAsync(tourId, autoRecalculateIfMissing: true, ct);
            decimal totalRevenue = request.OverrideTotalAmount.HasValue && request.OverrideTotalAmount.Value > 0m
                ? Math.Round(request.OverrideTotalAmount.Value, 2)
                : (ledger?.ContractedPackageRevenue > 0m ? ledger.ContractedPackageRevenue : Math.Max(tour.TotalFee, tour.BaseFee));

            if (totalRevenue <= 0m)
            {
                throw new InvalidOperationException("ZERO_REVENUE");
            }

            if (request.ReplacePending)
            {
                var pendingAr = await _context.CashflowMilestones
                    .Where(m => m.TourId == tourId && m.Direction == CashflowDirection.Inflow && m.SourceType == "ArPaymentPlan" && !m.IsSettled && m.SettledAmount == 0m)
                    .ToListAsync(ct);
                if (pendingAr.Any()) _context.CashflowMilestones.RemoveRange(pendingAr);
            }

            // Deduct already-settled AR from remaining amount if keeping settled rows
            decimal alreadySettledAr = await _context.CashflowMilestones
                .Where(m => m.TourId == tourId && m.Direction == CashflowDirection.Inflow && m.SourceType == "ArPaymentPlan" && (m.IsSettled || m.SettledAmount > 0m))
                .SumAsync(m => m.IsSettled ? m.Amount : m.SettledAmount, ct);

            decimal targetPlanAmount = Math.Max(0m, Math.Round(totalRevenue - (request.ReplacePending ? alreadySettledAr : 0m), 2));
            if (targetPlanAmount == 0m && alreadySettledAr >= totalRevenue)
            {
                return await _context.CashflowMilestones.Where(m => m.TourId == tourId && m.Direction == CashflowDirection.Inflow).OrderBy(m => m.DueDate).ToListAsync(ct);
            }

            var client = tour.Project?.Client;
            string clientName = client?.Name ?? $"Client #{tour.Project?.ClientId ?? 0}";
            string cpKey = client != null ? UnifiedCounterpartyResolver.BuildKey("Client", client.Id) : "CLIENT:0";
            DateTime confirmDate = (request.ConfirmationDate ?? DateTime.UtcNow).Date;
            DateTime arrivalDate = tour.ArrivalDate.Year >= 2000 ? tour.ArrivalDate.Date : confirmDate.AddDays(30);
            DateTime departureDate = tour.EndDate.Year >= 2000 ? tour.EndDate.Date : arrivalDate.AddDays(7);

            List<(string Label, string Stage, decimal Pct, PlanAnchorType Anchor, int Offset)> rules;
            if (request.CustomSplits != null && request.CustomSplits.Count > 0)
            {
                rules = request.CustomSplits
                    .Select(s => (s.Label, s.MilestoneStage, s.Percentage, s.AnchorType, s.OffsetDays))
                    .ToList();
            }
            else
            {
                PaymentPlanTemplate? tpl = null;
                if (request.TemplateId.HasValue)
                {
                    tpl = await _context.PaymentPlanTemplates
                        .Include(t => t.Rules)
                        .FirstOrDefaultAsync(t => t.Id == request.TemplateId.Value, ct);
                }
                tpl ??= await _context.PaymentPlanTemplates
                    .Include(t => t.Rules)
                    .Where(t => t.Direction == CashflowDirection.Inflow && t.IsActive)
                    .OrderByDescending(t => t.IsDefault)
                    .ThenBy(t => t.Id)
                    .FirstOrDefaultAsync(ct);

                if (tpl != null && tpl.Rules.Count > 0)
                {
                    rules = tpl.Rules
                        .OrderBy(r => r.SequenceNo)
                        .Select(r => (r.Label, r.MilestoneStage, r.Percentage, r.AnchorType, r.OffsetDays))
                        .ToList();
                }
                else
                {
                    decimal depPct = client?.DepositPct > 0m ? client.DepositPct : 30m;
                    rules = new()
                    {
                        ("Deposit", "Deposit", depPct, PlanAnchorType.ConfirmationDate, 0),
                        ("Final Balance", "FinalBalance", Math.Max(0m, 100m - depPct), PlanAnchorType.ArrivalDate, -(client?.BalanceDueDaysBeforeArrival ?? 7))
                    };
                }
            }

            var amounts = SplitWithExactCentResidual(targetPlanAmount, rules.Select(r => r.Pct).ToList());
            var created = new List<CashflowMilestone>();

            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                var m = new CashflowMilestone
                {
                    TourId = tourId,
                    ProjectId = tour.ProjectId,
                    Direction = CashflowDirection.Inflow,
                    Title = $"{rule.Label} — {tour.TourCode}",
                    Counterparty = clientName,
                    UnifiedCounterpartyKey = cpKey,
                    CounterpartyType = "Client",
                    CounterpartyId = client?.Id,
                    MilestoneStage = rule.Stage,
                    SourceType = "ArPaymentPlan",
                    Amount = amounts[i],
                    SettledAmount = 0m,
                    ProbabilityWeightPct = tour.TourStatusId == 1 || tour.TourStatusId == 2 ? 50.00m : 100.00m,
                    Status = MilestoneStatus.Pending,
                    InstallmentIndex = i + 1,
                    Currency = client?.DefaultCurrency ?? "EUR",
                    DueDate = ComputeDueDate(rule.Anchor, rule.Offset, confirmDate, arrivalDate, departureDate),
                    Notes = $"Generated by PaymentPlanEngine ({rule.Pct:0.##}%)",
                    CreatedAtUtc = DateTime.UtcNow
                };
                _context.CashflowMilestones.Add(m);
                created.Add(m);
            }

            await _context.SaveChangesAsync(ct);
            return created;
        }

        public async Task<List<CashflowMilestone>> GenerateApPlanFromServicesAsync(int tourId, GenerateApPlanRequest? request = null, CancellationToken ct = default)
        {
            await EnsureDefaultTemplatesSeededAsync(ct);

            var tour = await _context.Tours
                .Include(t => t.TourServices)
                .FirstOrDefaultAsync(t => t.Id == tourId, ct);

            if (tour == null) throw new KeyNotFoundException($"Tour #{tourId} not found.");
            if (tour.AccountingClosed) throw new InvalidOperationException("TOUR_ACCOUNTING_CLOSED");

            var costServices = (tour.TourServices ?? new List<TourService>())
                .Where(ts => !TourBaseFeeSyncHelper.IsEffectiveRevenue(ts) && ts.TotalAmount > 0m)
                .ToList();

            if (costServices.Count == 0)
            {
                return new List<CashflowMilestone>();
            }

            var hotels = await _context.Hotels.AsNoTracking().ToDictionaryAsync(h => h.Id, ct);
            var transports = await _context.TransportCompanies.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
            var guides = await _context.Guides.AsNoTracking().ToDictionaryAsync(g => g.Id, ct);
            var vendors = await _context.Vendors.AsNoTracking().ToDictionaryAsync(v => v.Id, ct);

            PaymentPlanTemplate? explicitTpl = request?.TemplateId.HasValue == true
                ? await _context.PaymentPlanTemplates.Include(t => t.Rules).FirstOrDefaultAsync(t => t.Id == request.TemplateId.Value, ct)
                : null;

            if (request?.ReplacePending != false)
            {
                var pendingAp = await _context.CashflowMilestones
                    .Where(m => m.TourId == tourId && m.Direction == CashflowDirection.Outflow && m.SourceType == "ApSchedule" && !m.IsSettled && m.SettledAmount == 0m)
                    .ToListAsync(ct);
                if (pendingAp.Any()) _context.CashflowMilestones.RemoveRange(pendingAp);
            }

            var resolver = new UnifiedCounterpartyResolver(_context);
            var settledApRows = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => m.TourId == tourId && m.Direction == CashflowDirection.Outflow && m.SourceType == "ApSchedule" && (m.IsSettled || m.SettledAmount > 0m))
                .ToListAsync(ct);

            var settledApByKey = settledApRows
                .GroupBy(m => m.UnifiedCounterpartyKey ?? "")
                .ToDictionary(g => g.Key, g => g.Sum(x => x.IsSettled ? x.Amount : x.SettledAmount));

            DateTime arrivalDate = tour.ArrivalDate.Year >= 2000 ? tour.ArrivalDate.Date : DateTime.UtcNow.Date.AddDays(30);
            DateTime departureDate = tour.EndDate.Year >= 2000 ? tour.EndDate.Date : arrivalDate.AddDays(7);

            // Group expense services by UnifiedCounterpartyKey so each supplier gets a clean consolidated AP schedule
            var grouped = costServices
                .Select(s => new { Service = s, Cp = resolver.ResolveForService(s, hotels, transports, guides, vendors) })
                .GroupBy(x => x.Cp.Key)
                .ToList();

            var created = new List<CashflowMilestone>();

            foreach (var grp in grouped)
            {
                var first = grp.First();
                decimal totalCost = Math.Round(grp.Sum(x => x.Service.TotalAmount), 2);
                decimal alreadySettled = settledApByKey.TryGetValue(grp.Key, out var sAmt) ? sAmt : 0m;
                decimal remainingCost = Math.Max(0m, Math.Round(totalCost - alreadySettled, 2));
                if (remainingCost <= 0m) continue;

                List<(string Label, string Stage, decimal Pct, PlanAnchorType Anchor, int Offset)> rules;
                if (explicitTpl != null && explicitTpl.Rules.Count > 0)
                {
                    rules = explicitTpl.Rules
                        .OrderBy(r => r.SequenceNo)
                        .Select(r => (r.Label, r.MilestoneStage, r.Percentage, r.AnchorType, r.OffsetDays))
                        .ToList();
                }
                else if (first.Cp.DepositPct > 0m && first.Cp.DepositPct < 100m)
                {
                    decimal dep = first.Cp.DepositPct;
                    decimal bal = Math.Round(100m - dep, 2);
                    rules = new()
                    {
                        ($"Prepayment ({dep:0.##}%)", "Prepayment", dep, PlanAnchorType.ArrivalDate, -first.Cp.DepositDueDays),
                        ($"Final Balance ({bal:0.##}%)", "FinalBalance", bal, PlanAnchorType.ArrivalDate, -first.Cp.BalanceDueDays)
                    };
                }
                else
                {
                    rules = new()
                    {
                        ("Full Settlement", "FinalBalance", 100m, PlanAnchorType.ArrivalDate, -first.Cp.BalanceDueDays)
                    };
                }

                var amounts = SplitWithExactCentResidual(remainingCost, rules.Select(r => r.Pct).ToList());
                for (int i = 0; i < rules.Count; i++)
                {
                    var r = rules[i];
                    var m = new CashflowMilestone
                    {
                        TourId = tourId,
                        ProjectId = tour.ProjectId,
                        Direction = CashflowDirection.Outflow,
                        Title = $"{first.Cp.Name} — {r.Label}",
                        Counterparty = first.Cp.Name,
                        UnifiedCounterpartyKey = grp.Key,
                        CounterpartyType = first.Cp.Type,
                        CounterpartyId = first.Cp.Id,
                        LinkedTourServiceId = first.Service.Id,
                        MilestoneStage = r.Stage,
                        SourceType = "ApSchedule",
                        Amount = amounts[i],
                        SettledAmount = 0m,
                        ProbabilityWeightPct = tour.TourStatusId == 1 || tour.TourStatusId == 2 ? 50.00m : 100.00m,
                        Status = MilestoneStatus.Pending,
                        InstallmentIndex = i + 1,
                        Currency = first.Cp.Currency,
                        DueDate = ComputeDueDate(r.Anchor, r.Offset, DateTime.UtcNow.Date, arrivalDate, departureDate),
                        Notes = $"Auto-scheduled from {grp.Count()} {first.Cp.Type} service(s)",
                        CreatedAtUtc = DateTime.UtcNow
                    };
                    _context.CashflowMilestones.Add(m);
                    created.Add(m);
                }
            }

            await _context.SaveChangesAsync(ct);
            return created;
        }

        public async Task<TourCashflowSummaryDto?> GetTourCashflowSummaryAsync(int tourId, CancellationToken ct = default)
        {
            var tour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourId, ct);
            if (tour == null) return null;

            var ledger = await _ledgerService.GetLedgerAsync(tourId, autoRecalculateIfMissing: true, ct);
            var milestones = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => m.TourId == tourId && m.Status != MilestoneStatus.Cancelled)
                .OrderBy(m => m.DueDate)
                .ThenBy(m => m.Id)
                .ToListAsync(ct);

            decimal contractedPkg = ledger?.ContractedPackageRevenue ?? Math.Max(tour.TotalFee, tour.BaseFee);
            decimal contractedCost = (ledger?.ContractedHotelCost ?? 0m)
                + (ledger?.ContractedTransportCost ?? 0m)
                + (ledger?.ContractedGuideCost ?? 0m)
                + (ledger?.ContractedEntranceCost ?? 0m);

            var arRows = milestones.Where(m => m.Direction == CashflowDirection.Inflow).ToList();
            var apRows = milestones.Where(m => m.Direction == CashflowDirection.Outflow).ToList();

            decimal scheduledAr = Math.Round(arRows.Sum(m => m.Amount), 2);
            decimal collectedAr = Math.Round(arRows.Sum(m => m.IsSettled ? Math.Max(m.SettledAmount, m.Amount) : m.SettledAmount), 2);
            decimal overdueAr = Math.Round(arRows.Where(m => !m.IsSettled && m.DueDate.Date < DateTime.UtcNow.Date).Sum(m => Math.Max(0m, m.Amount - m.SettledAmount)), 2);

            decimal scheduledAp = Math.Round(apRows.Sum(m => m.Amount), 2);
            decimal paidAp = Math.Round(apRows.Sum(m => m.IsSettled ? Math.Max(m.SettledAmount, m.Amount) : m.SettledAmount), 2);

            return new TourCashflowSummaryDto
            {
                TourId = tourId,
                ContractedGrossRevenue = contractedPkg,
                ScheduledArTotal = scheduledAr,
                UnscheduledArDelta = Math.Round(contractedPkg - scheduledAr, 2),
                CollectedArTotal = collectedAr,
                OverdueArTotal = overdueAr,
                ContractedSupplierCost = Math.Round(contractedCost, 2),
                ScheduledApTotal = scheduledAp,
                PaidApTotal = paidAp,
                NetTourCashPosition = Math.Round(collectedAr - paidAp, 2),
                Milestones = milestones
            };
        }

        public async Task<CashflowMilestone?> RebalanceFinalArInstallmentAsync(int tourId, CancellationToken ct = default)
        {
            var tour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourId, ct);
            if (tour == null) return null;
            if (tour.AccountingClosed) throw new InvalidOperationException("TOUR_ACCOUNTING_CLOSED");

            var ledger = await _ledgerService.GetLedgerAsync(tourId, autoRecalculateIfMissing: true, ct);
            decimal contractedPkg = ledger?.ContractedPackageRevenue ?? Math.Max(tour.TotalFee, tour.BaseFee);

            var arRows = await _context.CashflowMilestones
                .Where(m => m.TourId == tourId && m.Direction == CashflowDirection.Inflow && m.Status != MilestoneStatus.Cancelled)
                .OrderByDescending(m => m.DueDate)
                .ThenByDescending(m => m.Id)
                .ToListAsync(ct);

            decimal currentSum = arRows.Sum(m => m.Amount);
            decimal delta = Math.Round(contractedPkg - currentSum, 2);
            if (delta == 0m) return arRows.FirstOrDefault();

            var target = arRows.FirstOrDefault(m => !m.IsSettled);
            if (target != null && target.Amount + delta >= target.SettledAmount)
            {
                target.Amount = Math.Round(target.Amount + delta, 2);
                if (target.SettledAmount >= target.Amount && target.Amount > 0m)
                {
                    target.IsSettled = true;
                    target.Status = MilestoneStatus.Settled;
                }
                target.Notes = (target.Notes ?? "") + $" [Rebalanced {delta:+0.00;-0.00;0.00}]";
                await _context.SaveChangesAsync(ct);
                return target;
            }

            if (delta > 0m)
            {
                var extra = new CashflowMilestone
                {
                    TourId = tourId,
                    ProjectId = tour.ProjectId,
                    Direction = CashflowDirection.Inflow,
                    Title = $"Rebalance Adjustment — {tour.TourCode}",
                    Counterparty = arRows.FirstOrDefault()?.Counterparty ?? "Client",
                    UnifiedCounterpartyKey = arRows.FirstOrDefault()?.UnifiedCounterpartyKey ?? "CLIENT:0",
                    CounterpartyType = "Client",
                    MilestoneStage = "FinalBalance",
                    SourceType = "ArPaymentPlan",
                    Amount = delta,
                    Currency = "EUR",
                    DueDate = tour.ArrivalDate.Year >= 2000 ? tour.ArrivalDate.Date.AddDays(-7) : DateTime.UtcNow.Date.AddDays(7),
                    Status = MilestoneStatus.Pending,
                    CreatedAtUtc = DateTime.UtcNow
                };
                _context.CashflowMilestones.Add(extra);
                await _context.SaveChangesAsync(ct);
                return extra;
            }

            return null;
        }
    }
}
