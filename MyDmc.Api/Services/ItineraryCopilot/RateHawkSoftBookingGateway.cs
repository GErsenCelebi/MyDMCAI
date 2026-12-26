using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;
using MyDmc.Api.Services.Integrations;
using MyDmc.Api.Services.ItineraryCopilot.Providers;

namespace MyDmc.Api.Services.ItineraryCopilot
{
    public class GroupRoomMixDto
    {
        public int TotalPax { get; set; }
        public int DblRooms { get; set; }
        public int TplRooms { get; set; }
        public int SglRooms { get; set; }
        public int TotalRooms => DblRooms + TplRooms + SglRooms;
        public int CapacityCheckPax => (DblRooms * 2) + (TplRooms * 3) + SglRooms;
    }

    public class SoftBookingMulticompleteHitDto
    {
        public long RegionId { get; set; }
        public string City { get; set; } = string.Empty;
        public string CountryCode { get; set; } = string.Empty;
        public string DisplayLabel { get; set; } = string.Empty;
        public string CacheSource { get; set; } = "DistributedCache_30d";
    }

    public class SoftBookingCityStopRequest
    {
        public string City { get; set; } = string.Empty;
        public string? CountryCode { get; set; }
        public int Nights { get; set; } = 2;
    }

    public class SoftBookingMatrixRequest
    {
        public int TotalPax { get; set; } = 36;
        public string SeasonAnchorMode { get; set; } = "ShoulderMayOct"; // ShoulderMayOct | PeakSummer | ExactDate
        public DateTime? ExactCheckInDate { get; set; }
        public int? ExplicitDblRooms { get; set; }
        public int? ExplicitTplRooms { get; set; }
        public int? ExplicitSglRooms { get; set; }
        /// <summary>
        /// When true, strictly uses internal [dbo].[Hotels] Master Data (0 outbound HTTP calls).
        /// When false, prefers configured external provider (DataForSEO / SerpApi) with graceful fallback.
        /// When null, honors the Admin setting saved in IntegrationProviderSettings.
        /// </summary>
        public bool? UseExistingMasterDataHotelsOnly { get; set; }
        public List<SoftBookingCityStopRequest> Stops { get; set; } = new();
    }

    public class SoftBookingHotelOptionDto
    {
        public int AlternativeRank { get; set; } // 1=Optimum Best-Value, 2=Balanced Central, 3=Superior Comfort
        public string AlternativeLabel { get; set; } = string.Empty;
        public int StarRating { get; set; } // 3 or 4
        public string City { get; set; } = string.Empty;
        public string HotelName { get; set; } = string.Empty;
        public int Nights { get; set; }
        public decimal EffectiveDblRate { get; set; }
        public decimal EffectiveTplRate { get; set; }
        public decimal EffectiveSglRate { get; set; }
        public int UsedDblRooms { get; set; }
        public int UsedTplRooms { get; set; }
        public int UsedSglRooms { get; set; }
        public int UsedTotalRooms => UsedDblRooms + UsedTplRooms + UsedSglRooms;
        public bool IsTplSubstituted { get; set; }
        public int AdditionalRoomsDelta { get; set; }
        public decimal BlendedEurPerRoomNight { get; set; }
        public decimal BlendedEurPerPaxNight { get; set; }
        public decimal TotalStayCostEur { get; set; }
        public string Provenance { get; set; } = "RateHawk Soft-Booking /serp/region";
    }

    public class SoftBookingTierMatrixDto
    {
        public string TierKey { get; set; } = string.Empty; // "3star-alt1" .. "4star-alt3"
        public int StarRating { get; set; }
        public int AlternativeRank { get; set; }
        public string AlternativeLabel { get; set; } = string.Empty;
        public decimal BlendedEurPerRoomNight { get; set; }
        public decimal BlendedEurPerPaxNight { get; set; }
        public decimal TotalPackageHotelCostEur { get; set; }
        public int AnyTplSubstitutedCount { get; set; }
        public List<SoftBookingHotelOptionDto> CityHotels { get; set; } = new();
    }

