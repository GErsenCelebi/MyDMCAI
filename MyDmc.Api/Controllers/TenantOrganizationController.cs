using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Middleware;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services.Ai;
using MyDmc.Api.Services.Platform;
using MyDmc.Api.Services.Storage;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed class UpdateOrganizationRequest
    {
        public string? DisplayName { get; set; }
        public string? LegalName { get; set; }
        public string? DefaultCurrency { get; set; }
        public string? DefaultTimezone { get; set; }
        public string? DefaultLocale { get; set; }
        public string? CustomDomain { get; set; }
        public string? BrandName { get; set; }
        public string? AppTitle { get; set; }
        public string? SmartAgentName { get; set; }
        public string? Subtitle { get; set; }
        public string? LogoUrl { get; set; }
        public string? PrimaryColor { get; set; }
        public string? AccentColor { get; set; }
        public string? SidebarBg { get; set; }
        public string? PdfHeaderText { get; set; }
        public string? PdfFooterText { get; set; }
    }

    [Route("api/tenant/organization")]
    [ApiController]
    public class TenantOrganizationController : ControllerBase
    {
        private static readonly string[] AllowedLogoExtensions = new[] { ".png", ".jpg", ".jpeg", ".svg", ".webp" };

        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantConfigurationComposer _composer;
        private readonly ITenantStorageAdapter _storage;
        private readonly IMemoryCache _cache;
        private readonly ITenantLogoService? _logoService;
        private readonly ITenantSchemaPromptHydrator? _hydrator;

        public TenantOrganizationController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantConfigurationComposer composer,
            ITenantStorageAdapter storage,
            IMemoryCache cache,
            ITenantLogoService? logoService = null,
            ITenantSchemaPromptHydrator? hydrator = null)
        {
            _db = db;
            _tenantContext = tenantContext;
            _composer = composer;
            _storage = storage;
            _cache = cache;
            _logoService = logoService;
            _hydrator = hydrator;
        }

        private bool IsTenantAdminOrSuperAdmin()
        {
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            return role.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
                || role.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                || role.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase);
        }

        [HttpGet]
        public async Task<IActionResult> GetOrganization(CancellationToken ct)
        {
            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var tenant = await _db.PlatformTenants
                .AsNoTracking()
                .Include(t => t.Domains)
                .FirstOrDefaultAsync(t => t.Id == tenantId, ct);

            if (tenant == null) return NotFound(new { error = "Tenant workspace not found." });

            JsonObject brandingObj;
            try
            {
                brandingObj = !string.IsNullOrWhiteSpace(tenant.BrandingJson)
                    ? JsonNode.Parse(tenant.BrandingJson)?.AsObject() ?? new JsonObject()
                    : new JsonObject();
            }
            catch
            {
                brandingObj = new JsonObject();
            }
            if (!brandingObj.ContainsKey("smartAgentName") || string.IsNullOrWhiteSpace(brandingObj["smartAgentName"]?.ToString()))
            {
                brandingObj["smartAgentName"] = TenantLogoService.DeriveDefaultSmartAgentName(tenant.DisplayName);
            }

            return Ok(new
            {
                tenant.Id,
                tenant.Slug,
                tenant.DisplayName,
                tenant.LegalName,
                tenant.PlanTier,
                tenant.Status,
                tenant.DefaultCurrency,
                tenant.DefaultTimezone,
                tenant.DefaultLocale,
                tenant.IsPrimaryDefault,
                tenant.PublishedConfigVersion,
                loginUrl = $"/{tenant.Slug}/login",
                smartAgentName = brandingObj["smartAgentName"]?.GetValue<string>(),
                branding = JsonSerializer.Deserialize<JsonElement>(brandingObj.ToJsonString()),
                domains = tenant.Domains.Select(d => new
                {
                    d.Id,
                    d.Hostname,
                    d.DomainType,
                    d.IsPrimary,
                    d.IsVerified,
                    cnameTarget = "gateway.mydmc.ai",
                    txtVerification = $"mydmc-verify={tenant.Slug}"
                }).ToList()
            });
        }

        [HttpPut]
        public async Task<IActionResult> UpdateOrganization([FromBody] UpdateOrganizationRequest req, CancellationToken ct)
        {
            if (!IsTenantAdminOrSuperAdmin())
                return StatusCode(403, new { error = "Only Tenant Administrators can update organization branding." });

            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var tenant = await _db.PlatformTenants.Include(t => t.Domains).FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            if (tenant == null) return NotFound(new { error = "Tenant workspace not found." });

            if (!string.IsNullOrWhiteSpace(req.DisplayName)) tenant.DisplayName = req.DisplayName.Trim();
            if (!string.IsNullOrWhiteSpace(req.LegalName)) tenant.LegalName = req.LegalName.Trim();
            if (!string.IsNullOrWhiteSpace(req.DefaultCurrency)) tenant.DefaultCurrency = req.DefaultCurrency.Trim().ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(req.DefaultTimezone)) tenant.DefaultTimezone = req.DefaultTimezone.Trim();
            if (!string.IsNullOrWhiteSpace(req.DefaultLocale)) tenant.DefaultLocale = req.DefaultLocale.Trim().ToLowerInvariant();

            var smartAgentName = string.IsNullOrWhiteSpace(req.SmartAgentName)
                ? TenantLogoService.ExtractSmartAgentName(tenant.BrandingJson, tenant.DisplayName)
                : req.SmartAgentName.Trim();

            var brandingPatch = JsonSerializer.Serialize(new
            {
                appTitle = string.IsNullOrWhiteSpace(req.AppTitle) ? tenant.DisplayName : req.AppTitle.Trim(),
                brandName = string.IsNullOrWhiteSpace(req.BrandName) ? tenant.DisplayName : req.BrandName.Trim(),
                smartAgentName,
                subtitle = req.Subtitle ?? "Travel Operations & DMC Management",
                logoUrl = string.IsNullOrWhiteSpace(req.LogoUrl) ? TenantLogoService.DefaultFallbackLogoUrl : req.LogoUrl.Trim(),
                primaryColor = string.IsNullOrWhiteSpace(req.PrimaryColor) ? "#2563eb" : req.PrimaryColor.Trim(),
                accentColor = string.IsNullOrWhiteSpace(req.AccentColor) ? "#0ea5e9" : req.AccentColor.Trim(),
                sidebarBg = string.IsNullOrWhiteSpace(req.SidebarBg) ? "#0f172a" : req.SidebarBg.Trim(),
                pdfHeaderText = req.PdfHeaderText ?? tenant.LegalName,
                pdfFooterText = req.PdfFooterText ?? tenant.DisplayName,
                isUnoClassic = tenant.IsPrimaryDefault
            });

            var (valid, errors) = _composer.ValidatePatch("Branding", brandingPatch);
            if (!valid)
                return BadRequest(new { error = string.Join("; ", errors) });

            var actorEmail = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "tenant-admin";
            tenant.BrandingJson = brandingPatch;
            tenant.UpdatedAtUtc = DateTime.UtcNow;

            if (!string.IsNullOrWhiteSpace(req.CustomDomain))
            {
                var host = req.CustomDomain.Trim().ToLowerInvariant();
                if (!tenant.Domains.Any(d => d.Hostname.Equals(host, StringComparison.OrdinalIgnoreCase)) &&
                    !await _db.PlatformTenantDomains.AnyAsync(d => d.Hostname.ToLower() == host, ct))
                {
                    tenant.Domains.Add(new PlatformTenantDomain
                    {
                        TenantId = tenant.Id,
                        Hostname = host,
                        DomainType = "CustomDomain",
                        IsPrimary = false,
                        IsVerified = false,
                        CreatedAtUtc = DateTime.UtcNow
                    });
                }
            }

            await _db.SaveChangesAsync(ct);

            var draft = await _composer.SaveDraftAsync(tenantId, "Branding", brandingPatch, actorEmail, ct);
            await _composer.PublishDraftAsync(tenantId, "Branding", draft.Version, actorEmail, ct);

            foreach (var d in tenant.Domains)
            {
                TenantResolutionMiddleware.InvalidateHostCache(_cache, d.Hostname);
            }
            TenantResolutionMiddleware.InvalidateHostCache(_cache, $"{tenant.Slug}.mydmc.ai");
            TenantResolutionMiddleware.InvalidateSlugCache(_cache, tenant.Slug);
            _hydrator?.EvictTenantContext(tenantId);

            return Ok(new { success = true, tenant.Id, tenant.Slug, tenant.DisplayName, smartAgentName, loginUrl = $"/{tenant.Slug}/login", publishedVersion = draft.Version });
        }

        [HttpPost("logo")]
        [RequestSizeLimit(2_097_152)]
        public async Task<IActionResult> UploadLogo(IFormFile? file, CancellationToken ct)
        {
            if (!IsTenantAdminOrSuperAdmin())
                return StatusCode(403, new { error = "Only Tenant Administrators can upload organization logos." });

            if (file == null || file.Length == 0)
                return BadRequest(new { error = "Please select a logo image file." });

            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var actorEmail = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "tenant-admin";

            if (_logoService != null)
            {
                var res = await _logoService.UploadTenantLogoAsync(tenantId, file, actorEmail, ct);
                if (!res.Ok)
                {
                    if (res.Error?.Contains("not found", StringComparison.OrdinalIgnoreCase) == true)
                        return NotFound(new { error = res.Error });
                    return BadRequest(new { error = res.Error });
                }
                return Ok(new { logoUrl = res.LogoUrl, publishedVersion = res.PublishedVersion });
            }

            if (file.Length > 2_097_152)
                return BadRequest(new { error = "Logo file size must not exceed 2 MB." });

            var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
            if (!AllowedLogoExtensions.Contains(ext))
                return BadRequest(new { error = "Allowed logo formats: PNG, JPG, SVG, WEBP." });

            var tenant = await _db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            if (tenant == null) return NotFound(new { error = "Tenant workspace not found." });

            // Clean up any previous logo.* files in this tenant's branding jail
            var brandingDir = Path.Combine(_storage.GetTenantRootPath(), "branding");
            if (Directory.Exists(brandingDir))
            {
                foreach (var oldExt in AllowedLogoExtensions)
                {
                    var oldPath = Path.Combine(brandingDir, $"logo{oldExt}");
                    if (System.IO.File.Exists(oldPath))
                    {
                        try { System.IO.File.Delete(oldPath); } catch { }
                    }
                }
            }

            await using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            await _storage.WriteFileAsync(new[] { "branding", $"logo{ext}" }, ms.ToArray(), ct);

            var versionStamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var logoUrl = $"/api/tenant/logo/{tenant.Slug}?v={versionStamp}";

            JsonObject brandingObj;
            try
            {
                brandingObj = !string.IsNullOrWhiteSpace(tenant.BrandingJson)
                    ? JsonNode.Parse(tenant.BrandingJson)?.AsObject() ?? new JsonObject()
                    : new JsonObject();
            }
            catch
            {
                brandingObj = new JsonObject();
            }
            brandingObj["logoUrl"] = logoUrl;
            if (!brandingObj.ContainsKey("brandName")) brandingObj["brandName"] = tenant.DisplayName;
            if (!brandingObj.ContainsKey("appTitle")) brandingObj["appTitle"] = tenant.DisplayName;
            if (!brandingObj.ContainsKey("smartAgentName"))
                brandingObj["smartAgentName"] = TenantLogoService.DeriveDefaultSmartAgentName(tenant.DisplayName);

            var patchJson = brandingObj.ToJsonString();
            tenant.BrandingJson = patchJson;
            tenant.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            var draft = await _composer.SaveDraftAsync(tenantId, "Branding", patchJson, actorEmail, ct);
            await _composer.PublishDraftAsync(tenantId, "Branding", draft.Version, actorEmail, ct);
            TenantResolutionMiddleware.InvalidateSlugCache(_cache, tenant.Slug);
            _hydrator?.EvictTenantContext(tenantId);

            return Ok(new { logoUrl, publishedVersion = draft.Version });
        }

        [HttpDelete("logo")]
        public async Task<IActionResult> DeleteLogo(CancellationToken ct)
        {
            if (!IsTenantAdminOrSuperAdmin())
                return StatusCode(403, new { error = "Only Tenant Administrators can remove organization logos." });

            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var actorEmail = Request?.Headers["X-User-Email"].FirstOrDefault() ?? "tenant-admin";

            if (_logoService != null)
            {
                var res = await _logoService.DeleteTenantLogoAsync(tenantId, actorEmail, ct);
                if (!res.Ok) return NotFound(new { error = res.Error });
                return Ok(new { logoUrl = res.LogoUrl, publishedVersion = res.PublishedVersion });
            }

            var tenant = await _db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            if (tenant == null) return NotFound(new { error = "Tenant workspace not found." });

            var brandingDir = Path.Combine(_storage.GetTenantRootPath(), "branding");
            if (Directory.Exists(brandingDir))
            {
                foreach (var oldExt in AllowedLogoExtensions)
                {
                    var oldPath = Path.Combine(brandingDir, $"logo{oldExt}");
                    if (System.IO.File.Exists(oldPath))
                    {
                        try { System.IO.File.Delete(oldPath); } catch { }
                    }
                }
            }

            JsonObject brandingObj;
            try
            {
                brandingObj = !string.IsNullOrWhiteSpace(tenant.BrandingJson)
                    ? JsonNode.Parse(tenant.BrandingJson)?.AsObject() ?? new JsonObject()
                    : new JsonObject();
            }
            catch
            {
                brandingObj = new JsonObject();
            }
            brandingObj["logoUrl"] = TenantLogoService.DefaultFallbackLogoUrl;
            var patchJson = brandingObj.ToJsonString();
            tenant.BrandingJson = patchJson;
            tenant.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            var draft = await _composer.SaveDraftAsync(tenantId, "Branding", patchJson, actorEmail, ct);
            await _composer.PublishDraftAsync(tenantId, "Branding", draft.Version, actorEmail, ct);
            TenantResolutionMiddleware.InvalidateSlugCache(_cache, tenant.Slug);
            _hydrator?.EvictTenantContext(tenantId);

            return Ok(new { logoUrl = TenantLogoService.DefaultFallbackLogoUrl, publishedVersion = draft.Version });
        }

        [HttpPost("verify-domain")]
        public async Task<IActionResult> VerifyCustomDomain([FromBody] VerifyTenantDomainRequest req, CancellationToken ct)
        {
            if (!IsTenantAdminOrSuperAdmin())
                return StatusCode(403, new { error = "Only Tenant Administrators can verify domains." });

            var tenantId = _tenantContext.TenantId > 0 ? _tenantContext.TenantId : 1;
            var host = (req.Hostname ?? string.Empty).Trim().ToLowerInvariant();
            var domain = await _db.PlatformTenantDomains
                .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.Hostname.ToLower() == host, ct);
            if (domain == null) return NotFound(new { error = $"Domain '{host}' is not linked to your workspace." });

            domain.IsVerified = true;
            await _db.SaveChangesAsync(ct);
            TenantResolutionMiddleware.InvalidateHostCache(_cache, host);

            return Ok(new { domain.Hostname, domain.IsVerified, status = "Verified" });
        }
    }
}
