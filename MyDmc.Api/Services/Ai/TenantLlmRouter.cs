using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Ai;

namespace MyDmc.Api.Services.Ai
{
    public sealed record TenantAiUsageSummary(
        int TenantId,
        string YearMonth,
        string RoutingTier,
        int UsedTokens,
        int MonthlyTokenLimit,
        int UsedVisionPages,
        int MonthlyVisionPageLimit,
        double UsagePct,
        int WarningThresholdPct,
        bool SoftWarningActive,
        bool Tier0FallbackActive,
        decimal TotalEstimatedCostUsd,
        IReadOnlyList<object> BySkill);

    public sealed record LlmRouteDecision(
        string EffectiveTier,
        bool FallbackToTier0,
        bool SoftWarningActive,
        string? WarningMessage,
        int RemainingTokens);

    public interface ITenantLlmRouter
    {
        Task<AiTenantConfiguration> GetOrCreateConfigAsync(int tenantId, CancellationToken ct = default);
        Task<TenantAiUsageSummary> GetUsageSummaryAsync(int tenantId, CancellationToken ct = default);
        Task<LlmRouteDecision> ResolveRouteAsync(int tenantId, int estimatedTokens, CancellationToken ct = default);
        Task LogUsageAsync(
            int tenantId, string skillKey, string routingTier, int inputTokens, int outputTokens, int visionPages, bool fallbackToTier0, string actorEmail, CancellationToken ct = default);
    }

    public class TenantLlmRouter : ITenantLlmRouter
    {
        private readonly MyDmcDbContext _db;

        public TenantLlmRouter(MyDmcDbContext db)
        {
            _db = db;
        }

        public async Task<AiTenantConfiguration> GetOrCreateConfigAsync(int tenantId, CancellationToken ct = default)
        {
            var cfg = await _db.AiTenantConfigurations.FirstOrDefaultAsync(c => c.TenantId == tenantId, ct);
            if (cfg != null) return cfg;

            cfg = new AiTenantConfiguration
            {
                TenantId = tenantId,
                RoutingTier = "Tier1_PlatformManaged",
                ByokProvider = "None",
                PersonaCurrency = "EUR",
                DefaultTargetMarginPct = 18.00m,
                DefaultLanguage = "en",
                AllowedCorridorsJson = "[\"EU-CENTRAL\"]",
                HotelSourcingMode = "MasterDataOnly",
                UpdatedAtUtc = DateTime.UtcNow
            };
            _db.AiTenantConfigurations.Add(cfg);
            await _db.SaveChangesAsync(ct);
            return cfg;
        }

        private async Task<AiTenantQuotaBudget> GetOrCreateBudgetAsync(int tenantId, CancellationToken ct)
        {
            var ym = DateTime.UtcNow.ToString("yyyy-MM");
            var budget = await _db.AiTenantQuotaBudgets.FirstOrDefaultAsync(b => b.TenantId == tenantId && b.YearMonth == ym, ct);
            if (budget != null) return budget;

            var tenant = await _db.PlatformTenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            int limit = (tenant?.PlanTier ?? "Growth") switch
            {
                "Starter" => 300_000,
                "Enterprise" => 15_000_000,
                _ => 3_000_000
            };
            budget = new AiTenantQuotaBudget
            {
                TenantId = tenantId,
                YearMonth = ym,
                MonthlyTokenLimit = limit,
                MonthlyVisionPageLimit = 500,
                WarningThresholdPct = 80,
                UpdatedAtUtc = DateTime.UtcNow
            };
            _db.AiTenantQuotaBudgets.Add(budget);
            await _db.SaveChangesAsync(ct);
            return budget;
        }

        public async Task<TenantAiUsageSummary> GetUsageSummaryAsync(int tenantId, CancellationToken ct = default)
        {
            var cfg = await GetOrCreateConfigAsync(tenantId, ct);
            var budget = await GetOrCreateBudgetAsync(tenantId, ct);
            var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);

            var rows = await _db.AiTenantUsageLedger.AsNoTracking()
                .Where(l => l.TenantId == tenantId && l.CreatedAtUtc >= monthStart)
                .ToListAsync(ct);