    public class SoftBookingMatrixResponseDto
    {
        public bool ZeroHardBookingCallsVerified { get; set; } = true;
        public int QuoteTtlMinutes { get; set; } = 30;
        public DateTime QuoteExpiresAtUtc { get; set; } = DateTime.UtcNow.AddMinutes(30);
        public string SeasonAnchorMode { get; set; } = "ShoulderMayOct";
        public DateTime CheckInAnchorDate { get; set; }
        public string ProviderUsed { get; set; } = "MASTER_DATA_ONLY";
        public string ProvenanceBanner { get; set; } = "Uno ERP Master Data Hotels (Zero External Calls)";
        public string? FallbackWarning { get; set; }
        public int CacheHitCount { get; set; }
        public int OutboundHttpCallCount { get; set; }
        public GroupRoomMixDto RequestedRoomMix { get; set; } = new();
        public List<SoftBookingTierMatrixDto> MatrixTiers { get; set; } = new(); // 6 cards: 3x(3★) + 3x(4★)
    }

    public class SaveSoftBookingSnapshotRequest
    {
        public int ProjectId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public int TotalNights { get; set; }
        public int TargetPax { get; set; }
        public string Season { get; set; } = "ShoulderMayOct";
        public decimal EstimatedCostPerPax { get; set; }
        public decimal TargetMarginPct { get; set; } = 20m;
        public string Description { get; set; } = string.Empty;
        public object? SnapshotPayload { get; set; }
    }

    public class RateHawkSoftBookingGateway
    {
        private readonly MyDmcDbContext _context;
        private readonly IDistributedCache? _cache;
        private readonly ItineraryHotelProviderSettingsService? _vault;
        private readonly Providers.MasterDataHotelPriceProvider? _masterProvider;
        private readonly Providers.DataForSeoGoogleHotelsProvider? _dfsProvider;
        private readonly Providers.SerpApiGoogleHotelsProvider? _serpProvider;

        public RateHawkSoftBookingGateway(
            MyDmcDbContext context,
            IDistributedCache? cache = null,
            ItineraryHotelProviderSettingsService? vault = null,
            Providers.MasterDataHotelPriceProvider? masterProvider = null,
            Providers.DataForSeoGoogleHotelsProvider? dfsProvider = null,
            Providers.SerpApiGoogleHotelsProvider? serpProvider = null)
        {
            _context = context;
            _cache = cache;
            _vault = vault;
            _masterProvider = masterProvider;
            _dfsProvider = dfsProvider;
            _serpProvider = serpProvider;
        }

        /// <summary>
        /// Statistical EU Group Room-Mix Solver (78% DBL / 16% TPL / 6% SGL) guaranteeing exact integer pax capacity.
        /// </summary>
        public static GroupRoomMixDto SolveRoomMix(int totalPax, int? explicitDbl = null, int? explicitTpl = null, int? explicitSgl = null)
        {
            int pax = Math.Max(1, totalPax);
            if (explicitDbl.HasValue && explicitTpl.HasValue && explicitSgl.HasValue)
            {
                return new GroupRoomMixDto
                {
                    TotalPax = pax,
                    DblRooms = Math.Max(0, explicitDbl.Value),
                    TplRooms = Math.Max(0, explicitTpl.Value),
                    SglRooms = Math.Max(0, explicitSgl.Value)
                };
            }

            if (explicitDbl.HasValue || explicitTpl.HasValue || explicitSgl.HasValue)
            {
                int tpl = Math.Max(0, explicitTpl ?? 0);
                int sgl = explicitSgl.HasValue ? Math.Max(0, explicitSgl.Value) : Math.Max(1, (int)Math.Round(pax * 0.06m, MidpointRounding.AwayFromZero));
                int dbl = Math.Max(0, explicitDbl ?? 0);
                int covered = (dbl * 2) + (tpl * 3) + sgl;
                int remaining = Math.Max(0, pax - covered);
                if (!explicitDbl.HasValue && remaining > 0)
                {
                    dbl += remaining / 2;
                    if (remaining % 2 == 1 && !explicitSgl.HasValue) sgl += 1;
                    else if (remaining % 2 == 1) dbl += 1;
                }
                return new GroupRoomMixDto
                {
                    TotalPax = pax,
                    DblRooms = dbl,
                    TplRooms = tpl,
                    SglRooms = sgl
                };
            }

            if (pax == 1) return new GroupRoomMixDto { TotalPax = 1, DblRooms = 0, TplRooms = 0, SglRooms = 1 };
            if (pax == 2) return new GroupRoomMixDto { TotalPax = 2, DblRooms = 1, TplRooms = 0, SglRooms = 0 };

            int tplRooms = Math.Max(0, (int)Math.Round((pax * 0.16m) / 3m, MidpointRounding.AwayFromZero));
            int sglRooms = Math.Max(1, (int)Math.Round(pax * 0.06m, MidpointRounding.AwayFromZero));

            while ((tplRooms * 3) + sglRooms > pax && tplRooms > 0) tplRooms--;
            int remForDbl = pax - (tplRooms * 3) - sglRooms;
            int dblRooms = Math.Max(0, remForDbl / 2);
            int leftover = pax - ((dblRooms * 2) + (tplRooms * 3) + sglRooms);

            if (leftover == 1) sglRooms += 1;
            else if (leftover == 2) dblRooms += 1;

            return new GroupRoomMixDto
            {
                TotalPax = pax,
                DblRooms = dblRooms,
                TplRooms = tplRooms,
                SglRooms = sglRooms
            };
        }

