using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record SaveConfigDraftRequest(string PatchJson);
    public sealed record UpsertStrategyBindingRequest(string ContractName, string StrategyKey, string? ConfigJson);

    [Route("api/tenant/configurations")]
    [ApiController]
    public class TenantConfigurationsController : ControllerBase
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantConfigurationComposer _composer;

        public TenantConfigurationsController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantConfigurationComposer composer)
        {
            _db = db;
            _tenantContext = tenantContext;
            _composer = composer;
        }

        private bool IsAdmin()
        {
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            return role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
                || role.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                || role.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase);
        }

        [HttpGet("{domain}")]
        public async Task<IActionResult> GetConfiguration(string domain, CancellationToken ct)
        {
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var effective = await _composer.GetEffectiveConfigAsync(tenantId, domain, ct);
            var versions = await _composer.GetVersionsAsync(tenantId, domain, ct);

            return Ok(new
            {
                effective.TenantId,
                effective.ConfigDomain,
                effective.PublishedVersion,
                effective.Checksum,
                effective = JsonSerializer.Deserialize<JsonElement>(effective.EffectiveJson),
                overlay = JsonSerializer.Deserialize<JsonElement>(effective.OverlayJson),
                defaults = JsonSerializer.Deserialize<JsonElement>(effective.DefaultsJson),
                versions = versions.Select(v => new
                {
                    v.Id,
                    v.Version,
                    v.Status,
                    v.Checksum,
                    v.PublishedBy,
                    v.PublishedAtUtc,
                    v.CreatedAtUtc
                }).ToList()
            });
        }

        [HttpPost("{domain}/draft")]
        public async Task<IActionResult> SaveDraft(string domain, [FromBody] SaveConfigDraftRequest req, CancellationToken ct)
        {
            if (!IsAdmin()) return StatusCode(403, new { error = "Administrator role required." });
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var actor = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "tenant-admin";
            try
            {
                var draft = await _composer.SaveDraftAsync(tenantId, domain, req.PatchJson, actor, ct);
                return Ok(new { draft.Id, draft.ConfigDomain, draft.Version, draft.Status, draft.Checksum });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPost("{domain}/publish/{version:int}")]
        public async Task<IActionResult> Publish(string domain, int version, CancellationToken ct)
        {
            if (!IsAdmin()) return StatusCode(403, new { error = "Administrator role required." });
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var actor = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "tenant-admin";
            try
            {
                var published = await _composer.PublishDraftAsync(tenantId, domain, version, actor, ct);
                return Ok(new { published.Id, published.ConfigDomain, published.Version, published.Status, published.PublishedAtUtc });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { error = ex.Message });
            }
        }

        [HttpPost("{domain}/rollback/{version:int}")]
        public async Task<IActionResult> Rollback(string domain, int version, CancellationToken ct)
        {
            if (!IsAdmin()) return StatusCode(403, new { error = "Administrator role required." });
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var actor = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "tenant-admin";
            try
            {
                var restored = await _composer.RollbackToVersionAsync(tenantId, domain, version, actor, ct);
                return Ok(new { restored.Id, restored.ConfigDomain, restored.Version, restored.Status, rolledBackFrom = version });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { error = ex.Message });
            }
        }

        [HttpGet("{domain}/diff")]
        public async Task<IActionResult> Diff(string domain, [FromQuery] int fromVersion, [FromQuery] int toVersion, CancellationToken ct)
        {
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var diff = await _composer.DiffVersionsAsync(tenantId, domain, fromVersion, toVersion, ct);
            return Ok(diff);
        }

        [HttpGet("strategies")]
        public async Task<IActionResult> ListStrategies(CancellationToken ct)
        {
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var items = await _db.PlatformTenantStrategyBindings
                .AsNoTracking()
                .Where(b => b.TenantId == tenantId)
                .OrderBy(b => b.ContractName)
                .ToListAsync(ct);
            return Ok(items);
        }

        [HttpPut("strategies")]
        public async Task<IActionResult> UpsertStrategy([FromBody] UpsertStrategyBindingRequest req, CancellationToken ct)
        {
            if (!IsAdmin()) return StatusCode(403, new { error = "Administrator role required." });
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var actor = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "tenant-admin";

            var existing = await _db.PlatformTenantStrategyBindings
                .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.ContractName == req.ContractName, ct);
            if (existing == null)
            {
                existing = new PlatformTenantStrategyBinding
                {
                    TenantId = tenantId,
                    ContractName = req.ContractName.Trim(),
                    StrategyKey = req.StrategyKey.Trim(),
                    ConfigJson = req.ConfigJson,
                    IsActive = true,
                    UpdatedBy = actor,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _db.PlatformTenantStrategyBindings.Add(existing);
            }
            else
            {
                existing.StrategyKey = req.StrategyKey.Trim();
                existing.ConfigJson = req.ConfigJson;
                existing.IsActive = true;
                existing.UpdatedBy = actor;
                existing.UpdatedAtUtc = DateTime.UtcNow;
            }
            await _db.SaveChangesAsync(ct);
            if (_composer is TenantConfigurationComposer concrete)
            {
                concrete.EvictStrategyCache(tenantId, req.ContractName);
            }
            return Ok(existing);
        }
    }
}
