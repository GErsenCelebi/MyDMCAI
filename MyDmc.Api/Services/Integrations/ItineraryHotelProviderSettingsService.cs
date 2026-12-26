using System;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.Integrations
{
    public class ItineraryHotelProviderSettingsDto
    {
        public string ProviderKey { get; set; } = "ITINERARY_SOFT_BOOKING";
        public string ActiveProvider { get; set; } = "DATAFORSEO_GOOGLE_HOTELS";
        public string BaseUrl { get; set; } = "https://api.dataforseo.com";
        public string? ApiLogin { get; set; }
        public string? SecretMask { get; set; }
        public bool HasSecret { get; set; }
        public string DefaultCurrency { get; set; } = "EUR";
        public string DefaultLanguage { get; set; } = "en";
        public int CacheTtlHours { get; set; } = 24;
        public decimal? LastAccountBalanceUsd { get; set; }
        public DateTime? LastTestedAtUtc { get; set; }
        public string? LastTestStatus { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
        public string UpdatedBy { get; set; } = "System";
    }

    public class UpdateItineraryHotelProviderRequest
    {
        public string ActiveProvider { get; set; } = "DATAFORSEO_GOOGLE_HOTELS";
        public string? BaseUrl { get; set; }
        public string? ApiLogin { get; set; }
        public string? ApiSecret { get; set; }
        public string? DefaultCurrency { get; set; }
        public string? DefaultLanguage { get; set; }
        public int CacheTtlHours { get; set; } = 24;
    }

    public class ProviderConnectionTestResultDto
    {
        public bool Success { get; set; }
        public string ActiveProvider { get; set; } = string.Empty;
        public int LatencyMs { get; set; }
        public int? DataForSeoStatusCode { get; set; }
        public decimal? AccountBalanceUsd { get; set; }
        public bool AccountVerificationPending { get; set; }
        public string StatusMessage { get; set; } = string.Empty;
    }

    public class ItineraryHotelProviderSettingsService
    {
        public const string DefaultProviderKey = "ITINERARY_SOFT_BOOKING";
        public const string ProviderMasterDataOnly = "MASTER_DATA_ONLY";
        public const string ProviderDataForSeo = "DATAFORSEO_GOOGLE_HOTELS";
        public const string ProviderSerpApi = "SERPAPI_GOOGLE_HOTELS";

        private readonly MyDmcDbContext _db;
        private readonly IDataProtector _protector;
        private readonly IConfiguration _cfg;
        private readonly IHttpClientFactory? _httpFactory;
        private readonly System.Threading.SemaphoreSlim _dbLock = new(1, 1);

        public ItineraryHotelProviderSettingsService(
            MyDmcDbContext db,
            IDataProtectionProvider protectionProvider,
            IConfiguration cfg,
            IHttpClientFactory? httpFactory = null)
        {
            _db = db;
            _protector = protectionProvider.CreateProtector("UnoErp.Integrations.ItineraryHotelProvider.v1");
            _cfg = cfg;
            _httpFactory = httpFactory;
        }

        public static string MaskSecret(string? plain)
        {
            if (string.IsNullOrWhiteSpace(plain)) return string.Empty;
            string s = plain.Trim();
            string tail = s.Length <= 4 ? s : s[^4..];
            return "••••••••" + tail;
        }

        public async Task<IntegrationProviderSetting> EnsureDefaultRecordAsync(CancellationToken ct = default)
        {
            var existing = await _db.IntegrationProviderSettings
                .FirstOrDefaultAsync(x => x.ProviderKey == DefaultProviderKey, ct);
            if (existing != null) return existing;

            string cfgProvider = (_cfg["HotelPricing:Provider"] ?? string.Empty).Trim().ToLowerInvariant() switch
            {
                "serpapi" => ProviderSerpApi,
                "masterdataonly" or "master_data_only" => ProviderMasterDataOnly,
                _ => ProviderDataForSeo
            };

            string? cfgLogin = _cfg["HotelPricing:DataForSEO:Login"] ?? _cfg["DATAFORSEO_LOGIN"];
            string? cfgPass = _cfg["HotelPricing:DataForSEO:Password"] ?? _cfg["DATAFORSEO_PASSWORD"];
            string? cfgSerp = _cfg["HotelPricing:SerpApi:ApiKey"] ?? _cfg["SERPAPI_API_KEY"];
            string? plainSecret = !string.IsNullOrWhiteSpace(cfgPass) ? cfgPass : cfgSerp;

            var row = new IntegrationProviderSetting
            {
                ProviderKey = DefaultProviderKey,
                ActiveProvider = cfgProvider,
                BaseUrl = "https://api.dataforseo.com",
                ApiLogin = cfgLogin,
                EncryptedApiSecret = !string.IsNullOrWhiteSpace(plainSecret) ? _protector.Protect(plainSecret) : null,
                SecretMask = !string.IsNullOrWhiteSpace(plainSecret) ? MaskSecret(plainSecret) : null,
                DefaultCurrency = _cfg["HotelPricing:Currency"] ?? "EUR",
                DefaultLanguage = _cfg["HotelPricing:Language"] ?? "en",
                CacheTtlHours = int.TryParse(_cfg["HotelPricing:CacheHours"], out int ch) ? Math.Clamp(ch, 1, 168) : 24,
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedBy = "System Seed"
            };
            _db.IntegrationProviderSettings.Add(row);
            await _db.SaveChangesAsync(ct);
            return row;
        }

        public async Task<ItineraryHotelProviderSettingsDto> GetMaskedAsync(CancellationToken ct = default)
        {
            await _dbLock.WaitAsync(ct);
            try
            {
                var row = await EnsureDefaultRecordAsync(ct);
                var (_, secFallback) = await GetDecryptedCredentialsUnsafeAsync(ct);
                bool hasSecret = !string.IsNullOrWhiteSpace(row.EncryptedApiSecret) || !string.IsNullOrWhiteSpace(secFallback);
                return ToDto(row, hasSecret, row.SecretMask ?? (string.IsNullOrWhiteSpace(secFallback) ? null : MaskSecret(secFallback)));
            }
            finally
            {
                _dbLock.Release();
            }
        }

        public async Task<ItineraryHotelProviderSettingsDto> SaveAsync(
            UpdateItineraryHotelProviderRequest req,
            string actorEmail,
            string actorRole,
            CancellationToken ct = default)
        {
            var row = await EnsureDefaultRecordAsync(ct);
            string normalizedProvider = (req.ActiveProvider ?? string.Empty).Trim().ToUpperInvariant();
            if (normalizedProvider != ProviderMasterDataOnly && normalizedProvider != ProviderDataForSeo && normalizedProvider != ProviderSerpApi)
            {
                normalizedProvider = ProviderDataForSeo;
            }

            row.ActiveProvider = normalizedProvider;
            row.BaseUrl = string.IsNullOrWhiteSpace(req.BaseUrl) ? "https://api.dataforseo.com" : req.BaseUrl.Trim().TrimEnd('/');
            if (req.ApiLogin != null) row.ApiLogin = req.ApiLogin.Trim();
            row.DefaultCurrency = string.IsNullOrWhiteSpace(req.DefaultCurrency) ? "EUR" : req.DefaultCurrency.Trim().ToUpperInvariant();
            row.DefaultLanguage = string.IsNullOrWhiteSpace(req.DefaultLanguage) ? "en" : req.DefaultLanguage.Trim().ToLowerInvariant();
            row.CacheTtlHours = Math.Clamp(req.CacheTtlHours <= 0 ? 24 : req.CacheTtlHours, 1, 168);

            if (!string.IsNullOrWhiteSpace(req.ApiSecret) && !req.ApiSecret.Trim().StartsWith("••", StringComparison.Ordinal))
            {
                string rawSecret = req.ApiSecret.Trim();
                row.EncryptedApiSecret = _protector.Protect(rawSecret);
                row.SecretMask = MaskSecret(rawSecret);
            }

            row.UpdatedAtUtc = DateTime.UtcNow;
            row.UpdatedBy = string.IsNullOrWhiteSpace(actorEmail) ? "Administrator" : actorEmail;

            // Strict SecOps: NEVER record plaintext secret in AuditLogs
            _db.AuditLogs.Add(new AuditLog
            {
                UserName = row.UpdatedBy,
                UserEmail = row.UpdatedBy,
                UserRole = string.IsNullOrWhiteSpace(actorRole) ? "Administrator" : actorRole,
                Action = "UPDATE",
                EntityName = "IntegrationProviderSetting",
                EntityId = row.ProviderKey,
                Summary = $"Updated Itinerary Hotel Provider vault to '{row.ActiveProvider}' (Currency={row.DefaultCurrency}, Cache={row.CacheTtlHours}h, SecretMask={row.SecretMask ?? "unchanged"})",
                Timestamp = DateTime.UtcNow
            });

            await _db.SaveChangesAsync(ct);
            return ToDto(row, !string.IsNullOrWhiteSpace(row.EncryptedApiSecret), row.SecretMask);
        }

        public async Task<(string? Login, string? Secret)> GetDecryptedCredentialsAsync(CancellationToken ct = default)
        {
            await _dbLock.WaitAsync(ct);
            try
            {
                return await GetDecryptedCredentialsUnsafeAsync(ct);
            }
            finally
            {
                _dbLock.Release();
            }
        }

        private async Task<(string? Login, string? Secret)> GetDecryptedCredentialsUnsafeAsync(CancellationToken ct = default)
        {
            var row = await _db.IntegrationProviderSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.ProviderKey == DefaultProviderKey, ct);

            string? secret = null;
            if (!string.IsNullOrWhiteSpace(row?.EncryptedApiSecret))
            {
                try { secret = _protector.Unprotect(row.EncryptedApiSecret); } catch { secret = null; }
            }

            string? login = !string.IsNullOrWhiteSpace(row?.ApiLogin)
                ? row.ApiLogin
                : (_cfg["HotelPricing:DataForSEO:Login"] ?? _cfg["DATAFORSEO_LOGIN"]);

            if (string.IsNullOrWhiteSpace(secret))
            {
                if (string.Equals(row?.ActiveProvider, ProviderSerpApi, StringComparison.OrdinalIgnoreCase))
                    secret = _cfg["HotelPricing:SerpApi:ApiKey"] ?? _cfg["SERPAPI_API_KEY"];
                else
                    secret = _cfg["HotelPricing:DataForSEO:Password"] ?? _cfg["DATAFORSEO_PASSWORD"]
                          ?? _cfg["HotelPricing:SerpApi:ApiKey"] ?? _cfg["SERPAPI_API_KEY"];
            }

            return (login, secret);
        }

        public async Task<ProviderConnectionTestResultDto> TestConnectionAsync(string actorEmail, string actorRole, CancellationToken ct = default)
        {
            var row = await EnsureDefaultRecordAsync(ct);
            var sw = Stopwatch.StartNew();

            if (row.ActiveProvider == ProviderMasterDataOnly)
            {
                int count = await _db.Hotels.CountAsync(ct);
                sw.Stop();
                row.LastTestedAtUtc = DateTime.UtcNow;
                row.LastTestStatus = $"MasterDataOnly Ready ({count} contracted hotels in DB)";
                await _db.SaveChangesAsync(ct);
                return new ProviderConnectionTestResultDto
                {
                    Success = true,
                    ActiveProvider = row.ActiveProvider,
                    LatencyMs = (int)sw.ElapsedMilliseconds,
                    StatusMessage = row.LastTestStatus
                };
            }

            var (login, secret) = await GetDecryptedCredentialsAsync(ct);
            if (string.IsNullOrWhiteSpace(secret) || (row.ActiveProvider == ProviderDataForSeo && string.IsNullOrWhiteSpace(login)))
            {
                sw.Stop();
                row.LastTestedAtUtc = DateTime.UtcNow;
                row.LastTestStatus = "Credentials missing in encrypted vault / User Secrets";
                await _db.SaveChangesAsync(ct);
                return new ProviderConnectionTestResultDto
                {
                    Success = false,
                    ActiveProvider = row.ActiveProvider,
                    LatencyMs = (int)sw.ElapsedMilliseconds,
                    StatusMessage = row.LastTestStatus
                };
            }

            if (row.ActiveProvider == ProviderSerpApi)
            {
                sw.Stop();
                row.LastTestedAtUtc = DateTime.UtcNow;
                row.LastTestStatus = "SerpApi key stored in encrypted vault";
                await _db.SaveChangesAsync(ct);
                return new ProviderConnectionTestResultDto
                {
                    Success = true,
                    ActiveProvider = row.ActiveProvider,
                    LatencyMs = (int)sw.ElapsedMilliseconds,
                    StatusMessage = row.LastTestStatus
                };
            }

            // Free zero-cost probe: GET https://api.dataforseo.com/v3/appendix/user_data
            try
            {
                var client = _httpFactory?.CreateClient("HotelPricing") ?? new HttpClient();
                string url = $"{row.BaseUrl.TrimEnd('/')}/v3/appendix/user_data";
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{login}:{secret}")));
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(12));
                using var resp = await client.SendAsync(req, cts.Token);
                string json = await resp.Content.ReadAsStringAsync(cts.Token);
                sw.Stop();

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                int rootCode = root.TryGetProperty("status_code", out var sc) ? sc.GetInt32() : (int)resp.StatusCode;
                decimal? balance = null;
                int? taskCode = null;
                string? taskMsg = null;

                if (root.TryGetProperty("tasks", out var tasks) && tasks.ValueKind == JsonValueKind.Array && tasks.GetArrayLength() > 0)
                {
                    var t0 = tasks[0];
                    if (t0.TryGetProperty("status_code", out var tsc)) taskCode = tsc.GetInt32();
                    if (t0.TryGetProperty("status_message", out var tsm)) taskMsg = tsm.GetString();
                    if (t0.TryGetProperty("result", out var resArr) && resArr.ValueKind == JsonValueKind.Array && resArr.GetArrayLength() > 0)
                    {
                        if (resArr[0].TryGetProperty("money", out var money) && money.TryGetProperty("balance", out var bal) && bal.TryGetDecimal(out var bd))
                        {
                            balance = bd;
                        }
                    }
                }

                int effectiveCode = taskCode ?? rootCode;
                bool pendingVerif = effectiveCode == 40104;
                bool ok = resp.IsSuccessStatusCode && effectiveCode == 20000;

                row.LastAccountBalanceUsd = balance ?? row.LastAccountBalanceUsd;
                row.LastTestedAtUtc = DateTime.UtcNow;
                row.LastTestStatus = pendingVerif
                    ? "DataForSEO HTTP 200 / 40104 Verification Pending (auto-fallback to MasterData active)"
                    : (ok ? $"Connected ({effectiveCode}) — Balance: ${balance ?? 0:F2}" : $"DataForSEO status {effectiveCode}: {taskMsg}");
                await _db.SaveChangesAsync(ct);

                return new ProviderConnectionTestResultDto
                {
                    Success = ok,
                    ActiveProvider = row.ActiveProvider,
                    LatencyMs = (int)sw.ElapsedMilliseconds,
                    DataForSeoStatusCode = effectiveCode,
                    AccountBalanceUsd = balance,
                    AccountVerificationPending = pendingVerif,
                    StatusMessage = row.LastTestStatus
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                row.LastTestedAtUtc = DateTime.UtcNow;
                row.LastTestStatus = $"Offline/Timeout: {ex.Message}";
                await _db.SaveChangesAsync(ct);
                return new ProviderConnectionTestResultDto
                {
                    Success = false,
                    ActiveProvider = row.ActiveProvider,
                    LatencyMs = (int)sw.ElapsedMilliseconds,
                    StatusMessage = row.LastTestStatus
                };
            }
        }

        private static ItineraryHotelProviderSettingsDto ToDto(IntegrationProviderSetting row, bool hasSecret, string? mask) => new()
        {
            ProviderKey = row.ProviderKey,
            ActiveProvider = row.ActiveProvider,
            BaseUrl = row.BaseUrl,
            ApiLogin = row.ApiLogin,
            SecretMask = mask,
            HasSecret = hasSecret,
            DefaultCurrency = row.DefaultCurrency,
            DefaultLanguage = row.DefaultLanguage,
            CacheTtlHours = row.CacheTtlHours,
            LastAccountBalanceUsd = row.LastAccountBalanceUsd,
            LastTestedAtUtc = row.LastTestedAtUtc,
            LastTestStatus = row.LastTestStatus,
            UpdatedAtUtc = row.UpdatedAtUtc,
            UpdatedBy = row.UpdatedBy
        };
    }
}
