using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Finance
{
    public class UmbrellaDepositPoolItemDto
    {
        public int MilestoneId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Counterparty { get; set; } = string.Empty;
        public decimal ReceivedAmount { get; set; }
        public decimal AllocatedToToursAmount { get; set; }
        public decimal UnallocatedBalance { get; set; }
        public DateTime ReceivedAtUtc { get; set; }
    }

    public class ProjectTourFinanceRowDto
    {
        public int TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public DateTime ArrivalDate { get; set; }
        public string StatusName { get; set; } = string.Empty;
        public int Pax { get; set; }
        public decimal ContractedRevenue { get; set; }
        public decimal DirectCosts { get; set; }
        public decimal GrossProfit { get; set; }
        public decimal MarginPct { get; set; }
        public decimal ArScheduled { get; set; }
        public decimal ArCollected { get; set; }
        public decimal ArCollectedPct { get; set; }
        public decimal ApScheduled { get; set; }
        public decimal ApPaid { get; set; }
        public decimal ApPaidPct { get; set; }
        public decimal NetCashFlowToday { get; set; }
        public DateTime? NextMilestoneDueDate { get; set; }
        public string? NextMilestoneTitle { get; set; }
        public bool AccountingClosed { get; set; }
    }

    public class ProjectCashCurvePointDto
    {
        public string PeriodKey { get; set; } = string.Empty;
        public decimal ExpectedInflow { get; set; }
        public decimal ActualInflow { get; set; }
        public decimal ExpectedOutflow { get; set; }
        public decimal ActualOutflow { get; set; }
        public decimal CumulativeNetCash { get; set; }
    }

    public class ProjectFinanceSummaryDto
    {
        public int ProjectId { get; set; }
        public string ProjectCode { get; set; } = string.Empty;
        public string ClientName { get; set; } = string.Empty;
        // 8 Executive KPIs
        public decimal ApproxBudget { get; set; }
        public decimal ContractedGrossRevenue { get; set; }
        public decimal ContractedDirectCosts { get; set; }
        public decimal ProjectedMarginPct { get; set; }
        public decimal ProjectedGrossProfit { get; set; }
        public decimal TotalArCollected { get; set; }
        public decimal TotalApPaid { get; set; }
        public decimal NetCashPosition { get; set; }
        public decimal UnallocatedMasterDepositPool { get; set; }
        public decimal AllocatedMasterDepositPool { get; set; }
        public decimal PeakWorkingCapitalDeficitEur { get; set; }
        public DateTime? PeakDeficitDate { get; set; }
        // Sub-collections
        public List<UmbrellaDepositPoolItemDto> UmbrellaDeposits { get; set; } = new();
        public List<ProjectTourFinanceRowDto> Tours { get; set; } = new();
        public List<ProjectCashCurvePointDto> CashCurve { get; set; } = new();
        public List<CashflowMilestone> ChildOpenArMilestones { get; set; } = new();
    }

    public class ProjectFinanceAggregationService
    {
        private readonly MyDmcDbContext _context;

        public ProjectFinanceAggregationService(MyDmcDbContext context)
        {
            _context = context;
        }

        public async Task<ProjectFinanceSummaryDto?> BuildProjectFinanceSummaryAsync(int projectId, CancellationToken ct = default)
        {
            var project = await _context.Projects
                .AsNoTracking()
                .Include(p => p.Client)
                .FirstOrDefaultAsync(p => p.Id == projectId, ct);

            if (project == null) return null;

            // Server-side set queries (zero N+1 loops!)
            var statusNames = await _context.TourStatuses
                .AsNoTracking()
                .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

            var tours = await _context.Tours
                .AsNoTracking()
                .Where(t => t.ProjectId == projectId)
                .OrderBy(t => t.ArrivalDate)
                .ToListAsync(ct);

            var activeTours = tours.Where(t => t.TourStatusId != 6).ToList(); // Exclude Cancelled
            var activeTourIds = activeTours.Select(t => t.Id).ToList();

            var ledgers = await _context.TourFinancialLedgers
                .AsNoTracking()
                .Where(l => activeTourIds.Contains(l.TourId))
                .ToDictionaryAsync(l => l.TourId, ct);

            // For active tours lacking a materialized ledger yet, compute cleanly from TourServices set query
            var missingLedgerIds = activeTourIds.Where(id => !ledgers.ContainsKey(id)).ToList();
            Dictionary<int, List<TourService>> fallbackServices = missingLedgerIds.Count > 0
                ? (await _context.TourServices.AsNoTracking().Where(ts => missingLedgerIds.Contains(ts.TourId)).ToListAsync(ct))
                    .GroupBy(ts => ts.TourId).ToDictionary(g => g.Key, g => g.ToList())
                : new();

            var milestones = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => (m.ProjectId == projectId || (m.TourId.HasValue && activeTourIds.Contains(m.TourId.Value))) && m.Status != MilestoneStatus.Cancelled)
                .ToListAsync(ct);

            var allocations = await _context.PaymentAllocations
                .AsNoTracking()
                .Where(a => a.ProjectId == projectId || (a.TourId.HasValue && activeTourIds.Contains(a.TourId.Value)))
                .ToListAsync(ct);

            // Umbrella deposits
            var umbrellaRows = milestones.Where(m => m.SourceType == "UmbrellaDeposit" && m.TourId == null).ToList();
            var umbrellaDtos = umbrellaRows.Select(u =>
            {
                decimal alloc = Math.Round(allocations.Where(a => a.SourceUmbrellaMilestoneId == u.Id).Sum(a => a.AllocatedAmount), 2);
                decimal rec = Math.Round(u.SettledAmount > 0m ? u.SettledAmount : u.Amount, 2);
                return new UmbrellaDepositPoolItemDto
                {
                    MilestoneId = u.Id,
                    Title = u.Title,
                    Counterparty = u.Counterparty ?? project.Client?.Name ?? "Client",
                    ReceivedAmount = rec,
                    AllocatedToToursAmount = alloc,
                    UnallocatedBalance = Math.Max(0m, Math.Round(rec - alloc, 2)),
                    ReceivedAtUtc = u.SettledAtUtc ?? u.DueDate
                };
            }).ToList();

            decimal totalUnallocatedPool = Math.Round(umbrellaDtos.Sum(x => x.UnallocatedBalance), 2);
            decimal totalAllocatedPool = Math.Round(umbrellaDtos.Sum(x => x.AllocatedToToursAmount), 2);

            var tourRows = new List<ProjectTourFinanceRowDto>();
            foreach (var t in activeTours)
            {
                decimal rev = 0m, costs = 0m;
                if (ledgers.TryGetValue(t.Id, out var l))
                {
                    rev = l.TotalGrossRevenue;
                    costs = l.TotalDirectCosts;
                }
                else
                {
                    var svcs = fallbackServices.TryGetValue(t.Id, out var list) ? list : new();
                    rev = TourFinancialLedgerService.ResolveCanonicalPackageRevenue(t, svcs);
                    costs = Math.Round(svcs.Where(ts => !TourBaseFeeSyncHelper.IsEffectiveRevenue(ts)).Sum(ts => ts.TotalAmount), 2);
                }

                var tMiles = milestones.Where(m => m.TourId == t.Id).ToList();
                decimal arSched = Math.Round(tMiles.Where(m => m.Direction == CashflowDirection.Inflow).Sum(m => m.Amount), 2);
                decimal arColl = Math.Round(tMiles.Where(m => m.Direction == CashflowDirection.Inflow).Sum(m => m.IsSettled ? Math.Max(m.SettledAmount, m.Amount) : m.SettledAmount), 2);
                decimal apSched = Math.Round(tMiles.Where(m => m.Direction == CashflowDirection.Outflow).Sum(m => m.Amount), 2);
                decimal apPaid = Math.Round(tMiles.Where(m => m.Direction == CashflowDirection.Outflow).Sum(m => m.IsSettled ? Math.Max(m.SettledAmount, m.Amount) : m.SettledAmount), 2);
                var nextM = tMiles.Where(m => !m.IsSettled).OrderBy(m => m.DueDate).FirstOrDefault();

                decimal gp = Math.Round(rev - costs, 2);
                tourRows.Add(new ProjectTourFinanceRowDto
                {
                    TourId = t.Id,
                    TourCode = t.TourCode,
                    Destination = t.Destination,
                    ArrivalDate = t.ArrivalDate,
                    StatusName = statusNames.TryGetValue(t.TourStatusId, out var sName) ? sName : "Confirmed",
                    Pax = t.Pax,
                    ContractedRevenue = Math.Round(rev, 2),
                    DirectCosts = Math.Round(costs, 2),
                    GrossProfit = gp,
                    MarginPct = rev > 0m ? Math.Round((gp / rev) * 100m, 2) : 0m,
                    ArScheduled = arSched,
                    ArCollected = arColl,
                    ArCollectedPct = (arSched > 0m ? Math.Round((arColl / arSched) * 100m, 1) : (rev > 0m ? Math.Round((arColl / rev) * 100m, 1) : 0m)),
                    ApScheduled = apSched,
                    ApPaid = apPaid,
                    ApPaidPct = (apSched > 0m ? Math.Round((apPaid / apSched) * 100m, 1) : (costs > 0m ? Math.Round((apPaid / costs) * 100m, 1) : 0m)),
                    NetCashFlowToday = Math.Round(arColl - apPaid, 2),
                    NextMilestoneDueDate = nextM?.DueDate,
                    NextMilestoneTitle = nextM?.Title,
                    AccountingClosed = t.AccountingClosed
                });
            }

            decimal totalRev = Math.Round(tourRows.Sum(r => r.ContractedRevenue), 2);
            decimal totalCost = Math.Round(tourRows.Sum(r => r.DirectCosts), 2);
            decimal totalGp = Math.Round(totalRev - totalCost, 2);
            decimal totalArCollected = Math.Round(tourRows.Sum(r => r.ArCollected) + totalUnallocatedPool, 2);
            decimal totalApPaid = Math.Round(tourRows.Sum(r => r.ApPaid), 2);

            // Chronological Cash Curve & Peak Working Capital Deficit
            var nonUmbrella = milestones.Where(m => m.SourceType != "UmbrellaDeposit").OrderBy(m => m.DueDate).ToList();
            decimal runningNet = totalUnallocatedPool;
            decimal peakDeficit = 0m;
            DateTime? peakDate = null;

            foreach (var m in nonUmbrella)
            {
                decimal amt = m.IsSettled ? Math.Max(m.SettledAmount, m.Amount) : m.Amount;
                runningNet += m.Direction == CashflowDirection.Inflow ? amt : -amt;
                if (runningNet < peakDeficit)
                {
                    peakDeficit = Math.Round(runningNet, 2);
                    peakDate = m.DueDate;
                }
            }

            var curve = nonUmbrella
                .GroupBy(m => m.DueDate.ToString("yyyy-MM", CultureInfo.InvariantCulture))
                .OrderBy(g => g.Key)
                .Select(g => new
                {
                    Period = g.Key,
                    ExpIn = Math.Round(g.Where(x => x.Direction == CashflowDirection.Inflow).Sum(x => x.Amount), 2),
                    ActIn = Math.Round(g.Where(x => x.Direction == CashflowDirection.Inflow).Sum(x => x.IsSettled ? Math.Max(x.SettledAmount, x.Amount) : x.SettledAmount), 2),
                    ExpOut = Math.Round(g.Where(x => x.Direction == CashflowDirection.Outflow).Sum(x => x.Amount), 2),
                    ActOut = Math.Round(g.Where(x => x.Direction == CashflowDirection.Outflow).Sum(x => x.IsSettled ? Math.Max(x.SettledAmount, x.Amount) : x.SettledAmount), 2)
                })
                .ToList();

            decimal cum = totalUnallocatedPool;
            var curveDtos = new List<ProjectCashCurvePointDto>();
            foreach (var pt in curve)
            {
                cum = Math.Round(cum + pt.ExpIn - pt.ExpOut, 2);
                curveDtos.Add(new ProjectCashCurvePointDto
                {
                    PeriodKey = pt.Period,
                    ExpectedInflow = pt.ExpIn,
                    ActualInflow = pt.ActIn,
                    ExpectedOutflow = pt.ExpOut,
                    ActualOutflow = pt.ActOut,
                    CumulativeNetCash = cum
                });
            }

            return new ProjectFinanceSummaryDto
            {
                ProjectId = project.Id,
                ProjectCode = project.ProjectCode,
                ClientName = project.Client?.Name ?? "Agency Client",
                ApproxBudget = Math.Round(project.ApproxBudget, 2),
                ContractedGrossRevenue = totalRev,
                ContractedDirectCosts = totalCost,
                ProjectedGrossProfit = totalGp,
                ProjectedMarginPct = totalRev > 0m ? Math.Round((totalGp / totalRev) * 100m, 2) : 0m,
                TotalArCollected = totalArCollected,
                TotalApPaid = totalApPaid,
                NetCashPosition = Math.Round(totalArCollected - totalApPaid, 2),
                UnallocatedMasterDepositPool = totalUnallocatedPool,
                AllocatedMasterDepositPool = totalAllocatedPool,
                PeakWorkingCapitalDeficitEur = peakDeficit,
                PeakDeficitDate = peakDate,
                UmbrellaDeposits = umbrellaDtos,
                Tours = tourRows,
                CashCurve = curveDtos,
                ChildOpenArMilestones = milestones
                    .Where(m => m.Direction == CashflowDirection.Inflow && m.TourId.HasValue && !m.IsSettled)
                    .OrderBy(m => m.DueDate)
                    .ToList()
            };
        }
    }
}
