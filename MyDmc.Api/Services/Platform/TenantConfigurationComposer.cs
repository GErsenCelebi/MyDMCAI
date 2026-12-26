using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Platform;

namespace MyDmc.Api.Services.Platform
{
    public sealed record ComposedConfigResult(
        int TenantId,
        string ConfigDomain,
        int PublishedVersion,
        string EffectiveJson,
        string OverlayJson,
        string DefaultsJson,
        string Checksum);

    public sealed record ConfigDiffEntry(string Path, string ChangeType, string? Before, string? After);

    public sealed record ConfigDiffResult(
        int TenantId,
        string ConfigDomain,
        int FromVersion,
        int ToVersion,
        IReadOnlyList<ConfigDiffEntry> Changes);

    public interface ITenantConfigurationComposer
    {
        JsonObject ApplyRfc7396MergePatch(JsonObject target, JsonObject patch);
        (bool Valid, List<string> Errors) ValidatePatch(string configDomain, string patchJson);
        Task<ComposedConfigResult> GetEffectiveConfigAsync(int tenantId, string configDomain, CancellationToken ct = default);
        Task<IReadOnlyList<PlatformTenantConfiguration>> GetVersionsAsync(int tenantId, string configDomain, CancellationToken ct = default);
        Task<PlatformTenantConfiguration> SaveDraftAsync(int tenantId, string configDomain, string patchJson, string actorEmail, CancellationToken ct = default);
        Task<PlatformTenantConfiguration> PublishDraftAsync(int tenantId, string configDomain, int version, string actorEmail, CancellationToken ct = default);
        Task<PlatformTenantConfiguration> RollbackToVersionAsync(int tenantId, string configDomain, int targetVersion, string actorEmail, CancellationToken ct = default);
        Task<ConfigDiffResult> DiffVersionsAsync(int tenantId, string configDomain, int fromVersion, int toVersion, CancellationToken ct = default);
        Task<string> ResolveStrategyKeyAsync(int tenantId, string contractName, string defaultKey, CancellationToken ct = default);
        void EvictTenantDomainCache(int tenantId, string configDomain);
    }

    /// <summary>
    /// Layer-2 Anti-Coupling Engine: composes immutable PlatformDefaults/*.default.json
    /// with per-tenant RFC 7396 JSON Merge Patch overlays in [dbo].[Platform_TenantConfigurations].
    /// Supports Draft/Publish/Diff/1-click Rollback with instant single-tenant cache eviction.
    /// </summary>
    public class TenantConfigurationComposer : ITenantConfigurationComposer
    {
        public static readonly HashSet<string> SupportedDomains = new(StringComparer.OrdinalIgnoreCase)
        {
            "Branding", "Workflow", "ServiceMap", "Itinerary", "Metadata", "Dashboard", "Preset"
        };

        private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = false };
        private readonly MyDmcDbContext _db;
        private readonly IMemoryCache _cache;
        private readonly string _defaultsRoot;

        public TenantConfigurationComposer(MyDmcDbContext db, IMemoryCache cache, IWebHostEnvironment env)
        {
            _db = db;
            _cache = cache;
            var contentRoot = string.IsNullOrWhiteSpace(env.ContentRootPath)
                ? Directory.GetCurrentDirectory()
                : env.ContentRootPath;
            _defaultsRoot = Path.Combine(contentRoot, "PlatformDefaults");
        }

        private static string CacheKey(int tenantId, string configDomain) =>
            $"tenant_cfg_v1:{tenantId}:{configDomain.Trim().ToLowerInvariant()}";

        private static string StrategyCacheKey(int tenantId, string contractName) =>
            $"tenant_strat_v1:{tenantId}:{contractName.Trim().ToLowerInvariant()}";

        public void EvictTenantDomainCache(int tenantId, string configDomain)
        {
            _cache.Remove(CacheKey(tenantId, configDomain));
        }

        /// <summary>
        /// Pure RFC 7396 JSON Merge Patch:
        /// - null removes the target key
        /// - nested objects merge recursively
        /// - arrays and primitives replace the target value
        /// </summary>
        public JsonObject ApplyRfc7396MergePatch(JsonObject target, JsonObject patch)
        {
            var result = target.DeepClone().AsObject();
            foreach (var kv in patch)
            {
                if (kv.Value == null)
                {
                    result.Remove(kv.Key);
                }
                else if (kv.Value is JsonObject patchObj && result[kv.Key] is JsonObject existingObj)
                {
                    result[kv.Key] = ApplyRfc7396MergePatch(existingObj, patchObj);
                }
                else
                {
                    result[kv.Key] = kv.Value.DeepClone();
                }
            }
            return result;
        }