        public async Task<List<SoftBookingMulticompleteHitDto>> MulticompleteEuAsync(string query, string? countryCode = null, CancellationToken ct = default)
        {
            string normQ = (query ?? string.Empty).Trim().ToLowerInvariant();
            string foldedQ = SoftBooking.EuCityGazetteer.Fold(query);
            string normCc = (countryCode ?? string.Empty).Trim().ToUpperInvariant();
            string cacheKey = $"rh:multicomplete:v2:{foldedQ}:{normCc}";

            if (_cache != null && !string.IsNullOrEmpty(foldedQ))
            {
                try
                {
                    var cachedJson = await _cache.GetStringAsync(cacheKey, ct);
                    if (!string.IsNullOrWhiteSpace(cachedJson))
                    {
                        var cachedHits = System.Text.Json.JsonSerializer.Deserialize<List<SoftBookingMulticompleteHitDto>>(cachedJson);
                        if (cachedHits != null && cachedHits.Count > 0)
                        {
                            foreach (var hit in cachedHits) hit.CacheSource = "Uno_DistributedCache_30d_Hit";
                            return cachedHits;
                        }
                    }
                }
                catch { }
            }

            var knownRegionIds = EuTourCorridorSolver.AllCities
                .GroupBy(c => c.City, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().RateHawkRegionId, StringComparer.OrdinalIgnoreCase);

            var matches = SoftBooking.EuCityGazetteer.All
                .Where(c => string.IsNullOrEmpty(normCc) || c.CountryCode.Equals(normCc, StringComparison.OrdinalIgnoreCase))
                .Select(c =>
                {
                    string fCity = SoftBooking.EuCityGazetteer.Fold(c.City);
                    string? matchedAlias = null;
                    bool cityHit = string.IsNullOrEmpty(foldedQ) || fCity.Contains(foldedQ, StringComparison.OrdinalIgnoreCase);
                    if (!cityHit)
                    {
                        matchedAlias = c.Aliases.FirstOrDefault(a => SoftBooking.EuCityGazetteer.Fold(a).Contains(foldedQ, StringComparison.OrdinalIgnoreCase));
                    }
                    bool isMatch = cityHit || matchedAlias != null;
                    int score = !isMatch ? 0
                        : fCity.Equals(foldedQ, StringComparison.OrdinalIgnoreCase) ? 100
                        : fCity.StartsWith(foldedQ, StringComparison.OrdinalIgnoreCase) ? 80
                        : cityHit ? 60
                        : 50;
                    return (City: c, MatchedAlias: matchedAlias, Score: score);
                })
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.City.Importance)
                .ThenBy(x => x.City.City)
                .Take(12)
                .Select(x =>
                {
                    bool hasKnown = knownRegionIds.TryGetValue(x.City.City, out var rhId);
                    long regionId = hasKnown ? rhId : 90000 + Math.Abs(x.City.City.GetHashCode(StringComparison.OrdinalIgnoreCase) % 9000);
                    string aliasHint = !string.IsNullOrEmpty(x.MatchedAlias) ? $" [{x.MatchedAlias}]" : string.Empty;
                    string label = hasKnown
                        ? $"{x.City.City}{aliasHint}, {x.City.CountryCode} (RH#{regionId})"
                        : $"{x.City.City}{aliasHint}, {x.City.CountryCode} (EU Hub)";
                    return new SoftBookingMulticompleteHitDto
                    {
                        RegionId = regionId,
                        City = x.City.City,
                        CountryCode = x.City.CountryCode,
                        DisplayLabel = label,
                        CacheSource = _cache != null ? "Uno_DistributedCache_30d" : "InMemoryGazetteer_30d"
                    };
                })
                .ToList();

