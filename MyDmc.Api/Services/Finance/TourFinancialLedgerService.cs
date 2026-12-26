using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.DomainEvents;

namespace MyDmc.Api.Services.Finance
{
    public class InvoiceLineVarianceDetailDto
    {
        public int InvoiceLineId { get; set; }
        public int? TourServiceId { get; set; }
        public string Description { get; set; } = string.Empty;
        public decimal ExpectedAmount { get; set; }
        public decimal BilledAmount { get; set; }
        public decimal VarianceAmount { get; set; }
        public decimal VariancePct { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class InvoiceReconciliationResultDto
    {
        public int InvoiceId { get; set; }
        public int TourId { get; set; }
        public string InvoiceNo { get; set; } = string.Empty;
        public InvoiceType InvoiceType { get; set; }
        public ReconciliationStatus ReconciliationStatus { get; set; }
        public decimal ExpectedAmount { get; set; }
        public decimal BilledAmount { get; set; }
        public decimal VarianceAmount { get; set; }
        public decimal VariancePct { get; set; }
        public decimal GraceThresholdPct { get; set; } = 1.0m;
        public string VarianceNotes { get; set; } = string.Empty;
        public bool BackfilledFromLinesJson { get; set; }
        public List<InvoiceLineVarianceDetailDto> LineDetails { get; set; } = new();
    }

    public class InvoiceBackfillResultDto
    {
        public int InvoicesScanned { get; set; }
        public int InvoicesBackfilled { get; set; }
        public int LinesCreated { get; set; }
    }

    public class PohodaPpdCashItemDto
    {
        public int SaleId { get; set; }
        public int PassengerId { get; set; }
        public string Description { get; set; } = string.Empty;
        public string PaymentMethod { get; set; } = "Cash EUR";
        public decimal AmountEur { get; set; }
    }

    public class PohodaPpdPreviewDto
    {
        public int TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public string VoucherType { get; set; } = "PPD (CashReceiptVoucher)";
        public string Currency { get; set; } = "EUR";
        public string SyncTransportMode { get; set; } = "Windows1250XmlExport";
        public decimal CashGrossAmount { get; set; }
        public decimal ExcludedCreditCardAmount { get; set; }
        public decimal ExcludedAgencyOfficeAmount { get; set; }
        public decimal GuideCommissionRatePct { get; set; }
        public decimal GuideCommissionPayable { get; set; }
        public decimal NetCashHandoverAmount { get; set; }
        public int CashTicketCount { get; set; }
        public int ExcludedNonCashTicketCount { get; set; }
        public List<PohodaPpdCashItemDto> CashItems { get; set; } = new();
        public string PohodaXmlPreview { get; set; } = string.Empty;
    }

    public interface ITourFinancialLedgerService
    {
        Task<TourFinancialLedger?> GetLedgerAsync(int tourId, bool autoRecalculateIfMissing = true, CancellationToken ct = default);
        Task<TourFinancialLedger?> RecalculateLedgerAsync(int tourId, string triggerReason, string? correlationId = null, bool writeOutbox = true, CancellationToken ct = default);
        Task<InvoiceReconciliationResultDto?> ReconcileInvoiceAsync(int invoiceId, string? correlationId = null, CancellationToken ct = default);
        Task<InvoiceBackfillResultDto> BackfillLegacyInvoiceLinesAsync(int? tourId = null, CancellationToken ct = default);
        Task<PohodaPpdPreviewDto?> BuildPohodaPpdPreviewAsync(int tourId, CancellationToken ct = default);
    }

    public class TourFinancialLedgerService : ITourFinancialLedgerService
    {
        private const decimal GraceTolerancePct = 1.0m;

        private readonly MyDmcDbContext _context;
        private readonly IMediator? _mediator;
        private readonly IDistributedCache? _distributedCache;
        private readonly IFeatureFlagService? _featureFlags;

        public TourFinancialLedgerService(
            MyDmcDbContext context,
            IMediator? mediator = null,
            IDistributedCache? distributedCache = null,
            IFeatureFlagService? featureFlags = null)
        {
            _context = context;
            _mediator = mediator;
            _distributedCache = distributedCache;
            _featureFlags = featureFlags;
        }

        public async Task<TourFinancialLedger?> GetLedgerAsync(
            int tourId,
            bool autoRecalculateIfMissing = true,
            CancellationToken ct = default)
        {
            var existing = await _context.TourFinancialLedgers
                .FirstOrDefaultAsync(l => l.TourId == tourId, ct);

            if (existing != null || !autoRecalculateIfMissing)
            {
                return existing;
            }

            return await RecalculateLedgerAsync(tourId, "InitialMaterialization", correlationId: null, writeOutbox: false, ct);
        }

        public async Task<TourFinancialLedger?> RecalculateLedgerAsync(
            int tourId,
            string triggerReason,
            string? correlationId = null,
            bool writeOutbox = true,
            CancellationToken ct = default)
        {
            var tour = await _context.Tours
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == tourId, ct);

            if (tour == null)
            {
                return null;
            }

            var services = await _context.TourServices
                .AsNoTracking()
                .Where(ts => ts.TourId == tourId)
                .ToListAsync(ct);

            var categoriesById = await _context.ServiceCategories
                .AsNoTracking()
                .ToDictionaryAsync(c => c.Id, ct);
            foreach (var ts in services)
            {
                if (categoriesById.TryGetValue(ts.ServiceCategoryId, out var cat))
                {
                    ts.ServiceCategory = cat;
                }
            }

            var invoices = await _context.Invoices
                .AsNoTracking()
                .Where(i => i.TourId == tourId)
                .ToListAsync(ct);

            var excursionSales = await _context.TourExcursionSales
                .AsNoTracking()
                .Where(s => s.TourId == tourId)
                .ToListAsync(ct);

            // 1. Contracted Package Revenue (strictly honors Fix #72 canonical Category-8 Base Tour Fee; ignores City Tax / Cat-1012)
            decimal contractedPackageRevenue = ResolveCanonicalPackageRevenue(tour, services);

            // 2. Optional Excursion Revenue with strict Payment-Mode Segregation (GAP-05)
            decimal cashExcRev = 0m;
            decimal cardExcRev = 0m;
            decimal agencyExcRev = 0m;

            if (excursionSales.Count > 0)
            {
                foreach (var sale in excursionSales)
                {
                    var mode = ClassifyPaymentMethod(sale.PaymentMethod);
                    if (mode == PaymentModeBucket.Cash)
                    {
                        cashExcRev += sale.UnitPrice;
                    }
                    else if (mode == PaymentModeBucket.CreditCard)
                    {
                        cardExcRev += sale.UnitPrice;
                    }
                    else
                    {
                        agencyExcRev += sale.UnitPrice;
                    }
                }
            }
            else
            {
                // Mode 1 fallback when only manual Category-6 excursion revenue services exist without passenger sales matrix
                var manualExcRevenue = services
                    .Where(ts => (ts.ServiceCategoryId == 6 || ts.ExcursionId.HasValue || ts.ExcursionPackageId.HasValue)
                              && TourBaseFeeSyncHelper.IsEffectiveRevenue(ts))
                    .Sum(ts => ts.TotalAmount);

                cashExcRev = manualExcRevenue;
            }

            cashExcRev = Math.Round(cashExcRev, 2);
            cardExcRev = Math.Round(cardExcRev, 2);
            agencyExcRev = Math.Round(agencyExcRev, 2);
            decimal optionalExcursionRevenue = Math.Round(cashExcRev + cardExcRev + agencyExcRev, 2);

            // 3. Guide Commission & Physical Cash Handover (POHODA PPD Cash-only rule)
            decimal commissionRatePct = tour.GuideCommission > 0m ? tour.GuideCommission : 10.00m;
            decimal guideCommissionsPayable = Math.Round(optionalExcursionRevenue * (commissionRatePct / 100m), 2);
            decimal netCashHandover = Math.Round(Math.Max(0m, cashExcRev - guideCommissionsPayable), 2);

            // 4. Direct Contracted Supplier Costs (disjoint single-bucket assignment across all expense TourServices)
            decimal hotelCost = 0m;
            decimal transportCost = 0m;
            decimal guideCost = 0m;
            decimal entranceCost = 0m;

            foreach (var ts in services)
            {
                if (TourBaseFeeSyncHelper.IsEffectiveRevenue(ts))
                {
                    continue;
                }

                if (ts.ServiceCategoryId == 1 || ts.HotelId.HasValue)
                {
                    hotelCost += ts.TotalAmount;
                }
                else if (ts.ServiceCategoryId == 4 || ts.GuideId.HasValue)
                {
                    guideCost += ts.TotalAmount;
                }
                else if (ts.ServiceCategoryId == 2
                      || ts.ServiceCategoryId == 3
                      || ts.ServiceCategoryId == 5
                      || ts.ServiceCategoryId == 9
                      || ts.TransportCompanyId.HasValue
                      || ts.DriverId.HasValue)
                {
                    transportCost += ts.TotalAmount;
                }
                else
                {
                    // Excursions AP supplier costs (Cat 6 expense), entrance tickets, tips, vendor costs
                    entranceCost += ts.TotalAmount;
                }
            }

            hotelCost = Math.Round(hotelCost, 2);
            transportCost = Math.Round(transportCost, 2);
            guideCost = Math.Round(guideCost, 2);
            entranceCost = Math.Round(entranceCost, 2);

            // 5. Statutory AR & AP Invoice Totals
            decimal totalInvoicedClient = Math.Round(
                invoices.Where(i => i.Type == InvoiceType.ClientSalesAR).Sum(i => i.TotalAmount), 2);
            decimal totalBilledSupplier = Math.Round(
                invoices.Where(i => i.Type == InvoiceType.SupplierExpenseAP).Sum(i => i.TotalAmount), 2);

            // 6. Upsert TourFinancialLedger Aggregate Root
            var ledger = await _context.TourFinancialLedgers
                .FirstOrDefaultAsync(l => l.TourId == tourId, ct);

            if (ledger == null)
            {
                ledger = new TourFinancialLedger { TourId = tourId };
                _context.TourFinancialLedgers.Add(ledger);
            }

            ledger.ContractedPackageRevenue = contractedPackageRevenue;
            ledger.OptionalExcursionRevenue = optionalExcursionRevenue;
            ledger.CashExcursionRevenue = cashExcRev;
            ledger.CreditCardExcursionRevenue = cardExcRev;
            ledger.AgencyOfficeExcursionRevenue = agencyExcRev;
            ledger.NetCashHandover = netCashHandover;
            ledger.ContractedHotelCost = hotelCost;
            ledger.ContractedTransportCost = transportCost;
            ledger.ContractedGuideCost = guideCost;
            ledger.ContractedEntranceCost = entranceCost;
            ledger.GuideCommissionsPayable = guideCommissionsPayable;
            ledger.TotalInvoicedClientAmount = totalInvoicedClient;
            ledger.TotalBilledSupplierAmount = totalBilledSupplier;
            ledger.IsAccountingSealed = tour.AccountingClosed;
            ledger.LastCalculatedUtc = DateTime.UtcNow;
            ledger.LastTriggerReason = string.IsNullOrWhiteSpace(triggerReason) ? "ManualRecalculation" : triggerReason;

            if (writeOutbox)
            {
                var now = DateTime.UtcNow;
                _context.DomainEventOutboxMessages.Add(new DomainEventOutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    EventType = "TourFinancialLedgerRecalculated",
                    AggregateTourId = tourId,
                    CorrelationId = correlationId,
                    PayloadJson = JsonSerializer.Serialize(new
                    {
                        tourId,
                        triggerReason = ledger.LastTriggerReason,
                        totalGrossRevenue = ledger.TotalGrossRevenue,
                        totalDirectCosts = ledger.TotalDirectCosts,
                        grossProfit = ledger.GrossProfit,
                        netCashHandover = ledger.NetCashHandover
                    }),
                    OccurredOnUtc = now,
                    ProcessedOnUtc = now,
                    Status = "Processed"
                });
            }

            await _context.SaveChangesAsync(ct);

            if (_distributedCache != null)
            {
                try
                {
                    await _distributedCache.RemoveAsync($"uno:ledger:tour:{tourId}", ct);
                }
                catch
                {
                    // Cache invalidation is best-effort
                }
            }

            return ledger;
        }