        public (bool Valid, List<string> Errors) ValidatePatch(string configDomain, string patchJson)
        {
            var errors = new List<string>();
            if (!SupportedDomains.Contains(configDomain))
            {
                errors.Add($"Unsupported configuration domain '{configDomain}'. Allowed: {string.Join(", ", SupportedDomains)}.");
                return (false, errors);
            }

            if (string.IsNullOrWhiteSpace(patchJson))
            {
                errors.Add("Patch JSON payload cannot be empty.");
                return (false, errors);
            }

            JsonNode? parsed;
            try
            {
                parsed = JsonNode.Parse(patchJson);
            }
            catch (JsonException ex)
            {
                errors.Add($"Invalid JSON syntax: {ex.Message}");
                return (false, errors);
            }

            if (parsed is not JsonObject obj)
            {
                errors.Add("RFC 7396 patch root must be a JSON object.");
                return (false, errors);
            }

            // Domain-specific deterministic guards
            if (configDomain.Equals("Workflow", StringComparison.OrdinalIgnoreCase))
            {
                if (obj.TryGetPropertyValue("tourStatuses", out var ts) && ts != null && ts is not JsonArray)
                    errors.Add("Workflow.tourStatuses must be an array.");
                if (obj.TryGetPropertyValue("projectStatuses", out var ps) && ps != null && ps is not JsonArray)
                    errors.Add("Workflow.projectStatuses must be an array.");
                if (obj.TryGetPropertyValue("transitions", out var tr) && tr != null && tr is not JsonArray)
                    errors.Add("Workflow.transitions must be an array.");
            }
            else if (configDomain.Equals("ServiceMap", StringComparison.OrdinalIgnoreCase))
            {
                if (obj.TryGetPropertyValue("categories", out var cats) && cats != null && cats is not JsonArray)
                    errors.Add("ServiceMap.categories must be an array.");
            }
            else if (configDomain.Equals("Itinerary", StringComparison.OrdinalIgnoreCase))
            {
                if (obj.TryGetPropertyValue("freeTourLeaderRatio", out var ftl) && ftl != null &&
                    (!int.TryParse(ftl.ToJsonString(), out var ratio) || ratio < 0 || ratio > 200))
                {
                    errors.Add("Itinerary.freeTourLeaderRatio must be an integer between 0 and 200.");
                }
            }
            else if (configDomain.Equals("Branding", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var colorKey in new[] { "primaryColor", "accentColor", "sidebarBg" })
                {
                    if (obj.TryGetPropertyValue(colorKey, out var val) && val != null)
                    {
                        var s = val.ToString();
                        if (!string.IsNullOrEmpty(s) && !System.Text.RegularExpressions.Regex.IsMatch(s, "^#[0-9a-fA-F]{3,8}$"))
                        {
                            errors.Add($"Branding.{colorKey} must be a valid hex color (e.g. #2563eb).");
                        }
                    }
                }
            }

            return (errors.Count == 0, errors);
        }

        public async Task<ComposedConfigResult> GetEffectiveConfigAsync(int tenantId, string configDomain, CancellationToken ct = default)
        {
            var normalizedDomain = NormalizeDomain(configDomain);
            var key = CacheKey(tenantId, normalizedDomain);
            if (_cache.TryGetValue(key, out ComposedConfigResult? cached) && cached != null)
            {
                return cached;
            }

            var defaultsJson = LoadDefaultJson(normalizedDomain);
            var published = await _db.PlatformTenantConfigurations
                .AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.ConfigDomain == normalizedDomain && c.Status == "Published")
                .OrderByDescending(c => c.Version)
                .FirstOrDefaultAsync(ct);

            var overlayJson = published?.PayloadJson ?? "{}";
            var baseObj = JsonNode.Parse(defaultsJson)?.AsObject() ?? new JsonObject();
            JsonObject patchObj;
            try { patchObj = JsonNode.Parse(overlayJson)?.AsObject() ?? new JsonObject(); }
            catch { patchObj = new JsonObject(); }

