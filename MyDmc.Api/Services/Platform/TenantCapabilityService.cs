using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services.Platform
{
    public sealed record QuotaCheckResult(bool Allowed, string Resource, long Current, long Limit, string UpgradePlan);

    public sealed record TenantQuotaSummary(
        string PlanTier,
        int UsersCurrent, int UsersLimit,
        int ActiveToursCurrent, int ActiveToursLimit,
        int StorageGbLimit,
        int MonthlyAiTokensLimit);

    public interface ITenantCapabilityService
    {
        bool EvaluateFormula(bool globalKillSwitch, bool planDefault, string? overrideState, bool roleAllowed = true);
        Task<bool> IsEnabledAsync(int tenantId, string capabilityKey, string? roleName = null, CancellationToken ct = default);
        Task<Dictionary<string, bool>> GetEffectiveCapabilitiesAsync(int tenantId, string? roleName = null, CancellationToken ct = default);
        Task<QuotaCheckResult> CheckQuotaAsync(int tenantId, string resource, CancellationToken ct = default);
        Task<TenantQuotaSummary> GetQuotaSummaryAsync(int tenantId, CancellationToken ct = default);
        void InvalidateTenantCache(int tenantId);
        void InvalidateAllCaches();
    }

    /// <summary>
    /// 3-Layer Deterministic Capability Engine (Sprint M3 — #12):
    /// Effective(T, F, R) = GlobalKillSwitch(F) && (TenantOverride(T, F) ?? PlanDefault(Plan(T), F)) && TenantRoleAllowed(T, F, R)
    /// </summary>
    public class TenantCapabilityService : ITenantCapabilityService
    {
        private const string VersionCacheKey = "cap_matrix_global_ver";
        private readonly MyDmcDbContext _db;
        private readonly IMemoryCache _cache;
        private readonly ITenantContext _tenantContext;

        public TenantCapabilityService(MyDmcDbContext db, IMemoryCache cache, ITenantContext tenantContext)
        {
            _db = db;
            _cache = cache;
            _tenantContext = tenantContext;
        }

        private int GetGlobalVersion()
        {
            if (_cache.TryGetValue(VersionCacheKey, out int v)) return v;
            _cache.Set(VersionCacheKey, 1, new MemoryCacheEntryOptions { Size = 1 });
            return 1;
        }

        private string TenantCacheKey(int tenantId) => $"cap_matrix_v{GetGlobalVersion()}:t{tenantId}";

        public void InvalidateTenantCache(int tenantId) => _cache.Remove(TenantCacheKey(tenantId));

        public void InvalidateAllCaches()
        {
            var next = GetGlobalVersion() + 1;
            _cache.Set(VersionCacheKey, next, new MemoryCacheEntryOptions { Size = 1 });
        }

        public bool EvaluateFormula(bool globalKillSwitch, bool planDefault, string? overrideState, bool roleAllowed = true)
        {
            if (!globalKillSwitch) return false;
            bool resolved = (overrideState ?? "InheritPlan").Trim() switch
            {
                var s when s.Equals("ForceOn", StringComparison.OrdinalIgnoreCase) => true,
                var s when s.Equals("ForceOff", StringComparison.OrdinalIgnoreCase) => false,
                _ => planDefault
            };
            return resolved && roleAllowed;
        }

        public async Task<bool> IsEnabledAsync(int tenantId, string capabilityKey, string? roleName = null, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(capabilityKey)) return false;
            var all = await GetEffectiveCapabilitiesAsync(tenantId, roleName, ct);
            return all.TryGetValue(capabilityKey, out var enabled) && enabled;
        }

        public async Task<Dictionary<string, bool>> GetEffectiveCapabilitiesAsync(int tenantId, string? roleName = null, CancellationToken ct = default)
        {
            var effTenantId = tenantId > 0 ? tenantId : 1;
            var key = TenantCacheKey(effTenantId);

            if (!_cache.TryGetValue(key, out Dictionary<string, bool>? map) || map == null)
            {
                using var bypass = _tenantContext.BeginSuperAdminBypassScope("capability-eval");
                var tenant = await _db.PlatformTenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == effTenantId, ct);
                var planKey = tenant?.PlanTier ?? "Enterprise";

                var plan = await _db.PlatformSubscriptionPlans.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.PlanKey == planKey, ct);
                var planCaps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (plan != null && !string.IsNullOrWhiteSpace(plan.IncludedCapabilitiesJson))
                {
                    try
                    {
                        var parsed = JsonSerializer.Deserialize<List<string>>(plan.IncludedCapabilitiesJson);
                        if (parsed != null)
                        {
                            foreach (var c in parsed) planCaps.Add(c);
                        }
                    }
                    catch { }
                }

                var globals = await _db.PlatformGlobalCapabilityFlags.AsNoTracking().ToListAsync(ct);
                var overrides = await _db.PlatformTenantFeatureOverrides.AsNoTracking()
                    .Where(o => o.TenantId == effTenantId)
                    .ToDictionaryAsync(o => o.CapabilityKey, o => o.OverrideState, StringComparer.OrdinalIgnoreCase, ct);

                map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (var g in globals)
                {
                    overrides.TryGetValue(g.CapabilityKey, out var ov);
                    map[g.CapabilityKey] = EvaluateFormula(
                        g.GlobalKillSwitchEnabled,
                        planCaps.Contains(g.CapabilityKey),
                        ov,
                        roleAllowed: true);
                }

                _cache.Set(key, map, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
                    Size = 1
                });
            }

            if (string.IsNullOrWhiteSpace(roleName) ||
                roleName.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
                roleName.Equals("Administrator", StringComparison.OrdinalIgnoreCase))
            {
                return new Dictionary<string, bool>(map, StringComparer.OrdinalIgnoreCase);
            }

            // Apply role restriction for Finance/Payroll screens if configured
            var result = new Dictionary<string, bool>(map, StringComparer.OrdinalIgnoreCase);
            if (roleName.Equals("Guide", StringComparison.OrdinalIgnoreCase))
            {
                result["Finance.CashFlowAndTreasury30_60_90"] = false;
                result["Finance.WhatIfScenarioSimulator"] = false;
                result["Accounting.PohodaXmlAdapter"] = false;
            }
            return result;
        }

        public async Task<TenantQuotaSummary> GetQuotaSummaryAsync(int tenantId, CancellationToken ct = default)
        {
            var effTenantId = tenantId > 0 ? tenantId : 1;
            using var bypass = _tenantContext.BeginSuperAdminBypassScope("quota-summary");
            var tenant = await _db.PlatformTenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == effTenantId, ct);
            var planKey = tenant?.PlanTier ?? "Enterprise";
            var plan = await _db.PlatformSubscriptionPlans.AsNoTracking().FirstOrDefaultAsync(p => p.PlanKey == planKey, ct);
            var ov = await _db.PlatformTenantQuotas.AsNoTracking().FirstOrDefaultAsync(q => q.TenantId == effTenantId, ct);

            var usersCount = await _db.Users.IgnoreQueryFilters().CountAsync(u => u.TenantId == effTenantId && u.IsActive, ct);
            var yearStart = new DateTime(DateTime.UtcNow.Year, 1, 1);
            var toursCount = await _db.Tours.IgnoreQueryFilters().CountAsync(t => t.TenantId == effTenantId && t.ArrivalDate >= yearStart, ct);

            return new TenantQuotaSummary(
                planKey,
                usersCount, ov?.MaxUsersOverride ?? plan?.MaxUsers ?? 250,
                toursCount, ov?.MaxActiveToursOverride ?? plan?.MaxActiveToursPerYear ?? 5000,
                ov?.MaxStorageGbOverride ?? plan?.MaxStorageGb ?? 500,
                ov?.MonthlyAiTokensOverride ?? plan?.MonthlyAiTokens ?? 15_000_000);
        }

        public async Task<QuotaCheckResult> CheckQuotaAsync(int tenantId, string resource, CancellationToken ct = default)
        {
            var s = await GetQuotaSummaryAsync(tenantId, ct);
            var upgrade = s.PlanTier == "Starter" ? "Growth" : "Enterprise";
            return resource.ToLowerInvariant() switch
            {
                "users" or "maxusers" => new QuotaCheckResult(s.UsersCurrent < s.UsersLimit, "MaxUsers", s.UsersCurrent, s.UsersLimit, upgrade),
                "tours" or "maxactivetoursperyear" => new QuotaCheckResult(s.ActiveToursCurrent < s.ActiveToursLimit, "MaxActiveToursPerYear", s.ActiveToursCurrent, s.ActiveToursLimit, upgrade),
                _ => new QuotaCheckResult(true, resource, 0, int.MaxValue, upgrade)
            };
        }
    }
}
