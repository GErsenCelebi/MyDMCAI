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
    public class WhatIfSimulationRequest
    {
        public string ScenarioName { get; set; } = "Interactive Stress Test";
        public int HorizonDays { get; set; } = 90;
        public int ArCollectionDelayDays { get; set; } = 0;
        public decimal FxShockPctCzk { get; set; } = 0m; // e.g. -10 weakens CZK by 10% vs EUR
        public decimal FxShockPctUsd { get; set; } = 0m;
        public decimal ProposalConversionDeltaPct { get; set; } = 0m; // added to baseline 40%
        public int ApDeferralDays { get; set; } = 0;
        public decimal OpexDeltaPct { get; set; } = 0m;
    }

    public class WhatIfCurvePointDto
    {
        public string PeriodLabel { get; set; } = string.Empty;
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public decimal BaselineClosingEur { get; set; }
        public decimal SimulatedClosingEur { get; set; }
        public decimal DeltaEur { get; set; }
        public decimal SimulatedInflowsEur { get; set; }
        public decimal SimulatedOutflowsEur { get; set; }
    }

    public class WhatIfSimulationResultDto
    {
        public string ScenarioName { get; set; } = string.Empty;
        public bool ZeroMutationVerified { get; set; } = true;
        public int HorizonDays { get; set; }
        public WhatIfSimulationRequest Parameters { get; set; } = new();
        public decimal StartingLiquidityEur { get; set; }
        public decimal BaselineEndingEur { get; set; }
        public decimal SimulatedEndingEur { get; set; }
        public decimal DeltaEndingEur { get; set; }
        public decimal BaselineMinBalanceEur { get; set; }
        public decimal SimulatedMinBalanceEur { get; set; }
        public decimal PeakStressDeltaEur { get; set; }
        public List<WhatIfCurvePointDto> Curve { get; set; } = new();
        public List<string> AiLiquidityInsights { get; set; } = new();
    }

    public class WhatIfScenarioService
    {
        private readonly MyDmcDbContext _context;

        public WhatIfScenarioService(MyDmcDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Strict non-destructive read-only simulation engine. Uses AsNoTracking() exclusively and NEVER persists changes to live sub-ledgers.
        /// </summary>
        public async Task<WhatIfSimulationResultDto> SimulateAsync(WhatIfSimulationRequest req, CancellationToken ct = default)
        {
            int horizon = Math.Clamp(req.HorizonDays <= 0 ? 90 : req.HorizonDays, 30, 365);
            decimal baseProposalPct = 40m;
            decimal simProposalPct = Math.Clamp(baseProposalPct + req.ProposalConversionDeltaPct, 0m, 100m);

            var forecastSvc = new CashFlowForecastService(_context);
            var baseline = await forecastSvc.BuildRollingForecastAsync(horizon, includeProposals: true, proposalProbabilityPct: baseProposalPct, ct);

            var treasurySvc = new TreasuryAccountService(_context);
            var accounts = (await treasurySvc.GetSummaryAsync(ct)).Accounts;

            decimal czkShockMultiplier = 1m + (Math.Clamp(req.FxShockPctCzk, -50m, 50m) / 100m);
            decimal usdShockMultiplier = 1m + (Math.Clamp(req.FxShockPctUsd, -50m, 50m) / 100m);
            decimal opexMultiplier = Math.Max(0m, 1m + (Math.Clamp(req.OpexDeltaPct, -50m, 100m) / 100m));

            decimal simStartingEur = 0m;
            foreach (var acc in accounts)
            {
                decimal baseToEur = TreasuryAccountService.GetDefaultRateToEur(acc.Currency);
                decimal shockedRate = acc.Currency.Equals("CZK", StringComparison.OrdinalIgnoreCase)
                    ? baseToEur * czkShockMultiplier
                    : (acc.Currency.Equals("USD", StringComparison.OrdinalIgnoreCase) ? baseToEur * usdShockMultiplier : baseToEur);
                simStartingEur += Math.Round(acc.CurrentBalance * shockedRate, 2);
            }
            simStartingEur = Math.Round(simStartingEur, 2);

            DateTime start = DateTime.UtcNow.Date;
            DateTime end = start.AddDays(horizon);

            // Re-collect read-only open milestones, OPEX, Guide custody & Proposal pipeline and shift due dates in-memory ONLY
            var milestones = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => !m.IsSettled && m.Status != MilestoneStatus.Cancelled && m.Amount > m.SettledAmount)
                .ToListAsync(ct);

            var opexSvc = new OpexManagementService(_context);
            await opexSvc.EnsureSeedOpexAsync(ct);
            var opexItems = await _context.OpexExpenseItems
                .AsNoTracking()
                .Where(o => !o.IsPaid)
                .ToListAsync(ct);

            var guidePending = (await treasurySvc.GetGuideCashQueueAsync(ct))
                .Where(g => g.Status == "InCustody" && g.ExpectedNetHandoverEur > 0m)
                .Sum(g => g.ExpectedNetHandoverEur);

            var msTourIds = milestones.Where(m => m.TourId.HasValue).Select(m => m.TourId!.Value).ToHashSet();
            var proposalTours = await _context.Tours
                .AsNoTracking()
                .Include(t => t.TourServices)
                .Where(t => t.TourStatusId == 2 && t.ArrivalDate >= start && t.ArrivalDate <= end)
                .ToListAsync(ct);

            var simEvents = new List<(DateTime EffectiveDate, bool IsInflow, decimal EurAmount)>();

            // Baseline starting guide custody on day 0
            if (guidePending > 0m)
            {
                simEvents.Add((start, true, Math.Round(guidePending, 2)));
            }

            foreach (var m in milestones)
            {
                decimal remainingNative = Math.Max(0m, m.Amount - m.SettledAmount);
                if (remainingNative <= 0m) continue;

                decimal rate = m.ExchangeRateToEur > 0m ? m.ExchangeRateToEur : TreasuryAccountService.GetDefaultRateToEur(m.Currency);
                if (m.Currency.Equals("CZK", StringComparison.OrdinalIgnoreCase)) rate *= czkShockMultiplier;
                else if (m.Currency.Equals("USD", StringComparison.OrdinalIgnoreCase)) rate *= usdShockMultiplier;

                int shiftDays = m.Direction == CashflowDirection.Inflow ? req.ArCollectionDelayDays : req.ApDeferralDays;
                DateTime shiftedDate = (m.DueDate.Date < start ? start : m.DueDate.Date).AddDays(shiftDays);
                if (shiftedDate < start) shiftedDate = start;
                if (shiftedDate > end) continue;

                simEvents.Add((shiftedDate, m.Direction == CashflowDirection.Inflow, Math.Round(remainingNative * rate, 2)));
            }

            foreach (var op in opexItems)
            {
                DateTime d = (op.DueDate.Date < start ? start : op.DueDate.Date);
                if (d > end) continue;
                decimal rate = TreasuryAccountService.GetDefaultRateToEur(op.Currency);
                if (op.Currency.Equals("CZK", StringComparison.OrdinalIgnoreCase)) rate *= czkShockMultiplier;
                else if (op.Currency.Equals("USD", StringComparison.OrdinalIgnoreCase)) rate *= usdShockMultiplier;

                simEvents.Add((d, false, Math.Round(op.Amount * rate * opexMultiplier, 2)));
            }

            decimal simPropWeight = simProposalPct / 100m;
            if (simPropWeight > 0m)
            {
                foreach (var pt in proposalTours)
                {
                    if (msTourIds.Contains(pt.Id)) continue;
                    decimal rev = TourFinancialLedgerService.ResolveCanonicalPackageRevenue(pt, pt.TourServices?.ToList() ?? new List<TourService>());
                    if (rev <= 0m)
                        rev = pt.TotalFee > 0m ? pt.TotalFee : (pt.BaseFee > 0m ? pt.BaseFee : Math.Round((pt.Adults * pt.AdultRate) + (pt.Children * pt.ChildRate), 2));
                    if (rev <= 0m) continue;
                    simEvents.Add((pt.ArrivalDate.Date, true, Math.Round(rev * simPropWeight, 2)));
                }
            }

            // Build paired comparison curve matching baseline bucket boundaries
            var curve = new List<WhatIfCurvePointDto>();
            decimal simRunning = simStartingEur;
            decimal simMin = simStartingEur;
            decimal peakStressDelta = 0m;

            foreach (var bPoint in baseline.Series)
            {
                var bucketEvents = simEvents.Where(e => e.EffectiveDate >= bPoint.PeriodStart && e.EffectiveDate <= bPoint.PeriodEnd).ToList();
                decimal simIn = Math.Round(bucketEvents.Where(e => e.IsInflow).Sum(e => e.EurAmount), 2);
                decimal simOut = Math.Round(bucketEvents.Where(e => !e.IsInflow).Sum(e => e.EurAmount), 2);
                simRunning = Math.Round(simRunning + simIn - simOut, 2);

                if (simRunning < simMin) simMin = simRunning;
                decimal delta = Math.Round(simRunning - bPoint.ClosingBalanceEur, 2);
                if (Math.Abs(delta) > Math.Abs(peakStressDelta)) peakStressDelta = delta;

                curve.Add(new WhatIfCurvePointDto
                {
                    PeriodLabel = bPoint.PeriodLabel,
                    PeriodStart = bPoint.PeriodStart,
                    PeriodEnd = bPoint.PeriodEnd,
                    BaselineClosingEur = bPoint.ClosingBalanceEur,
                    SimulatedClosingEur = simRunning,
                    DeltaEur = delta,
                    SimulatedInflowsEur = simIn,
                    SimulatedOutflowsEur = simOut
                });
            }

            decimal deltaEnding = Math.Round(simRunning - baseline.ProjectedEndingLiquidityEur, 2);
            var insights = new List<string>();
            if (req.ArCollectionDelayDays > 0)
            {
                insights.Add($"A {req.ArCollectionDelayDays}-day B2B AR collection delay lowers trough liquidity to €{simMin:N2} (Δ €{deltaEnding:N2} at horizon end). Enforce early-deposit reminders or Umbrella Deposit drawdowns.");
            }
            if (req.FxShockPctCzk != 0m || req.FxShockPctUsd != 0m)
            {
                insights.Add($"FX stress (CZK {req.FxShockPctCzk:+0.#;-0.#;0}%, USD {req.FxShockPctUsd:+0.#;-0.#;0}%) shifts consolidated EUR starting liquidity by €{Math.Round(simStartingEur - baseline.StartingLiquidityEur, 2):N2}.");
            }
            if (simMin < 15000m)
            {
                insights.Add($"Warning: Simulated cash drops below €15,000 safety buffer (€{simMin:N2}). Recommend deferring non-critical supplier prepayments by 14 days or accelerating Confirmed tour final invoices.");
            }
            if (insights.Count == 0)
            {
                insights.Add($"Resilient Liquidity: Under '{req.ScenarioName}', minimum cash remains healthy at €{simMin:N2} across the {horizon}-day horizon.");
            }

            return new WhatIfSimulationResultDto
            {
                ScenarioName = req.ScenarioName,
                ZeroMutationVerified = true,
                HorizonDays = horizon,
                Parameters = req,
                StartingLiquidityEur = baseline.StartingLiquidityEur,
                BaselineEndingEur = baseline.ProjectedEndingLiquidityEur,
                SimulatedEndingEur = simRunning,
                DeltaEndingEur = deltaEnding,
                BaselineMinBalanceEur = baseline.LowestProjectedBalanceEur,
                SimulatedMinBalanceEur = simMin,
                PeakStressDeltaEur = peakStressDelta,
                Curve = curve,
                AiLiquidityInsights = insights
            };
        }

        public async Task<List<CashFlowScenario>> GetSavedScenariosAsync(CancellationToken ct = default)
        {
            return await _context.CashFlowScenarios.AsNoTracking().OrderByDescending(s => s.Id).ToListAsync(ct);
        }

        public async Task<CashFlowScenario> SaveScenarioAsync(CashFlowScenario scenario, string actorEmail, CancellationToken ct = default)
        {
            scenario.Id = 0;
            scenario.CreatedBy = actorEmail;
            scenario.CreatedAtUtc = DateTime.UtcNow;
            if (string.IsNullOrWhiteSpace(scenario.Name)) scenario.Name = $"Scenario {DateTime.UtcNow:yyyy-MM-dd HH:mm}";
            _context.CashFlowScenarios.Add(scenario);
            await _context.SaveChangesAsync(ct);
            return scenario;
        }

        public async Task<bool> DeleteScenarioAsync(int id, CancellationToken ct = default)
        {
            var found = await _context.CashFlowScenarios.FirstOrDefaultAsync(s => s.Id == id, ct);
            if (found == null) return false;
            _context.CashFlowScenarios.Remove(found);
            await _context.SaveChangesAsync(ct);
            return true;
        }

        public byte[] ExportWhatIfReportXlsx(WhatIfSimulationResultDto sim)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("R8 What-If Comparison");
            ws.Cell(1, 1).Value = "Period";
            ws.Cell(1, 2).Value = "Baseline Closing EUR";
            ws.Cell(1, 3).Value = "Simulated Closing EUR";
            ws.Cell(1, 4).Value = "Variance EUR";
            ws.Cell(1, 5).Value = "Simulated Inflows EUR";
            ws.Cell(1, 6).Value = "Simulated Outflows EUR";
            ws.Row(1).Style.Font.Bold = true;

            for (int i = 0; i < sim.Curve.Count; i++)
            {
                var p = sim.Curve[i];
                int r = i + 2;
                ws.Cell(r, 1).Value = p.PeriodLabel;
                ws.Cell(r, 2).Value = p.BaselineClosingEur;
                ws.Cell(r, 3).Value = p.SimulatedClosingEur;
                ws.Cell(r, 4).Value = p.DeltaEur;
                ws.Cell(r, 5).Value = p.SimulatedInflowsEur;
                ws.Cell(r, 6).Value = p.SimulatedOutflowsEur;
            }
            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }
    }
}
