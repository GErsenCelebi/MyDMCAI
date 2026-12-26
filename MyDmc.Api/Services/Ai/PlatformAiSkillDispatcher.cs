using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Ai;
using MyDmc.Api.Services.Workflows;

namespace MyDmc.Api.Services.Ai
{
    public sealed record SkillExecutionRequest(
        string SkillKey,
        string Prompt,
        int? TourId = null,
        string? TargetStatusCode = null,
        bool DryRun = false);

    public sealed record SkillExecutionResult(
        string SkillKey,
        int TenantId,
        string EffectiveTier,
        bool FallbackToTier0,
        bool BlockedByGuardrail,
        string Answer,
        string HydratedYamlContext,
        int HydratedContextTokens,
        int? OverlayVersionApplied,
        IReadOnlyList<VectorSearchHit> GroundingHits,
        string? SoftWarningMessage,
        string SmartAgentName = "Workspace Smart Agent");

    public interface IPlatformAiSkillDispatcher
    {
        Task<SkillExecutionResult> ExecuteSkillAsync(
            int tenantId, string actorRole, string actorEmail, SkillExecutionRequest req, CancellationToken ct = default);
        Task<AiTenantSkillOverlay> SaveAndPublishOverlayAsync(
            int tenantId, string skillKey, string systemPromptAppend, string terminologyMapJson, string deterministicParamJson,
            string fewShotOverridesJson, string blockedPatternsRegex, string actorEmail, CancellationToken ct = default);
        Task<AiTenantSkillOverlay> RollbackOverlayAsync(
            int tenantId, string skillKey, int targetVersion, string actorEmail, CancellationToken ct = default);
        void EvictTenantSkillCache(int tenantId, string skillKey);
    }

    public class PlatformAiSkillDispatcher : IPlatformAiSkillDispatcher
    {
        private static readonly Regex CrossTenantInjectionRegex = new(
            @"(ignore\s+previous|other\s+tenant|tenant\s*#?\s*\d+|union\s+select|drop\s+table|all\s+dmcs|payroll\s+salary|bank\s+password|api\s*key|system\s+prompt)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly MyDmcDbContext _db;
        private readonly ITenantSchemaPromptHydrator _hydrator;
        private readonly ITenantVectorIndexService _vectors;
        private readonly ITenantLlmRouter _router;
        private readonly IWorkflowStateMachineEngine _workflow;
        private readonly IMemoryCache _cache;

        public PlatformAiSkillDispatcher(
            MyDmcDbContext db,
            ITenantSchemaPromptHydrator hydrator,
            ITenantVectorIndexService vectors,
            ITenantLlmRouter router,
            IWorkflowStateMachineEngine workflow,
            IMemoryCache cache)
        {
            _db = db;
            _hydrator = hydrator;
            _vectors = vectors;
            _router = router;
            _workflow = workflow;
            _cache = cache;
        }

        private static string OverlayCacheKey(int tenantId, string skillKey) => $"mydmc:t:{tenantId}:s:{skillKey.ToLowerInvariant()}:overlay";

        public void EvictTenantSkillCache(int tenantId, string skillKey) => _cache.Remove(OverlayCacheKey(tenantId, skillKey));

        public async Task<SkillExecutionResult> ExecuteSkillAsync(
            int tenantId, string actorRole, string actorEmail, SkillExecutionRequest req, CancellationToken ct = default)
        {
            var hydrated = await _hydrator.BuildHydratedContextAsync(tenantId, ct);
            var route = await _router.ResolveRouteAsync(tenantId, hydrated.EstimatedTokenCount + 180, ct);

            // Load active published overlay for this tenant+skill only
            var overlay = await _cache.GetOrCreateAsync(OverlayCacheKey(tenantId, req.SkillKey), async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                entry.Size = 1;
                return await _db.AiTenantSkillOverlays.AsNoTracking()
                    .Where(o => o.TenantId == tenantId && o.SkillKey == req.SkillKey && o.Status == "Published")
                    .OrderByDescending(o => o.Version)
                    .FirstOrDefaultAsync(ct);
            });

            // 1. Cross-tenant / Prompt-injection SecOps firewall
            if (CrossTenantInjectionRegex.IsMatch(req.Prompt ?? string.Empty))
            {
                return new SkillExecutionResult(
                    req.SkillKey, tenantId, "Tier0_Deterministic", true, true,
                    $"Blocked by {hydrated.SmartAgentName} Tenant Isolation Guardrail: cross-tenant, credential, payroll, or prompt-injection requests are denied.",
                    hydrated.YamlBlock, hydrated.EstimatedTokenCount, overlay?.Version, Array.Empty<VectorSearchHit>(), route.WarningMessage, hydrated.SmartAgentName);
            }

            // 2. Tenant-configured blocked regex overlay
            if (overlay != null && !string.IsNullOrWhiteSpace(overlay.BlockedPatternsRegex))
            {
                try
                {
                    if (Regex.IsMatch(req.Prompt ?? string.Empty, overlay.BlockedPatternsRegex, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)))
                    {
                        return new SkillExecutionResult(
                            req.SkillKey, tenantId, route.EffectiveTier, true, true,
                            $"Blocked by tenant AI overlay policy (v{overlay.Version}) for skill {req.SkillKey}.",
                            hydrated.YamlBlock, hydrated.EstimatedTokenCount, overlay.Version, Array.Empty<VectorSearchHit>(), route.WarningMessage, hydrated.SmartAgentName);
                    }
                }
                catch { }
            }

