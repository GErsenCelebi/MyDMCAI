using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services
{
    /// <summary>
    /// Canonical primary Base Tour Fee identification and parent Tour synchronization helper (Issue #72).
    /// Ensures secondary revenue/tax rows (such as Category 1012 City Tax or CityTax rows in Category 8)
    /// never overwrite Tour.BaseFee / Tour.TotalFee.
    /// </summary>
    public static class TourBaseFeeSyncHelper
    {
        public const int InvoicedFeeCategoryId = 8;

        public static bool IsEffectiveRevenue(TourService ts, ServiceCategory? svcCat = null)
        {
            if (ts == null) return false;
            var cat = svcCat ?? ts.ServiceCategory;
            return ts.IsRevenue == true || (ts.IsRevenue == null && cat?.IsRevenue == true);
        }

        public static bool IsCityTaxOrSecondaryFee(TourService ts)
        {
            if (ts == null) return true;
            if (ts.ServiceCategoryId != InvoicedFeeCategoryId) return true;

            var desc = (ts.Description ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(desc)) return false;

            return desc.Contains("city tax", StringComparison.OrdinalIgnoreCase)
                || desc.Contains("citytax", StringComparison.OrdinalIgnoreCase)
                || desc.Contains("hotel tax", StringComparison.OrdinalIgnoreCase)
                || desc.Contains("tourist tax", StringComparison.OrdinalIgnoreCase)
                || desc.Contains("local tax", StringComparison.OrdinalIgnoreCase)
                || desc.Contains("collected by guide", StringComparison.OrdinalIgnoreCase);
        }

        public static bool HasPrimaryBaseFeeName(string? description)
        {
            if (string.IsNullOrWhiteSpace(description)) return false;
            var desc = description.Trim();
            return desc.StartsWith("Base Tour Fee", StringComparison.OrdinalIgnoreCase)
                || desc.Contains("Agency Fee", StringComparison.OrdinalIgnoreCase)
                || desc.Contains("Agengy Fee", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Determines whether the candidate TourService is a canonical primary Base Tour Fee row:
        /// - Must have ServiceCategoryId == 8 (Invoiced Fee)
        /// - Must be effectively revenue (IsRevenue == true or null with category IsRevenue == true)
        /// - Must NOT be a CityTax / secondary tax row
        /// - Must either match a canonical primary Base Tour Fee / Agency Fee name OR be the sole non-CityTax Category-8 revenue row on the tour.
        /// </summary>
        public static bool IsCanonicalBaseFeeRow(
            TourService candidate,
            IEnumerable<TourService> allTourServices,
            ServiceCategory? candidateCategory = null)
        {
            if (candidate == null) return false;
            if (candidate.ServiceCategoryId != InvoicedFeeCategoryId) return false;
            if (!IsEffectiveRevenue(candidate, candidateCategory)) return false;
            if (IsCityTaxOrSecondaryFee(candidate)) return false;

            if (HasPrimaryBaseFeeName(candidate.Description))
            {
                return true;
            }

            // Otherwise canonical ONLY if it is the sole non-CityTax Category-8 revenue row on the tour
            var otherEligibleCat8Rows = (allTourServices ?? Enumerable.Empty<TourService>())
                .Where(s => s != null
                    && !ReferenceEquals(s, candidate)
                    && (candidate.Id <= 0 || s.Id != candidate.Id)
                    && s.ServiceCategoryId == InvoicedFeeCategoryId
                    && IsEffectiveRevenue(s)
                    && !IsCityTaxOrSecondaryFee(s))
                .ToList();

            return otherEligibleCat8Rows.Count == 0;
        }

        /// <summary>
        /// Finds the canonical primary Base Tour Fee row among a tour's services, or null if none exist.
        /// Never returns Category 1012 or any CityTax row.
        /// </summary>
        public static TourService? FindCanonicalBaseFeeRow(IEnumerable<TourService> allTourServices)
        {
            var eligible = (allTourServices ?? Enumerable.Empty<TourService>())
                .Where(s => s != null
                    && s.ServiceCategoryId == InvoicedFeeCategoryId
                    && IsEffectiveRevenue(s)
                    && !IsCityTaxOrSecondaryFee(s))
                .ToList();

            if (eligible.Count == 0) return null;

            var namedPrimary = eligible
                .Where(s => HasPrimaryBaseFeeName(s.Description))
                .OrderByDescending(s => s.Id)
                .FirstOrDefault();

            if (namedPrimary != null) return namedPrimary;

            // Sole non-CityTax Category-8 revenue row
            return eligible.Count == 1 ? eligible[0] : null;
        }

        /// <summary>
        /// Recomputes Tour.BaseFee and Tour.TotalFee strictly from remaining canonical primary Base Tour Fee rows.
        /// Sets both to 0 if no canonical primary Base Tour Fee row remains (never leaving stale secondary tax amounts or €250 fallbacks).
        /// </summary>
        public static async Task SyncTourBaseFeeFromCanonicalRowsAsync(MyDmcDbContext context, int tourId)
        {
            var tour = await context.Tours.FirstOrDefaultAsync(t => t.Id == tourId);
            if (tour == null) return;

            var tourServices = await context.TourServices
                .Include(ts => ts.ServiceCategory)
                .Where(ts => ts.TourId == tourId)
                .ToListAsync();

            var canonical = FindCanonicalBaseFeeRow(tourServices);
            if (canonical != null)
            {
                tour.BaseFee = canonical.UnitPrice;
                tour.TotalFee = canonical.TotalAmount;
            }
            else
            {
                tour.BaseFee = 0m;
                tour.TotalFee = 0m;
            }

            await context.SaveChangesAsync();
        }
    }
}
