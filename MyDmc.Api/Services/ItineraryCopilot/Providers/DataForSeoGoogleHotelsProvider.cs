using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using MyDmc.Api.Services.Integrations;
using MyDmc.Api.Services.ItineraryCopilot.SoftBooking;

namespace MyDmc.Api.Services.ItineraryCopilot.Providers
{
    internal class CachedDataForSeoCityHotel
    {
        public string HotelIdentifier { get; set; } = string.Empty;
        public string HotelName { get; set; } = string.Empty;
        public int Stars { get; set; }
        public decimal PriceEur { get; set; }
        public double? ReviewScore { get; set; }
        public int? ReviewVotes { get; set; }
    }

    /// <summary>
    /// Read-only live market availability & pricing provider via DataForSEO Google Hotels Live API (Sprint 16 #162 AC-02/AC-03).
    /// Strictly caches per city/country/checkIn/nights for 24h in Uno_DistributedCache and gracefully falls back to MasterData on 40104/429/timeout.
    /// </summary>
    public class DataForSeoGoogleHotelsProvider : ISoftBookingHotelPriceProvider
    {
        private readonly HttpClient _http;
        private readonly IDistributedCache? _cache;
        private readonly ItineraryHotelProviderSettingsService _vault;
        private readonly MasterDataHotelPriceProvider _fallback;

        public DataForSeoGoogleHotelsProvider(
            HttpClient http,
            IDistributedCache? cache,
            ItineraryHotelProviderSettingsService vault,
            MasterDataHotelPriceProvider fallback)
        {
            _http = http;
            _cache = cache;
            _vault = vault;
            _fallback = fallback;
        }

        public string ProviderKey => "DATAFORSEO_GOOGLE_HOTELS";

        public static string BuildCacheKey(string city, string countryCode, DateTime checkInDate, int nights) =>
            $"itn:hotels:dfs:{city.Trim().ToLowerInvariant()}:{(countryCode ?? "EU").Trim().ToUpperInvariant()}:{checkInDate:yyyy-MM-dd}:{nights}";

        public async Task<ProviderStopOptionsResult> GetCityOptionsAsync(
            SoftBookingCityStopRequest stop,
            GroupRoomMixDto mix,
            decimal seasonFactor,
            DateTime checkInDate,
            string currency,
            CancellationToken ct = default)
        {
            string city = string.IsNullOrWhiteSpace(stop.City) ? "Prague" : stop.City.Trim();
            string countryCode = string.IsNullOrWhiteSpace(stop.CountryCode) ? "EU" : stop.CountryCode.Trim().ToUpperInvariant();
            int nights = Math.Max(1, stop.Nights);
            string cacheKey = BuildCacheKey(city, countryCode, checkInDate, nights);

            var vaultCfg = await _vault.GetMaskedAsync(ct);
            int cacheHours = Math.Clamp(vaultCfg.CacheTtlHours <= 0 ? 24 : vaultCfg.CacheTtlHours, 1, 168);

            if (_cache != null)
            {
                try
                {
                    var cachedJson = await _cache.GetStringAsync(cacheKey, ct);
                    if (!string.IsNullOrWhiteSpace(cachedJson))
                    {
                        var cachedItems = JsonSerializer.Deserialize<List<CachedDataForSeoCityHotel>>(cachedJson);
                        if (cachedItems != null && cachedItems.Count > 0)
                        {
                            return new ProviderStopOptionsResult
                            {
                                ProviderUsed = ProviderKey,
                                Provenance = "Live Google Hotels via DataForSEO (24h Cached • Zero Booking Commitment)",
                                CacheHitCount = 1,
                                OutboundHttpCallCount = 0,
                                Options = MapItemsToMatrixOptions(city, nights, mix, cachedItems)
                            };
                        }
                    }
                }
                catch { }
            }

            var (login, password) = await _vault.GetDecryptedCredentialsAsync(ct);
            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
            {
                var fb = await _fallback.GetCityOptionsAsync(stop, mix, seasonFactor, checkInDate, currency, ct);
                fb.FallbackWarning = "DataForSEO credentials not configured — served from Master Data Hotels.";
                return fb;
            }

            try
            {
                string countryName = EuCityGazetteer.FindFuzzy(city)?.Country ?? countryCode;
                string endpoint = $"{vaultCfg.BaseUrl.TrimEnd('/')}/v3/business_data/google/hotel_searches/live";
                var payload = new[]
                {
                    new Dictionary<string, object>
                    {
                        ["keyword"] = $"{city}, {countryName}",
                        ["location_name"] = countryName,
                        ["language_code"] = string.IsNullOrWhiteSpace(vaultCfg.DefaultLanguage) ? "en" : vaultCfg.DefaultLanguage,
                        ["currency"] = string.IsNullOrWhiteSpace(currency) ? vaultCfg.DefaultCurrency : currency,
                        ["check_in"] = checkInDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["check_out"] = checkInDate.AddDays(nights).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["adults"] = 2,
                        ["stars"] = new[] { 3, 4 },
                        ["sort_by"] = "lowest_price",
                        ["depth"] = 30
                    }
                };

                using var msg = new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                msg.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{login}:{password}")));

                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(25));
                using var resp = await _http.SendAsync(msg, cts.Token);
                string body = await resp.Content.ReadAsStringAsync(cts.Token);

                if (!resp.IsSuccessStatusCode)
                {
                    var fb = await _fallback.GetCityOptionsAsync(stop, mix, seasonFactor, checkInDate, currency, ct);
                    fb.OutboundHttpCallCount = 1;
                    fb.FallbackWarning = $"DataForSEO returned HTTP {(int)resp.StatusCode} — served from Master Data Hotels.";
                    return fb;
                }

                var (items, statusCode, statusMsg) = ParseLiveSearchResponse(body);
                if (statusCode == 40104)
                {
                    var fb = await _fallback.GetCityOptionsAsync(stop, mix, seasonFactor, checkInDate, currency, ct);
                    fb.OutboundHttpCallCount = 1;
                    fb.FallbackWarning = "DataForSEO returned 40104 (Account Verification Pending) — served from Master Data Hotels.";
                    return fb;
                }
                if (items.Count == 0 || (statusCode.HasValue && statusCode.Value != 20000))
                {
                    var fb = await _fallback.GetCityOptionsAsync(stop, mix, seasonFactor, checkInDate, currency, ct);
                    fb.OutboundHttpCallCount = 1;
                    fb.FallbackWarning = $"DataForSEO status {statusCode?.ToString() ?? "Empty"} ({statusMsg ?? "no live items"}) — served from Master Data Hotels.";
                    return fb;
                }

                if (_cache != null)
                {
                    try
                    {
                        await _cache.SetStringAsync(
                            cacheKey,
                            JsonSerializer.Serialize(items),
                            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(cacheHours) },
                            ct);
                    }
                    catch { }
                }