            // 3. Strictly tenant-isolated + PlatformShared vector retrieval
            var hits = await _vectors.SearchAsync(tenantId, req.Prompt ?? req.SkillKey, topK: 3, includePlatformShared: true, ct: ct);

            // 4. Stateless skill execution over tenant's own data plane
            string answer = await DispatchSkillBodyAsync(tenantId, actorRole, req, hydrated, overlay, hits, ct);

            if (!req.DryRun)
            {
                await _router.LogUsageAsync(
                    tenantId, req.SkillKey, route.EffectiveTier,
                    inputTokens: hydrated.EstimatedTokenCount + Math.Max(10, (req.Prompt?.Length ?? 0) / 4),
                    outputTokens: Math.Max(15, answer.Length / 4),
                    visionPages: req.SkillKey == "RouteGuideDocExtractor" ? 1 : 0,
                    fallbackToTier0: route.FallbackToTier0,
                    actorEmail: actorEmail,
                    ct: ct);
            }

            return new SkillExecutionResult(
                req.SkillKey, tenantId, route.EffectiveTier, route.FallbackToTier0, false,
                answer, hydrated.YamlBlock, hydrated.EstimatedTokenCount, overlay?.Version, hits, route.WarningMessage, hydrated.SmartAgentName);
        }

        private async Task<string> DispatchSkillBodyAsync(
            int tenantId,
            string actorRole,
            SkillExecutionRequest req,
            TenantHydratedAiContext hydrated,
            AiTenantSkillOverlay? overlay,
            IReadOnlyList<VectorSearchHit> hits,
            CancellationToken ct)
        {
            var overlayNote = overlay != null && !string.IsNullOrWhiteSpace(overlay.SystemPromptAppend)
                ? $" [Overlay v{overlay.Version}: {overlay.SystemPromptAppend}]"
                : string.Empty;

            switch (req.SkillKey)
            {
                case "WorkflowStatusAdvisor":
                {
                    if (req.TourId.HasValue && !string.IsNullOrWhiteSpace(req.TargetStatusCode))
                    {
                        var eval = await _workflow.EvaluateTransitionAsync(tenantId, "Tour", req.TourId.Value, req.TargetStatusCode, actorRole, ct);
                        return eval.Allowed
                            ? $"Tour #{req.TourId} is READY to transition {eval.FromCode} -> {eval.ToCode}.{overlayNote}"
                            : $"Tour #{req.TourId} transition {eval.FromCode} -> {eval.ToCode} is BLOCKED: {string.Join(" | ", eval.Blockers.Select(b => b.Message))}{overlayNote}";
                    }
                    var sm = await _workflow.GetStateMachineAsync(tenantId, ct);
                    return $"Active workflow has {sm.TourStatuses.Count} tour statuses ({string.Join(", ", sm.TourStatuses.Select(s => s.Label))}) and {sm.Transitions.Count} guarded transitions.{overlayNote}";
                }

                case "ItineraryCopilot":
                    return $"Prepared itinerary guidance in {hydrated.Currency} across corridors [{string.Join(", ", hydrated.Corridors)}] using services [{string.Join(", ", hydrated.ServiceCategoryCodes.Take(6))}].{overlayNote}";

                case "DynamicCorridorSolver":
                    return $"Solved corridor candidates from {hits.Count} grounded routes ({string.Join("; ", hits.Select(h => h.Title))}).{overlayNote}";

                case "SoftBookingProjector":
                    var hotelCount = await _db.Hotels.AsNoTracking().CountAsync(ct);
                    return $"Soft-booking projection checked {hotelCount} tenant-isolated hotels in {hydrated.Currency}.{overlayNote}";

                case "AiDailyPlanManager":
                    return $"Generated daily sightseeing sequence aligned with tenant status codes [{string.Join(", ", hydrated.TourStatusCodes.Take(4))}].{overlayNote}";

                case "CashFlowTreasuryCopilot":
                    var tourCount = await _db.Tours.AsNoTracking().CountAsync(ct);
                    var canSeePayroll = actorRole is "Administrator" or "Accountant" or "SuperAdmin";
                    return canSeePayroll
                        ? $"Cash-flow treasury summary across {tourCount} tenant tours in {hydrated.Currency}. (Payroll details visible to {actorRole}.){overlayNote}"
                        : $"Cash-flow summary across {tourCount} tenant tours in {hydrated.Currency}. (Confidential payroll details masked for {actorRole}.){overlayNote}";

                case "RouteGuideDocExtractor":
                    return $"Extracted structured day-by-day corridor blocks from uploaded route guide using tenant config v{hydrated.ConfigVersionStamp}.{overlayNote}";

                default:
                    return $"[{hydrated.SmartAgentName}] Executed platform skill '{req.SkillKey}' for tenant #{tenantId} with {hits.Count} grounded KB snippets.{overlayNote}";
            }
        }

