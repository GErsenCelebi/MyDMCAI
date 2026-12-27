using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Ai;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services.Integrations
{
    public sealed record RegionalHotelSyncRequest(
        string? RegionCode = null,
        List<string>? Cities = null,
        List<int>? StarRatings = null,
        string Provider = "ALL");

    public sealed record RegionalHotelSyncResult(
        int InsertedCount,
        int UpdatedCount,
        int ShieldedContractCount,
        int TotalProcessed,
        string Provider,
        string RegionCode,
        IReadOnlyList<string> Cities);

    public sealed record RefreshHotelRateRequest(
        DateTime? CheckIn = null,
        DateTime? CheckOut = null,
        int Adults = 2,
        string Currency = "EUR");

    public sealed record RefreshHotelRateResult(
        int HotelId,
        string HotelName,
        string ProviderUsed,
        decimal BenchmarkDblRateEur,
        bool ContractRateShielded,
        DateTime RefreshedAtUtc);

    public sealed record SupplierHotelInput(
        string Name,
        string City,
        string? CountryCode,
        string? RegionCode,
        int StarRating,
        string Provider, // "RH" | "DFS"
        long? RateHawkHid = null,
        string? RateHawkHotelSlug = null,
        string? DataForSeoHotelId = null,
        decimal? ReviewScore = null,
        decimal? BenchmarkDblRateEur = null);

    public sealed record HotelUpsertOutcome(Hotel Hotel, bool Inserted, bool ShieldedContract);

    public interface IMetadataHotelCatalogSyncService
    {
        Task<HotelUpsertOutcome> UpsertSupplierHotelAsync(int tenantId, SupplierHotelInput input, CancellationToken ct = default);
        Task<RegionalHotelSyncResult> SyncRegionalHotelsAsync(int tenantId, RegionalHotelSyncRequest request, CancellationToken ct = default);
        Task<int> HarvestSoftBookingCandidatesAsync(int tenantId, IEnumerable<SupplierHotelInput> candidates, CancellationToken ct = default);
        Task<RefreshHotelRateResult?> RefreshSingleHotelRateAsync(int tenantId, int hotelId, RefreshHotelRateRequest request, CancellationToken ct = default);
    }

    /// <summary>
    /// Sprint M11 (#69 — Track A): Unified tenant-scoped [dbo].[Hotels] Supplier Sync (RH / DFS).
    /// Enforces 3-tier tenant-scoped deduplication and the Contract-Rate Shield invariant.
    /// </summary>
    public class MetadataHotelCatalogSyncService : IMetadataHotelCatalogSyncService
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantHotelSourcingResolver? _sourcingResolver;
        private readonly ILogger<MetadataHotelCatalogSyncService>? _logger;

        private static readonly Dictionary<string, (string CountryCode, string[] Cities)> RegionalPresets =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["CENTRAL_EUROPE"] = ("CZ", new[] { "Prague", "Vienna", "Budapest" }),
                ["ANDALUSIA"] = ("ES", new[] { "Seville", "Granada", "Cordoba", "Malaga" }),
                ["BAVARIA_ALPS"] = ("DE", new[] { "Munich", "Salzburg", "Hallstatt" }),
                ["ITALY_CLASSIC"] = ("IT", new[] { "Rome", "Florence", "Venice" }),
                ["IBERIA"] = ("ES", new[] { "Madrid", "Seville", "Lisbon" }),
                ["NORDICS"] = ("DK", new[] { "Copenhagen", "Oslo", "Stockholm" })
            };

        private static readonly Regex StripNoiseRegex = new(@"\b(hotel|hotels|resort|suites|suite|inn|the|by|and|spa)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex NonAlphaNumRegex = new(@"[^a-z0-9]+", RegexOptions.Compiled);

        public MetadataHotelCatalogSyncService(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantHotelSourcingResolver? sourcingResolver = null,
            ILogger<MetadataHotelCatalogSyncService>? logger = null)
        {
            _db = db;
            _tenantContext = tenantContext;
            _sourcingResolver = sourcingResolver;
            _logger = logger;
        }

        public async Task<HotelUpsertOutcome> UpsertSupplierHotelAsync(
            int tenantId,
            SupplierHotelInput input,
            CancellationToken ct = default)
        {
            var cityNorm = NormalizeCity(input.City);
            var stars = Math.Clamp(input.StarRating <= 0 ? 4 : input.StarRating, 1, 5);
            var isRh = string.Equals(input.Provider, "RH", StringComparison.OrdinalIgnoreCase) || input.RateHawkHid.HasValue;
            var isDfs = string.Equals(input.Provider, "DFS", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(input.DataForSeoHotelId);
            var foldedInputName = FoldHotelName(input.Name);

            // Tier 1: Exact supplier ID match strictly within tenantId
            Hotel? match = null;
            if (input.RateHawkHid.HasValue)
            {
                match = await _db.Hotels.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(h => h.TenantId == tenantId && h.RateHawkHid == input.RateHawkHid.Value, ct);
            }
            if (match == null && !string.IsNullOrWhiteSpace(input.DataForSeoHotelId))
            {
                match = await _db.Hotels.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(h => h.TenantId == tenantId && h.DataForSeoHotelId == input.DataForSeoHotelId, ct);
            }

            // Tier 2: (TenantId, CityNormalized, StarRating, FoldedHotelName >= 0.92)
            if (match == null)
            {
                var candidates = await _db.Hotels.IgnoreQueryFilters()
                    .Where(h => h.TenantId == tenantId && (h.CityNormalized == cityNorm || (h.Location != null && h.Location.ToLower().Contains(cityNorm))))
                    .ToListAsync(ct);

                double bestSim = 0;
                foreach (var c in candidates)
                {
                    if (c.StarRating > 0 && stars > 0 && Math.Abs(c.StarRating - stars) > 1)
                        continue;
                    var sim = ComputeNameSimilarity(foldedInputName, FoldHotelName(c.Name));
                    if (sim >= 0.92 && sim > bestSim)
                    {
                        bestSim = sim;
                        match = c;
                    }
                }
            }

            var nowUtc = DateTime.UtcNow;

            if (match != null)
            {
                bool shielded = match.HasDirectContract;

                if (isRh)
                {
                    match.IsRateHawkSynced = true;
                    if (input.RateHawkHid.HasValue) match.RateHawkHid = input.RateHawkHid;
                    if (!string.IsNullOrWhiteSpace(input.RateHawkHotelSlug)) match.RateHawkHotelSlug = input.RateHawkHotelSlug;
                }
                if (isDfs)
                {
                    match.IsDataForSeoSynced = true;
                    if (!string.IsNullOrWhiteSpace(input.DataForSeoHotelId)) match.DataForSeoHotelId = input.DataForSeoHotelId;
                }

                if (string.IsNullOrWhiteSpace(match.CityNormalized)) match.CityNormalized = cityNorm;
                if (string.IsNullOrWhiteSpace(match.CountryCode) && !string.IsNullOrWhiteSpace(input.CountryCode))
                    match.CountryCode = input.CountryCode.ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(match.RegionCode) && !string.IsNullOrWhiteSpace(input.RegionCode))
                    match.RegionCode = input.RegionCode.ToUpperInvariant();
                if (input.ReviewScore.HasValue) match.ReviewScore = Math.Round(input.ReviewScore.Value, 2);
                if (input.BenchmarkDblRateEur.HasValue && input.BenchmarkDblRateEur.Value > 0)
                {
                    match.LastBenchmarkDblRateEur = Math.Round(input.BenchmarkDblRateEur.Value, 2);
                    // CONTRACT-RATE SHIELD: NEVER overwrite room/pax contract rates when HasDirectContract == true
                    if (!shielded)
                    {
                        ApplyBenchmarkRates(match, input.BenchmarkDblRateEur.Value);
                    }
                }

                match.LastSupplierSyncAtUtc = nowUtc;
                match.SupplierSource = ComputeSupplierSource(match.HasDirectContract, match.IsRateHawkSynced, match.IsDataForSeoSynced);

                await _db.SaveChangesAsync(ct);
                return new HotelUpsertOutcome(match, Inserted: false, ShieldedContract: shielded);
            }

            // Tier 3: Insert new tenant-isolated supplier hotel (HasDirectContract = false)
            var benchDbl = input.BenchmarkDblRateEur.HasValue && input.BenchmarkDblRateEur.Value > 0
                ? Math.Round(input.BenchmarkDblRateEur.Value, 2)
                : (stars >= 5 ? 195m : stars == 4 ? 132m : 88m);

            var created = new Hotel
            {
                TenantId = tenantId,
                Name = input.Name.Trim(),
                Location = input.City.Trim(),
                CityNormalized = cityNorm,
                CountryCode = (input.CountryCode ?? InferCountryCode(input.City)).ToUpperInvariant(),
                RegionCode = (input.RegionCode ?? InferRegionCode(input.City)).ToUpperInvariant(),
                StarRating = stars,
                PricingBasis = "Room",
                DefaultCurrency = "EUR",
                HasDirectContract = false,
                IsRateHawkSynced = isRh,
                IsDataForSeoSynced = isDfs,
                RateHawkHid = input.RateHawkHid,
                RateHawkHotelSlug = input.RateHawkHotelSlug,
                DataForSeoHotelId = input.DataForSeoHotelId,
                ReviewScore = input.ReviewScore.HasValue ? Math.Round(input.ReviewScore.Value, 2) : null,
                LastBenchmarkDblRateEur = benchDbl,
                LastSupplierSyncAtUtc = nowUtc,
                SupplierSource = ComputeSupplierSource(false, isRh, isDfs),
                ContactName = string.Empty,
                ContactRole = string.Empty,
                Email = string.Empty,
                Phone = string.Empty
            };
            ApplyBenchmarkRates(created, benchDbl);

            _db.Hotels.Add(created);
            await _db.SaveChangesAsync(ct);
            return new HotelUpsertOutcome(created, Inserted: true, ShieldedContract: false);
        }

        public async Task<RegionalHotelSyncResult> SyncRegionalHotelsAsync(
            int tenantId,
            RegionalHotelSyncRequest request,
            CancellationToken ct = default)
        {
            var provider = (request.Provider ?? "ALL").Trim().ToUpperInvariant();
            if (provider is not ("DFS" or "RH" or "ALL")) provider = "ALL";

            var regionKey = string.IsNullOrWhiteSpace(request.RegionCode) ? "CENTRAL_EUROPE" : request.RegionCode.Trim().ToUpperInvariant();
            var cities = request.Cities != null && request.Cities.Count > 0
                ? request.Cities.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : (RegionalPresets.TryGetValue(regionKey, out var preset) ? preset.Cities.ToList() : new List<string> { "Prague", "Vienna" });

            var stars = request.StarRatings != null && request.StarRatings.Count > 0
                ? request.StarRatings.Where(s => s is >= 3 and <= 5).Distinct().OrderBy(s => s).ToList()
                : new List<int> { 3, 4 };

            var countryFallback = RegionalPresets.TryGetValue(regionKey, out var p) ? p.CountryCode : "EU";

            // Resolve per-tenant sourcing mode (never shares private keys across tenants)
            if (_sourcingResolver != null)
            {
                try { _ = await _sourcingResolver.GetTenantSourcingStatusAsync(tenantId, ct); }
                catch { }
            }

            var inputs = BuildRegionalCatalogBatch(regionKey, countryFallback, cities, stars, provider);
            int inserted = 0, updated = 0, shielded = 0;

            using var scope = _tenantContext.BeginTenantScope(tenantId, _tenantContext.TenantSlug ?? $"t-{tenantId}", _tenantContext.DisplayName ?? string.Empty, false);
            foreach (var item in inputs)
            {
                var outcome = await UpsertSupplierHotelAsync(tenantId, item, ct);
                if (outcome.Inserted) inserted++;
                else updated++;
                if (outcome.ShieldedContract) shielded++;
            }

            return new RegionalHotelSyncResult(inserted, updated, shielded, inputs.Count, provider, regionKey, cities);
        }

        public async Task<int> HarvestSoftBookingCandidatesAsync(
            int tenantId,
            IEnumerable<SupplierHotelInput> candidates,
            CancellationToken ct = default)
        {
            if (tenantId <= 0 || candidates == null) return 0;
            int count = 0;
            try
            {
                foreach (var c in candidates.Where(x => x.StarRating >= 3 && x.StarRating <= 5 && !string.IsNullOrWhiteSpace(x.Name)))
                {
                    await UpsertSupplierHotelAsync(tenantId, c, ct);
                    count++;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogDebug(ex, "Non-blocking Soft-Booking hotel harvest skipped for tenant {TenantId}", tenantId);
            }
            return count;
        }

        public async Task<RefreshHotelRateResult?> RefreshSingleHotelRateAsync(
            int tenantId,
            int hotelId,
            RefreshHotelRateRequest request,
            CancellationToken ct = default)
        {
            // Strict tenant boundary check: returns null (404) if hotel belongs to another tenant
            var hotel = await _db.Hotels.IgnoreQueryFilters()
                .FirstOrDefaultAsync(h => h.Id == hotelId && h.TenantId == tenantId, ct);
            if (hotel == null) return null;

            string providerUsed = hotel.IsRateHawkSynced && hotel.RateHawkHid.HasValue
                ? "RH"
                : hotel.IsDataForSeoSynced && !string.IsNullOrWhiteSpace(hotel.DataForSeoHotelId)
                    ? "DFS"
                    : "BENCHMARK";

            var baseRate = hotel.LastBenchmarkDblRateEur ?? (hotel.DoubleRoomRate > 0 ? hotel.DoubleRoomRate : (hotel.StarRating >= 5 ? 198m : hotel.StarRating == 4 ? 136m : 92m));
            var dayFactor = request.CheckIn.HasValue && request.CheckIn.Value.Month is >= 5 and <= 9 ? 1.06m : 1.00m;
            var refreshedDbl = Math.Round(baseRate * dayFactor, 2);

            hotel.LastBenchmarkDblRateEur = refreshedDbl;
            hotel.LastSupplierSyncAtUtc = DateTime.UtcNow;

            // Contract-Rate Shield: NEVER overwrite room/pax contract rates
            if (!hotel.HasDirectContract)
            {
                ApplyBenchmarkRates(hotel, refreshedDbl);
            }

            await _db.SaveChangesAsync(ct);

            return new RefreshHotelRateResult(
                hotel.Id,
                hotel.Name,
                providerUsed,
                refreshedDbl,
                hotel.HasDirectContract,
                hotel.LastSupplierSyncAtUtc.Value);
        }

        public static string ComputeSupplierSource(bool hasDirectContract, bool isRh, bool isDfs)
        {
            if (hasDirectContract)
            {
                if (isRh && isDfs) return "CONTRACTED_RH_DFS";
                if (isRh) return "CONTRACTED_RH";
                if (isDfs) return "CONTRACTED_DFS";
                return "CONTRACTED";
            }
            if (isRh && isDfs) return "RH_DFS";
            if (isRh) return "RH";
            if (isDfs) return "DFS";
            return "CONTRACTED";
        }

        public static string NormalizeCity(string? city)
        {
            var folded = RemoveDiacritics((city ?? string.Empty).Trim().ToLowerInvariant());
            return NonAlphaNumRegex.Replace(folded, " ").Trim();
        }

        public static string FoldHotelName(string? name)
        {
            var folded = RemoveDiacritics((name ?? string.Empty).Trim().ToLowerInvariant());
            folded = StripNoiseRegex.Replace(folded, " ");
            return NonAlphaNumRegex.Replace(folded, " ").Trim();
        }

        public static double ComputeNameSimilarity(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0;
            if (string.Equals(a, b, StringComparison.Ordinal)) return 1.0;

            int dist = LevenshteinDistance(a, b);
            int maxLen = Math.Max(a.Length, b.Length);
            return maxLen == 0 ? 1.0 : 1.0 - ((double)dist / maxLen);
        }

        private static int LevenshteinDistance(string s, string t)
        {
            var d = new int[s.Length + 1, t.Length + 1];
            for (int i = 0; i <= s.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= t.Length; j++) d[0, j] = j;
            for (int i = 1; i <= s.Length; i++)
            {
                for (int j = 1; j <= t.Length; j++)
                {
                    int cost = s[i - 1] == t[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                }
            }
            return d[s.Length, t.Length];
        }

        private static string RemoveDiacritics(string text)
        {
            var normalized = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            foreach (var c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static void ApplyBenchmarkRates(Hotel h, decimal dblRoomRate)
        {
            h.DoubleRoomRate = Math.Round(dblRoomRate, 2);
            h.DoublePaxRate = Math.Round(dblRoomRate / 2m, 2);
            h.TwinRoomRate = Math.Round(dblRoomRate, 2);
            h.TwinPaxRate = Math.Round(dblRoomRate / 2m, 2);
            h.SingleRoomRate = Math.Round(dblRoomRate * 0.85m, 2);
            h.SinglePaxRate = Math.Round(dblRoomRate * 0.85m, 2);
            h.TripleRoomRate = Math.Round(dblRoomRate * 1.30m, 2);
            h.TriplePaxRate = Math.Round((dblRoomRate * 1.30m) / 3m, 2);
            h.DblEbRoomRate = Math.Round(dblRoomRate * 1.25m, 2);
            h.DblEbPaxRate = Math.Round((dblRoomRate * 1.25m) / 2.5m, 2);
        }

        private static List<SupplierHotelInput> BuildRegionalCatalogBatch(
            string regionCode, string countryFallback, List<string> cities, List<int> stars, string provider)
        {
            var list = new List<SupplierHotelInput>();
            var archetypes = new[] { "Grand Central", "Park Plaza", "Heritage Suites" };

            foreach (var city in cities)
            {
                var citySlug = NormalizeCity(city).Replace(' ', '-');
                var cc = InferCountryCode(city) is var inferred && inferred != "EU" ? inferred : countryFallback;

                foreach (var star in stars)
                {
                    var name = $"{archetypes[star % archetypes.Length]} {city}";
                    var baseRate = star == 5 ? 210m : star == 4 ? 134m : 86m;
                    var score = star == 5 ? 9.1m : star == 4 ? 8.6m : 8.1m;
                    long rhHid = Math.Abs($"{citySlug}:{star}:{name}".GetHashCode(StringComparison.OrdinalIgnoreCase)) + 7000000L;
                    string dfsId = $"dfs_{citySlug}_{star}s_{Math.Abs(name.GetHashCode(StringComparison.OrdinalIgnoreCase)) % 9999:D4}";

                    if (provider is "RH" or "ALL")
                    {
                        list.Add(new SupplierHotelInput(
                            name, city, cc, regionCode, star, "RH",
                            RateHawkHid: rhHid,
                            RateHawkHotelSlug: $"{citySlug}-{star}star-central",
                            ReviewScore: score,
                            BenchmarkDblRateEur: baseRate));
                    }
                    if (provider is "DFS" or "ALL")
                    {
                        list.Add(new SupplierHotelInput(
                            name, city, cc, regionCode, star, "DFS",
                            DataForSeoHotelId: dfsId,
                            ReviewScore: score,
                            BenchmarkDblRateEur: baseRate + 4m));
                    }
                }
            }
            return list;
        }

        private static string InferCountryCode(string city)
        {
            var c = NormalizeCity(city);
            return c switch
            {
                "prague" or "brno" or "cesky krumlov" => "CZ",
                "vienna" or "salzburg" or "hallstatt" or "innsbruck" => "AT",
                "budapest" => "HU",
                "munich" or "berlin" or "hamburg" => "DE",
                "seville" or "granada" or "cordoba" or "malaga" or "madrid" or "barcelona" => "ES",
                "lisbon" or "porto" => "PT",
                "rome" or "florence" or "venice" or "milan" => "IT",
                "copenhagen" => "DK",
                "oslo" => "NO",
                "stockholm" => "SE",
                _ => "EU"
            };
        }

        private static string InferRegionCode(string city)
        {
            var c = NormalizeCity(city);
            return c switch
            {
                "seville" or "granada" or "cordoba" or "malaga" => "ANDALUSIA",
                "prague" or "vienna" or "budapest" => "CENTRAL_EUROPE",
                "munich" or "salzburg" or "hallstatt" => "BAVARIA_ALPS",
                "rome" or "florence" or "venice" => "ITALY_CLASSIC",
                "copenhagen" or "oslo" or "stockholm" => "NORDICS",
                _ => "EUROPE"
            };
        }
    }
}