            var merged = ApplyRfc7396MergePatch(baseObj, patchObj);
            var effectiveJson = merged.ToJsonString(PrettyJson);
            var checksum = ComputeSha256(effectiveJson);

            var result = new ComposedConfigResult(
                tenantId,
                normalizedDomain,
                published?.Version ?? 0,
                effectiveJson,
                overlayJson,
                defaultsJson,
                checksum);

            _cache.Set(key, result, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
                Size = 1
            });

            return result;
        }

        public async Task<IReadOnlyList<PlatformTenantConfiguration>> GetVersionsAsync(int tenantId, string configDomain, CancellationToken ct = default)
        {
            var normalizedDomain = NormalizeDomain(configDomain);
            return await _db.PlatformTenantConfigurations
                .AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.ConfigDomain == normalizedDomain)
                .OrderByDescending(c => c.Version)
                .ToListAsync(ct);
        }

        public async Task<PlatformTenantConfiguration> SaveDraftAsync(
            int tenantId, string configDomain, string patchJson, string actorEmail, CancellationToken ct = default)
        {
            var normalizedDomain = NormalizeDomain(configDomain);
            var (valid, errors) = ValidatePatch(normalizedDomain, patchJson);
            if (!valid)
            {
                throw new InvalidOperationException($"Invalid {normalizedDomain} configuration patch: {string.Join("; ", errors)}");
            }

            var maxVersion = await _db.PlatformTenantConfigurations
                .Where(c => c.TenantId == tenantId && c.ConfigDomain == normalizedDomain)
                .Select(c => (int?)c.Version)
                .MaxAsync(ct) ?? 0;

            var draft = new PlatformTenantConfiguration
            {
                TenantId = tenantId,
                ConfigDomain = normalizedDomain,
                Version = maxVersion + 1,
                Status = "Draft",
                PayloadJson = patchJson,
                Checksum = ComputeSha256(patchJson),
                PublishedBy = actorEmail,
                CreatedAtUtc = DateTime.UtcNow
            };
            _db.PlatformTenantConfigurations.Add(draft);
            await _db.SaveChangesAsync(ct);
            return draft;
        }

        public async Task<PlatformTenantConfiguration> PublishDraftAsync(
            int tenantId, string configDomain, int version, string actorEmail, CancellationToken ct = default)
        {
            var normalizedDomain = NormalizeDomain(configDomain);
            var target = await _db.PlatformTenantConfigurations
                .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.ConfigDomain == normalizedDomain && c.Version == version, ct)
                ?? throw new KeyNotFoundException($"Configuration version v{version} not found for tenant #{tenantId}/{normalizedDomain}.");

            var previousPublished = await _db.PlatformTenantConfigurations
                .Where(c => c.TenantId == tenantId && c.ConfigDomain == normalizedDomain && c.Status == "Published" && c.Id != target.Id)
                .ToListAsync(ct);
            foreach (var prev in previousPublished)
            {
                prev.Status = "Archived";
            }

            target.Status = "Published";
            target.PublishedBy = actorEmail;
            target.PublishedAtUtc = DateTime.UtcNow;

            var tenant = await _db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            if (tenant != null)
            {
                tenant.PublishedConfigVersion = target.Version;
                tenant.UpdatedAtUtc = DateTime.UtcNow;
                if (normalizedDomain == "Branding")
                {
                    var effective = ApplyRfc7396MergePatch(
                        JsonNode.Parse(LoadDefaultJson("Branding"))?.AsObject() ?? new JsonObject(),
                        JsonNode.Parse(target.PayloadJson)?.AsObject() ?? new JsonObject());
                    tenant.BrandingJson = effective.ToJsonString(PrettyJson);
                }
            }

            await _db.SaveChangesAsync(ct);
            EvictTenantDomainCache(tenantId, normalizedDomain);
            return target;
        }

        public async Task<PlatformTenantConfiguration> RollbackToVersionAsync(
            int tenantId, string configDomain, int targetVersion, string actorEmail, CancellationToken ct = default)
        {
            var normalizedDomain = NormalizeDomain(configDomain);
            var source = await _db.PlatformTenantConfigurations
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.ConfigDomain == normalizedDomain && c.Version == targetVersion, ct)
                ?? throw new KeyNotFoundException($"Rollback target version v{targetVersion} not found for tenant #{tenantId}/{normalizedDomain}.");

            var draft = await SaveDraftAsync(tenantId, normalizedDomain, source.PayloadJson, actorEmail, ct);
            return await PublishDraftAsync(tenantId, normalizedDomain, draft.Version, actorEmail, ct);
        }

        public async Task<ConfigDiffResult> DiffVersionsAsync(
            int tenantId, string configDomain, int fromVersion, int toVersion, CancellationToken ct = default)
        {
            var normalizedDomain = NormalizeDomain(configDomain);
            var fromCfg = await _db.PlatformTenantConfigurations.AsNoTracking()
                .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.ConfigDomain == normalizedDomain && c.Version == fromVersion, ct);
            var toCfg = await _db.PlatformTenantConfigurations.AsNoTracking()
                .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.ConfigDomain == normalizedDomain && c.Version == toVersion, ct);

            var fromObj = TryParseObject(fromCfg?.PayloadJson ?? "{}");
            var toObj = TryParseObject(toCfg?.PayloadJson ?? "{}");
            var changes = new List<ConfigDiffEntry>();
            CollectDiff(string.Empty, fromObj, toObj, changes);
            return new ConfigDiffResult(tenantId, normalizedDomain, fromVersion, toVersion, changes);
        }

        public async Task<string> ResolveStrategyKeyAsync(int tenantId, string contractName, string defaultKey, CancellationToken ct = default)
        {
            var key = StrategyCacheKey(tenantId, contractName);
            if (_cache.TryGetValue(key, out string? cached) && !string.IsNullOrEmpty(cached))
            {
                return cached;
            }

            var binding = await _db.PlatformTenantStrategyBindings
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.ContractName == contractName && b.IsActive, ct);

            var resolved = string.IsNullOrWhiteSpace(binding?.StrategyKey) ? defaultKey : binding!.StrategyKey;
            _cache.Set(key, resolved, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
                Size = 1
            });
            return resolved;
        }

        public void EvictStrategyCache(int tenantId, string contractName) => _cache.Remove(StrategyCacheKey(tenantId, contractName));

        private string LoadDefaultJson(string normalizedDomain)
        {
            var candidates = new[]
            {
                Path.Combine(_defaultsRoot, $"{normalizedDomain}.default.json"),
                Path.Combine(AppContext.BaseDirectory, "PlatformDefaults", $"{normalizedDomain}.default.json")
            };
            foreach (var p in candidates)
            {
                if (File.Exists(p)) return File.ReadAllText(p, Encoding.UTF8);
            }
            return "{}";
        }

        private static string NormalizeDomain(string domain)
        {
            var match = SupportedDomains.FirstOrDefault(d => d.Equals(domain?.Trim(), StringComparison.OrdinalIgnoreCase));
            return match ?? (domain ?? "Preset").Trim();
        }

        private static JsonObject TryParseObject(string json)
        {
            try { return JsonNode.Parse(json)?.AsObject() ?? new JsonObject(); }
            catch { return new JsonObject(); }
        }

        private static void CollectDiff(string prefix, JsonObject a, JsonObject b, List<ConfigDiffEntry> changes)
        {
            var allKeys = a.Select(k => k.Key).Union(b.Select(k => k.Key)).OrderBy(k => k);
            foreach (var k in allKeys)
            {
                var path = string.IsNullOrEmpty(prefix) ? k : $"{prefix}.{k}";
                var inA = a.TryGetPropertyValue(k, out var valA);
                var inB = b.TryGetPropertyValue(k, out var valB);
                if (!inA && inB)
                {
                    changes.Add(new ConfigDiffEntry(path, "Added", null, valB?.ToJsonString()));
                }
                else if (inA && !inB)
                {
                    changes.Add(new ConfigDiffEntry(path, "Removed", valA?.ToJsonString(), null));
                }
                else if (valA is JsonObject objA && valB is JsonObject objB)
                {
                    CollectDiff(path, objA, objB, changes);
                }
                else if (valA?.ToJsonString() != valB?.ToJsonString())
                {
                    changes.Add(new ConfigDiffEntry(path, "Modified", valA?.ToJsonString(), valB?.ToJsonString()));
                }
            }
        }

        private static string ComputeSha256(string input) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
    }
}
