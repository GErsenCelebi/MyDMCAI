using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record GlobalKillSwitchRequest(string CapabilityKey, bool Enabled);
    public sealed record UpdateTenantCapabilityRequest(string CapabilityKey, string OverrideState);
    public sealed record UpdateTenantQuotaRequest(int? MaxUsersOverride, int? MaxActiveToursOverride, int? MaxStorageGbOverride, int? MonthlyAiTokensOverride);
    public sealed record UpdateRolePermissionDto(string RoleName, string ScreenKey, bool CanView, bool CanEntry, bool CanUpdate, bool CanDelete);

    [Route("api")]
    [ApiController]
    public class PlatformCapabilityMatrixController : ControllerBase
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantCapabilityService _capabilities;
        private readonly IMemoryCache? _cache;

        public PlatformCapabilityMatrixController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantCapabilityService capabilities,
            IMemoryCache? cache = null)
        {
            _db = db;
            _tenantContext = tenantContext;
            _capabilities = capabilities;
            _cache = cache;
        }

        private string Role() => (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
        private string Email() => (Request?.Headers["X-User-Email"].FirstOrDefault() ?? "system").Trim();
        private bool IsSuperAdmin() => Role().Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase);
        private bool IsAdminOrSuperAdmin() => IsSuperAdmin() || Role().Equals("Administrator", StringComparison.OrdinalIgnoreCase) || Role().Equals("Admin", StringComparison.OrdinalIgnoreCase);

        [HttpGet("platform/feature-matrix")]
        public async Task<IActionResult> GetFeatureMatrix(CancellationToken ct)
        {
            if (!IsSuperAdmin())
                return StatusCode(403, new { code = "SuperAdminRequired", error = "SuperAdmin role required." });

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("feature-matrix-read");
            var plans = await _db.PlatformSubscriptionPlans.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct);
            var globals = await _db.PlatformGlobalCapabilityFlags.AsNoTracking().OrderBy(f => f.Category).ThenBy(f => f.CapabilityKey).ToListAsync(ct);
            var tenants = await _db.PlatformTenants.AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct);
            var overrides = await _db.PlatformTenantFeatureOverrides.AsNoTracking().ToListAsync(ct);
            var quotas = await _db.PlatformTenantQuotas.AsNoTracking().ToDictionaryAsync(q => q.TenantId, ct);

            var planSets = plans.ToDictionary(
                p => p.PlanKey,
                p => {
                    try { return new HashSet<string>(JsonSerializer.Deserialize<List<string>>(p.IncludedCapabilitiesJson) ?? new(), StringComparer.OrdinalIgnoreCase); }
                    catch { return new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
                },
                StringComparer.OrdinalIgnoreCase);

            var matrix = tenants.Select(t =>
            {
                var pSet = planSets.GetValueOrDefault(t.PlanTier) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var cells = globals.ToDictionary(g => g.CapabilityKey, g =>
                {
                    var ov = overrides.FirstOrDefault(o => o.TenantId == t.Id && o.CapabilityKey.Equals(g.CapabilityKey, StringComparison.OrdinalIgnoreCase));
                    var state = ov?.OverrideState ?? "InheritPlan";
                    var planDef = pSet.Contains(g.CapabilityKey);
                    var effective = _capabilities.EvaluateFormula(g.GlobalKillSwitchEnabled, planDef, state);
                    return new { overrideState = state, planDefault = planDef, effective, isCustomOverride = state != "InheritPlan" };
                });
                quotas.TryGetValue(t.Id, out var q);
                return new
                {
                    tenantId = t.Id,
                    t.Slug,
                    t.DisplayName,
                    t.PlanTier,
                    t.Status,
                    cells,
                    quotaOverride = q == null ? null : new { q.MaxUsersOverride, q.MaxActiveToursOverride, q.MaxStorageGbOverride, q.MonthlyAiTokensOverride }
                };
            }).ToList();

            return Ok(new { plans, globals, tenants = matrix });
        }

        [HttpPut("platform/feature-matrix/global-kill-switch")]
        public async Task<IActionResult> ToggleGlobalKillSwitch([FromBody] GlobalKillSwitchRequest req, CancellationToken ct)
        {
            if (!IsSuperAdmin())
                return StatusCode(403, new { code = "SuperAdminRequired", error = "SuperAdmin role required." });

            var flag = await _db.PlatformGlobalCapabilityFlags.FirstOrDefaultAsync(f => f.CapabilityKey == req.CapabilityKey, ct);
            if (flag == null) return NotFound(new { error = $"Capability '{req.CapabilityKey}' not found." });

            flag.GlobalKillSwitchEnabled = req.Enabled;
            flag.UpdatedBy = Email();
            flag.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            _capabilities.InvalidateAllCaches();
            return Ok(flag);
        }

        [HttpPut("platform/feature-matrix/tenant/{tenantId:int}")]
        public async Task<IActionResult> UpdateTenantCapability(int tenantId, [FromBody] UpdateTenantCapabilityRequest req, CancellationToken ct)
        {
            if (!IsSuperAdmin())
                return StatusCode(403, new { code = "SuperAdminRequired", error = "SuperAdmin role required." });

            var allowed = new[] { "InheritPlan", "ForceOn", "ForceOff" };
            if (!allowed.Contains(req.OverrideState, StringComparer.OrdinalIgnoreCase))
                return BadRequest(new { error = "OverrideState must be InheritPlan, ForceOn, or ForceOff." });

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("feature-matrix-write");
            var ov = await _db.PlatformTenantFeatureOverrides
                .FirstOrDefaultAsync(o => o.TenantId == tenantId && o.CapabilityKey == req.CapabilityKey, ct);
            if (ov == null)
            {
                ov = new PlatformTenantFeatureOverride
                {
                    TenantId = tenantId,
                    CapabilityKey = req.CapabilityKey,
                    OverrideState = allowed.First(a => a.Equals(req.OverrideState, StringComparison.OrdinalIgnoreCase)),
                    UpdatedBy = Email(),
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _db.PlatformTenantFeatureOverrides.Add(ov);
            }
            else
            {
                ov.OverrideState = allowed.First(a => a.Equals(req.OverrideState, StringComparison.OrdinalIgnoreCase));
                ov.UpdatedBy = Email();
                ov.UpdatedAtUtc = DateTime.UtcNow;
            }
            await _db.SaveChangesAsync(ct);
            _capabilities.InvalidateTenantCache(tenantId);
            if (string.Equals(req.CapabilityKey, PublicLandingController.CapabilityKey, StringComparison.OrdinalIgnoreCase))
            {
                PublicLandingController.InvalidateLandingCache(_cache, tenantId);
            }

            var effective = await _capabilities.IsEnabledAsync(tenantId, req.CapabilityKey, null, ct);
            return Ok(new { ov.TenantId, ov.CapabilityKey, ov.OverrideState, effective });
        }

        [HttpPut("platform/feature-matrix/tenant/{tenantId:int}/quotas")]
        public async Task<IActionResult> UpdateTenantQuotas(int tenantId, [FromBody] UpdateTenantQuotaRequest req, CancellationToken ct)
        {
            if (!IsSuperAdmin())
                return StatusCode(403, new { code = "SuperAdminRequired", error = "SuperAdmin role required." });

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("quota-write");
            var q = await _db.PlatformTenantQuotas.FirstOrDefaultAsync(x => x.TenantId == tenantId, ct);
            if (q == null)
            {
                q = new PlatformTenantQuota { TenantId = tenantId };
                _db.PlatformTenantQuotas.Add(q);
            }
            q.MaxUsersOverride = req.MaxUsersOverride;
            q.MaxActiveToursOverride = req.MaxActiveToursOverride;
            q.MaxStorageGbOverride = req.MaxStorageGbOverride;
            q.MonthlyAiTokensOverride = req.MonthlyAiTokensOverride;
            q.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return Ok(q);
        }

        [HttpGet("tenant/plan-and-permissions")]
        public async Task<IActionResult> GetPlanAndPermissions(CancellationToken ct)
        {
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var quotas = await _capabilities.GetQuotaSummaryAsync(tenantId, ct);
            var effectiveCaps = await _capabilities.GetEffectiveCapabilitiesAsync(tenantId, Role(), ct);
            var rolePermissions = await _db.PlatformTenantRolePermissions
                .AsNoTracking()
                .Where(r => r.TenantId == tenantId)
                .OrderBy(r => r.RoleName).ThenBy(r => r.ScreenKey)
                .ToListAsync(ct);

            return Ok(new
            {
                tenantId,
                quotas,
                effectiveCapabilities = effectiveCaps,
                rolePermissions
            });
        }

        [HttpPut("tenant/plan-and-permissions/roles")]
        public async Task<IActionResult> UpdateRolePermissions([FromBody] List<UpdateRolePermissionDto> items, CancellationToken ct)
        {
            if (!IsAdminOrSuperAdmin())
                return StatusCode(403, new { error = "Administrator role required." });

            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            foreach (var dto in items)
            {
                var row = await _db.PlatformTenantRolePermissions
                    .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.RoleName == dto.RoleName && r.ScreenKey == dto.ScreenKey, ct);
                // Preserve Manager Payroll lump-sum masking invariant
                var maskPayroll = dto.RoleName.Equals("Manager", StringComparison.OrdinalIgnoreCase) ||
                                  dto.RoleName.Equals("TourAdmin", StringComparison.OrdinalIgnoreCase) ||
                                  dto.RoleName.Equals("Guide", StringComparison.OrdinalIgnoreCase);

                if (row == null)
                {
                    _db.PlatformTenantRolePermissions.Add(new PlatformTenantRolePermission
                    {
                        TenantId = tenantId,
                        RoleName = dto.RoleName,
                        ScreenKey = dto.ScreenKey,
                        CanView = dto.CanView,
                        CanEntry = dto.CanEntry,
                        CanUpdate = dto.CanUpdate,
                        CanDelete = dto.CanDelete,
                        MaskPayrollDetail = maskPayroll
                    });
                }
                else
                {
                    row.CanView = dto.CanView;
                    row.CanEntry = dto.CanEntry;
                    row.CanUpdate = dto.CanUpdate;
                    row.CanDelete = dto.CanDelete;
                    if (maskPayroll) row.MaskPayrollDetail = true;
                }
            }
            await _db.SaveChangesAsync(ct);
            _capabilities.InvalidateTenantCache(tenantId);
            return Ok(new { success = true, updatedCount = items.Count });
        }
    }
}
