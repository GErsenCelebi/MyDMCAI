using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Data;
using MyDmc.Api.Services.Integrations;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services.ItineraryCopilot.SoftBooking
{
    /// <summary>
    /// Soft-booking hotel price provider configuration (section "HotelPricing" in appsettings / user-secrets / env vars).
    /// Secrets are NEVER stored in source: use `dotnet user-secrets set "HotelPricing:SerpApi:ApiKey" "..."` locally
    /// and environment variables (HotelPricing__SerpApi__ApiKey) on the hosting panel.
    /// </summary>
    public class HotelPricingOptions
    {
        public string Provider { get; set; } = "SerpApi";          // SerpApi | DataForSEO | MasterDataOnly
        public string Currency { get; set; } = "EUR";
        public string Language { get; set; } = "en";
        public int CacheHours { get; set; } = 24;
        public int MaxCandidatesPerSearch { get; set; } = 12;
        public int TimeoutSeconds { get; set; } = 25;
        /// <summary>Single = Double × factor; Triple = Double × factor (Google Hotels returns per-room prices for 2 adults).</summary>
        public decimal SingleRateFactor { get; set; } = 0.85m;
        public decimal TripleRateFactor { get; set; } = 1.30m;
        public string SerpApiKey { get; set; } = string.Empty;
        public string DataForSeoLogin { get; set; } = string.Empty;
        public string DataForSeoPassword { get; set; } = string.Empty;

        public static HotelPricingOptions FromConfiguration(IConfiguration cfg)
        {
            var o = new HotelPricingOptions();
            var s = cfg.GetSection("HotelPricing");
            o.Provider = s["Provider"] ?? o.Provider;
            o.Currency = s["Currency"] ?? o.Currency;
            o.Language = s["Language"] ?? o.Language;
            if (int.TryParse(s["CacheHours"], out var ch)) o.CacheHours = ch;
            if (int.TryParse(s["MaxCandidatesPerSearch"], out var mc)) o.MaxCandidatesPerSearch = mc;
            if (int.TryParse(s["TimeoutSeconds"], out var ts)) o.TimeoutSeconds = ts;
            if (decimal.TryParse(s["SingleRateFactor"], NumberStyles.Any, CultureInfo.InvariantCulture, out var sf)) o.SingleRateFactor = sf;
            if (decimal.TryParse(s["TripleRateFactor"], NumberStyles.Any, CultureInfo.InvariantCulture, out var tf)) o.TripleRateFactor = tf;
            o.SerpApiKey = s["SerpApi:ApiKey"] ?? cfg["SERPAPI_API_KEY"] ?? string.Empty;
            o.DataForSeoLogin = s["DataForSEO:Login"] ?? cfg["DATAFORSEO_LOGIN"] ?? string.Empty;
            o.DataForSeoPassword = s["DataForSEO:Password"] ?? cfg["DATAFORSEO_PASSWORD"] ?? string.Empty;
            return o;
        }
    }

    public class HotelSearchOutcome
    {
        public List<HotelPriceCandidate> Candidates { get; set; } = new();
        public string Provider { get; set; } = string.Empty;
        public bool FromCache { get; set; }
        public string? Error { get; set; }
    }

    public interface IHotelPriceProvider
    {
        string Name { get; }
        bool IsConfigured { get; }
        Task<HotelSearchOutcome> SearchAsync(HotelStayRequest request, CancellationToken ct);
    }

    /// <summary>Google Hotels market prices via SerpApi (engine=google_hotels). Read-only: no booking, no liability.</summary>
    public class SerpApiGoogleHotelsProvider : IHotelPriceProvider
    {
        private readonly HttpClient _http;
        private readonly HotelPricingOptions _opt;
        private readonly ILogger? _log;
        public SerpApiGoogleHotelsProvider(HttpClient http, HotelPricingOptions opt, ILogger? log = null) { _http = http; _opt = opt; _log = log; }

        public string Name => "SerpApi-GoogleHotels";
        public bool IsConfigured => !string.IsNullOrWhiteSpace(_opt.SerpApiKey);

        public async Task<HotelSearchOutcome> SearchAsync(HotelStayRequest req, CancellationToken ct)
        {
            var outcome = new HotelSearchOutcome { Provider = Name };
            if (!IsConfigured) { outcome.Error = "SerpApi API key is not configured (HotelPricing:SerpApi:ApiKey)."; return outcome; }

            string country = EuCityGazetteer.FindExact(req.City)?.Country ?? req.CountryCode;
            var qs = new Dictionary<string, string>
            {
                ["engine"] = "google_hotels",
                ["q"] = $"{req.StarRating} star hotels in {req.City}, {country}",
                ["check_in_date"] = req.CheckIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["check_out_date"] = req.CheckOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["adults"] = "2",
                ["currency"] = string.IsNullOrWhiteSpace(req.Currency) ? _opt.Currency : req.Currency,
                ["hl"] = _opt.Language,
                ["gl"] = string.IsNullOrWhiteSpace(req.CountryCode) ? "it" : req.CountryCode.ToLowerInvariant(),
                ["hotel_class"] = req.StarRating.ToString(CultureInfo.InvariantCulture),
                ["api_key"] = _opt.SerpApiKey
            };
            string url = "https://serpapi.com/search.json?" + string.Join("&", qs.Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value)}"));

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, _opt.TimeoutSeconds)));
                using var resp = await _http.GetAsync(url, cts.Token);
                string body = await resp.Content.ReadAsStringAsync(cts.Token);
                if (!resp.IsSuccessStatusCode)
                {
                    outcome.Error = $"SerpApi HTTP {(int)resp.StatusCode}: {Truncate(body, 200)}";
                    return outcome;
                }
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (root.TryGetProperty("error", out var err)) { outcome.Error = "SerpApi: " + err.GetString(); return outcome; }
                if (!root.TryGetProperty("properties", out var props) || props.ValueKind != JsonValueKind.Array) { outcome.Error = "SerpApi returned no properties."; return outcome; }

                foreach (var p in props.EnumerateArray())
                {
                    string type = GetString(p, "type") ?? "hotel";
                    if (!type.Contains("hotel", StringComparison.OrdinalIgnoreCase)) continue; // skip vacation rentals
                    decimal? rate = GetDecimal(p, "rate_per_night", "extracted_lowest") ?? GetDecimal(p, "rate_per_night", "extracted_before_taxes_fees");
                    if (!rate.HasValue || rate <= 0)
                    {
                        decimal? total = GetDecimal(p, "total_rate", "extracted_lowest");
                        if (total.HasValue && req.Nights > 0) rate = Math.Round(total.Value / req.Nights, 2);
                    }
                    if (!rate.HasValue || rate <= 0) continue;
                    int stars = (int)(GetDecimal(p, "extracted_hotel_class") ?? ParseStars(GetString(p, "hotel_class")) ?? req.StarRating);
                    double? lat = null, lon = null;
                    if (p.TryGetProperty("gps_coordinates", out var gps))
                    {
                        if (gps.TryGetProperty("latitude", out var la) && la.TryGetDouble(out var lav)) lat = lav;
                        if (gps.TryGetProperty("longitude", out var lo) && lo.TryGetDouble(out var lov)) lon = lov;
                    }
                    outcome.Candidates.Add(new HotelPriceCandidate
                    {
                        HotelName = GetString(p, "name") ?? "Unnamed hotel",
                        City = req.City,
                        StarRating = stars,
                        NightlyRateDouble = Math.Round(rate.Value, 2),
                        Latitude = lat,
                        Longitude = lon,
                        DistanceToCenterKm = lat.HasValue && lon.HasValue ? Math.Round(EuCityGazetteer.DistanceKm(lat.Value, lon.Value, req.CityCenterLat, req.CityCenterLon), 2) : null,
                        GuestRating = (double?)GetDecimal(p, "overall_rating"),
                        ReviewCount = (int?)GetDecimal(p, "reviews"),
                        Link = GetString(p, "link"),
                        ProviderHotelId = GetString(p, "property_token"),
                        Provider = Name,
                        RoomTypeRatesEstimated = true
                    });
                    if (outcome.Candidates.Count >= _opt.MaxCandidatesPerSearch) break;
                }
                if (outcome.Candidates.Count == 0) outcome.Error = $"SerpApi returned no priced {req.StarRating}★ hotels in {req.City} for these dates.";
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { outcome.Error = "SerpApi request timed out."; }
            catch (Exception ex) when (ex is HttpRequestException || ex is JsonException)
            {
                _log?.LogWarning(ex, "SerpApi hotel search failed for {City}", req.City);
                var inner = ex.InnerException != null ? $" ({ex.InnerException.Message})" : "";
                outcome.Error = $"SerpApi request failed: {ex.Message}{inner}";
            }
            return outcome;
        }

        internal static string? GetString(JsonElement e, string prop) =>
            e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        internal static decimal? GetDecimal(JsonElement e, params string[] path)
        {
            var cur = e;
            foreach (var p in path)
            {
                if (cur.ValueKind != JsonValueKind.Object || !cur.TryGetProperty(p, out cur)) return null;
            }
            if (cur.ValueKind == JsonValueKind.Number && cur.TryGetDecimal(out var d)) return d;
            if (cur.ValueKind == JsonValueKind.String && decimal.TryParse(Regex.Replace(cur.GetString() ?? "", @"[^\d.,]", "").Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var ds)) return ds;
            return null;
        }

        internal static int? ParseStars(string? s)
        {
            var m = Regex.Match(s ?? string.Empty, @"([1-5])");
            return m.Success ? int.Parse(m.Groups[1].Value) : null;
        }

        internal static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";
    }

    /// <summary>
    /// Google Hotels market prices via DataForSEO (business_data/google/hotel_searches/live, Basic auth).
    /// NOTE: parsing is defensive; verify field mapping against a live DataForSEO response before relying on it.
    /// </summary>
    public class DataForSeoGoogleHotelsProvider : IHotelPriceProvider
    {
        private readonly HttpClient _http;
        private readonly HotelPricingOptions _opt;
        private readonly ILogger? _log;
        public DataForSeoGoogleHotelsProvider(HttpClient http, HotelPricingOptions opt, ILogger? log = null) { _http = http; _opt = opt; _log = log; }

        public string Name => "DataForSEO-GoogleHotels";
        public bool IsConfigured => !string.IsNullOrWhiteSpace(_opt.DataForSeoLogin) && !string.IsNullOrWhiteSpace(_opt.DataForSeoPassword);

        public async Task<HotelSearchOutcome> SearchAsync(HotelStayRequest req, CancellationToken ct)
        {
            var outcome = new HotelSearchOutcome { Provider = Name };
            if (!IsConfigured) { outcome.Error = "DataForSEO login/password are not configured."; return outcome; }
            string country = EuCityGazetteer.FindExact(req.City)?.Country ?? req.CountryCode;
            var payload = new[]
            {
                new Dictionary<string, object>
                {
                    ["keyword"] = $"{req.StarRating} star hotels in {req.City}",
                    ["location_name"] = country,
                    ["language_code"] = _opt.Language,
                    ["currency"] = string.IsNullOrWhiteSpace(req.Currency) ? _opt.Currency : req.Currency,
                    ["check_in"] = req.CheckIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["check_out"] = req.CheckOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["adults"] = 2
                }
            };
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, _opt.TimeoutSeconds)));
                using var msg = new HttpRequestMessage(HttpMethod.Post, "https://api.dataforseo.com/v3/business_data/google/hotel_searches/live")
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                msg.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_opt.DataForSeoLogin}:{_opt.DataForSeoPassword}")));
                using var resp = await _http.SendAsync(msg, cts.Token);
                string body = await resp.Content.ReadAsStringAsync(cts.Token);
                if (!resp.IsSuccessStatusCode) { outcome.Error = $"DataForSEO HTTP {(int)resp.StatusCode}: {SerpApiGoogleHotelsProvider.Truncate(body, 200)}"; return outcome; }

                using var doc = JsonDocument.Parse(body);
                if (!doc.RootElement.TryGetProperty("tasks", out var tasks) || tasks.GetArrayLength() == 0) { outcome.Error = "DataForSEO returned no tasks."; return outcome; }
                var task = tasks[0];
                if (task.TryGetProperty("status_code", out var sc) && sc.GetInt32() != 20000)
                {
                    outcome.Error = "DataForSEO: " + SerpApiGoogleHotelsProvider.GetString(task, "status_message");
                    return outcome;
                }
                if (!task.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array) { outcome.Error = "DataForSEO returned no result."; return outcome; }
                foreach (var r in results.EnumerateArray())
                {
                    if (!r.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) continue;
                    foreach (var it in items.EnumerateArray())
                    {
                        int stars = (int)(SerpApiGoogleHotelsProvider.GetDecimal(it, "stars") ?? 0);
                        if (stars > 0 && stars != req.StarRating) continue;
                        decimal? price = SerpApiGoogleHotelsProvider.GetDecimal(it, "prices", "price");
                        if (!price.HasValue || price <= 0) continue;
                        double? lat = (double?)SerpApiGoogleHotelsProvider.GetDecimal(it, "location", "latitude");
                        double? lon = (double?)SerpApiGoogleHotelsProvider.GetDecimal(it, "location", "longitude");
                        outcome.Candidates.Add(new HotelPriceCandidate
                        {
                            HotelName = SerpApiGoogleHotelsProvider.GetString(it, "title") ?? "Unnamed hotel",
                            City = req.City,
                            StarRating = stars > 0 ? stars : req.StarRating,
                            NightlyRateDouble = Math.Round(price.Value, 2),
                            Latitude = lat,
                            Longitude = lon,
                            DistanceToCenterKm = lat.HasValue && lon.HasValue ? Math.Round(EuCityGazetteer.DistanceKm(lat.Value, lon.Value, req.CityCenterLat, req.CityCenterLon), 2) : null,
                            GuestRating = (double?)SerpApiGoogleHotelsProvider.GetDecimal(it, "reviews", "value"),
                            ReviewCount = (int?)SerpApiGoogleHotelsProvider.GetDecimal(it, "reviews", "votes_count"),
                            Link = SerpApiGoogleHotelsProvider.GetString(it, "url"),
                            ProviderHotelId = SerpApiGoogleHotelsProvider.GetString(it, "hotel_identifier"),
                            Provider = Name,
                            RoomTypeRatesEstimated = true
                        });
                        if (outcome.Candidates.Count >= _opt.MaxCandidatesPerSearch) break;
                    }
                }
                if (outcome.Candidates.Count == 0) outcome.Error = $"DataForSEO returned no priced {req.StarRating}★ hotels in {req.City}.";
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { outcome.Error = "DataForSEO request timed out."; }
            catch (Exception ex) when (ex is HttpRequestException || ex is JsonException || ex is InvalidOperationException)
            {
                _log?.LogWarning(ex, "DataForSEO hotel search failed for {City}", req.City);
                var inner = ex.InnerException != null ? $" ({ex.InnerException.Message})" : "";
                outcome.Error = $"DataForSEO request failed: {ex.Message}{inner}";
            }
            return outcome;
        }
    }

    /// <summary>Contracted hotels from Master Data → Hotels (only used when explicitly chosen or as an offline fallback).</summary>
    public class MasterDataHotelPriceProvider : IHotelPriceProvider
    {
        private readonly MyDmcDbContext _db;
        public MasterDataHotelPriceProvider(MyDmcDbContext db) { _db = db; }
        public string Name => "MasterData";
        public bool IsConfigured => true;

        public async Task<HotelSearchOutcome> SearchAsync(HotelStayRequest req, CancellationToken ct)
        {
            var outcome = new HotelSearchOutcome { Provider = Name };
            var city = req.City;
            var hotels = await _db.Hotels.AsNoTracking()
                .Where(h => (h.Location != null && h.Location.Contains(city)) || h.Name.Contains(city))
                .ToListAsync(ct);
            foreach (var h in hotels.Where(h => h.StarRating == 0 || h.StarRating == req.StarRating))
            {
                decimal dbl = h.DoubleRoomRate > 0 ? h.DoubleRoomRate : (h.DoublePaxRate > 0 ? h.DoublePaxRate * 2 : 0);
                if (dbl <= 0) continue;
                outcome.Candidates.Add(new HotelPriceCandidate
                {
                    HotelName = h.Name,
                    City = req.City,
                    StarRating = h.StarRating > 0 ? h.StarRating : req.StarRating,
                    NightlyRateDouble = dbl,
                    NightlyRateSingle = h.SingleRoomRate > 0 ? h.SingleRoomRate : (h.SinglePaxRate > 0 ? h.SinglePaxRate : null),
                    NightlyRateTriple = h.TripleRoomRate > 0 ? h.TripleRoomRate : (h.TriplePaxRate > 0 ? h.TriplePaxRate * 3 : null),
                    Address = h.Location,
                    ProviderHotelId = $"md-{h.Id}",
                    Provider = Name
                });
            }
            if (outcome.Candidates.Count == 0) outcome.Error = $"No {req.StarRating}★ Master Data hotel with rates in {req.City}.";
            return outcome;
        }
    }

    /// <summary>
    /// Resolves the configured live provider, applies 24h distributed caching and falls back to Master Data.
    /// Never invents hotel names: when nothing is found the caller receives an explicit estimate flag.
    /// </summary>
    public class HotelPricingService
    {
        private readonly HotelPricingOptions _opt;
        private readonly IHttpClientFactory _httpFactory;
        private readonly MyDmcDbContext _db;
        private readonly IDistributedCache? _cache;
        private readonly ILogger<HotelPricingService>? _log;
        private readonly ItineraryHotelProviderSettingsService? _vault;
        private readonly IMetadataHotelCatalogSyncService? _catalogSync;
        private readonly ITenantContext? _tenantContext;
        private readonly SemaphoreSlim _dbLock = new(1, 1);

        public HotelPricingService(
            IConfiguration cfg,
            IHttpClientFactory httpFactory,
            MyDmcDbContext db,
            IDistributedCache? cache = null,
            ILogger<HotelPricingService>? log = null,
            ItineraryHotelProviderSettingsService? vault = null,
            IMetadataHotelCatalogSyncService? catalogSync = null,
            ITenantContext? tenantContext = null)
        {
            _opt = HotelPricingOptions.FromConfiguration(cfg);
            _httpFactory = httpFactory;
            _db = db;
            _cache = cache;
            _log = log;
            _vault = vault;
            _catalogSync = catalogSync;
            _tenantContext = tenantContext;
        }

        public HotelPricingOptions Options => _opt;

        public IHotelPriceProvider? GetLiveProvider(HotelPricingOptions? overrideOpts = null)
        {
            var opts = overrideOpts ?? _opt;
            var http = _httpFactory.CreateClient("HotelPricing");
            IHotelPriceProvider? p = opts.Provider.Trim().ToLowerInvariant() switch
            {
                "serpapi" => new SerpApiGoogleHotelsProvider(http, opts, _log),
                "dataforseo" => new DataForSeoGoogleHotelsProvider(http, opts, _log),
                _ => null
            };
            return p != null && p.IsConfigured ? p : null;
        }

        private async Task<(HotelPricingOptions Opts, bool VaultForcesMasterData)> ResolveEffectiveOptionsAsync(CancellationToken ct)
        {
            if (_vault == null) return (_opt, false);
            try
            {
                var masked = await _vault.GetMaskedAsync(ct);
                if (string.Equals(masked.ActiveProvider, ItineraryHotelProviderSettingsService.ProviderMasterDataOnly, StringComparison.OrdinalIgnoreCase))
                {
                    return (_opt, true);
                }
                var (login, secret) = await _vault.GetDecryptedCredentialsAsync(ct);
                if (!string.IsNullOrWhiteSpace(secret))
                {
                    var clone = new HotelPricingOptions
                    {
                        Provider = masked.ActiveProvider switch
                        {
                            ItineraryHotelProviderSettingsService.ProviderDataForSeo => "dataforseo",
                            ItineraryHotelProviderSettingsService.ProviderSerpApi => "serpapi",
                            _ => _opt.Provider
                        },
                        SerpApiKey = string.Equals(masked.ActiveProvider, ItineraryHotelProviderSettingsService.ProviderSerpApi, StringComparison.OrdinalIgnoreCase)
                            ? secret
                            : _opt.SerpApiKey,
                        DataForSeoLogin = string.Equals(masked.ActiveProvider, ItineraryHotelProviderSettingsService.ProviderDataForSeo, StringComparison.OrdinalIgnoreCase)
                            ? (login ?? _opt.DataForSeoLogin)
                            : _opt.DataForSeoLogin,
                        DataForSeoPassword = string.Equals(masked.ActiveProvider, ItineraryHotelProviderSettingsService.ProviderDataForSeo, StringComparison.OrdinalIgnoreCase)
                            ? secret
                            : _opt.DataForSeoPassword,
                        Currency = !string.IsNullOrWhiteSpace(masked.DefaultCurrency) ? masked.DefaultCurrency : _opt.Currency,
                        CacheHours = masked.CacheTtlHours > 0 ? masked.CacheTtlHours : _opt.CacheHours,
                        SingleRateFactor = _opt.SingleRateFactor,
                        TripleRateFactor = _opt.TripleRateFactor
                    };
                    return (clone, false);
                }
            }
            catch { }
            return (_opt, false);
        }

        public object GetStatus()
        {
            var live = GetLiveProvider();
            return new
            {
                configuredProvider = _opt.Provider,
                liveProviderReady = live != null,
                liveProviderName = live?.Name,
                serpApiKeyPresent = !string.IsNullOrWhiteSpace(_opt.SerpApiKey),
                dataForSeoCredentialsPresent = !string.IsNullOrWhiteSpace(_opt.DataForSeoLogin) && !string.IsNullOrWhiteSpace(_opt.DataForSeoPassword),
                currency = _opt.Currency,
                cacheHours = _opt.CacheHours,
                singleRateFactor = _opt.SingleRateFactor,
                tripleRateFactor = _opt.TripleRateFactor,
                message = live != null
                    ? $"Live soft-booking prices via {live.Name} (read-only, no booking liability)."
                    : "No live hotel price provider configured — quotes fall back to Master Data hotels or are flagged as ESTIMATES. Set HotelPricing:SerpApi:ApiKey (user-secrets / env var)."
            };
        }

        public async Task<HotelSearchOutcome> SearchAsync(HotelStayRequest req, bool masterDataOnly, CancellationToken ct)
        {
            HotelPricingOptions effOpt;
            bool vaultForcesMaster;
            await _dbLock.WaitAsync(ct);
            try
            {
                (effOpt, vaultForcesMaster) = await ResolveEffectiveOptionsAsync(ct);
            }
            finally
            {
                _dbLock.Release();
            }
            var messages = new List<string>();
            if (!masterDataOnly && !vaultForcesMaster)
            {
                var live = GetLiveProvider(effOpt);
                if (live != null)
                {
                    string key = $"hp:{live.Name}:{EuCityGazetteer.Fold(req.City)}:{req.CheckIn:yyyyMMdd}:{req.CheckOut:yyyyMMdd}:{req.StarRating}:{req.Currency}";
                    if (_cache != null)
                    {
                        try
                        {
                            var cached = await _cache.GetStringAsync(key, ct);
                            if (!string.IsNullOrWhiteSpace(cached))
                            {
                                var list = JsonSerializer.Deserialize<List<HotelPriceCandidate>>(cached);
                                if (list != null && list.Count > 0) return new HotelSearchOutcome { Candidates = list, Provider = live.Name, FromCache = true };
                            }
                        }
                        catch (Exception ex) when (ex is JsonException || ex is InvalidOperationException) { }
                    }

                    var liveOutcome = await live.SearchAsync(req, ct);
                    if (liveOutcome.Candidates.Count > 0)
                    {
                        if (_cache != null)
                        {
                            try
                            {
                                await _cache.SetStringAsync(key, JsonSerializer.Serialize(liveOutcome.Candidates),
                                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(Math.Max(1, effOpt.CacheHours)) }, ct);
                            }
                            catch (Exception ex) when (ex is InvalidOperationException) { }
                        }
                        if (_catalogSync != null)
                        {
                            try
                            {
                                var harvestTenantId = _tenantContext != null && _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
                                var provTag = liveOutcome.Provider.Contains("DataForSEO", StringComparison.OrdinalIgnoreCase) ? "DFS"
                                    : liveOutcome.Provider.Contains("RateHawk", StringComparison.OrdinalIgnoreCase) ? "RH" : "DFS";
                                var inputs = liveOutcome.Candidates
                                    .Where(c => !string.IsNullOrWhiteSpace(c.HotelName))
                                    .Select(c => new SupplierHotelInput(
                                        Name: c.HotelName,
                                        City: string.IsNullOrWhiteSpace(c.City) ? req.City : c.City,
                                        CountryCode: req.CountryCode,
                                        RegionCode: null,
                                        StarRating: c.StarRating > 0 ? c.StarRating : req.StarRating,
                                        Provider: provTag,
                                        DataForSeoHotelId: provTag == "DFS" ? c.ProviderHotelId : null,
                                        ReviewScore: c.GuestRating.HasValue ? (decimal?)Math.Round(c.GuestRating.Value, 2) : null,
                                        BenchmarkDblRateEur: c.NightlyRateDouble > 0 ? c.NightlyRateDouble : null))
                                    .ToList();
                                await _dbLock.WaitAsync(ct);
                                try
                                {
                                    await _catalogSync.HarvestSoftBookingCandidatesAsync(harvestTenantId, inputs, ct);
                                }
                                finally
                                {
                                    _dbLock.Release();
                                }
                            }
                            catch (Exception ex)
                            {
                                _log?.LogDebug(ex, "Passive hotel catalog harvest skipped for {City}", req.City);
                            }
                        }
                        return liveOutcome;
                    }
                    if (!string.IsNullOrEmpty(liveOutcome.Error)) messages.Add(liveOutcome.Error);
                }
                else
                {
                    messages.Add($"Live provider '{effOpt.Provider}' is not configured.");
                }
            }

            HotelSearchOutcome md;
            await _dbLock.WaitAsync(ct);
            try
            {
                md = await new MasterDataHotelPriceProvider(_db).SearchAsync(req, ct);
            }
            finally
            {
                _dbLock.Release();
            }
            if (md.Candidates.Count > 0)
            {
                md.Error = messages.Count > 0 ? string.Join(" ", messages) : null;
                return md;
            }
            messages.Add(md.Error ?? string.Empty);
            return new HotelSearchOutcome { Provider = "None", Error = string.Join(" ", messages.Where(m => !string.IsNullOrWhiteSpace(m))) };
        }
    }
}
