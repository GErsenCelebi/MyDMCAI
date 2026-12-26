using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Services.Platform;

namespace MyDmc.Api.Services.Ai
{
    public sealed record TenantHydratedAiContext(
        int TenantId,
        string ConfigVersionStamp,
        string YamlBlock,
        int EstimatedTokenCount,
        IReadOnlyList<string> TourStatusCodes,
        IReadOnlyList<string> ServiceCategoryCodes,
        IReadOnlyList<string> Corridors,
        string Currency,
        string SmartAgentName = "Workspace Smart Agent");

    public interface ITenantSchemaPromptHydrator
    {
        Task<TenantHydratedAiContext> BuildHydratedContextAsync(int tenantId, CancellationToken ct = default);
        void EvictTenantContext(int tenantId);
    }

    /// <summary>
    /// Compiles the active tenant's 6 JSON domain configs into a concise &lt;260-token YAML block
    /// cached strictly per TenantId &amp; config version stamp.
    /// </summary>
    public class TenantSchemaPromptHydrator : ITenantSchemaPromptHydrator
    {
        private readonly ITenantConfigurationComposer _composer;
        private readonly IMemoryCache _cache;

        public TenantSchemaPromptHydrator(ITenantConfigurationComposer composer, IMemoryCache cache)
        {
            _composer = composer;
            _cache = cache;
        }

        private static string CacheKey(int tenantId) => $"mydmc:t:{tenantId}:prompt_hydrator";

        public void EvictTenantContext(int tenantId) => _cache.Remove(CacheKey(tenantId));

        public async Task<TenantHydratedAiContext> BuildHydratedContextAsync(int tenantId, CancellationToken ct = default)
        {
            var wf = await _composer.GetEffectiveConfigAsync(tenantId, "Workflow", ct);
            var sm = await _composer.GetEffectiveConfigAsync(tenantId, "ServiceMap", ct);
            var it = await _composer.GetEffectiveConfigAsync(tenantId, "Itinerary", ct);
            var br = await _composer.GetEffectiveConfigAsync(tenantId, "Branding", ct);
            var md = await _composer.GetEffectiveConfigAsync(tenantId, "Metadata", ct);
            var db = await _composer.GetEffectiveConfigAsync(tenantId, "Dashboard", ct);

            var stamp = $"{wf.PublishedVersion}.{sm.PublishedVersion}.{it.PublishedVersion}.{br.PublishedVersion}.{md.PublishedVersion}.{db.PublishedVersion}";

            if (_cache.TryGetValue<TenantHydratedAiContext>(CacheKey(tenantId), out var cached) &&
                cached != null && cached.ConfigVersionStamp == stamp)
            {
                return cached;
            }

            var tourStatuses = ExtractArrayCodes(wf.EffectiveJson, "tourStatuses", "code");
            var projectStatuses = ExtractArrayCodes(wf.EffectiveJson, "projectStatuses", "code");
            var serviceCats = ExtractArrayCodes(sm.EffectiveJson, "categories", "code");
            var corridors = ExtractStringArray(it.EffectiveJson, "corridors");
            var currency = ExtractScalar(br.EffectiveJson, "defaultCurrency") ?? "EUR";
            var brandName = ExtractScalar(br.EffectiveJson, "brandName") ?? $"Tenant #{tenantId}";
            var smartAgentName = ExtractScalar(br.EffectiveJson, "smartAgentName");
            if (string.IsNullOrWhiteSpace(smartAgentName))
                smartAgentName = TenantLogoService.DeriveDefaultSmartAgentName(brandName);

            var sb = new StringBuilder();
            sb.AppendLine($"tenant: {tenantId} # {brandName}");
            sb.AppendLine($"assistant_name: \"{smartAgentName}\"");
            sb.AppendLine($"currency: {currency}");
            sb.AppendLine($"cfg_v: \"{stamp}\"");
            sb.AppendLine($"tour_statuses: [{string.Join(",", tourStatuses.Take(10))}]");
            sb.AppendLine($"proj_statuses: [{string.Join(",", projectStatuses.Take(8))}]");
            sb.AppendLine($"services: [{string.Join(",", serviceCats.Take(12))}]");
            sb.AppendLine($"corridors: [{string.Join(",", corridors.Take(8))}]");

            var yaml = sb.ToString().TrimEnd();
            // Strictly enforce <260 token budget (~4 chars per token)
            if (yaml.Length > 980) yaml = yaml[..980];
            int estTokens = Math.Max(1, (int)Math.Ceiling(yaml.Length / 4.0));

            var result = new TenantHydratedAiContext(
                tenantId, stamp, yaml, estTokens, tourStatuses, serviceCats, corridors, currency, smartAgentName);

            _cache.Set(CacheKey(tenantId), result, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
                Size = 1
            });
            return result;
        }

        private static List<string> ExtractArrayCodes(string json, string arrayProp, string itemProp)
        {
            var list = new List<string>();
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty(arrayProp, out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in arr.EnumerateArray())
                    {
                        if (el.TryGetProperty(itemProp, out var p) && p.ValueKind == JsonValueKind.String)
                        {
                            var val = p.GetString();
                            if (!string.IsNullOrWhiteSpace(val)) list.Add(val);
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private static List<string> ExtractStringArray(string json, string arrayProp)
        {
            var list = new List<string>();
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty(arrayProp, out var arr) && arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in arr.EnumerateArray())
                    {
                        if (el.ValueKind == JsonValueKind.String)
                        {
                            var val = el.GetString();
                            if (!string.IsNullOrWhiteSpace(val)) list.Add(val);
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private static string? ExtractScalar(string json, string prop)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.String)
                    return p.GetString();
            }
            catch { }
            return null;
        }
    }
}
