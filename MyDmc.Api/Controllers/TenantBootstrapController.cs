using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using MyDmc.Api.Data;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    /// <summary>
    /// Public host-resolved bootstrap endpoint consumed by Next.js TenantBootstrapProvider.
    /// Zero authentication required so login page renders white-label branding for each DMC tenant
    /// (and exact UNO Classic Day-1 branding for Tenant #001 on uno-dmc.cz / site84253).
    /// </summary>
    [Route("api/tenant")]
    [ApiController]
    public class TenantBootstrapController : ControllerBase
    {
        private static readonly Regex SafeSlugRegex = new(@"^[a-z0-9-]+$", RegexOptions.Compiled);
        private static readonly string[] AllowedLogoExtensions = new[] { ".png", ".jpg", ".jpeg", ".svg", ".webp" };

        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly IWebHostEnvironment? _env;
        private readonly MyDmc.Api.Services.Platform.ITenantCapabilityService? _capabilities;

        public TenantBootstrapController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            IWebHostEnvironment? env = null,
            MyDmc.Api.Services.Platform.ITenantCapabilityService? capabilities = null)
        {
            _db = db;
            _tenantContext = tenantContext;
            _env = env;
            _capabilities = capabilities;
        }

        [HttpGet("directory")]
        public async Task<IActionResult> GetDirectory(CancellationToken ct)
        {
            var isDevOrTest = _env != null &&
                (_env.IsDevelopment() || _env.EnvironmentName.Equals("Testing", StringComparison.OrdinalIgnoreCase));
            var roleHeader = Request?.Headers["X-User-Role"].FirstOrDefault();
            var isSuperAdmin = string.Equals(roleHeader, "SuperAdmin", StringComparison.OrdinalIgnoreCase)
                || (User?.IsInRole("SuperAdmin") ?? false);

            if (!isDevOrTest && !isSuperAdmin)
            {
                return StatusCode(403, new
                {
                    code = "DirectoryRestricted",
                    error = "Tenant directory listing is restricted. Use your organization login URL /{slug}/login."
                });
            }

            var tenants = await _db.PlatformTenants
                .AsNoTracking()
                .Where(t => t.Status != "Archived")
                .OrderBy(t => t.Id)
                .ToListAsync(ct);

            var result = tenants.Select(t =>
            {
                string logoUrl = TenantLogoService.DefaultFallbackLogoUrl;
                string primaryColor = "#2563eb";
                if (!string.IsNullOrWhiteSpace(t.BrandingJson))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(t.BrandingJson);
                        if (doc.RootElement.TryGetProperty("logoUrl", out var lu) && lu.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(lu.GetString()))
                            logoUrl = lu.GetString()!;
                        if (doc.RootElement.TryGetProperty("primaryColor", out var pc) && pc.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(pc.GetString()))
                            primaryColor = pc.GetString()!;
                    }
                    catch { }
                }
                return new
                {
                    id = t.Id,
                    slug = t.Slug,
                    displayName = t.DisplayName,
                    logoUrl,
                    primaryColor,
                    smartAgentName = TenantLogoService.ExtractSmartAgentName(t.BrandingJson, t.DisplayName),
                    loginUrl = $"/{t.Slug}/login",
                    isPrimaryDefault = t.IsPrimaryDefault
                };
            }).ToList();

            return Ok(result);
        }

        [HttpGet("bootstrap/by-slug/{slug}")]
        public async Task<IActionResult> GetBootstrapBySlug(string slug, CancellationToken ct)
        {
            var normalized = (slug ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(normalized) || !SafeSlugRegex.IsMatch(normalized))
                return NotFound(new { code = "OrganizationNotFound", error = "Organization workspace not found." });

            var tenant = await _db.PlatformTenants
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Slug.ToLower() == normalized && t.Status != "Archived", ct);

            if (tenant == null)
                return NotFound(new { code = "OrganizationNotFound", error = "Organization workspace not found." });

            var branding = NormalizeBrandingJson(tenant.BrandingJson, tenant.DisplayName, tenant.IsPrimaryDefault);

            return Ok(new
            {
                tenantId = tenant.Id,
                slug = tenant.Slug,
                displayName = tenant.DisplayName,
                legalName = tenant.LegalName,
                status = tenant.Status,
                isSuspended = string.Equals(tenant.Status, "Suspended", StringComparison.OrdinalIgnoreCase),
                defaultCurrency = tenant.DefaultCurrency,
                defaultTimezone = tenant.DefaultTimezone,
                defaultLocale = tenant.DefaultLocale,
                loginUrl = $"/{tenant.Slug}/login",
                branding
            });
        }

        [HttpGet("logo/{slug}")]
        public async Task<IActionResult> GetTenantLogo(string slug, CancellationToken ct)
        {
            var normalized = (slug ?? string.Empty).Trim().ToLowerInvariant();
            if (!SafeSlugRegex.IsMatch(normalized))
                return BadRequest(new { error = "Invalid tenant slug." });

            var contentRoot = string.IsNullOrWhiteSpace(_env?.ContentRootPath)
                ? Directory.GetCurrentDirectory()
                : _env!.ContentRootPath;

            var brandingDir = Path.Combine(contentRoot, "App_Data", "Tenants", normalized, "branding");
            if (Directory.Exists(brandingDir))
            {
                foreach (var ext in AllowedLogoExtensions)
                {
                    var candidate = Path.Combine(brandingDir, $"logo{ext}");
                    if (System.IO.File.Exists(candidate))
                    {
                        var contentType = ext switch
                        {
                            ".svg" => "image/svg+xml",
                            ".jpg" or ".jpeg" => "image/jpeg",
                            ".webp" => "image/webp",
                            _ => "image/png"
                        };
                        var bytes = await System.IO.File.ReadAllBytesAsync(candidate, ct);
                        return File(bytes, contentType);
                    }
                }
            }

            // Fallback to tenant's BrandingJson logoUrl if pointing to a local static asset
            var tenant = await _db.PlatformTenants.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Slug.ToLower() == normalized && t.Status != "Archived", ct);
            if (tenant != null && !string.IsNullOrWhiteSpace(tenant.BrandingJson))
            {
                try
                {
                    using var doc = JsonDocument.Parse(tenant.BrandingJson);
                    if (doc.RootElement.TryGetProperty("logoUrl", out var lu) && lu.ValueKind == JsonValueKind.String)
                    {
                        var logoUrl = lu.GetString() ?? string.Empty;
                        if (logoUrl.StartsWith("/") && !logoUrl.StartsWith("/api/"))
                        {
                            var staticPath = Path.Combine(contentRoot, "wwwroot", logoUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                            if (System.IO.File.Exists(staticPath))
                            {
                                var ext = Path.GetExtension(staticPath).ToLowerInvariant();
                                var ctType = ext == ".svg" ? "image/svg+xml" : ext is ".jpg" or ".jpeg" ? "image/jpeg" : ext == ".webp" ? "image/webp" : "image/png";
                                return File(await System.IO.File.ReadAllBytesAsync(staticPath, ct), ctType);
                            }
                        }
                    }
                }
                catch { }
            }

            var defaultBadge = Path.Combine(contentRoot, "wwwroot", "dmsagent-ai-icon-badge.png");
            if (System.IO.File.Exists(defaultBadge))
            {
                return File(await System.IO.File.ReadAllBytesAsync(defaultBadge, ct), "image/png");
            }

            var defaultSvg = Path.Combine(contentRoot, "wwwroot", "mydmc-logo.svg");
            if (System.IO.File.Exists(defaultSvg))
            {
                return File(await System.IO.File.ReadAllBytesAsync(defaultSvg, ct), "image/svg+xml");
            }

            return NotFound();
        }

        [HttpGet("bootstrap")]
        public async Task<IActionResult> GetBootstrap(CancellationToken ct)
        {
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var tenant = await _db.PlatformTenants
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

            var preset = await _db.PlatformTenantConfigurations
                .AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.ConfigDomain == "Preset" && c.Status == "Published")
                .OrderByDescending(c => c.Version)
                .FirstOrDefaultAsync(ct);

            var flags = await _db.FeatureFlags
                .AsNoTracking()
                .ToDictionaryAsync(f => f.Key, f => f.IsEnabled, StringComparer.OrdinalIgnoreCase, ct);

            object? branding = null;
            object? navigation = null;
            bool isUnoClassic = tenant?.IsPrimaryDefault ?? _tenantContext.IsPrimaryDefault;

            if (tenant != null && !string.IsNullOrWhiteSpace(tenant.BrandingJson))
            {
                try { branding = JsonSerializer.Deserialize<JsonElement>(tenant.BrandingJson); } catch { }
            }

            if (preset != null && !string.IsNullOrWhiteSpace(preset.PayloadJson))
            {
                try
                {
                    using var doc = JsonDocument.Parse(preset.PayloadJson);
                    var root = doc.RootElement;
                    if (branding == null && root.TryGetProperty("branding", out var b))
                    {
                        branding = b.Clone();
                    }
                    if (root.TryGetProperty("navigation", out var nav))
                    {
                        navigation = nav.Clone();
                    }
                    if (root.TryGetProperty("isUnoClassic", out var classicProp) && classicProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        isUnoClassic = classicProp.GetBoolean();
                    }
                    if (root.TryGetProperty("featureFlags", out var presetFlags) && presetFlags.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in presetFlags.EnumerateObject())
                        {
                            if (!flags.ContainsKey(prop.Name) && prop.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                            {
                                flags[prop.Name] = prop.Value.GetBoolean();
                            }
                        }
                    }
                }
                catch { }
            }

            branding ??= NormalizeBrandingJson(
                null,
                tenant?.DisplayName ?? _tenantContext.DisplayName ?? "MyDMC.ai",
                isUnoClassic);

            if (tenant != null && !string.IsNullOrWhiteSpace(tenant.BrandingJson))
            {
                branding = NormalizeBrandingJson(tenant.BrandingJson, tenant.DisplayName, isUnoClassic);
            }

            var effectiveCapabilities = _capabilities != null
                ? await _capabilities.GetEffectiveCapabilitiesAsync(tenantId, null, ct)
                : new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            object? quotas = _capabilities != null
                ? await _capabilities.GetQuotaSummaryAsync(tenantId, ct)
                : null;

            return Ok(new
            {
                tenantId = tenant?.Id ?? tenantId,
                slug = tenant?.Slug ?? _tenantContext.TenantSlug,
                displayName = tenant?.DisplayName ?? _tenantContext.DisplayName,
                legalName = tenant?.LegalName ?? string.Empty,
                planTier = tenant?.PlanTier ?? _tenantContext.PlanTier,
                isPrimaryDefault = tenant?.IsPrimaryDefault ?? _tenantContext.IsPrimaryDefault,
                isUnoClassic,
                isControlPlane = _tenantContext.IsControlPlane,
                resolutionSource = _tenantContext.ResolutionSource,
                defaultCurrency = tenant?.DefaultCurrency ?? "EUR",
                defaultTimezone = tenant?.DefaultTimezone ?? "Europe/Prague",
                defaultLocale = tenant?.DefaultLocale ?? "en",
                presetVersion = preset?.Version ?? (tenant?.PublishedConfigVersion ?? 1),
                branding,
                navigation,
                featureFlags = flags,
                effectiveCapabilities,
                quotas
            });
        }

        private static JsonElement NormalizeBrandingJson(string? rawJson, string displayName, bool isUnoClassic)
        {
            JsonObject obj;
            try
            {
                obj = !string.IsNullOrWhiteSpace(rawJson)
                    ? JsonNode.Parse(rawJson)?.AsObject() ?? new JsonObject()
                    : new JsonObject();
            }
            catch
            {
                obj = new JsonObject();
            }

            var safeName = string.IsNullOrWhiteSpace(displayName) ? "Workspace" : displayName.Trim();
            if (!obj.ContainsKey("brandName") || string.IsNullOrWhiteSpace(obj["brandName"]?.ToString()))
                obj["brandName"] = safeName;
            if (!obj.ContainsKey("appTitle") || string.IsNullOrWhiteSpace(obj["appTitle"]?.ToString()))
                obj["appTitle"] = safeName;
            if (!obj.ContainsKey("subtitle") || string.IsNullOrWhiteSpace(obj["subtitle"]?.ToString()))
                obj["subtitle"] = "Travel Operations & DMC Management";
            if (!obj.ContainsKey("logoUrl") || string.IsNullOrWhiteSpace(obj["logoUrl"]?.ToString()))
                obj["logoUrl"] = TenantLogoService.DefaultFallbackLogoUrl;
            if (!obj.ContainsKey("primaryColor") || string.IsNullOrWhiteSpace(obj["primaryColor"]?.ToString()))
                obj["primaryColor"] = "#2563eb";
            if (!obj.ContainsKey("accentColor") || string.IsNullOrWhiteSpace(obj["accentColor"]?.ToString()))
                obj["accentColor"] = "#0ea5e9";
            if (!obj.ContainsKey("sidebarBg") || string.IsNullOrWhiteSpace(obj["sidebarBg"]?.ToString()))
                obj["sidebarBg"] = "#0f172a";
            if (!obj.ContainsKey("smartAgentName") || string.IsNullOrWhiteSpace(obj["smartAgentName"]?.ToString()))
                obj["smartAgentName"] = TenantLogoService.DeriveDefaultSmartAgentName(safeName);
            obj["isUnoClassic"] = isUnoClassic;

            return JsonSerializer.Deserialize<JsonElement>(obj.ToJsonString());
        }
    }
}