                return new ProviderStopOptionsResult
                {
                    ProviderUsed = ProviderKey,
                    Provenance = "Live Google Hotels via DataForSEO (24h Cached • Zero Booking Commitment)",
                    CacheHitCount = 0,
                    OutboundHttpCallCount = 1,
                    Options = MapItemsToMatrixOptions(city, nights, mix, items)
                };
            }
            catch (Exception ex)
            {
                var fb = await _fallback.GetCityOptionsAsync(stop, mix, seasonFactor, checkInDate, currency, ct);
                fb.OutboundHttpCallCount = 1;
                fb.FallbackWarning = $"DataForSEO unreachable ({ex.Message}) — served from Master Data Hotels.";
                return fb;
            }
        }

        public async Task<object> GetHotelDetailsAsync(HotelDetailsLookupRequest req, CancellationToken ct = default)
        {
            var vaultCfg = await _vault.GetMaskedAsync(ct);
            var (login, password) = await _vault.GetDecryptedCredentialsAsync(ct);
            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
            {
                return new
                {
                    provider = ProviderKey,
                    hotelName = req.HotelName,
                    city = req.City,
                    fallback = true,
                    message = "DataForSEO credentials not configured for deep hotel_info lookup."
                };
            }

            try
            {
                var checkIn = (req.CheckInDate ?? DateTime.UtcNow.Date.AddDays(45)).Date;
                string country = EuCityGazetteer.FindFuzzy(req.City)?.Country ?? (req.CountryCode ?? "Czech Republic");
                string url = $"{vaultCfg.BaseUrl.TrimEnd('/')}/v3/business_data/google/hotel_info/live/advanced";
                var payload = new[]
                {
                    new Dictionary<string, object>
                    {
                        ["hotel_identifier"] = req.HotelIdentifier,
                        ["keyword"] = $"{req.HotelName}, {req.City}",
                        ["location_name"] = country,
                        ["language_code"] = vaultCfg.DefaultLanguage,
                        ["currency"] = vaultCfg.DefaultCurrency,
                        ["check_in"] = checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["check_out"] = checkIn.AddDays(Math.Max(1, req.Nights)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["adults"] = 2
                    }
                };
                using var msg = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                msg.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{login}:{password}")));
                using var resp = await _http.SendAsync(msg, ct);
                string body = await resp.Content.ReadAsStringAsync(ct);
                return new { provider = ProviderKey, httpStatus = (int)resp.StatusCode, rawResultLength = body.Length, hotelName = req.HotelName, city = req.City };
            }
            catch (Exception ex)
            {
                return new { provider = ProviderKey, fallback = true, error = ex.Message };
            }
        }

        internal static (List<CachedDataForSeoCityHotel> Items, int? StatusCode, string? StatusMessage) ParseLiveSearchResponse(string json)
        {
            var items = new List<CachedDataForSeoCityHotel>();
            int? code = null;
            string? msg = null;

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("status_code", out var rsc)) code = rsc.GetInt32();
            if (root.TryGetProperty("status_message", out var rsm)) msg = rsm.GetString();

            if (!root.TryGetProperty("tasks", out var tasks) || tasks.ValueKind != JsonValueKind.Array || tasks.GetArrayLength() == 0)
            {
                return (items, code, msg);
            }

            var t0 = tasks[0];
            if (t0.TryGetProperty("status_code", out var tsc)) code = tsc.GetInt32();
            if (t0.TryGetProperty("status_message", out var tsm)) msg = tsm.GetString();
            if (code != 20000) return (items, code, msg);

            if (!t0.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array)
                return (items, code, msg);

            foreach (var r in results.EnumerateArray())
            {
                if (!r.TryGetProperty("items", out var rawItems) || rawItems.ValueKind != JsonValueKind.Array) continue;
                foreach (var it in rawItems.EnumerateArray())
                {
                    int stars = (int)(SoftBooking.SerpApiGoogleHotelsProvider.GetDecimal(it, "stars") ?? 0);
                    if (stars != 3 && stars != 4) continue;
                    decimal? price = SoftBooking.SerpApiGoogleHotelsProvider.GetDecimal(it, "prices", "price");
                    if (!price.HasValue || price.Value <= 0m) continue;

                    items.Add(new CachedDataForSeoCityHotel
                    {
                        HotelIdentifier = SoftBooking.SerpApiGoogleHotelsProvider.GetString(it, "hotel_identifier") ?? string.Empty,
                        HotelName = SoftBooking.SerpApiGoogleHotelsProvider.GetString(it, "title") ?? "Google Hotel",
                        Stars = stars,
                        PriceEur = Math.Round(price.Value, 2),
                        ReviewScore = (double?)SoftBooking.SerpApiGoogleHotelsProvider.GetDecimal(it, "reviews", "value"),
                        ReviewVotes = (int?)SoftBooking.SerpApiGoogleHotelsProvider.GetDecimal(it, "reviews", "votes_count")
                    });
                }
            }

            return (items, code, msg);
        }

        private static List<SoftBookingHotelOptionDto> MapItemsToMatrixOptions(
            string city,
            int nights,
            GroupRoomMixDto mix,
            List<CachedDataForSeoCityHotel> items)
        {
            var rankLabels = new[] { "Alt 1: Optimum Best-Value", "Alt 2: Balanced Central", "Alt 3: Superior Comfort" };
            var result = new List<SoftBookingHotelOptionDto>();

            foreach (int stars in new[] { 3, 4 })
            {
                var pool = items.Where(i => i.Stars == stars).OrderBy(i => i.PriceEur).ToList();
                if (pool.Count == 0) pool = items.OrderBy(i => i.PriceEur).ToList();

                for (int r = 0; r < 3; r++)
                {
                    var hit = pool.Count > 0 ? pool[Math.Min(r, pool.Count - 1)] : new CachedDataForSeoCityHotel { HotelName = $"{city} Google Hotel", PriceEur = stars == 4 ? 125m : 85m, Stars = stars };
                    decimal dbl = Math.Round(hit.PriceEur * (r == 1 && pool.Count == 1 ? 1.12m : (r == 2 && pool.Count < 3 ? 1.24m : 1.00m)), 2);
                    decimal sgl = Math.Round(dbl * 0.80m, 2);
                    decimal tpl = Math.Round(dbl * 1.30m, 2);

                    bool supportsTpl = !(stars == 4 && r >= 1 && mix.TplRooms > 0);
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

                    decimal nightlyHotelTotal = Math.Round((usedDbl * dbl) + (usedTpl * tpl) + (usedSgl * sgl), 2);
                    int totRooms = Math.Max(1, usedDbl + usedTpl + usedSgl);
                    result.Add(new SoftBookingHotelOptionDto
                    {
                        AlternativeRank = r + 1,
                        AlternativeLabel = rankLabels[r],
                        StarRating = stars,
                        City = city,
                        HotelName = $"{hit.HotelName} ({stars}★)",
                        Nights = nights,
                        EffectiveDblRate = dbl,
                        EffectiveTplRate = tpl,
                        EffectiveSglRate = sgl,
                        UsedDblRooms = usedDbl,
                        UsedTplRooms = usedTpl,
                        UsedSglRooms = usedSgl,
                        IsTplSubstituted = substituted,
                        AdditionalRoomsDelta = extraRooms,
                        BlendedEurPerRoomNight = Math.Round(nightlyHotelTotal / totRooms, 2),
                        BlendedEurPerPaxNight = Math.Round(nightlyHotelTotal / Math.Max(1, mix.TotalPax), 2),
                        TotalStayCostEur = Math.Round(nightlyHotelTotal * nights, 2),
                        Provenance = "Live Google Hotels via DataForSEO (24h Cached • Zero Booking Commitment)"
                    });
                }
            }

            return result;
        }
    }
}