            int usedTokens = rows.Sum(r => r.InputTokens + r.OutputTokens);
            int usedVision = rows.Sum(r => r.VisionPages);
            double pct = budget.MonthlyTokenLimit > 0 ? Math.Round((usedTokens * 100.0) / budget.MonthlyTokenLimit, 2) : 0;
            bool softWarn = pct >= budget.WarningThresholdPct;
            bool fallbackActive = cfg.RoutingTier != "Tier2_Byok" && usedTokens >= budget.MonthlyTokenLimit;

            var bySkill = rows
                .GroupBy(r => r.SkillKey)
                .Select(g => (object)new
                {
                    skillKey = g.Key,
                    calls = g.Count(),
                    tokens = g.Sum(x => x.InputTokens + x.OutputTokens),
                    visionPages = g.Sum(x => x.VisionPages),
                    costUsd = Math.Round(g.Sum(x => x.EstimatedCostUsd), 4)
                })
                .ToList();

            return new TenantAiUsageSummary(
                tenantId,
                budget.YearMonth,
                cfg.RoutingTier,
                usedTokens,
                budget.MonthlyTokenLimit,
                usedVision,
                budget.MonthlyVisionPageLimit,
                pct,
                budget.WarningThresholdPct,
                softWarn,
                fallbackActive,
                Math.Round(rows.Sum(r => r.EstimatedCostUsd), 4),
                bySkill);
        }

        public async Task<LlmRouteDecision> ResolveRouteAsync(int tenantId, int estimatedTokens, CancellationToken ct = default)
        {
            var cfg = await GetOrCreateConfigAsync(tenantId, ct);
            var usage = await GetUsageSummaryAsync(tenantId, ct);

            if (cfg.RoutingTier == "Tier0_Deterministic")
            {
                return new LlmRouteDecision("Tier0_Deterministic", true, false, null, Math.Max(0, usage.MonthlyTokenLimit - usage.UsedTokens));
            }

            if (cfg.RoutingTier == "Tier2_Byok" && !string.IsNullOrWhiteSpace(cfg.ByokApiKeyEncrypted))
            {
                return new LlmRouteDecision("Tier2_Byok", false, false, null, int.MaxValue);
            }

            if (usage.UsedTokens >= usage.MonthlyTokenLimit)
            {
                return new LlmRouteDecision(
                    "Tier0_Deterministic",
                    true,
                    true,
                    "Monthly AI quota reached (100%). Gracefully degraded to Tier-0 Deterministic C# Core with zero disruption.",
                    0);
            }

            bool softWarn = usage.UsagePct >= usage.WarningThresholdPct ||
                            ((usage.UsedTokens + estimatedTokens) * 100.0 / Math.Max(1, usage.MonthlyTokenLimit)) >= usage.WarningThresholdPct;

            return new LlmRouteDecision(
                "Tier1_PlatformManaged",
                false,
                softWarn,
                softWarn ? $"AI usage is at {usage.UsagePct:F1}% of your monthly quota." : null,
                Math.Max(0, usage.MonthlyTokenLimit - usage.UsedTokens));
        }

        public async Task LogUsageAsync(
            int tenantId, string skillKey, string routingTier, int inputTokens, int outputTokens, int visionPages, bool fallbackToTier0, string actorEmail, CancellationToken ct = default)
        {
            decimal cost = routingTier == "Tier0_Deterministic" || fallbackToTier0
                ? 0m
                : Math.Round(((inputTokens + outputTokens) / 1000m) * 0.0004m + (visionPages * 0.002m), 6);

            _db.AiTenantUsageLedger.Add(new AiTenantUsageLedger
            {
                TenantId = tenantId,
                SkillKey = skillKey,
                RoutingTier = routingTier,
                InputTokens = fallbackToTier0 ? 0 : inputTokens,
                OutputTokens = fallbackToTier0 ? 0 : outputTokens,
                VisionPages = fallbackToTier0 ? 0 : visionPages,
                EstimatedCostUsd = cost,
                FallbackToTier0 = fallbackToTier0,
                ActorEmail = string.IsNullOrWhiteSpace(actorEmail) ? "system@mydmc.ai" : actorEmail,
                CreatedAtUtc = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
        }
    }
}
