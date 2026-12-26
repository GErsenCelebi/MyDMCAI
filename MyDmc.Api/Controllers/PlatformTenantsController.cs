using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Data;
using MyDmc.Api.Data.Bootstrap;
using MyDmc.Api.Middleware;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Ai;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record UpdateTenantStatusRequest(string Status, string? Reason);
    public sealed record VerifyTenantDomainRequest(string Hostname);
    public sealed record ImpersonateTenantRequest(string Reason, int? DurationMinutes);
    public sealed class UpdateTenantBrandingRequest
    {
        public string? DisplayName { get; set; }
        public string? SmartAgentName { get; set; }
        public string? PrimaryColor { get; set; }
        public string? AccentColor { get; set; }
        public string? SidebarBg { get; set; }
    }

    /// <summary>
    /// SuperAdmin Control Plane APIs (Sprint M2 — #7).
    /// Strictly gated to Role == SuperAdmin on every endpoint.
    /// </summary>
    [Route("api/platform")]
    [ApiController]
    public class PlatformTenantsController : ControllerBase
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantOnboardingOrchestrator _onboarding;
        private readonly ITokenService _tokenService;
        private readonly IMemoryCache _cache;
        private readonly ITenantLogoService? _logoService;
        private readonly ITenantConfigurationComposer? _composer;
        private readonly ITenantSchemaPromptHydrator? _hydrator;
        private readonly IServiceProvider? _serviceProvider;

        public PlatformTenantsController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantOnboardingOrchestrator onboarding,
            ITokenService tokenService,
            IMemoryCache cache,
            ITenantLogoService? logoService = null,
            ITenantConfigurationComposer? composer = null,
            ITenantSchemaPromptHydrator? hydrator = null,
            IServiceProvider? serviceProvider = null)
        {
            _db = db;
            _tenantContext = tenantContext;
            _onboarding = onboarding;
            _tokenService = tokenService;
            _cache = cache;
            _logoService = logoService;
            _composer = composer;
            _hydrator = hydrator;
            _serviceProvider = serviceProvider;
        }

        private (string Email, string Role) Actor()
        {
            var email = (Request?.Headers["X-User-Email"].FirstOrDefault() ?? string.Empty).Trim();
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            return (email, role);
        }

        private IActionResult? RequireSuperAdmin()
        {
            var (_, role) = Actor();
            if (!string.Equals(role, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(403, new
                {
                    code = "SuperAdminRequired",
                    error = "Forbidden: SuperAdmin role is required to access Platform Control Plane APIs."
                });
            }
            return null;
        }

        [HttpGet("tenants")]
        public async Task<IActionResult> ListTenants(CancellationToken ct)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("platform-list-tenants");
            var tenants = await _db.PlatformTenants
                .AsNoTracking()
                .Include(t => t.Domains)
                .OrderBy(t => t.Id)
                .ToListAsync(ct);

            var userCounts = await _db.Users.IgnoreQueryFilters()
                .GroupBy(u => u.TenantId)
                .Select(g => new { TenantId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

            var projectCounts = await _db.Projects.IgnoreQueryFilters()
                .GroupBy(p => p.TenantId)
                .Select(g => new { TenantId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

            var tourCounts = await _db.Tours.IgnoreQueryFilters()
                .GroupBy(t => t.TenantId)
                .Select(g => new { TenantId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

            var items = tenants.Select(t =>
            {
                string logoUrl = TenantLogoService.DefaultFallbackLogoUrl;
                string primaryColor = "#2563eb";
                string accentColor = "#0ea5e9";
                string sidebarBg = "#0f172a";
                if (!string.IsNullOrWhiteSpace(t.BrandingJson))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(t.BrandingJson);
                        if (doc.RootElement.TryGetProperty("logoUrl", out var lu) && lu.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(lu.GetString()))
                            logoUrl = lu.GetString()!;
                        if (doc.RootElement.TryGetProperty("primaryColor", out var pc) && pc.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(pc.GetString()))
                            primaryColor = pc.GetString()!;
                        if (doc.RootElement.TryGetProperty("accentColor", out var ac) && ac.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(ac.GetString()))
                            accentColor = ac.GetString()!;
                        if (doc.RootElement.TryGetProperty("sidebarBg", out var sb) && sb.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(sb.GetString()))
                            sidebarBg = sb.GetString()!;
                    }
                    catch { }
                }
                var smartAgentName = TenantLogoService.ExtractSmartAgentName(t.BrandingJson, t.DisplayName);
                return new
                {
                    t.Id,
                    t.Slug,
                    t.DisplayName,
                    t.LegalName,
                    t.PlanTier,
                    t.Status,
                    t.IsPrimaryDefault,
                    t.DefaultCurrency,
                    t.DefaultTimezone,
                    t.DefaultLocale,
                    t.PublishedConfigVersion,
                    t.CreatedAtUtc,
                    t.UpdatedAtUtc,
                    loginUrl = $"/{t.Slug}/login",
                    logoUrl,
                    smartAgentName,
                    primaryColor,
                    accentColor,
                    sidebarBg,
                    usersCount = userCounts.GetValueOrDefault(t.Id, 0),
                    projectsCount = projectCounts.GetValueOrDefault(t.Id, 0),
                    toursCount = tourCounts.GetValueOrDefault(t.Id, 0),
                    domains = t.Domains.Select(d => new { d.Id, d.Hostname, d.DomainType, d.IsPrimary, d.IsVerified }).ToList()
                };
            }).ToList();

            return Ok(new
            {
                summary = new
                {
                    totalTenants = items.Count,
                    activeTenants = items.Count(x => x.Status == "Active"),
                    suspendedTenants = items.Count(x => x.Status == "Suspended"),
                    totalUsers = items.Sum(x => x.usersCount),
                    totalProjects = items.Sum(x => x.projectsCount),
                    totalTours = items.Sum(x => x.toursCount)
                },
                tenants = items
            });
        }

        [HttpPost("tenants/provision")]
        public async Task<IActionResult> ProvisionTenant([FromBody] ProvisionTenantRequest req, CancellationToken ct)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;

            var (email, _) = Actor();
            try
            {
                var result = await _onboarding.ProvisionTenantAsync(req, string.IsNullOrEmpty(email) ? "superadmin@mydmc.ai" : email, ct);
                if (req.SeedDemoData && _serviceProvider != null)
                {
                    var vectors = _serviceProvider.GetService<ITenantVectorIndexService>();
                    var cfg = _serviceProvider.GetService<IConfiguration>();
                    if (vectors != null)
                    {
                        var demoPass = !string.IsNullOrWhiteSpace(req.AdminPassword)
                            ? req.AdminPassword
                            : (cfg?["DemoTenant:DefaultPassword"] ?? "Demo@MyDmc2027!");
                        await DemoTenantSeeder.SeedOperationalDataForTenantAsync(
                            _db, _tenantContext, vectors, result.TenantId, result.Slug, result.DisplayName, demoPass, ct);
                    }
                }
                TenantResolutionMiddleware.InvalidateHostCache(_cache, result.PrimarySubdomain);
                TenantResolutionMiddleware.InvalidateSlugCache(_cache, result.Slug);
                if (!string.IsNullOrWhiteSpace(result.CustomDomain))
                {
                    TenantResolutionMiddleware.InvalidateHostCache(_cache, result.CustomDomain);
                }
                return Ok(result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPatch("tenants/{id:int}/status")]
        public async Task<IActionResult> UpdateTenantStatus(int id, [FromBody] UpdateTenantStatusRequest req, CancellationToken ct)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;

            var allowed = new[] { "Active", "Trial", "Suspended", "Archived" };
            if (!allowed.Contains(req.Status, StringComparer.OrdinalIgnoreCase))
            {
                return BadRequest(new { error = $"Invalid status '{req.Status}'. Allowed: {string.Join(", ", allowed)}." });
            }

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("platform-status-update");
            var tenant = await _db.PlatformTenants.Include(t => t.Domains).FirstOrDefaultAsync(t => t.Id == id, ct);
            if (tenant == null) return NotFound(new { error = $"Tenant #{id} not found." });

            var oldStatus = tenant.Status;
            tenant.Status = allowed.First(s => s.Equals(req.Status, StringComparison.OrdinalIgnoreCase));
            tenant.UpdatedAtUtc = DateTime.UtcNow;

            var (email, _) = Actor();
            _db.PlatformAuditLogs.Add(new PlatformAuditLog
            {
                ActorEmail = email,
                ActorRole = "SuperAdmin",
                Action = "TENANT_STATUS_CHANGED",
                TargetTenantId = id,
                Reason = req.Reason ?? $"Changed status {oldStatus} -> {tenant.Status}",
                MetadataJson = JsonSerializer.Serialize(new { oldStatus, newStatus = tenant.Status }),
                TimestampUtc = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);

            foreach (var d in tenant.Domains)
            {
                TenantResolutionMiddleware.InvalidateHostCache(_cache, d.Hostname);
            }
            TenantResolutionMiddleware.InvalidateHostCache(_cache, $"{tenant.Slug}.mydmc.ai");

            return Ok(new { tenant.Id, tenant.Slug, oldStatus, status = tenant.Status });
        }

        [HttpPost("tenants/{id:int}/verify-domain")]
        public async Task<IActionResult> VerifyDomain(int id, [FromBody] VerifyTenantDomainRequest req, CancellationToken ct)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;

            var host = (req.Hostname ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(host) || !host.Contains('.'))
                return BadRequest(new { error = "Valid hostname is required." });

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("platform-verify-domain");
            var domain = await _db.PlatformTenantDomains
                .FirstOrDefaultAsync(d => d.TenantId == id && d.Hostname.ToLower() == host, ct);
            if (domain == null)
            {
                return NotFound(new { error = $"Domain '{host}' not registered for tenant #{id}." });
            }

            domain.IsVerified = true;
            var (email, _) = Actor();
            _db.PlatformAuditLogs.Add(new PlatformAuditLog
            {
                ActorEmail = email,
                ActorRole = "SuperAdmin",
                Action = "DOMAIN_VERIFIED",
                TargetTenantId = id,
                Reason = $"Verified domain {host}",
                TimestampUtc = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            TenantResolutionMiddleware.InvalidateHostCache(_cache, host);

            return Ok(new { domain.Id, domain.Hostname, domain.IsVerified, dnsRecordHint = $"CNAME {host} -> gateway.mydmc.ai" });
        }

        [HttpPost("tenants/{id:int}/impersonate")]
        public async Task<IActionResult> ImpersonateTenant(int id, [FromBody] ImpersonateTenantRequest req, CancellationToken ct)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;

            if (string.IsNullOrWhiteSpace(req.Reason) || req.Reason.Trim().Length < 4)
            {
                return BadRequest(new { error = "Mandatory support ticket or reason (min 4 chars) is required for impersonation." });
            }

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("platform-impersonate");
            var tenant = await _db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (tenant == null) return NotFound(new { error = $"Tenant #{id} not found." });

            var minutes = Math.Clamp(req.DurationMinutes ?? 30, 5, 60);
            var sessionId = "imp-" + Guid.NewGuid().ToString("N").Substring(0, 12);
            var expiresAtUtc = DateTime.UtcNow.AddMinutes(minutes);
            var (email, _) = Actor();

            var token = _tokenService.GenerateToken(
                userId: 99999,
                email: string.IsNullOrEmpty(email) ? "superadmin@mydmc.ai" : email,
                name: $"SuperAdmin (Impersonating {tenant.DisplayName})",
                role: "SuperAdmin",
                guideId: null,
                lifetime: TimeSpan.FromMinutes(minutes),
                tenantNumericId: tenant.Id,
                tenantSlug: tenant.Slug,
                impersonationSessionId: sessionId);

            _db.PlatformAuditLogs.Add(new PlatformAuditLog
            {
                ActorEmail = string.IsNullOrEmpty(email) ? "superadmin@mydmc.ai" : email,
                ActorRole = "SuperAdmin",
                Action = "TENANT_IMPERSONATION_STARTED",
                TargetTenantId = tenant.Id,
                Reason = req.Reason.Trim(),
                ImpersonationSessionId = sessionId,
                MetadataJson = JsonSerializer.Serialize(new { tenant.Slug, durationMinutes = minutes, expiresAtUtc }),
                TimestampUtc = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);

            return Ok(new
            {
                impersonationSessionId = sessionId,
                tenantId = tenant.Id,
                tenantSlug = tenant.Slug,
                tenantDisplayName = tenant.DisplayName,
                reason = req.Reason.Trim(),
                durationMinutes = minutes,
                expiresAtUtc,
                token
            });
        }

        [HttpPost("tenants/{id:int}/logo")]
        [RequestSizeLimit(2_097_152)]
        public async Task<IActionResult> UploadTenantLogo(int id, IFormFile? file, CancellationToken ct)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;
            if (_logoService == null) return StatusCode(500, new { error = "Logo service unavailable." });
            if (file == null) return BadRequest(new { error = "Please select a logo image file." });

            var (email, _) = Actor();
            var res = await _logoService.UploadTenantLogoAsync(id, file, string.IsNullOrEmpty(email) ? "superadmin@mydmc.ai" : email, ct);
            if (!res.Ok)
            {
                if (res.Error?.Contains("not found", StringComparison.OrdinalIgnoreCase) == true)
                    return NotFound(new { error = res.Error });
                return BadRequest(new { error = res.Error });
            }

            _db.PlatformAuditLogs.Add(new PlatformAuditLog
            {
                ActorEmail = string.IsNullOrEmpty(email) ? "superadmin@mydmc.ai" : email,
                ActorRole = "SuperAdmin",
                Action = "TENANT_LOGO_UPDATED",
                TargetTenantId = id,
                Reason = $"Uploaded logo ({res.LogoUrl})",
                TimestampUtc = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);

            return Ok(new { logoUrl = res.LogoUrl, publishedVersion = res.PublishedVersion });
        }

        [HttpDelete("tenants/{id:int}/logo")]
        public async Task<IActionResult> DeleteTenantLogo(int id, CancellationToken ct)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;
            if (_logoService == null) return StatusCode(500, new { error = "Logo service unavailable." });

            var (email, _) = Actor();
            var res = await _logoService.DeleteTenantLogoAsync(id, string.IsNullOrEmpty(email) ? "superadmin@mydmc.ai" : email, ct);
            if (!res.Ok)
                return NotFound(new { error = res.Error });

            _db.PlatformAuditLogs.Add(new PlatformAuditLog
            {
                ActorEmail = string.IsNullOrEmpty(email) ? "superadmin@mydmc.ai" : email,
                ActorRole = "SuperAdmin",
                Action = "TENANT_LOGO_REMOVED",
                TargetTenantId = id,
                Reason = "Reset logo to default fallback",
                TimestampUtc = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);

            return Ok(new { logoUrl = res.LogoUrl, publishedVersion = res.PublishedVersion });
        }

        [HttpPut("tenants/{id:int}/branding")]
        public async Task<IActionResult> UpdateTenantBranding(int id, [FromBody] UpdateTenantBrandingRequest req, CancellationToken ct)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("platform-branding-update");
            var tenant = await _db.PlatformTenants.Include(t => t.Domains).FirstOrDefaultAsync(t => t.Id == id, ct);
            if (tenant == null) return NotFound(new { error = $"Tenant #{id} not found." });

            if (!string.IsNullOrWhiteSpace(req.DisplayName))
                tenant.DisplayName = req.DisplayName.Trim();

            JsonObject obj;
            try
            {
                obj = !string.IsNullOrWhiteSpace(tenant.BrandingJson)
                    ? JsonNode.Parse(tenant.BrandingJson)?.AsObject() ?? new JsonObject()
                    : new JsonObject();
            }
            catch
            {
                obj = new JsonObject();
            }

            obj["brandName"] = tenant.DisplayName;
            obj["appTitle"] = tenant.DisplayName;
            if (!string.IsNullOrWhiteSpace(req.SmartAgentName))
                obj["smartAgentName"] = req.SmartAgentName.Trim();
            else if (!obj.ContainsKey("smartAgentName"))
                obj["smartAgentName"] = TenantLogoService.DeriveDefaultSmartAgentName(tenant.DisplayName);
            if (!string.IsNullOrWhiteSpace(req.PrimaryColor)) obj["primaryColor"] = req.PrimaryColor.Trim();
            if (!string.IsNullOrWhiteSpace(req.AccentColor)) obj["accentColor"] = req.AccentColor.Trim();
            if (!string.IsNullOrWhiteSpace(req.SidebarBg)) obj["sidebarBg"] = req.SidebarBg.Trim();

            var patchJson = obj.ToJsonString();
            if (_composer != null)
            {
                var (valid, errors) = _composer.ValidatePatch("Branding", patchJson);
                if (!valid) return BadRequest(new { error = string.Join("; ", errors) });
            }

            var (email, _) = Actor();
            var actor = string.IsNullOrEmpty(email) ? "superadmin@mydmc.ai" : email;
            tenant.BrandingJson = patchJson;
            tenant.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            int publishedVersion = tenant.PublishedConfigVersion;
            if (_composer != null)
            {
                var draft = await _composer.SaveDraftAsync(id, "Branding", patchJson, actor, ct);
                await _composer.PublishDraftAsync(id, "Branding", draft.Version, actor, ct);
                publishedVersion = draft.Version;
            }

            TenantResolutionMiddleware.InvalidateSlugCache(_cache, tenant.Slug);
            TenantResolutionMiddleware.InvalidateHostCache(_cache, $"{tenant.Slug}.mydmc.ai");
            foreach (var d in tenant.Domains) TenantResolutionMiddleware.InvalidateHostCache(_cache, d.Hostname);
            _hydrator?.EvictTenantContext(id);

            return Ok(new
            {
                success = true,
                tenant.Id,
                tenant.Slug,
                tenant.DisplayName,
                smartAgentName = obj["smartAgentName"]?.GetValue<string>(),
                publishedVersion
            });
        }

        [HttpPost("tenants/seed-demo")]
        public async Task<IActionResult> SeedCanonicalDemoTenant(CancellationToken ct)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;
            if (_serviceProvider == null) return StatusCode(500, new { error = "Service provider unavailable." });

            var vectors = _serviceProvider.GetService<ITenantVectorIndexService>();
            var env = _serviceProvider.GetService<IWebHostEnvironment>();
            var cfg = _serviceProvider.GetService<IConfiguration>();
            var logger = _serviceProvider.GetService<ILoggerFactory>()?.CreateLogger("DemoTenantSeeder");
            if (vectors == null || env == null || cfg == null || logger == null)
                return StatusCode(500, new { error = "Required demo seeding services unavailable." });

            var summary = await DemoTenantSeeder.SeedCanonicalDemoTenantAsync(
                _db, _tenantContext, _onboarding, vectors, env.ContentRootPath, cfg, logger, ct);
            TenantResolutionMiddleware.InvalidateSlugCache(_cache, summary.Slug);
            return Ok(summary);
        }

        [HttpGet("audit-logs")]
        public async Task<IActionResult> GetAuditLogs([FromQuery] int take = 100, CancellationToken ct = default)
        {
            var denied = RequireSuperAdmin();
            if (denied != null) return denied;

            var logs = await _db.PlatformAuditLogs
                .AsNoTracking()
                .OrderByDescending(l => l.TimestampUtc)
                .Take(Math.Clamp(take, 1, 500))
                .ToListAsync(ct);
            return Ok(logs);
        }
    }
}