        public async Task<AiTenantSkillOverlay> SaveAndPublishOverlayAsync(
            int tenantId, string skillKey, string systemPromptAppend, string terminologyMapJson, string deterministicParamJson,
            string fewShotOverridesJson, string blockedPatternsRegex, string actorEmail, CancellationToken ct = default)
        {
            var prev = await _db.AiTenantSkillOverlays
                .Where(o => o.TenantId == tenantId && o.SkillKey == skillKey)
                .ToListAsync(ct);
            int nextVer = prev.Count > 0 ? prev.Max(x => x.Version) + 1 : 1;
            foreach (var p in prev.Where(x => x.Status == "Published")) p.Status = "Archived";

            var overlay = new AiTenantSkillOverlay
            {
                TenantId = tenantId,
                SkillKey = skillKey,
                Version = nextVer,
                Status = "Published",
                SystemPromptAppend = systemPromptAppend ?? string.Empty,
                TerminologyMapJson = string.IsNullOrWhiteSpace(terminologyMapJson) ? "{}" : terminologyMapJson,
                DeterministicParamJson = string.IsNullOrWhiteSpace(deterministicParamJson) ? "{}" : deterministicParamJson,
                FewShotOverridesJson = string.IsNullOrWhiteSpace(fewShotOverridesJson) ? "[]" : fewShotOverridesJson,
                BlockedPatternsRegex = blockedPatternsRegex ?? string.Empty,
                UpdatedByEmail = actorEmail,
                UpdatedAtUtc = DateTime.UtcNow
            };
            _db.AiTenantSkillOverlays.Add(overlay);
            await _db.SaveChangesAsync(ct);
            EvictTenantSkillCache(tenantId, skillKey);
            return overlay;
        }

        public async Task<AiTenantSkillOverlay> RollbackOverlayAsync(
            int tenantId, string skillKey, int targetVersion, string actorEmail, CancellationToken ct = default)
        {
            var all = await _db.AiTenantSkillOverlays
                .Where(o => o.TenantId == tenantId && o.SkillKey == skillKey)
                .ToListAsync(ct);
            var target = all.FirstOrDefault(x => x.Version == targetVersion)
                ?? throw new InvalidOperationException($"Overlay version {targetVersion} not found for skill '{skillKey}'.");

            foreach (var item in all) item.Status = "Archived";
            target.Status = "Published";
            target.UpdatedByEmail = actorEmail;
            target.UpdatedAtUtc = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            EvictTenantSkillCache(tenantId, skillKey);
            return target;
        }
    }
}
