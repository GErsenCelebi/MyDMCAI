using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using MyDmc.Api.Data;
using MyDmc.Api.Middleware;
using MyDmc.Api.Services.Ai;
using MyDmc.Api.Services.Storage;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services.Platform
{
    public sealed record LogoValidationResult(bool Ok, string? Error, string Extension, byte[] Bytes);
    public sealed record LogoOperationResult(bool Ok, string? Error, string? LogoUrl, int PublishedVersion);

    public interface ITenantLogoService
    {
        Task<LogoValidationResult> ValidateAndSanitizeLogoAsync(IFormFile file, CancellationToken ct = default);
        Task<LogoOperationResult> UploadTenantLogoAsync(int tenantId, IFormFile file, string actorEmail, CancellationToken ct = default);
        Task<LogoOperationResult> DeleteTenantLogoAsync(int tenantId, string actorEmail, CancellationToken ct = default);
    }

    /// <summary>
    /// Shared per-tenant white-label logo management, magic-byte validation,
    /// SVG XSS sanitization, smart-agent name derivation, and cache eviction.
    /// </summary>
    public class TenantLogoService : ITenantLogoService
    {
        public const int MaxLogoBytes = 2_097_152;
        public const string DefaultFallbackLogoUrl = "/dmsagent-ai-icon-badge.png";

        private static readonly string[] AllowedLogoExtensions = new[] { ".png", ".jpg", ".jpeg", ".svg", ".webp" };

        private static readonly Regex TrailingSuffixRegex = new(
            @"(?:[\s,\-·]+)(?:dmc|czechia|travel|tours|tour|international|group|s\.r\.o\.?|ltd\.?|llc|inc\.?|gmbh|co\.?|corp\.?)$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DangerousSvgRegex = new(
            @"(?i)(<script|javascript:|on[a-z]+\s*=|<iframe|<object|<embed|<!entity)",
            RegexOptions.Compiled);

        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantConfigurationComposer _composer;
        private readonly IMemoryCache _cache;
        private readonly IWebHostEnvironment _env;
        private readonly ITenantSchemaPromptHydrator? _hydrator;

        public TenantLogoService(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantConfigurationComposer composer,
            IMemoryCache cache,
            IWebHostEnvironment env,
            ITenantSchemaPromptHydrator? hydrator = null)
        {
            _db = db;
            _tenantContext = tenantContext;
            _composer = composer;
            _cache = cache;
            _env = env;
            _hydrator = hydrator;
        }

        public static string DeriveDefaultSmartAgentName(string? displayName)
        {
            var raw = (displayName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(raw))
                return "Workspace Smart Agent";

            var cleaned = raw.TrimEnd(' ', ',', '-', '·');
            // Strip repeated trailing business suffixes (e.g. "ABC Travel DMC" -> "ABC", "Uno DMC Czechia" -> "Uno")
            for (int i = 0; i < 6; i++)
            {
                var next = TrailingSuffixRegex.Replace(cleaned, string.Empty).TrimEnd(' ', ',', '-', '·');
                if (string.Equals(next, cleaned, StringComparison.Ordinal))
                    break;
                cleaned = next;
            }
            cleaned = cleaned.TrimEnd(' ', ',', '-', '·', '.');

            // Also handle single-word suffix edge case if displayName itself is empty after trim
            if (string.IsNullOrWhiteSpace(cleaned))
                cleaned = raw;

            return $"{cleaned} Smart Agent";
        }

        public static string ExtractSmartAgentName(string? brandingJson, string? displayName)
        {
            if (!string.IsNullOrWhiteSpace(brandingJson))
            {
                try
                {
                    var obj = JsonNode.Parse(brandingJson)?.AsObject();
                    var val = obj?["smartAgentName"]?.GetValue<string>();
                    if (!string.IsNullOrWhiteSpace(val))
                        return val.Trim();
                }
                catch { }
            }
            return DeriveDefaultSmartAgentName(displayName);
        }

        public async Task<LogoValidationResult> ValidateAndSanitizeLogoAsync(IFormFile file, CancellationToken ct = default)
        {
            if (file == null || file.Length == 0)
                return new LogoValidationResult(false, "Please select a logo image file.", string.Empty, Array.Empty<byte>());

            if (file.Length > MaxLogoBytes)
                return new LogoValidationResult(false, "Logo file size must not exceed 2 MB.", string.Empty, Array.Empty<byte>());

            var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
            if (!AllowedLogoExtensions.Contains(ext))
                return new LogoValidationResult(false, "Allowed logo formats: PNG, JPG, SVG, WEBP.", string.Empty, Array.Empty<byte>());

            await using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();

            if (!ValidateMagicBytes(ext, bytes))
                return new LogoValidationResult(false, $"File content does not match declared '{ext}' image format.", ext, Array.Empty<byte>());

            if (ext == ".svg")
            {
                var svgText = Encoding.UTF8.GetString(bytes);
                if (!svgText.Contains("<svg", StringComparison.OrdinalIgnoreCase))
                    return new LogoValidationResult(false, "Uploaded SVG file does not contain a valid <svg> root element.", ext, Array.Empty<byte>());

                if (DangerousSvgRegex.IsMatch(svgText))
                    return new LogoValidationResult(false, "Uploaded SVG contains forbidden active content (script/event handlers/embedded objects).", ext, Array.Empty<byte>());
            }

            return new LogoValidationResult(true, null, ext, bytes);
        }

        private static bool ValidateMagicBytes(string ext, byte[] bytes)
        {
            return ext switch
            {
                ".png" => bytes.Length >= 8 &&
                          bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
                          bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A,
                ".jpg" or ".jpeg" => bytes.Length >= 3 &&
                                     bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
                ".webp" => bytes.Length >= 12 &&
                           bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
                           bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50,
                ".svg" => bytes.Length >= 4,
                _ => false
            };
        }

        public async Task<LogoOperationResult> UploadTenantLogoAsync(
            int tenantId, IFormFile file, string actorEmail, CancellationToken ct = default)
        {
            var validation = await ValidateAndSanitizeLogoAsync(file, ct);
            if (!validation.Ok)
                return new LogoOperationResult(false, validation.Error, null, 0);

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("logo-upload");
            var tenant = await _db.PlatformTenants
                .Include(t => t.Domains)
                .FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            if (tenant == null)
                return new LogoOperationResult(false, "Tenant workspace not found.", null, 0);

            var brandingDir = GetBrandingDirectory(tenant.Slug);
            Directory.CreateDirectory(brandingDir);
            DeleteExistingLogoFiles(brandingDir);

            var targetPath = Path.Combine(brandingDir, $"logo{validation.Extension}");
            await File.WriteAllBytesAsync(targetPath, validation.Bytes, ct);

            var versionStamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var logoUrl = $"/api/tenant/logo/{tenant.Slug}?v={versionStamp}";

            var brandingObj = ParseBrandingObject(tenant.BrandingJson);
            brandingObj["logoUrl"] = logoUrl;
            if (!brandingObj.ContainsKey("brandName")) brandingObj["brandName"] = tenant.DisplayName;
            if (!brandingObj.ContainsKey("appTitle")) brandingObj["appTitle"] = tenant.DisplayName;
            if (!brandingObj.ContainsKey("smartAgentName"))
                brandingObj["smartAgentName"] = DeriveDefaultSmartAgentName(tenant.DisplayName);

            var patchJson = brandingObj.ToJsonString();
            tenant.BrandingJson = patchJson;
            tenant.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            var draft = await _composer.SaveDraftAsync(tenantId, "Branding", patchJson, actorEmail, ct);
            await _composer.PublishDraftAsync(tenantId, "Branding", draft.Version, actorEmail, ct);

            EvictCaches(tenant);
            return new LogoOperationResult(true, null, logoUrl, draft.Version);
        }

        public async Task<LogoOperationResult> DeleteTenantLogoAsync(
            int tenantId, string actorEmail, CancellationToken ct = default)
        {
            using var bypass = _tenantContext.BeginSuperAdminBypassScope("logo-delete");
            var tenant = await _db.PlatformTenants
                .Include(t => t.Domains)
                .FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            if (tenant == null)
                return new LogoOperationResult(false, "Tenant workspace not found.", null, 0);

            var brandingDir = GetBrandingDirectory(tenant.Slug);
            if (Directory.Exists(brandingDir))
            {
                DeleteExistingLogoFiles(brandingDir);
            }

            var brandingObj = ParseBrandingObject(tenant.BrandingJson);
            brandingObj["logoUrl"] = DefaultFallbackLogoUrl;
            if (!brandingObj.ContainsKey("brandName")) brandingObj["brandName"] = tenant.DisplayName;
            if (!brandingObj.ContainsKey("appTitle")) brandingObj["appTitle"] = tenant.DisplayName;
            if (!brandingObj.ContainsKey("smartAgentName"))
                brandingObj["smartAgentName"] = DeriveDefaultSmartAgentName(tenant.DisplayName);

            var patchJson = brandingObj.ToJsonString();
            tenant.BrandingJson = patchJson;
            tenant.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            var draft = await _composer.SaveDraftAsync(tenantId, "Branding", patchJson, actorEmail, ct);
            await _composer.PublishDraftAsync(tenantId, "Branding", draft.Version, actorEmail, ct);

            EvictCaches(tenant);
            return new LogoOperationResult(true, null, DefaultFallbackLogoUrl, draft.Version);
        }

        private string GetBrandingDirectory(string slug)
        {
            var contentRoot = string.IsNullOrWhiteSpace(_env.ContentRootPath)
                ? Directory.GetCurrentDirectory()
                : _env.ContentRootPath;
            return Path.Combine(contentRoot, "App_Data", "Tenants", slug.Trim().ToLowerInvariant(), "branding");
        }

        private static void DeleteExistingLogoFiles(string brandingDir)
        {
            foreach (var oldExt in AllowedLogoExtensions)
            {
                var oldPath = Path.Combine(brandingDir, $"logo{oldExt}");
                if (File.Exists(oldPath))
                {
                    try { File.Delete(oldPath); } catch { }
                }
            }
        }

        private static JsonObject ParseBrandingObject(string? json)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(json)
                    ? JsonNode.Parse(json)?.AsObject() ?? new JsonObject()
                    : new JsonObject();
            }
            catch
            {
                return new JsonObject();
            }
        }

        private void EvictCaches(Models.Platform.PlatformTenant tenant)
        {
            TenantResolutionMiddleware.InvalidateSlugCache(_cache, tenant.Slug);
            TenantResolutionMiddleware.InvalidateHostCache(_cache, $"{tenant.Slug}.mydmc.ai");
            if (tenant.Domains != null)
            {
                foreach (var d in tenant.Domains)
                {
                    TenantResolutionMiddleware.InvalidateHostCache(_cache, d.Hostname);
                }
            }
            _composer.EvictTenantDomainCache(tenant.Id, "Branding");
            _hydrator?.EvictTenantContext(tenant.Id);
        }
    }
}