        public async Task<InvoiceReconciliationResultDto?> ReconcileInvoiceAsync(
            int invoiceId,
            string? correlationId = null,
            CancellationToken ct = default)
        {
            var invoice = await _context.Invoices
                .Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == invoiceId, ct);

            if (invoice == null)
            {
                return null;
            }

            bool backfilled = false;
            if (invoice.Lines.Count == 0 && !string.IsNullOrWhiteSpace(invoice.LinesJson))
            {
                var parsedLines = ParseLinesFromJson(invoice.Id, invoice.LinesJson);
                if (parsedLines.Count > 0)
                {
                    foreach (var line in parsedLines)
                    {
                        invoice.Lines.Add(line);
                    }
                    await _context.SaveChangesAsync(ct);
                    backfilled = true;
                }
            }

            var tourServices = await _context.TourServices
                .AsNoTracking()
                .Where(ts => ts.TourId == invoice.TourId)
                .ToListAsync(ct);

            var categoriesById = await _context.ServiceCategories
                .AsNoTracking()
                .ToDictionaryAsync(c => c.Id, ct);
            foreach (var ts in tourServices)
            {
                if (categoriesById.TryGetValue(ts.ServiceCategoryId, out var cat))
                {
                    ts.ServiceCategory = cat;
                }
            }

