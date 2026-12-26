using System;
using System.Collections.Generic;
using System.Globalization;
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
    public class CalendarCashEventDto
    {
        public string EventKey { get; set; } = string.Empty;
        public string SourceKind { get; set; } = "Milestone"; // Milestone | Opex | GuideHandover | ProposalPipeline
        public int? MilestoneId { get; set; }
        public int? TourId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Counterparty { get; set; } = string.Empty;
        public DateTime DueDate { get; set; }
        public string Direction { get; set; } = "Inflow"; // Inflow | Outflow
        public decimal NativeAmount { get; set; }
        public string Currency { get; set; } = "EUR";
        public decimal AmountEur { get; set; }
        public decimal WeightPct { get; set; } = 100m;
        public bool CanReschedule { get; set; }
    }

    public class LiquidityCalendarBucketDto
    {
        public string BucketKey { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal OpeningBalanceEur { get; set; }
        public decimal ScheduledInflowsEur { get; set; }
        public decimal ProposalWeightedInflowsEur { get; set; }
        public decimal ScheduledOutflowsEur { get; set; }
        public decimal NetChangeEur { get; set; }
        public decimal ClosingBalanceEur { get; set; }
        public bool IsDeficit { get; set; }
        public List<CalendarCashEventDto> Events { get; set; } = new();
    }

    public class LiquidityCalendarReportDto
    {
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public string Granularity { get; set; } = "weekly";
        public bool IncludeProposals { get; set; } = true;
        public decimal ProposalProbabilityPct { get; set; } = 50m;
        public decimal StartingTreasuryLiquidityEur { get; set; }
        public decimal ProjectedEndingLiquidityEur { get; set; }
        public decimal MinimumProjectedBalanceEur { get; set; }
        public int DeficitBucketsCount { get; set; }
        public List<LiquidityCalendarBucketDto> Buckets { get; set; } = new();
    }

    public class DeficitWarningAlertDto
    {
        public string AlertCode { get; set; } = string.Empty;
        public string Currency { get; set; } = "EUR";
        public string Scope { get; set; } = "ConsolidatedEUR"; // ConsolidatedEUR | NativeCurrency
        public string Severity { get; set; } = "Warning"; // Warning | Critical
        public DateTime FirstDeficitDate { get; set; }
        public decimal MinimumBalance { get; set; }
        public decimal BufferThreshold { get; set; }
        public decimal ShortfallAmount { get; set; }
        public string PrimaryDriver { get; set; } = string.Empty;
        public string RecommendedMitigation { get; set; } = string.Empty;
    }

    public class CurrencyForecastSeriesDto
    {
        public string Currency { get; set; } = "EUR";
        public decimal OpeningBalance { get; set; }
        public decimal ClosingBalance { get; set; }
        public decimal MinimumBalance { get; set; }
        public DateTime? FirstDeficitDate { get; set; }
        public decimal BufferThreshold { get; set; }
    }

    public class RollingForecastPointDto
    {
        public string PeriodLabel { get; set; } = string.Empty;
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public decimal OpeningBalanceEur { get; set; }
        public decimal ConfirmedInflowsEur { get; set; }
        public decimal ProposalWeightedInflowsEur { get; set; }
        public decimal ApAndOpexOutflowsEur { get; set; }
        public decimal ClosingBalanceEur { get; set; }
        public bool BelowZero { get; set; }
    }

    public class RollingForecastReportDto
    {
        public int HorizonDays { get; set; } = 90;
        public bool IncludeProposals { get; set; } = true;
        public decimal ProposalProbabilityPct { get; set; } = 50m;
        public decimal StartingLiquidityEur { get; set; }
        public decimal ProjectedEndingLiquidityEur { get; set; }
        public decimal LowestProjectedBalanceEur { get; set; }
        public decimal TotalScheduledInflowsEur { get; set; }
        public decimal TotalScheduledOutflowsEur { get; set; }
        public List<FxRateSnapshot> FxRates { get; set; } = new();
        public List<CurrencyForecastSeriesDto> ByCurrency { get; set; } = new();
        public List<DeficitWarningAlertDto> DeficitAlerts { get; set; } = new();
        public List<RollingForecastPointDto> Series { get; set; } = new();
    }

    public class CashFlowForecastService
    {
        private readonly MyDmcDbContext _context;

        public CashFlowForecastService(MyDmcDbContext context)
        {
            _context = context;
        }

        private async Task<(List<TreasuryAccountDto> Accounts, List<CalendarCashEventDto> Events)> CollectForwardEventsAsync(
            DateTime fromDate,
            DateTime toDate,
            bool includeProposals,
            decimal proposalProbabilityPct,
            CancellationToken ct)
        {
            var treasurySvc = new TreasuryAccountService(_context);
            var fxSvc = new FxRateService(_context);
            var summary = await treasurySvc.GetSummaryAsync(ct);

            var events = new List<CalendarCashEventDto>();
            var fxRatesCache = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

            async Task<decimal> ToEurRateAsync(string ccy)
            {
                string norm = string.IsNullOrWhiteSpace(ccy) ? "EUR" : ccy.Trim().ToUpperInvariant();
                if (!fxRatesCache.TryGetValue(norm, out decimal r))
                {
                    r = await fxSvc.GetRateToEurAsync(norm, ct);
                    fxRatesCache[norm] = r;
                }
                return r;
            }

            // 1. Open AR/AP Cashflow Milestones (Phase 1), excluding Draft (1) & Cancelled (6) tours + netting unallocated Umbrella Deposits
            var milestones = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => !m.IsSettled && m.Status != MilestoneStatus.Cancelled && m.Amount > m.SettledAmount)
                .OrderBy(m => m.DueDate)
                .ToListAsync(ct);

            var milestoneTourIdsAll = milestones.Where(m => m.TourId.HasValue).Select(m => m.TourId!.Value).Distinct().ToList();
            var tourStatusById = milestoneTourIdsAll.Count > 0
                ? await _context.Tours.AsNoTracking()
                    .Where(t => milestoneTourIdsAll.Contains(t.Id))
                    .ToDictionaryAsync(t => t.Id, t => t.TourStatusId, ct)
                : new Dictionary<int, int>();

            // Compute unallocated held Umbrella Project deposits so child-tour AR inflows do not double-count already-banked cash
            var umbrellaDeposits = await _context.CashflowMilestones
                .AsNoTracking()
                .Where(m => m.SourceType == "UmbrellaDeposit"
                    && m.ProjectId.HasValue
                    && !m.TourId.HasValue
                    && m.Direction == CashflowDirection.Inflow
                    && m.IsSettled
                    && m.Status != MilestoneStatus.Cancelled)
                .ToListAsync(ct);

            var umbrellaPoolByProjCcy = new Dictionary<(int ProjectId, string Currency), decimal>();
            if (umbrellaDeposits.Count > 0)
            {
                var uIds = umbrellaDeposits.Select(u => u.Id).ToList();
                var allocRows = await _context.PaymentAllocations
                    .AsNoTracking()
                    .Where(a => a.SourceUmbrellaMilestoneId.HasValue && uIds.Contains(a.SourceUmbrellaMilestoneId.Value))
                    .Select(a => new { UmbrellaId = a.SourceUmbrellaMilestoneId!.Value, a.AllocatedAmount })
                    .ToListAsync(ct);
                var allocByUmbId = allocRows
                    .GroupBy(a => a.UmbrellaId)
                    .ToDictionary(g => g.Key, g => g.Sum(x => x.AllocatedAmount));

                foreach (var u in umbrellaDeposits)
                {
                    decimal allocated = allocByUmbId.TryGetValue(u.Id, out decimal sumAlloc) ? sumAlloc : 0m;
                    decimal unallocated = Math.Round(Math.Max(0m, u.Amount - allocated), 2);
                    if (unallocated <= 0m) continue;
                    string uCcy = string.IsNullOrWhiteSpace(u.Currency) ? "EUR" : u.Currency.Trim().ToUpperInvariant();
                    var k = (u.ProjectId!.Value, uCcy);
                    umbrellaPoolByProjCcy[k] = umbrellaPoolByProjCcy.TryGetValue(k, out decimal cur) ? Math.Round(cur + unallocated, 2) : unallocated;
                }
            }

            foreach (var m in milestones)
            {
                if (m.TourId.HasValue && tourStatusById.TryGetValue(m.TourId.Value, out int tStatus) && (tStatus == 1 || tStatus == 6))
                {
                    continue; // Strictly exclude Draft & Cancelled tours
                }

                DateTime effectiveDate = m.DueDate.Date < fromDate ? fromDate : m.DueDate.Date;
                if (effectiveDate > toDate) continue;

                string normCcy = string.IsNullOrWhiteSpace(m.Currency) ? "EUR" : m.Currency.Trim().ToUpperInvariant();
                decimal remainingNative = Math.Round(Math.Max(0m, m.Amount - m.SettledAmount), 2);
                if (m.Direction == CashflowDirection.Inflow && m.ProjectId.HasValue && m.TourId.HasValue)
                {
                    var uKey = (m.ProjectId.Value, normCcy);
                    if (umbrellaPoolByProjCcy.TryGetValue(uKey, out decimal availPool) && availPool > 0m)
                    {
                        decimal netOut = Math.Min(remainingNative, availPool);
                        remainingNative = Math.Round(remainingNative - netOut, 2);
                        umbrellaPoolByProjCcy[uKey] = Math.Round(availPool - netOut, 2);
                    }
                }
                if (remainingNative <= 0m) continue;

                decimal rateToEur = m.ExchangeRateToEur > 0m && !normCcy.Equals("CZK", StringComparison.OrdinalIgnoreCase)
                    ? m.ExchangeRateToEur
                    : await ToEurRateAsync(normCcy);
                decimal amtEur = Math.Round(remainingNative * rateToEur, 2);

                events.Add(new CalendarCashEventDto
                {
                    EventKey = $"MS-{m.Id}",
                    SourceKind = "Milestone",
                    MilestoneId = m.Id,
                    TourId = m.TourId,
                    Title = m.Title,
                    Counterparty = m.Counterparty ?? "Counterparty",
                    DueDate = effectiveDate,
                    Direction = m.Direction == CashflowDirection.Inflow ? "Inflow" : "Outflow",
                    NativeAmount = remainingNative,
                    Currency = normCcy,
                    AmountEur = amtEur,
                    WeightPct = m.ProbabilityWeightPct > 0m ? m.ProbabilityWeightPct : 100m,
                    CanReschedule = true
                });
            }

            // 2. Unpaid Corporate OPEX items (Phase 2)
            var opexSvc = new OpexManagementService(_context);
            await opexSvc.EnsureSeedOpexAsync(ct);
            var unpaidOpex = await _context.OpexExpenseItems
                .AsNoTracking()
                .Include(o => o.Category)
                .Where(o => !o.IsPaid)
                .ToListAsync(ct);

            foreach (var op in unpaidOpex)
            {
                DateTime effectiveDate = op.DueDate.Date < fromDate ? fromDate : op.DueDate.Date;
                if (effectiveDate > toDate) continue;

                decimal rate = await ToEurRateAsync(op.Currency);
                decimal amtEur = Math.Round(op.Amount * rate, 2);

                events.Add(new CalendarCashEventDto
                {
                    EventKey = $"OPEX-{op.Id}",
                    SourceKind = "Opex",
                    Title = op.IsPayrollConfidential ? "Monthly Payroll Aggregate" : op.Title,
                    Counterparty = op.IsPayrollConfidential ? "Confidential Payroll" : op.PayeeName,
                    DueDate = effectiveDate,
                    Direction = "Outflow",
                    NativeAmount = op.Amount,
                    Currency = op.Currency,
                    AmountEur = amtEur,
                    WeightPct = 100m,
                    CanReschedule = false
                });
            }

            // 3. Guide Cash In Custody (Phase 2 -> expected safe deposit on today/fromDate)
            var guideQueue = await treasurySvc.GetGuideCashQueueAsync(ct);
            foreach (var g in guideQueue.Where(x => x.Status == "InCustody" && x.ExpectedNetHandoverEur > 0m))
            {
                events.Add(new CalendarCashEventDto
                {
                    EventKey = $"GUIDE-{g.TourId}",
                    SourceKind = "GuideHandover",
                    TourId = g.TourId,
                    Title = $"Guide Cash Handover ({g.TourCode})",
                    Counterparty = g.GuideName,
                    DueDate = fromDate,
                    Direction = "Inflow",
                    NativeAmount = g.ExpectedNetHandoverEur,
                    Currency = "EUR",
                    AmountEur = g.ExpectedNetHandoverEur,
                    WeightPct = 100m,
                    CanReschedule = false
                });
            }

            // 4. Proposal Tour Weighted Pipeline (TourStatusId == 2 Proposal, without existing AR milestones)
            if (includeProposals && proposalProbabilityPct > 0m)
            {
                var milestoneTourIds = milestones.Where(m => m.TourId.HasValue).Select(m => m.TourId!.Value).ToHashSet();
                var proposalTours = await _context.Tours
                    .AsNoTracking()
                    .Include(t => t.TourServices)
                    .Where(t => t.TourStatusId == 2 && t.ArrivalDate >= fromDate && t.ArrivalDate <= toDate)
                    .ToListAsync(ct);

                decimal weight = Math.Clamp(proposalProbabilityPct, 0m, 100m) / 100m;
                foreach (var pt in proposalTours)
                {
                    if (milestoneTourIds.Contains(pt.Id)) continue;
                    decimal baseRev = TourFinancialLedgerService.ResolveCanonicalPackageRevenue(pt, pt.TourServices?.ToList() ?? new List<TourService>());
                    if (baseRev <= 0m)
                    {
                        baseRev = pt.TotalFee > 0m
                            ? pt.TotalFee
                            : (pt.BaseFee > 0m ? pt.BaseFee : Math.Round((pt.Adults * pt.AdultRate) + (pt.Children * pt.ChildRate), 2));
                    }
                    if (baseRev <= 0m) continue;

                    decimal weightedEur = Math.Round(baseRev * weight, 2);
                    events.Add(new CalendarCashEventDto
                    {
                        EventKey = $"PROP-{pt.Id}",
                        SourceKind = "ProposalPipeline",
                        TourId = pt.Id,
                        Title = $"Proposal Weighted AR ({pt.TourCode})",
                        Counterparty = pt.Destination,
                        DueDate = pt.ArrivalDate.Date,
                        Direction = "Inflow",
                        NativeAmount = weightedEur,
                        Currency = "EUR",
                        AmountEur = weightedEur,
                        WeightPct = proposalProbabilityPct,
                        CanReschedule = false
                    });
                }
            }

            return (summary.Accounts, events.OrderBy(e => e.DueDate).ToList());
        }

        public async Task<LiquidityCalendarReportDto> BuildLiquidityCalendarAsync(
            DateTime? from = null,
            DateTime? to = null,
            string granularity = "weekly",
            bool includeProposals = true,
            decimal proposalProbabilityPct = 50m,
            CancellationToken ct = default)
        {
            DateTime start = (from ?? DateTime.UtcNow.Date).Date;
            DateTime end = (to ?? start.AddDays(90)).Date;
            if (end < start) (start, end) = (end, start);

            string gran = (granularity ?? "weekly").Trim().ToLowerInvariant();
            if (gran != "daily" && gran != "weekly" && gran != "monthly") gran = "weekly";

            var (accounts, events) = await CollectForwardEventsAsync(start, end, includeProposals, proposalProbabilityPct, ct);
            var fxSvc = new FxRateService(_context);
            decimal startingEur = 0m;
            foreach (var acc in accounts)
            {
                decimal rate = await fxSvc.GetRateToEurAsync(acc.Currency, ct);
                startingEur += Math.Round(acc.CurrentBalance * rate, 2);
            }
            startingEur = Math.Round(startingEur, 2);

            var buckets = new List<LiquidityCalendarBucketDto>();
            DateTime cursor = start;
            decimal running = startingEur;
            decimal minBal = startingEur;
            int deficitBuckets = 0;

            while (cursor <= end)
            {
                DateTime bEnd;
                string bKey;
                string bLabel;

                if (gran == "daily")
                {
                    bEnd = cursor;
                    bKey = cursor.ToString("yyyy-MM-dd");
                    bLabel = cursor.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
                }
                else if (gran == "monthly")
                {
                    var monthLast = new DateTime(cursor.Year, cursor.Month, DateTime.DaysInMonth(cursor.Year, cursor.Month));
                    bEnd = monthLast > end ? end : monthLast;
                    bKey = cursor.ToString("yyyy-MM");
                    bLabel = cursor.ToString("MMM yyyy", CultureInfo.InvariantCulture);
                }
                else
                {
                    bEnd = cursor.AddDays(6) > end ? end : cursor.AddDays(6);
                    bKey = $"{cursor:yyyy-MM-dd}";
                    bLabel = $"{cursor:dd MMM} - {bEnd:dd MMM}";
                }

                var bucketEvents = events.Where(e => e.DueDate >= cursor && e.DueDate <= bEnd).ToList();
                decimal schedIn = Math.Round(bucketEvents.Where(e => e.Direction == "Inflow" && e.SourceKind != "ProposalPipeline").Sum(e => e.AmountEur), 2);
                decimal propIn = Math.Round(bucketEvents.Where(e => e.SourceKind == "ProposalPipeline").Sum(e => e.AmountEur), 2);
                decimal schedOut = Math.Round(bucketEvents.Where(e => e.Direction == "Outflow").Sum(e => e.AmountEur), 2);
                decimal net = Math.Round(schedIn + propIn - schedOut, 2);
                decimal closing = Math.Round(running + net, 2);

                if (closing < minBal) minBal = closing;
                if (closing < 0m) deficitBuckets++;

                buckets.Add(new LiquidityCalendarBucketDto
                {
                    BucketKey = bKey,
                    Label = bLabel,
                    StartDate = cursor,
                    EndDate = bEnd,
                    OpeningBalanceEur = running,
                    ScheduledInflowsEur = schedIn,
                    ProposalWeightedInflowsEur = propIn,
                    ScheduledOutflowsEur = schedOut,
                    NetChangeEur = net,
                    ClosingBalanceEur = closing,
                    IsDeficit = closing < 0m,
                    Events = bucketEvents
                });

                running = closing;
                cursor = bEnd.AddDays(1);
            }

            return new LiquidityCalendarReportDto
            {
                FromDate = start,
                ToDate = end,
                Granularity = gran,
                IncludeProposals = includeProposals,
                ProposalProbabilityPct = proposalProbabilityPct,
                StartingTreasuryLiquidityEur = startingEur,
                ProjectedEndingLiquidityEur = running,
                MinimumProjectedBalanceEur = minBal,
                DeficitBucketsCount = deficitBuckets,
                Buckets = buckets
            };
        }

        public async Task<CashflowMilestone> RescheduleMilestoneAsync(
            int milestoneId,
            DateTime newDueDate,
            string actorEmail,
            string actorRole,
            CancellationToken ct = default)
        {
            var ms = await _context.CashflowMilestones.FirstOrDefaultAsync(m => m.Id == milestoneId, ct);
            if (ms == null)
            {
                throw new TreasuryDomainException(404, "MILESTONE_NOT_FOUND", $"CashflowMilestone #{milestoneId} not found.");
            }
            if (ms.TourId.HasValue)
            {
                bool closed = await _context.Tours.AsNoTracking().Where(t => t.Id == ms.TourId.Value).Select(t => t.AccountingClosed).FirstOrDefaultAsync(ct);
                if (closed)
                {
                    throw new TreasuryDomainException(409, "TOUR_ACCOUNTING_CLOSED", "Cannot reschedule milestone on an AccountingClosed tour.");
                }
            }

            var oldDue = ms.DueDate;
            ms.DueDate = newDueDate.Date;
            await _context.SaveChangesAsync(ct);

            _context.AuditLogs.Add(new AuditLog
            {
                UserEmail = actorEmail,
                UserName = actorEmail,
                UserRole = actorRole,
                Action = "UPDATE",
                EntityName = "CashflowMilestone",
                EntityId = ms.Id.ToString(),
                Summary = $"Rescheduled milestone '{ms.Title}' DueDate from {oldDue:yyyy-MM-dd} to {ms.DueDate:yyyy-MM-dd}",
                Timestamp = DateTime.UtcNow
            });
            await _context.SaveChangesAsync(ct);
            return ms;
        }

        public async Task<RollingForecastReportDto> BuildRollingForecastAsync(
            int horizonDays = 90,
            bool includeProposals = true,
            decimal proposalProbabilityPct = 50m,
            CancellationToken ct = default)
        {
            int horizon = Math.Clamp(horizonDays, 30, 365);
            DateTime start = DateTime.UtcNow.Date;
            DateTime end = start.AddDays(horizon);

            string gran = horizon <= 35 ? "daily" : (horizon <= 120 ? "weekly" : "monthly");
            var cal = await BuildLiquidityCalendarAsync(start, end, gran, includeProposals, proposalProbabilityPct, ct);

            var fxSvc = new FxRateService(_context);
            var fxRates = await fxSvc.GetLatestRatesAsync(ct);
            var (accounts, events) = await CollectForwardEventsAsync(start, end, includeProposals, proposalProbabilityPct, ct);

            // Per-Currency Deficit Early-Warning Radar (EUR, CZK, USD, TRY)
            var trackedCurrencies = accounts.Select(a => a.Currency)
                .Concat(events.Select(e => e.Currency))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c)
                .ToList();

            var currencySeries = new List<CurrencyForecastSeriesDto>();
            var alerts = new List<DeficitWarningAlertDto>();

            decimal totalEurBuffer = accounts.Sum(a => Math.Round(a.MinimumBufferThreshold * TreasuryAccountService.GetDefaultRateToEur(a.Currency), 2));

            foreach (var ccy in trackedCurrencies)
            {
                var ccyAccounts = accounts.Where(a => a.Currency.Equals(ccy, StringComparison.OrdinalIgnoreCase)).ToList();
                decimal openBal = Math.Round(ccyAccounts.Sum(a => a.CurrentBalance), 2);
                decimal buffer = Math.Round(ccyAccounts.Sum(a => a.MinimumBufferThreshold), 2);
                decimal runningNative = openBal;
                decimal minNative = openBal;
                DateTime? firstDeficit = null;
                CalendarCashEventDto? worstDriver = null;

                foreach (var dayGroup in events
                    .Where(e => e.Currency.Equals(ccy, StringComparison.OrdinalIgnoreCase))
                    .GroupBy(e => e.DueDate)
                    .OrderBy(g => g.Key))
                {
                    foreach (var ev in dayGroup)
                    {
                        runningNative += (ev.Direction == "Inflow" ? ev.NativeAmount : -ev.NativeAmount);
                        if (runningNative < minNative)
                        {
                            minNative = Math.Round(runningNative, 2);
                            worstDriver = ev;
                        }
                        if ((runningNative < 0m || (buffer > 0m && runningNative < buffer)) && firstDeficit == null)
                        {
                            firstDeficit = dayGroup.Key;
                            worstDriver ??= ev;
                        }
                    }
                }

                currencySeries.Add(new CurrencyForecastSeriesDto
                {
                    Currency = ccy,
                    OpeningBalance = openBal,
                    ClosingBalance = Math.Round(runningNative, 2),
                    MinimumBalance = minNative,
                    FirstDeficitDate = firstDeficit,
                    BufferThreshold = buffer
                });

                if (firstDeficit.HasValue)
                {
                    bool isCritical = minNative < 0m;
                    decimal targetLevel = isCritical ? 0m : buffer;
                    decimal shortfall = Math.Round(Math.Max(0m, targetLevel - minNative), 2);
                    alerts.Add(new DeficitWarningAlertDto
                    {
                        AlertCode = $"DEF-{ccy}-{firstDeficit.Value:yyyyMMdd}",
                        Currency = ccy,
                        Scope = "NativeCurrency",
                        Severity = isCritical ? "Critical" : "Warning",
                        FirstDeficitDate = firstDeficit.Value,
                        MinimumBalance = minNative,
                        BufferThreshold = buffer,
                        ShortfallAmount = shortfall,
                        PrimaryDriver = worstDriver != null ? $"{worstDriver.Title} ({worstDriver.Counterparty})" : "Outflow exceeds currency reserve",
                        RecommendedMitigation = ccy != "EUR"
                            ? $"Execute FX transfer to fund {shortfall:N2} {ccy} before {firstDeficit.Value:yyyy-MM-dd}"
                            : $"Accelerate Client AR collection by €{shortfall:N2} or defer AP outflow"
                    });
                }
            }

            // Consolidated EUR threshold alert if needed
            if (cal.MinimumProjectedBalanceEur < 0m || cal.MinimumProjectedBalanceEur < totalEurBuffer)
            {
                var firstEurDef = cal.Buckets.FirstOrDefault(b => b.ClosingBalanceEur < (cal.MinimumProjectedBalanceEur < 0m ? 0m : totalEurBuffer));
                if (firstEurDef != null)
                {
                    bool critical = cal.MinimumProjectedBalanceEur < 0m;
                    decimal shortfall = Math.Round(Math.Max(0m, (critical ? 0m : totalEurBuffer) - cal.MinimumProjectedBalanceEur), 2);
                    alerts.Add(new DeficitWarningAlertDto
                    {
                        AlertCode = $"DEF-CONSOL-{firstEurDef.StartDate:yyyyMMdd}",
                        Currency = "EUR",
                        Scope = "ConsolidatedEUR",
                        Severity = critical ? "Critical" : "Warning",
                        FirstDeficitDate = firstEurDef.StartDate,
                        MinimumBalance = cal.MinimumProjectedBalanceEur,
                        BufferThreshold = totalEurBuffer,
                        ShortfallAmount = shortfall,
                        PrimaryDriver = "Consolidated group liquidity trough",
                        RecommendedMitigation = $"Pull forward €{shortfall:N2} in Customer AR milestones or apply Umbrella Deposit drawdown"
                    });
                }
            }

            return new RollingForecastReportDto
            {
                HorizonDays = horizon,
                IncludeProposals = includeProposals,
                ProposalProbabilityPct = proposalProbabilityPct,
                StartingLiquidityEur = cal.StartingTreasuryLiquidityEur,
                ProjectedEndingLiquidityEur = cal.ProjectedEndingLiquidityEur,
                LowestProjectedBalanceEur = cal.MinimumProjectedBalanceEur,
                TotalScheduledInflowsEur = Math.Round(cal.Buckets.Sum(b => b.ScheduledInflowsEur + b.ProposalWeightedInflowsEur), 2),
                TotalScheduledOutflowsEur = Math.Round(cal.Buckets.Sum(b => b.ScheduledOutflowsEur), 2),
                FxRates = fxRates,
                ByCurrency = currencySeries,
                DeficitAlerts = alerts.OrderByDescending(a => a.Severity == "Critical").ThenBy(a => a.FirstDeficitDate).ToList(),
                Series = cal.Buckets.Select(b => new RollingForecastPointDto
                {
                    PeriodLabel = b.Label,
                    PeriodStart = b.StartDate,
                    PeriodEnd = b.EndDate,
                    OpeningBalanceEur = b.OpeningBalanceEur,
                    ConfirmedInflowsEur = b.ScheduledInflowsEur,
                    ProposalWeightedInflowsEur = b.ProposalWeightedInflowsEur,
                    ApAndOpexOutflowsEur = b.ScheduledOutflowsEur,
                    ClosingBalanceEur = b.ClosingBalanceEur,
                    BelowZero = b.IsDeficit
                }).ToList()
            };
        }

        public byte[] ExportLiquidityCalendarXlsx(LiquidityCalendarReportDto report)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("R6 Liquidity Calendar");
            ws.Cell(1, 1).Value = "Period";
            ws.Cell(1, 2).Value = "Start";
            ws.Cell(1, 3).Value = "End";
            ws.Cell(1, 4).Value = "Opening EUR";
            ws.Cell(1, 5).Value = "Confirmed Inflows EUR";
            ws.Cell(1, 6).Value = "Proposal Weighted EUR";
            ws.Cell(1, 7).Value = "Outflows EUR";
            ws.Cell(1, 8).Value = "Closing EUR";
            ws.Row(1).Style.Font.Bold = true;

            for (int i = 0; i < report.Buckets.Count; i++)
            {
                var b = report.Buckets[i];
                int r = i + 2;
                ws.Cell(r, 1).Value = b.Label;
                ws.Cell(r, 2).Value = b.StartDate.ToString("yyyy-MM-dd");
                ws.Cell(r, 3).Value = b.EndDate.ToString("yyyy-MM-dd");
                ws.Cell(r, 4).Value = b.OpeningBalanceEur;
                ws.Cell(r, 5).Value = b.ScheduledInflowsEur;
                ws.Cell(r, 6).Value = b.ProposalWeightedInflowsEur;
                ws.Cell(r, 7).Value = b.ScheduledOutflowsEur;
                ws.Cell(r, 8).Value = b.ClosingBalanceEur;
            }
            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        public byte[] ExportRollingForecastXlsx(RollingForecastReportDto report)
        {
            using var wb = new XLWorkbook();
            var ws1 = wb.Worksheets.Add("R7 Rolling Forecast");
            ws1.Cell(1, 1).Value = "Period";
            ws1.Cell(1, 2).Value = "Opening EUR";
            ws1.Cell(1, 3).Value = "Confirmed AR/Cash EUR";
            ws1.Cell(1, 4).Value = "Proposal Pipeline EUR";
            ws1.Cell(1, 5).Value = "AP & OPEX Outflows EUR";
            ws1.Cell(1, 6).Value = "Projected Closing EUR";
            ws1.Row(1).Style.Font.Bold = true;

            for (int i = 0; i < report.Series.Count; i++)
            {
                var p = report.Series[i];
                int r = i + 2;
                ws1.Cell(r, 1).Value = p.PeriodLabel;
                ws1.Cell(r, 2).Value = p.OpeningBalanceEur;
                ws1.Cell(r, 3).Value = p.ConfirmedInflowsEur;
                ws1.Cell(r, 4).Value = p.ProposalWeightedInflowsEur;
                ws1.Cell(r, 5).Value = p.ApAndOpexOutflowsEur;
                ws1.Cell(r, 6).Value = p.ClosingBalanceEur;
            }
            ws1.Columns().AdjustToContents();

            var ws2 = wb.Worksheets.Add("Deficit Radar Alerts");
            ws2.Cell(1, 1).Value = "Code";
            ws2.Cell(1, 2).Value = "Currency";
            ws2.Cell(1, 3).Value = "Severity";
            ws2.Cell(1, 4).Value = "First Deficit Date";
            ws2.Cell(1, 5).Value = "Shortfall";
            ws2.Cell(1, 6).Value = "Recommended Mitigation";
            ws2.Row(1).Style.Font.Bold = true;

            for (int i = 0; i < report.DeficitAlerts.Count; i++)
            {
                var a = report.DeficitAlerts[i];
                int r = i + 2;
                ws2.Cell(r, 1).Value = a.AlertCode;
                ws2.Cell(r, 2).Value = a.Currency;
                ws2.Cell(r, 3).Value = a.Severity;
                ws2.Cell(r, 4).Value = a.FirstDeficitDate.ToString("yyyy-MM-dd");
                ws2.Cell(r, 5).Value = a.ShortfallAmount;
                ws2.Cell(r, 6).Value = a.RecommendedMitigation;
            }
            ws2.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }
    }
}