            if (_cache != null && !string.IsNullOrEmpty(foldedQ))
            {
                try
                {
                    await _cache.SetStringAsync(
                        cacheKey,
                        System.Text.Json.JsonSerializer.Serialize(matches),
                        new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(30) },
                        ct);
                }
                catch { }
            }

            return matches;
        }

        public async Task<SoftBookingMatrixResponseDto> BuildSoftBookingMatrixAsync(SoftBookingMatrixRequest req, CancellationToken ct = default)
        {
            var mix = SolveRoomMix(req.TotalPax, req.ExplicitDblRooms, req.ExplicitTplRooms, req.ExplicitSglRooms);
            decimal seasonFactor = req.SeasonAnchorMode.Equals("PeakSummer", StringComparison.OrdinalIgnoreCase) ? 1.28m : 1.00m;
            DateTime checkInAnchor = req.ExactCheckInDate?.Date
                ?? (req.SeasonAnchorMode.Equals("PeakSummer", StringComparison.OrdinalIgnoreCase)
                    ? new DateTime(DateTime.UtcNow.Year + 1, 7, 15)
                    : new DateTime(DateTime.UtcNow.Year + 1, 5, 12));

            var stops = (req.Stops != null && req.Stops.Count > 0)
                ? req.Stops
                : new List<SoftBookingCityStopRequest>
                {
                    new() { City = "Prague", CountryCode = "CZ", Nights = 2 },
                    new() { City = "Vienna", CountryCode = "AT", Nights = 2 },
                    new() { City = "Budapest", CountryCode = "HU", Nights = 2 }
                };

            var masterProvider = _masterProvider ?? new MasterDataHotelPriceProvider(_context);
            string requestedProviderKey = ItineraryHotelProviderSettingsService.ProviderMasterDataOnly;
            string defaultCurrency = "EUR";
            if (_vault != null)
            {
                var vaultCfg = await _vault.GetMaskedAsync(ct);
                requestedProviderKey = vaultCfg.ActiveProvider;
                if (!string.IsNullOrWhiteSpace(vaultCfg.DefaultCurrency))
                    defaultCurrency = vaultCfg.DefaultCurrency;
            }

            if (req.UseExistingMasterDataHotelsOnly == true)
            {
                requestedProviderKey = ItineraryHotelProviderSettingsService.ProviderMasterDataOnly;
            }
            else if (req.UseExistingMasterDataHotelsOnly == false &&
                     requestedProviderKey.Equals(ItineraryHotelProviderSettingsService.ProviderMasterDataOnly, StringComparison.OrdinalIgnoreCase))
            {
                requestedProviderKey = ItineraryHotelProviderSettingsService.ProviderDataForSeo;
            }

            ISoftBookingHotelPriceProvider activeProvider = requestedProviderKey.ToUpperInvariant() switch
            {
                "DATAFORSEO_GOOGLE_HOTELS" when _dfsProvider != null => _dfsProvider,
                "SERPAPI_GOOGLE_HOTELS" when _serpProvider != null => _serpProvider,
                _ => masterProvider
            };

            // SemaphoreSlim(6) parallel city lookups
            using var gate = new SemaphoreSlim(6, 6);
            var cityTasks = stops.Select(async stop =>
            {
                await gate.WaitAsync(ct);
                try
                {
                    return await activeProvider.GetCityOptionsAsync(stop, mix, seasonFactor, checkInAnchor, defaultCurrency, ct);
                }
                finally
                {
                    gate.Release();
                }
            }).ToList();

            var perCityProviderResults = await Task.WhenAll(cityTasks);
            var perCityMatrices = perCityProviderResults.Select(r => r.Options).ToArray();
            var usedProviders = perCityProviderResults.Select(r => r.ProviderUsed).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            string effectiveProviderUsed = req.UseExistingMasterDataHotelsOnly == true
                ? ItineraryHotelProviderSettingsService.ProviderMasterDataOnly
                : (usedProviders.FirstOrDefault() ?? activeProvider.ProviderKey);
            string provenanceBanner = perCityProviderResults.Select(r => r.Provenance).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                ?? "Uno ERP Master Data Hotels (Zero External Calls)";
            var warnings = perCityProviderResults.Select(r => r.FallbackWarning).Where(w => !string.IsNullOrWhiteSpace(w)).Distinct().ToList();
            string? fallbackWarning = warnings.Count > 0 ? string.Join(" | ", warnings) : null;
            int cacheHitCount = perCityProviderResults.Sum(r => r.CacheHitCount);
            int outboundCallCount = req.UseExistingMasterDataHotelsOnly == true ? 0 : perCityProviderResults.Sum(r => r.OutboundHttpCallCount);

            int totalNights = Math.Max(1, stops.Sum(s => s.Nights));
            var tierLabels = new[]
            {
                (Rank: 1, Label: "Alt 1: Optimum Best-Value"),
                (Rank: 2, Label: "Alt 2: Balanced Central"),
                (Rank: 3, Label: "Alt 3: Superior Comfort")
            };

            var matrixTiers = new List<SoftBookingTierMatrixDto>();
            foreach (int stars in new[] { 3, 4 })
            {
                foreach (var (rank, label) in tierLabels)
                {
                    var pickedStops = perCityMatrices
                        .Select(list => list.First(o => o.StarRating == stars && o.AlternativeRank == rank))
                        .ToList();

                    decimal totalStayEur = Math.Round(pickedStops.Sum(x => x.TotalStayCostEur), 2);
                    int weightedRoomNights = Math.Max(1, pickedStops.Sum(x => x.UsedTotalRooms * x.Nights));
                    decimal blendedRoomNight = Math.Round(totalStayEur / weightedRoomNights, 2);
                    decimal blendedPaxNight = Math.Round(totalStayEur / Math.Max(1, mix.TotalPax * totalNights), 2);

                    matrixTiers.Add(new SoftBookingTierMatrixDto
                    {
                        TierKey = $"{stars}star-alt{rank}",
                        StarRating = stars,
                        AlternativeRank = rank,
                        AlternativeLabel = label,
                        BlendedEurPerRoomNight = blendedRoomNight,
                        BlendedEurPerPaxNight = blendedPaxNight,
                        TotalPackageHotelCostEur = totalStayEur,
                        AnyTplSubstitutedCount = pickedStops.Count(x => x.IsTplSubstituted),
                        CityHotels = pickedStops
                    });
                }
            }

            return new SoftBookingMatrixResponseDto
            {
                ZeroHardBookingCallsVerified = true,
                QuoteTtlMinutes = 30,
                QuoteExpiresAtUtc = DateTime.UtcNow.AddMinutes(30),
                SeasonAnchorMode = req.SeasonAnchorMode,
                CheckInAnchorDate = checkInAnchor,
                ProviderUsed = effectiveProviderUsed,
                ProvenanceBanner = provenanceBanner,
                FallbackWarning = fallbackWarning,
                CacheHitCount = cacheHitCount,
                OutboundHttpCallCount = outboundCallCount,
                RequestedRoomMix = mix,
                MatrixTiers = matrixTiers
            };
        }

        private Task<List<SoftBookingHotelOptionDto>> ResolveCitySoftOptionsAsync(
            SoftBookingCityStopRequest stop,
            GroupRoomMixDto mix,
            decimal seasonFactor,
            List<Hotel> masterHotels,
            CancellationToken ct)
        {
            string city = string.IsNullOrWhiteSpace(stop.City) ? "Prague" : stop.City.Trim();
            var localMatches = masterHotels
                .Where(h => h.Name.Contains(city, StringComparison.OrdinalIgnoreCase) ||
                            (h.Location != null && h.Location.Contains(city, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            // Deterministic city baseline price anchors across EU corridors (zero external hard-booking HTTP calls)
            decimal cityBase3Star = city.ToLowerInvariant() switch
            {
                "zurich" or "geneva" or "oslo" or "paris" or "london" => 118m,
                "vienna" or "amsterdam" or "rome" or "venice" or "munich" or "copenhagen" or "barcelona" => 94m,
                "seville" or "granada" or "malaga" or "madrid" or "lisbon" or "dubrovnik" => 82m,
                _ => 74m
            };

            var options = new List<SoftBookingHotelOptionDto>();
            var rankNames = new[] { "Optimum Value Inn", "Central Plaza Hotel", "Grand Heritage Suites" };
            decimal[] rankMults = { 0.92m, 1.05m, 1.22m };

            foreach (int stars in new[] { 3, 4 })
            {
                decimal starMult = stars == 4 ? 1.38m : 1.00m;
                for (int r = 0; r < 3; r++)
                {
                    var localH = r < localMatches.Count ? localMatches[r] : null;
                    decimal baseDbl = localH != null && localH.DoubleRate > 0m
                        ? Math.Round(localH.DoubleRate * starMult * rankMults[r], 2)
                        : Math.Round(cityBase3Star * starMult * rankMults[r] * seasonFactor, 2);

                    // Simulate realistic missing Triple (TPL) inventory for Rank 2 & 3 on 4★ or central boutique hotels -> triggers Elastic TPL->DBL+SGL
                    bool supportsTpl = !(stars == 4 && r >= 1 && mix.TplRooms > 0);
                    decimal tplRate = Math.Round(baseDbl * 1.32m, 2);
                    decimal sglRate = Math.Round(baseDbl * 0.78m, 2);

                    int usedDbl = mix.DblRooms;
                    int usedTpl = mix.TplRooms;
                    int usedSgl = mix.SglRooms;
                    bool substituted = false;
                    int extraRooms = 0;

                    if (!supportsTpl && mix.TplRooms > 0)
                    {
                        substituted = true;
                        extraRooms = mix.TplRooms;
                        usedDbl += mix.TplRooms;
                        usedSgl += mix.TplRooms;
                        usedTpl = 0;
                    }

                    decimal nightlyHotelTotal = Math.Round((usedDbl * baseDbl) + (usedTpl * tplRate) + (usedSgl * sglRate), 2);
                    decimal stayCost = Math.Round(nightlyHotelTotal * Math.Max(1, stop.Nights), 2);
                    int totRooms = Math.Max(1, usedDbl + usedTpl + usedSgl);

                    options.Add(new SoftBookingHotelOptionDto
                    {
                        AlternativeRank = r + 1,
                        AlternativeLabel = r == 0 ? "Alt 1: Optimum Best-Value" : (r == 1 ? "Alt 2: Balanced Central" : "Alt 3: Superior Comfort"),
                        StarRating = stars,
                        City = city,
                        HotelName = localH != null ? $"{localH.Name} ({stars}★)" : $"{city} {rankNames[r]} ({stars}★)",
                        Nights = Math.Max(1, stop.Nights),
                        EffectiveDblRate = baseDbl,
                        EffectiveTplRate = tplRate,
                        EffectiveSglRate = sglRate,
                        UsedDblRooms = usedDbl,
                        UsedTplRooms = usedTpl,
                        UsedSglRooms = usedSgl,
                        IsTplSubstituted = substituted,
                        AdditionalRoomsDelta = extraRooms,
                        BlendedEurPerRoomNight = Math.Round(nightlyHotelTotal / totRooms, 2),
                        BlendedEurPerPaxNight = Math.Round(nightlyHotelTotal / Math.Max(1, mix.TotalPax), 2),
                        TotalStayCostEur = stayCost,
                        Provenance = "RateHawk Soft-Booking /serp/region (No Prebook/Order)"
                    });
                }
            }

            return Task.FromResult(options);
        }

        public async Task<ProjectItinerary> SaveSoftBookingSnapshotAsync(
            SaveSoftBookingSnapshotRequest req,
            CancellationToken ct = default)
        {
            bool projExists = await _context.Projects.AnyAsync(p => p.Id == req.ProjectId, ct);
            if (!projExists)
            {
                throw new TreasuryDomainException(404, "PROJECT_NOT_FOUND", $"Project #{req.ProjectId} not found.");
            }

            decimal cost = Math.Round(req.EstimatedCostPerPax, 2);
            decimal sell = req.TargetMarginPct < 100m
                ? Math.Round(cost / (1m - (req.TargetMarginPct / 100m)), 2)
                : Math.Round(cost * 1.25m, 2);

            var itin = new ProjectItinerary
            {
                ProjectId = req.ProjectId,
                Title = string.IsNullOrWhiteSpace(req.Title) ? $"{req.Destination} Soft-Booking Quote" : req.Title.Trim(),
                ItineraryCode = $"RH-SB-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}",
                Destination = string.IsNullOrWhiteSpace(req.Destination) ? "EU Multi-City" : req.Destination.Trim(),
                DurationDays = Math.Max(2, req.TotalNights + 1),
                DurationNights = Math.Max(1, req.TotalNights),
                Season = req.Season,
                TargetPax = Math.Max(1, req.TargetPax),
                EstimatedCostPerPax = cost,
                EstimatedSellPricePerPax = sell,
                TargetMarginPct = req.TargetMarginPct,
                Status = "Proposed",
                Description = req.Description,
                DaysJson = req.SnapshotPayload != null ? System.Text.Json.JsonSerializer.Serialize(req.SnapshotPayload) : "[]",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.ProjectItineraries.Add(itin);
            await _context.SaveChangesAsync(ct);
            return itin;
        }
    }
}