            var servicesById = tourServices.ToDictionary(ts => ts.Id, ts => ts);

            decimal totalExpected = 0m;
            decimal totalBilled = 0m;
            var lineDetails = new List<InvoiceLineVarianceDetailDto>();
            var noteSegments = new List<string>();

            var linkedLines = invoice.Lines
                .Where(l => l.TourServiceId.HasValue && servicesById.ContainsKey(l.TourServiceId.Value))
                .ToList();

            if (linkedLines.Count > 0)
            {
                foreach (var group in linkedLines.GroupBy(l => l.TourServiceId!.Value))
                {
                    var svc = servicesById[group.Key];
                    decimal expected = Math.Round(svc.TotalAmount, 2);
                    decimal billed = Math.Round(group.Sum(l => l.LineTotal != 0m ? l.LineTotal : l.Quantity * l.UnitPrice), 2);
                    decimal diff = Math.Round(billed - expected, 2);
                    decimal pct = expected > 0m ? Math.Round((Math.Abs(diff) / expected) * 100m, 4) : (diff == 0m ? 0m : 100m);

                    string lineStatus = Math.Abs(diff) == 0m
                        ? nameof(ReconciliationStatus.MatchedClean)
                        : (pct <= GraceTolerancePct ? nameof(ReconciliationStatus.DiscrepancyUnderGrace) : nameof(ReconciliationStatus.DiscrepancyFlagged));

                    totalExpected += expected;
                    totalBilled += billed;

                    var firstLine = group.First();
                    lineDetails.Add(new InvoiceLineVarianceDetailDto
                    {
                        InvoiceLineId = firstLine.Id,
                        TourServiceId = svc.Id,
                        Description = !string.IsNullOrWhiteSpace(firstLine.Description) ? firstLine.Description : svc.Description,
                        ExpectedAmount = expected,
                        BilledAmount = billed,
                        VarianceAmount = diff,
                        VariancePct = pct,
                        Status = lineStatus
                    });

                    if (Math.Abs(diff) > 0m)
                    {
                        noteSegments.Add($"Service #{svc.Id} ({svc.Description}): expected €{expected:F2}, billed €{billed:F2} (Δ €{diff:+0.00;-0.00;0.00}, {pct:F2}%)");
                    }
                }

                // Include any unlinked invoice lines in billed total so invoice total isn't silently under-counted
                var unlinkedLines = invoice.Lines
                    .Where(l => !l.TourServiceId.HasValue || !servicesById.ContainsKey(l.TourServiceId.Value))
                    .ToList();

                foreach (var ul in unlinkedLines)
                {
                    decimal billed = Math.Round(ul.LineTotal != 0m ? ul.LineTotal : ul.Quantity * ul.UnitPrice, 2);
                    totalBilled += billed;
                    lineDetails.Add(new InvoiceLineVarianceDetailDto
                    {
                        InvoiceLineId = ul.Id,
                        TourServiceId = ul.TourServiceId,
                        Description = ul.Description,
                        ExpectedAmount = 0m,
                        BilledAmount = billed,
                        VarianceAmount = billed,
                        VariancePct = billed == 0m ? 0m : 100m,
                        Status = billed == 0m ? nameof(ReconciliationStatus.MatchedClean) : nameof(ReconciliationStatus.DiscrepancyFlagged)
                    });
                    if (billed != 0m)
                    {
                        noteSegments.Add($"Unlinked line '{ul.Description}': €{billed:F2} has no matching TourService");
                    }
                }
            }
            else
            {
                // Header-level fallback reconciliation against Tour aggregate costs/revenues
                var tour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == invoice.TourId, ct);
                totalBilled = Math.Round(invoice.TotalAmount, 2);

