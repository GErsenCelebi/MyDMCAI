using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record UpdateWebsiteLiveRequest(bool Enabled);

    /// <summary>
    /// Sprint M11 (#76 — Track C): Per-tenant WebsiteLive public landing page gate.
    /// Strictly default FALSE across ALL plans; exposes ONLY safe public brand fields anonymously.
    /// </summary>
    [ApiController]
    [Route("api")]
    public class PublicLandingController : ControllerBase
    {
        public const string CapabilityKey = "Website.PublicLandingLive";
        private static readonly Regex SafeSlugRegex = new(@"^[a-z0-9\-_]+$", RegexOptions.Compiled);
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantCapabilityService _capabilities;
        private readonly IFeatureFlagService _featureFlags;
        private readonly IMemoryCache _cache;
        private readonly IWebHostEnvironment? _env;

        public PublicLandingController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantCapabilityService capabilities,
            IFeatureFlagService featureFlags,
            IMemoryCache cache,
            IWebHostEnvironment? env = null)
        {
            _db = db;
            _tenantContext = tenantContext;
            _capabilities = capabilities;
            _featureFlags = featureFlags;
            _cache = cache;
            _env = env;
        }

        private static string CacheKey(int tenantId) => $"public_landing_cfg:t{tenantId}";

        public static void InvalidateLandingCache(IMemoryCache? cache, int tenantId)
        {
            if (cache == null) return;
            cache.Remove(CacheKey(tenantId));
        }

        private string Role() => (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
        private bool IsAdminOrSuperAdmin() =>
            Role().Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
            Role().Equals("Administrator", StringComparison.OrdinalIgnoreCase) ||
            Role().Equals("Admin", StringComparison.OrdinalIgnoreCase);

        [HttpGet("public/landing-config")]
        public async Task<IActionResult> GetPublicLandingConfig([FromQuery] string? slug = null, CancellationToken ct = default)
        {
            PlatformTenant? tenant = null;
            using (_tenantContext.BeginSuperAdminBypassScope("public-landing-config"))
            {
                if (!string.IsNullOrWhiteSpace(slug))
                {
                    var norm = slug.Trim().ToLowerInvariant();
                    tenant = await _db.PlatformTenants.AsNoTracking()
                        .FirstOrDefaultAsync(t => t.Slug.ToLower() == norm && t.Status == "Active", ct);
                }

                if (tenant == null && _tenantContext.TenantId > 0)
                {
                    tenant = await _db.PlatformTenants.AsNoTracking()
                        .FirstOrDefaultAsync(t => t.Id == _tenantContext.TenantId && t.Status == "Active", ct);
                }

                if (tenant == null)
                {
                    tenant = await _db.PlatformTenants.AsNoTracking()
                        .OrderByDescending(t => t.IsPrimaryDefault)
                        .ThenBy(t => t.Id)
                        .FirstOrDefaultAsync(t => t.Status == "Active", ct);
                }
            }

            if (tenant == null)
            {
                return Ok(new
                {
                    websiteLive = false,
                    brandName = "MyDMC.AI",
                    slug = "",
                    loginPath = "/login",
                    primaryColor = "#2563EB",
                    accentColor = "#0EA5E9",
                    tagline = "Enterprise Destination Management & Group Tours Platform",
                    logoUrl = "/mydmc-logo.svg"
                });
            }

            var ck = CacheKey(tenant.Id);
            if (_cache.TryGetValue(ck, out object? cachedPayload) && cachedPayload != null)
            {
                return Ok(cachedPayload);
            }

            var capEnabled = await _capabilities.IsEnabledAsync(tenant.Id, CapabilityKey, null, ct);
            bool flagEnabled = false;
            try
            {
                flagEnabled = await _featureFlags.IsEnabledAsync(FeatureFlagKeys.WebsiteLive);
            }
            catch { }

            var websiteLive = capEnabled || (flagEnabled && tenant.IsPrimaryDefault);

            string brandName = tenant.DisplayName;
            string primaryColor = "#2563EB";
            string accentColor = "#0EA5E9";
            string tagline = "Destination Management & Group Tour Operations";
            string? logoUrl = $"/api/tenant/logo/{Uri.EscapeDataString(tenant.Slug)}";

            JsonElement? landingVideos = null;
            JsonElement? visitorDemoLogin = null;

            if (!string.IsNullOrWhiteSpace(tenant.BrandingJson))
            {
                try
                {
                    using var doc = JsonDocument.Parse(tenant.BrandingJson);
                    var r = doc.RootElement;
                    if (r.TryGetProperty("brandName", out var bn) && bn.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(bn.GetString()))
                        brandName = bn.GetString()!;
                    if (r.TryGetProperty("primaryColor", out var pc) && pc.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(pc.GetString()))
                        primaryColor = pc.GetString()!;
                    if (r.TryGetProperty("accentColor", out var ac) && ac.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(ac.GetString()))
                        accentColor = ac.GetString()!;
                    if (r.TryGetProperty("tagline", out var tg) && tg.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(tg.GetString()))
                        tagline = tg.GetString()!;
                    if (websiteLive && r.TryGetProperty("landingVideos", out var lv) && lv.ValueKind == JsonValueKind.Array)
                        landingVideos = lv.Clone();
                    if (websiteLive && r.TryGetProperty("visitorDemoLogin", out var vdl) && vdl.ValueKind == JsonValueKind.Object)
                        visitorDemoLogin = vdl.Clone();
                }
                catch { }
            }

            // Strictly safe public fields only when WebsiteLive is OFF; when LIVE, also expose
            // tenant-configured landingVideos & optional visitorDemoLogin configured in BrandingJson.
            object payload = websiteLive
                ? new
                {
                    websiteLive,
                    slug = tenant.Slug,
                    brandName,
                    loginPath = $"/{tenant.Slug}/login",
                    primaryColor,
                    accentColor,
                    tagline,
                    logoUrl,
                    currency = tenant.DefaultCurrency,
                    landingVideos,
                    visitorDemoLogin
                }
                : new
                {
                    websiteLive,
                    slug = tenant.Slug,
                    brandName,
                    loginPath = $"/{tenant.Slug}/login",
                    primaryColor,
                    accentColor,
                    tagline,
                    logoUrl,
                    currency = tenant.DefaultCurrency
                };

            _cache.Set(ck, payload, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30),
                Size = 1
            });

            return Ok(payload);
        }

        [AllowAnonymous]
        [HttpGet("public/media/{slug}/{fileName}")]
        public async Task<IActionResult> GetPublicMedia(string slug, string fileName, CancellationToken ct = default)
        {
            var normalizedSlug = (slug ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(normalizedSlug) || !SafeSlugRegex.IsMatch(normalizedSlug))
                return BadRequest(new { error = "Invalid tenant slug." });

            var safeFileName = Path.GetFileName(fileName ?? string.Empty);
            if (string.IsNullOrWhiteSpace(safeFileName) ||
                !string.Equals(safeFileName, fileName, StringComparison.Ordinal) ||
                safeFileName.Contains("..", StringComparison.Ordinal))
            {
                return BadRequest(new { error = "Invalid media file name." });
            }

            var ext = Path.GetExtension(safeFileName).ToLowerInvariant();
            var contentType = ext switch
            {
                ".mp4" => "video/mp4",
                ".webm" => "video/webm",
                _ => null
            };
            if (contentType == null)
                return BadRequest(new { error = "Unsupported media format." });

            PlatformTenant? tenant;
            using (_tenantContext.BeginSuperAdminBypassScope("public-landing-media"))
            {
                tenant = await _db.PlatformTenants.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Slug.ToLower() == normalizedSlug && t.Status != "Archived", ct);
            }
            if (tenant == null || string.IsNullOrWhiteSpace(tenant.BrandingJson))
                return NotFound();

            // Allow ONLY files explicitly declared in this tenant's BrandingJson.landingVideos
            var allowed = false;
            try
            {
                using var doc = JsonDocument.Parse(tenant.BrandingJson);
                if (doc.RootElement.TryGetProperty("landingVideos", out var lv) && lv.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in lv.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object) continue;
                        if (item.TryGetProperty("fileName", out var fn) &&
                            fn.ValueKind == JsonValueKind.String &&
                            string.Equals(fn.GetString(), safeFileName, StringComparison.OrdinalIgnoreCase))
                        {
                            allowed = true;
                            break;
                        }
                    }
                }
            }
            catch
            {
                return NotFound();
            }

            if (!allowed)
                return NotFound();

            var contentRoot = _env?.ContentRootPath ?? Directory.GetCurrentDirectory();
            var candidates = new[]
            {
                Path.GetFullPath(Path.Combine(contentRoot, "App_Data", "Tenants", normalizedSlug, "marketing", safeFileName)),
                Path.GetFullPath(Path.Combine(contentRoot, "..", "UserManuals", "marketing", safeFileName)),
                Path.GetFullPath(Path.Combine(contentRoot, "UserManuals", "marketing", safeFileName))
            };

            var resolvedPath = candidates.FirstOrDefault(System.IO.File.Exists);
            if (resolvedPath == null)
                return NotFound();

            Response.Headers["Cache-Control"] = "public, max-age=3600";
            return PhysicalFile(resolvedPath, contentType, enableRangeProcessing: true);
        }

        [HttpPut("tenant/website-live")]
        public async Task<IActionResult> SetWebsiteLive([FromBody] UpdateWebsiteLiveRequest req, CancellationToken ct)
        {
            if (!IsAdminOrSuperAdmin())
            {
                return StatusCode(StatusCodes.Status403Forbidden, new
                {
                    error = "Forbidden: Administrator or SuperAdmin role required to toggle WebsiteLive."
                });
            }

            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var actorEmail = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "admin";
            var overrideState = req.Enabled ? "ForceOn" : "ForceOff";

            using (_tenantContext.BeginSuperAdminBypassScope("website-live-toggle"))
            {
                var ov = await _db.PlatformTenantFeatureOverrides
                    .FirstOrDefaultAsync(o => o.TenantId == tenantId && o.CapabilityKey == CapabilityKey, ct);
                if (ov == null)
                {
                    ov = new PlatformTenantFeatureOverride
                    {
                        TenantId = tenantId,
                        CapabilityKey = CapabilityKey,
                        OverrideState = overrideState,
                        UpdatedBy = actorEmail,
                        UpdatedAtUtc = DateTime.UtcNow
                    };
                    _db.PlatformTenantFeatureOverrides.Add(ov);
                }
                else
                {
                    ov.OverrideState = overrideState;
                    ov.UpdatedBy = actorEmail;
                    ov.UpdatedAtUtc = DateTime.UtcNow;
                }

                // Keep global FeatureFlag row aligned if primary default tenant toggles it
                var tenant = await _db.PlatformTenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
                if (tenant?.IsPrimaryDefault == true)
                {
                    try
                    {
                        await _featureFlags.SetFlagAsync(FeatureFlagKeys.WebsiteLive, req.Enabled, actorEmail);
                    }
                    catch { }
                }

                _db.AuditLogs.Add(new AuditLog
                {
                    UserName = actorEmail,
                    UserEmail = actorEmail,
                    UserRole = Role(),
                    Action = "UPDATE",
                    EntityName = "WebsiteLive",
                    EntityId = tenantId.ToString(),
                    Summary = $"Public website landing page set to {(req.Enabled ? "LIVE" : "HIDDEN (redirect to login)")} for tenant #{tenantId}",
                    NewValuesJson = JsonSerializer.Serialize(new { websiteLive = req.Enabled, overrideState }),
                    Timestamp = DateTime.UtcNow
                });

                await _db.SaveChangesAsync(ct);
            }

            _capabilities.InvalidateTenantCache(tenantId);
            InvalidateLandingCache(_cache, tenantId);

            return Ok(new { tenantId, websiteLive = req.Enabled, overrideState });
        }
    }
}
