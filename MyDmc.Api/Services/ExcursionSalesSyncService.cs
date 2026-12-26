using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services
{
    /// <summary>
    /// Canonical normalization, pricing, Horizontal/Vertical matrix verification,
    /// and atomic 2-step synchronization between TourExcursionSales and TourServices.
    /// Shared by BOTH Guide Excursion Sales Portal (BulkSettlement) and Excel Importer (TourImportController).
    /// </summary>
    public static class ExcursionSalesSyncService
    {
        public const string SourceManualEntry = "ManualEntry";
        public const string SourceProjectExcelImport = "ProjectExcelImport";
        public const string SourceExcursionSalesSync = "ExcursionSalesSync";

        private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);
        private static readonly Regex TrailingTagRegex = new(@"\s*\((?:CHD|CHILD|INF|INFANT|ADT|ADULT)\)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex CustomPriceRegex = new(@"(?:TRUE|YES|EVET|X|✓|☑|✔)\s*[,;:\s]\s*€?\s*(\d+(?:[.,]\d{1,2})?)\s*€?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Normalizes passenger names, excursion names, and codes for deterministic matching:
        /// strips tabs/NBSP/extra spaces, strips (CHD)/(INF) suffixes, folds Turkish & Latin diacritics, uppercases.
        /// </summary>
        public static string NormalizeMatchKey(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;

            var cleaned = input
                .Replace('\u00A0', ' ')
                .Replace('\t', ' ')
                .Trim();

            cleaned = TrailingTagRegex.Replace(cleaned, string.Empty).Trim();

            // Explicit Turkish character folding before FormD normalization
            var sb = new StringBuilder(cleaned.Length);
            foreach (char ch in cleaned)
            {
                switch (ch)
                {
                    case 'İ': case 'I': case 'ı': case 'i': sb.Append('I'); break;
                    case 'Ç': case 'ç': sb.Append('C'); break;
                    case 'Ğ': case 'ğ': sb.Append('G'); break;
                    case 'Ö': case 'ö': sb.Append('O'); break;
                    case 'Ş': case 'ş': sb.Append('S'); break;
                    case 'Ü': case 'ü': sb.Append('U'); break;
                    default: sb.Append(ch); break;
                }
            }

            var decomposed = sb.ToString().Normalize(NormalizationForm.FormD);
            var ascii = new StringBuilder(decomposed.Length);
            foreach (char ch in decomposed)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat != UnicodeCategory.NonSpacingMark)
                {
                    ascii.Append(char.ToUpperInvariant(ch));
                }
            }

            return WhitespaceRegex.Replace(ascii.ToString(), " ").Trim();
        }

        public static string NormalizeCompactKey(string? input)
        {
            return NormalizeMatchKey(input).Replace(" ", string.Empty);
        }

        public record ParsedBuyCell(bool IsBought, decimal? CustomUnitPrice, bool IsAnomaly, string RawValue);

        /// <summary>
        /// Parses an Excel sales matrix cell (boolean TRUE/FALSE, checkmark, "TRUE, 70" custom price, or numeric amount).
        /// </summary>
        public static ParsedBuyCell ParseBuyCell(string? rawValue)
        {
            string val = (rawValue ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(val))
                return new ParsedBuyCell(false, null, false, val);

            if (val.Equals("FALSE", StringComparison.OrdinalIgnoreCase) || val == "0" || val == "☐" || val == "-" || val.Equals("NO", StringComparison.OrdinalIgnoreCase) || val.Equals("HAYIR", StringComparison.OrdinalIgnoreCase))
                return new ParsedBuyCell(false, null, false, val);

            if (val.Equals("TRUE", StringComparison.OrdinalIgnoreCase) || val == "1" || val == "✓" || val == "☑" || val == "✔" || val.Equals("X", StringComparison.OrdinalIgnoreCase) || val.Equals("YES", StringComparison.OrdinalIgnoreCase) || val.Equals("EVET", StringComparison.OrdinalIgnoreCase))
                return new ParsedBuyCell(true, null, false, val);

            // Check custom price format like "TRUE, 70" or "TRUE 70€"
            var customMatch = CustomPriceRegex.Match(val);
            if (customMatch.Success)
            {
                var numStr = customMatch.Groups[1].Value.Replace(',', '.');
                if (decimal.TryParse(numStr, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal customPrice) && customPrice >= 0)
                {
                    return new ParsedBuyCell(true, Math.Round(customPrice, 2), true, val);
                }
            }

            // Pure numeric Euro amount (> 1) treated as custom unit price override
            var numericClean = val.Replace("€", "").Replace("EUR", "", StringComparison.OrdinalIgnoreCase).Trim().Replace(',', '.');
            if (decimal.TryParse(numericClean, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal numVal) && numVal > 0)
            {
                return new ParsedBuyCell(true, Math.Round(numVal, 2), true, val);
            }

            // Fallback contains TRUE (flag as anomaly so operator sees raw value)
            if (val.Contains("TRUE", StringComparison.OrdinalIgnoreCase))
                return new ParsedBuyCell(true, null, true, val);

            return new ParsedBuyCell(false, null, false, val);
        }

        /// <summary>
        /// Resolves standardized passenger age classification relative to Tour.ArrivalDate (never DateTime.Today).
        /// </summary>
        public static string ResolvePaxTypeAtArrival(Passenger? pax, DateTime? tourArrivalDate, bool excelIsChildFlag = false)
        {
            DateTime refDate = tourArrivalDate.HasValue && tourArrivalDate.Value.Year > 1900
                ? tourArrivalDate.Value.Date
                : DateTime.Today;

            if (pax != null && PassengerAgeHelper.HasPaxClassification(pax.DateOfBirth, pax.PaxType))
            {
                var resolved = PassengerAgeHelper.DeterminePaxType(pax.DateOfBirth, pax.PaxType, refDate);
                // If Excel explicitly marks Child and DB had no DOB (only defaulted to Adult), honor Child flag
                if (excelIsChildFlag && !pax.DateOfBirth.HasValue && string.Equals(resolved, "Adult", StringComparison.OrdinalIgnoreCase))
                {
                    return "Children";
                }
                return resolved;
            }

            return excelIsChildFlag ? "Children" : "Adult";
        }

        /// <summary>
        /// Enforces canonical DMC pricing policy:
        /// - Infant: €0.00 (free)
        /// - Children: 50% off adult basePrice (enforced automatically during Excel import & default settlement)
        /// - Adult: basePrice
        /// Explicit custom overrides (isCustomPrice=true with explicitPrice >= 0) are respected when intentionally set.
        /// </summary>
        public static (decimal UnitPrice, bool AdjustedToChildHalfPrice, bool IsCustomPrice) ResolveEffectiveUnitPrice(
            decimal basePrice,
            string paxType,
            decimal? explicitUnitPrice = null,
            bool isExplicitCustomOverride = false)
        {
            if (isExplicitCustomOverride && explicitUnitPrice.HasValue && explicitUnitPrice.Value >= 0m)
            {
                return (Math.Round(explicitUnitPrice.Value, 2), false, true);
            }

            if (string.Equals(paxType, "Infant", StringComparison.OrdinalIgnoreCase))
            {
                return (0.00m, false, false);
            }

            if (string.Equals(paxType, "Children", StringComparison.OrdinalIgnoreCase))
            {
                decimal halfPrice = Math.Round(basePrice * 0.5m, 2);
                bool wasAdjusted = basePrice > 0 && (!explicitUnitPrice.HasValue || Math.Abs(explicitUnitPrice.Value - halfPrice) > 0.009m);
                return (halfPrice, wasAdjusted, false);
            }

            decimal adultPrice = (explicitUnitPrice.HasValue && explicitUnitPrice.Value > 0m)
                ? Math.Round(explicitUnitPrice.Value, 2)
                : Math.Round(basePrice, 2);

            return (adultPrice, false, false);
        }

        public class MatrixReconciliationSummary
        {
            public bool IsMatrixConsistent { get; set; }
            public decimal HorizontalSum { get; set; }
            public decimal VerticalSum { get; set; }
            public decimal Delta { get; set; }
            public int TotalTickets { get; set; }
            public Dictionary<int, decimal> HorizontalByPassenger { get; set; } = new();
            public Dictionary<string, (int Qty, decimal Total)> VerticalByItem { get; set; } = new();
        }

        /// <summary>
        /// Horizontal & Vertical Matrix Accuracy Control:
        /// Verifies SUM(Passenger Row Totals) === SUM(Excursion/Package Column Totals) === Grand Total to €0.00.
        /// </summary>
        public static MatrixReconciliationSummary VerifyHorizontalAndVerticalTotals(IEnumerable<TourExcursionSale> sales)
        {
            var list = sales.ToList();
            var horiz = list
                .GroupBy(s => s.PassengerId)
                .ToDictionary(g => g.Key, g => Math.Round(g.Sum(x => x.UnitPrice), 2));

            var vert = list
                .GroupBy(s => s.ExcursionPackageId.HasValue ? $"PKG-{s.ExcursionPackageId.Value}" : $"EXC-{s.ExcursionId ?? 0}")
                .ToDictionary(g => g.Key, g => (Qty: g.Count(), Total: Math.Round(g.Sum(x => x.UnitPrice), 2)));

            decimal horizSum = Math.Round(horiz.Values.Sum(), 2);
            decimal vertSum = Math.Round(vert.Values.Sum(v => v.Total), 2);
            decimal delta = Math.Round(Math.Abs(horizSum - vertSum), 2);

            return new MatrixReconciliationSummary
            {
                IsMatrixConsistent = delta == 0.00m,
                HorizontalSum = horizSum,
                VerticalSum = vertSum,
                Delta = delta,
                TotalTickets = list.Count,
                HorizontalByPassenger = horiz,
                VerticalByItem = vert
            };
        }

        public class SyncProjectionResult
        {
            public decimal SyncedRevenueTotal { get; set; }
            public decimal SyncedCostTotal { get; set; }
            public int RevenueLinesCreated { get; set; }
            public int ExpenseLinesCreated { get; set; }
            public bool IsThreeWayMatchVerified { get; set; }
        }

        /// <summary>
        /// Step 2 (Chained Backend Sync): Projects committed TourExcursionSales into TourServices (both AR Revenue
        /// and AP Supplier Expense lines), preserving existing dates/vendors, never wiping ManualEntry services on empty
        /// payloads, and asserting exact €0.00 parity between TourExcursionSales and derived AR TourServices.
        /// </summary>
        public static async Task<SyncProjectionResult> SyncSalesToTourServicesAsync(
            MyDmcDbContext context,
            Tour tour,
            List<TourExcursionSale> newSales,
            Dictionary<int, Excursion> excursionsDict,
            Dictionary<int, ExcursionPackage> packagesDict,
            Dictionary<int, DateTime?>? excursionDates = null,
            Dictionary<int, DateTime?>? packageDates = null,
            bool replaceMatchedLegacyServices = true)
        {
            int tourId = tour.Id;

            // Load existing Category 6 / excursion-linked TourServices so we can preserve dates & avoid wiping unrelated ManualEntry rows
            var existingLinkedServices = await context.TourServices
                .Where(ts => ts.TourId == tourId && (ts.SourceType == SourceExcursionSalesSync || ts.ExcursionId != null || ts.ExcursionPackageId != null))
                .ToListAsync();

            // Cache existing dates per ExcursionId / ExcursionPackageId before replacing
            var preservedExcDates = new Dictionary<int, (DateTime? Start, DateTime? End)>();
            var preservedPkgDates = new Dictionary<int, (DateTime? Start, DateTime? End)>();
            foreach (var svc in existingLinkedServices)
            {
                if (svc.ExcursionId.HasValue && !preservedExcDates.ContainsKey(svc.ExcursionId.Value) && (svc.StartDate.HasValue || svc.ServiceDate.HasValue))
                {
                    preservedExcDates[svc.ExcursionId.Value] = (svc.StartDate ?? svc.ServiceDate, svc.EndDate ?? svc.ServiceEndDate ?? svc.StartDate ?? svc.ServiceDate);
                }
                if (svc.ExcursionPackageId.HasValue && !preservedPkgDates.ContainsKey(svc.ExcursionPackageId.Value) && (svc.StartDate.HasValue || svc.ServiceDate.HasValue))
                {
                    preservedPkgDates[svc.ExcursionPackageId.Value] = (svc.StartDate ?? svc.ServiceDate, svc.EndDate ?? svc.ServiceEndDate ?? svc.StartDate ?? svc.ServiceDate);
                }
            }

            // Determine which existing rows to replace:
            // - Always replace previously synced rows (SourceType == ExcursionSalesSync)
            // - When newSales has rows (Mode 3 live sales) and replaceMatchedLegacyServices == true,
            //   also replace legacy ExcursionId/ExcursionPackageId rows so totals never double-count.
            // - Never silently wipe ManualEntry rows when newSales is empty!
            var toRemove = existingLinkedServices
                .Where(ts =>
                    string.Equals(ts.SourceType, SourceExcursionSalesSync, StringComparison.OrdinalIgnoreCase) ||
                    (replaceMatchedLegacyServices && newSales.Any() && (ts.ExcursionId != null || ts.ExcursionPackageId != null)))
                .ToList();

            if (toRemove.Any())
            {
                context.TourServices.RemoveRange(toRemove);
            }

            decimal totalSyncedRevenue = 0m;
            decimal totalSyncedCost = 0m;
            int revLines = 0;
            int expLines = 0;

            // Preload ExcursionVendors for all referenced excursions
            var referencedExcIds = new HashSet<int>(
                newSales.Where(s => s.ExcursionId.HasValue).Select(s => s.ExcursionId!.Value));
            foreach (var pkgId in newSales.Where(s => s.ExcursionPackageId.HasValue).Select(s => s.ExcursionPackageId!.Value).Distinct())
            {
                if (packagesDict.TryGetValue(pkgId, out var pkg) && pkg.PackageItems != null)
                {
                    foreach (var pi in pkg.PackageItems) referencedExcIds.Add(pi.ExcursionId);
                }
            }

            var vendorsByExc = referencedExcIds.Any()
                ? (await context.ExcursionVendors
                    .Include(ev => ev.Vendor)
                    .Where(ev => referencedExcIds.Contains(ev.ExcursionId))
                    .ToListAsync())
                    .GroupBy(ev => ev.ExcursionId)
                    .ToDictionary(g => g.Key, g => g.ToList())
                : new Dictionary<int, List<ExcursionVendor>>();

            // 1. Standalone Excursions -> 1 AR Revenue line + Supplier AP Expense line(s)
            var standaloneGroups = newSales
                .Where(s => s.ExcursionId.HasValue && !s.ExcursionPackageId.HasValue)
                .GroupBy(s => s.ExcursionId!.Value)
                .ToList();

            foreach (var group in standaloneGroups)
            {
                int excId = group.Key;
                int soldCount = group.Count();
                decimal totalAmount = Math.Round(group.Sum(s => s.UnitPrice), 2);
                decimal avgUnitPrice = soldCount > 0 ? Math.Round(totalAmount / soldCount, 2) : 0m;

                excursionsDict.TryGetValue(excId, out var exc);
                exc ??= await context.Excursions.FindAsync(excId);
                string excName = exc?.Name ?? $"Excursion #{excId}";

                DateTime? startDate = null;
                DateTime? endDate = null;
                if (excursionDates != null && excursionDates.TryGetValue(excId, out var explicitDate) && explicitDate.HasValue)
                {
                    startDate = explicitDate;
                    endDate = explicitDate;
                }
                else if (preservedExcDates.TryGetValue(excId, out var preserved))
                {
                    startDate = preserved.Start;
                    endDate = preserved.End;
                }

                // 1A. Commercial AR Revenue Line
                context.TourServices.Add(new TourService
                {
                    TourId = tourId,
                    ServiceCategoryId = 6,
                    Description = excName,
                    Quantity = soldCount,
                    UnitPrice = avgUnitPrice,
                    TotalAmount = totalAmount,
                    StartDate = startDate,
                    EndDate = endDate,
                    ServiceDate = startDate,
                    ServiceEndDate = endDate,
                    IsRevenue = true,
                    ExcursionId = excId,
                    SourceType = SourceExcursionSalesSync
                });
                totalSyncedRevenue += totalAmount;
                revLines++;

                // 1B. Supplier AP Expense Line(s) — restores standalone supplier cost tracking!
                if (vendorsByExc.TryGetValue(excId, out var excVendors) && excVendors.Any())
                {
                    foreach (var ev in excVendors)
                    {
                        decimal supplierCost = ev.Cost > 0 ? ev.Cost : (exc?.Price ?? 0m);
                        if (supplierCost <= 0m) continue;
                        decimal totalLiability = Math.Round(soldCount * supplierCost, 2);
                        string vendorName = ev.Vendor?.Name ?? $"Vendor #{ev.VendorId}";

                        context.TourServices.Add(new TourService
                        {
                            TourId = tourId,
                            ServiceCategoryId = 6,
                            Description = $"{excName} - {vendorName}",
                            Quantity = soldCount,
                            UnitPrice = supplierCost,
                            TotalAmount = totalLiability,
                            StartDate = startDate,
                            EndDate = endDate,
                            ServiceDate = startDate,
                            ServiceEndDate = endDate,
                            IsRevenue = false,
                            VendorId = ev.VendorId,
                            ExcursionId = excId,
                            SourceType = SourceExcursionSalesSync
                        });
                        totalSyncedCost += totalLiability;
                        expLines++;
                    }
                }
                else if (exc != null && exc.Price > 0m)
                {
                    decimal totalLiability = Math.Round(soldCount * exc.Price, 2);
                    context.TourServices.Add(new TourService
                    {
                        TourId = tourId,
                        ServiceCategoryId = 6,
                        Description = $"{excName} (Supplier Expense)",
                        Quantity = soldCount,
                        UnitPrice = exc.Price,
                        TotalAmount = totalLiability,
                        StartDate = startDate,
                        EndDate = endDate,
                        ServiceDate = startDate,
                        ServiceEndDate = endDate,
                        IsRevenue = false,
                        VendorId = exc.VendorId,
                        ExcursionId = excId,
                        SourceType = SourceExcursionSalesSync
                    });
                    totalSyncedCost += totalLiability;
                    expLines++;
                }
            }

            // 2. Excursion Packages -> 1 AR Revenue Line + Itemized AP Supplier Expense Explosion
            var packageGroups = newSales
                .Where(s => s.ExcursionPackageId.HasValue)
                .GroupBy(s => s.ExcursionPackageId!.Value)
                .ToList();

            foreach (var group in packageGroups)
            {
                int pkgId = group.Key;
                int soldCount = group.Count();
                decimal totalRevenue = Math.Round(group.Sum(s => s.UnitPrice), 2);
                decimal avgUnitPrice = soldCount > 0 ? Math.Round(totalRevenue / soldCount, 2) : 0m;

                if (!packagesDict.TryGetValue(pkgId, out var pkg))
                {
                    pkg = await context.ExcursionPackages
                        .Include(p => p.PackageItems)
                            .ThenInclude(pi => pi.Excursion)
                        .FirstOrDefaultAsync(p => p.Id == pkgId);
                }
                if (pkg == null) continue;

                DateTime? startDate = null;
                DateTime? endDate = null;
                if (packageDates != null && packageDates.TryGetValue(pkgId, out var explicitDate) && explicitDate.HasValue)
                {
                    startDate = explicitDate;
                    endDate = explicitDate;
                }
                else if (preservedPkgDates.TryGetValue(pkgId, out var preserved))
                {
                    startDate = preserved.Start;
                    endDate = preserved.End;
                }

                // 2A. Package AR Revenue Line
                context.TourServices.Add(new TourService
                {
                    TourId = tourId,
                    ServiceCategoryId = 6,
                    Description = $"{pkg.Name} [Pack]",
                    Quantity = soldCount,
                    UnitPrice = avgUnitPrice,
                    TotalAmount = totalRevenue,
                    StartDate = startDate,
                    EndDate = endDate,
                    ServiceDate = startDate,
                    ServiceEndDate = endDate,
                    IsRevenue = true,
                    ExcursionPackageId = pkg.Id,
                    SourceType = SourceExcursionSalesSync
                });
                totalSyncedRevenue += totalRevenue;
                revLines++;

                // 2B. Itemized Supplier AP Expense Explosion
                foreach (var pi in pkg.PackageItems)
                {
                    int compExcId = pi.ExcursionId;
                    var compExc = pi.Excursion ?? (excursionsDict.TryGetValue(compExcId, out var ce) ? ce : await context.Excursions.FindAsync(compExcId));
                    string compName = compExc?.Name ?? $"Excursion #{compExcId}";

                    if (vendorsByExc.TryGetValue(compExcId, out var compVendors) && compVendors.Any())
                    {
                        foreach (var ev in compVendors)
                        {
                            decimal supplierCost = ev.Cost > 0 ? ev.Cost : (compExc?.Price ?? 0m);
                            string vendorName = ev.Vendor?.Name ?? $"Vendor #{ev.VendorId}";
                            decimal totalLiability = Math.Round(soldCount * supplierCost, 2);

                            context.TourServices.Add(new TourService
                            {
                                TourId = tourId,
                                ServiceCategoryId = 6,
                                Description = $"{pkg.Name}: {compName} - {vendorName}",
                                Quantity = soldCount,
                                UnitPrice = supplierCost,
                                TotalAmount = totalLiability,
                                StartDate = startDate,
                                EndDate = endDate,
                                ServiceDate = startDate,
                                ServiceEndDate = endDate,
                                IsRevenue = false,
                                VendorId = ev.VendorId,
                                ExcursionPackageId = pkg.Id,
                                ExcursionId = compExcId,
                                SourceType = SourceExcursionSalesSync
                            });
                            totalSyncedCost += totalLiability;
                            expLines++;
                        }
                    }
                    else
                    {
                        decimal supplierCost = compExc?.Price ?? 0m;
                        decimal totalLiability = Math.Round(soldCount * supplierCost, 2);

                        context.TourServices.Add(new TourService
                        {
                            TourId = tourId,
                            ServiceCategoryId = 6,
                            Description = $"{pkg.Name}: {compName} (Supplier Expense)",
                            Quantity = soldCount,
                            UnitPrice = supplierCost,
                            TotalAmount = totalLiability,
                            StartDate = startDate,
                            EndDate = endDate,
                            ServiceDate = startDate,
                            ServiceEndDate = endDate,
                            IsRevenue = false,
                            ExcursionPackageId = pkg.Id,
                            ExcursionId = compExcId,
                            SourceType = SourceExcursionSalesSync
                        });
                        totalSyncedCost += totalLiability;
                        expLines++;
                    }
                }
            }

            // 3. Post-Sync 3-Way Mathematical Assertion (strict €0.00 delta)
            decimal expectedSalesTotal = Math.Round(newSales.Sum(s => s.UnitPrice), 2);
            totalSyncedRevenue = Math.Round(totalSyncedRevenue, 2);
            bool matches = Math.Abs(expectedSalesTotal - totalSyncedRevenue) == 0.00m;

            if (!matches)
            {
                throw new InvalidOperationException(
                    $"Excursion Sales <-> Services 3-way reconciliation invariant violated for Tour #{tourId}: " +
                    $"TourExcursionSales sum (€{expectedSalesTotal:F2}) != Derived TourServices AR sum (€{totalSyncedRevenue:F2}). Transaction rolled back.");
            }

            return new SyncProjectionResult
            {
                SyncedRevenueTotal = totalSyncedRevenue,
                SyncedCostTotal = Math.Round(totalSyncedCost, 2),
                RevenueLinesCreated = revLines,
                ExpenseLinesCreated = expLines,
                IsThreeWayMatchVerified = matches
            };
        }
    }
}