                if (invoice.Type == InvoiceType.SupplierExpenseAP)
                {
                    totalExpected = Math.Round(
                        tourServices.Where(ts => !TourBaseFeeSyncHelper.IsEffectiveRevenue(ts)).Sum(ts => ts.TotalAmount), 2);
                }
                else if (invoice.Type == InvoiceType.ClientSalesAR && tour != null)
                {
                    totalExpected = ResolveCanonicalPackageRevenue(tour, tourServices);
                }
                else
                {
                    totalExpected = totalBilled;
                }
            }

            totalExpected = Math.Round(totalExpected, 2);
            totalBilled = Math.Round(totalBilled, 2);

            decimal varianceAmount = Math.Round(totalBilled - totalExpected, 2);
            decimal absVariance = Math.Abs(varianceAmount);
            decimal variancePct = totalExpected > 0m
                ? Math.Round((absVariance / totalExpected) * 100m, 4)
                : (absVariance == 0m ? 0m : 100m);

            ReconciliationStatus status;
            string varianceNotes;

            if (absVariance == 0m)
            {
                status = ReconciliationStatus.MatchedClean;
                varianceNotes = $"Matched clean (€0.00 variance against €{totalExpected:F2} contracted baseline).";
            }
            else if (variancePct <= GraceTolerancePct)
            {
                status = ReconciliationStatus.DiscrepancyUnderGrace;
                varianceNotes = $"Within 1.00% grace tolerance: variance €{varianceAmount:+0.00;-0.00;0.00} ({variancePct:F2}% of €{totalExpected:F2})."
                    + (noteSegments.Count > 0 ? " " + string.Join("; ", noteSegments) : string.Empty);
            }
            else
            {
                status = ReconciliationStatus.DiscrepancyFlagged;
                varianceNotes = $"DISCREPANCY FLAGGED (> 1.00% threshold): variance €{varianceAmount:+0.00;-0.00;0.00} ({variancePct:F2}% of €{totalExpected:F2})."
                    + (noteSegments.Count > 0 ? " " + string.Join("; ", noteSegments) : string.Empty);
            }

            invoice.ReconciliationStatus = status;
            invoice.VarianceNotes = varianceNotes;
            invoice.NeedsRecalculation = false;

            await _context.SaveChangesAsync(ct);

            // Emit MediatR SupplierBillMatchedEvent (or fallback directly to ledger recalc if mediator is null)
            if (invoice.TourId.HasValue)
            {
                if (_mediator != null)
                {
                    await _mediator.Publish(
                        new SupplierBillMatchedEvent(invoice.TourId.Value, invoice.Id, status, varianceAmount, correlationId),
                        ct);
                }
                else
                {
                    await RecalculateLedgerAsync(invoice.TourId.Value, $"SupplierBillMatched:{status}", correlationId, writeOutbox: true, ct);
                }
            }

            return new InvoiceReconciliationResultDto
            {
                InvoiceId = invoice.Id,
                TourId = invoice.TourId ?? 0,
                InvoiceNo = invoice.InvoiceNo,
                InvoiceType = invoice.Type,
                ReconciliationStatus = status,
                ExpectedAmount = totalExpected,
                BilledAmount = totalBilled,
                VarianceAmount = varianceAmount,
                VariancePct = variancePct,
                GraceThresholdPct = GraceTolerancePct,
                VarianceNotes = varianceNotes,
                BackfilledFromLinesJson = backfilled,
                LineDetails = lineDetails
            };
        }

        public async Task<InvoiceBackfillResultDto> BackfillLegacyInvoiceLinesAsync(
            int? tourId = null,
            CancellationToken ct = default)
        {
            var query = _context.Invoices.Include(i => i.Lines).AsQueryable();
            if (tourId.HasValue)
            {
                query = query.Where(i => i.TourId == tourId.Value);
            }

            var invoices = await query.ToListAsync(ct);
            int invoicesBackfilled = 0;
            int linesCreated = 0;

            foreach (var inv in invoices)
            {
                if (inv.Lines.Count > 0 || string.IsNullOrWhiteSpace(inv.LinesJson))
                {
                    continue;
                }

                var parsed = ParseLinesFromJson(inv.Id, inv.LinesJson);
                if (parsed.Count == 0) continue;

                foreach (var line in parsed)
                {
                    _context.InvoiceLines.Add(line);
                }

                invoicesBackfilled++;
                linesCreated += parsed.Count;
            }

            if (linesCreated > 0)
            {
                await _context.SaveChangesAsync(ct);
            }

            return new InvoiceBackfillResultDto
            {
                InvoicesScanned = invoices.Count,
                InvoicesBackfilled = invoicesBackfilled,
                LinesCreated = linesCreated
            };
        }

        public async Task<PohodaPpdPreviewDto?> BuildPohodaPpdPreviewAsync(int tourId, CancellationToken ct = default)
        {
            var tour = await _context.Tours
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == tourId, ct);

            if (tour == null)
            {
                return null;
            }

            var sales = await _context.TourExcursionSales
                .Include(s => s.Excursion)
                .Include(s => s.ExcursionPackage)
                .AsNoTracking()
                .Where(s => s.TourId == tourId)
                .OrderBy(s => s.Id)
                .ToListAsync(ct);

            var cashItems = new List<PohodaPpdCashItemDto>();
            decimal cashGross = 0m;
            decimal excludedCard = 0m;
            decimal excludedAgency = 0m;
            int excludedCount = 0;

            foreach (var s in sales)
            {
                var bucket = ClassifyPaymentMethod(s.PaymentMethod);
                if (bucket == PaymentModeBucket.Cash)
                {
                    cashGross += s.UnitPrice;
                    string itemDesc = s.ExcursionPackage != null
                        ? $"Tour Pack: {s.ExcursionPackage.Name}"
                        : (s.Excursion != null ? s.Excursion.Name : $"Excursion Sale #{s.Id}");

                    cashItems.Add(new PohodaPpdCashItemDto
                    {
                        SaleId = s.Id,
                        PassengerId = s.PassengerId,
                        Description = itemDesc,
                        PaymentMethod = string.IsNullOrWhiteSpace(s.PaymentMethod) ? "Cash EUR" : s.PaymentMethod,
                        AmountEur = Math.Round(s.UnitPrice, 2)
                    });
                }
                else if (bucket == PaymentModeBucket.CreditCard)
                {
                    excludedCard += s.UnitPrice;
                    excludedCount++;
                }
                else
                {
                    excludedAgency += s.UnitPrice;
                    excludedCount++;
                }
            }

            cashGross = Math.Round(cashGross, 2);
            excludedCard = Math.Round(excludedCard, 2);
            excludedAgency = Math.Round(excludedAgency, 2);

            decimal totalExcursionGross = Math.Round(cashGross + excludedCard + excludedAgency, 2);
            decimal commRatePct = tour.GuideCommission > 0m ? tour.GuideCommission : 10.00m;
            decimal guideCommission = Math.Round(totalExcursionGross * (commRatePct / 100m), 2);
            decimal netCashHandover = Math.Round(Math.Max(0m, cashGross - guideCommission), 2);

            bool directSync = _featureFlags?.IsEnabled(FeatureFlagKeys.PohodaMServerDirectSync) ?? false;
            string syncMode = directSync ? "PohodaMServerDirectHttp" : "Windows1250XmlExport";

            string xmlPreview = BuildPohodaPpdXml(tour, cashItems, cashGross);

            return new PohodaPpdPreviewDto
            {
                TourId = tour.Id,
                TourCode = tour.TourCode,
                VoucherType = "PPD (CashReceiptVoucher)",
                Currency = "EUR",
                SyncTransportMode = syncMode,
                CashGrossAmount = cashGross,
                ExcludedCreditCardAmount = excludedCard,
                ExcludedAgencyOfficeAmount = excludedAgency,
                GuideCommissionRatePct = commRatePct,
                GuideCommissionPayable = guideCommission,
                NetCashHandoverAmount = netCashHandover,
                CashTicketCount = cashItems.Count,
                ExcludedNonCashTicketCount = excludedCount,
                CashItems = cashItems,
                PohodaXmlPreview = xmlPreview
            };
        }

        public static decimal ResolveCanonicalPackageRevenue(Tour tour, List<TourService> services)
        {
            var canonical = TourBaseFeeSyncHelper.FindCanonicalBaseFeeRow(services);
            if (canonical != null)
            {
                return Math.Round(canonical.TotalAmount, 2);
            }

            if (tour.TotalFee > 0m)
            {
                return Math.Round(tour.TotalFee, 2);
            }

            if (tour.BaseFee > 0m)
            {
                decimal weightedPax = tour.Adults + (0.5m * tour.Children);
                if (weightedPax <= 0m) weightedPax = tour.Pax;
                return Math.Round(weightedPax * tour.BaseFee, 2);
            }

            return 0m;
        }

        private enum PaymentModeBucket
        {
            Cash,
            CreditCard,
            AgencyOffice
        }

        private static PaymentModeBucket ClassifyPaymentMethod(string? paymentMethod)
        {
            if (string.IsNullOrWhiteSpace(paymentMethod))
            {
                return PaymentModeBucket.Cash;
            }

            var norm = paymentMethod.Trim().ToLowerInvariant();
            if (norm.Contains("card") || norm.Contains("pos") || norm.Contains("visa") || norm.Contains("master"))
            {
                return PaymentModeBucket.CreditCard;
            }
            if (norm.Contains("agency") || norm.Contains("office") || norm.Contains("prepaid") || norm.Contains("pre-paid") || norm.Contains("transfer"))
            {
                return PaymentModeBucket.AgencyOffice;
            }

            return PaymentModeBucket.Cash;
        }

        private static List<InvoiceLine> ParseLinesFromJson(int invoiceId, string linesJson)
        {
            var result = new List<InvoiceLine>();
            if (string.IsNullOrWhiteSpace(linesJson)) return result;

            try
            {
                using var doc = JsonDocument.Parse(linesJson);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;

                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object) continue;

                    string desc = TryGetString(el, "description", "name", "item", "title") ?? "Invoice Line";
                    decimal qty = TryGetDecimal(el, "quantity", "qty", "count", "pax") ?? 1m;
                    decimal unitPrice = TryGetDecimal(el, "unitPrice", "price", "rate") ?? 0m;
                    decimal lineTotal = TryGetDecimal(el, "lineTotal", "total", "totalAmount", "amount") ?? Math.Round(qty * unitPrice, 2);
                    int? tourServiceId = TryGetInt(el, "tourServiceId", "serviceId");

                    result.Add(new InvoiceLine
                    {
                        InvoiceId = invoiceId,
                        TourServiceId = tourServiceId,
                        Description = desc.Length > 500 ? desc.Substring(0, 500) : desc,
                        Quantity = qty,
                        UnitPrice = Math.Round(unitPrice, 2),
                        LineTotal = Math.Round(lineTotal, 2)
                    });
                }
            }
            catch
            {
                // Legacy malformed JSON safely ignored without breaking reconciliation
            }

            return result;
        }

        private static string? TryGetString(JsonElement obj, params string[] names)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (names.Any(n => prop.Name.Equals(n, StringComparison.OrdinalIgnoreCase))
                    && prop.Value.ValueKind == JsonValueKind.String)
                {
                    return prop.Value.GetString();
                }
            }
            return null;
        }

        private static decimal? TryGetDecimal(JsonElement obj, params string[] names)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (!names.Any(n => prop.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) continue;

                if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetDecimal(out var num))
                {
                    return num;
                }
                if (prop.Value.ValueKind == JsonValueKind.String &&
                    decimal.TryParse(prop.Value.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                {
                    return parsed;
                }
            }
            return null;
        }

        private static int? TryGetInt(JsonElement obj, params string[] names)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (!names.Any(n => prop.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) continue;

                if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt32(out var num))
                {
                    return num;
                }
                if (prop.Value.ValueKind == JsonValueKind.String && int.TryParse(prop.Value.GetString(), out var parsed))
                {
                    return parsed;
                }
            }
            return null;
        }

        private static string BuildPohodaPpdXml(Tour tour, List<PohodaPpdCashItemDto> cashItems, decimal cashGross)
        {
            var sb = new StringBuilder();
            string safeTourCode = SecurityElement.Escape(tour.TourCode ?? $"TOUR-{tour.Id}") ?? $"TOUR-{tour.Id}";
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"Windows-1250\"?>");
            sb.AppendLine("<dat:dataPack version=\"2.0\" id=\"PPD-" + tour.Id + "\" application=\"UNO_ERP\" xmlns:dat=\"http://www.stormware.cz/schema/version_2/data.xsd\" xmlns:vch=\"http://www.stormware.cz/schema/version_2/voucher.xsd\" xmlns:typ=\"http://www.stormware.cz/schema/version_2/type.xsd\">");
            sb.AppendLine("  <dat:dataPackItem version=\"2.0\" id=\"VCH-" + tour.Id + "\">");
            sb.AppendLine("    <vch:voucher version=\"2.0\">");
            sb.AppendLine("      <vch:voucherHeader>");
            sb.AppendLine("        <vch:voucherType>receipt</vch:voucherType>");
            sb.AppendLine("        <vch:date>" + DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "</vch:date>");
            sb.AppendLine("        <vch:text>PPD Physical Cash Excursion Receipts - Tour " + safeTourCode + "</vch:text>");
            sb.AppendLine("      </vch:voucherHeader>");
            sb.AppendLine("      <vch:voucherDetail>");
            foreach (var item in cashItems)
            {
                string safeDesc = SecurityElement.Escape(item.Description) ?? "Excursion Cash";
                sb.AppendLine("        <vch:voucherItem>");
                sb.AppendLine($"          <vch:text>{safeDesc} (Pax #{item.PassengerId})</vch:text>");
                sb.AppendLine("          <vch:quantity>1</vch:quantity>");
                sb.AppendLine($"          <vch:foreignCurrency><typ:unitPrice>{item.AmountEur.ToString("F2", CultureInfo.InvariantCulture)}</typ:unitPrice></vch:foreignCurrency>");
                sb.AppendLine("        </vch:voucherItem>");
            }
            sb.AppendLine("      </vch:voucherDetail>");
            sb.AppendLine("      <vch:voucherSummary>");
            sb.AppendLine($"        <vch:foreignCurrency><typ:currency><typ:ids>EUR</typ:ids></typ:currency><typ:priceSum>{cashGross.ToString("F2", CultureInfo.InvariantCulture)}</typ:priceSum></vch:foreignCurrency>");
            sb.AppendLine("      </vch:voucherSummary>");
            sb.AppendLine("    </vch:voucher>");
            sb.AppendLine("  </dat:dataPackItem>");
            sb.AppendLine("</dat:dataPack>");
            return sb.ToString();
        }
    }
}
