using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Services.Platform;

namespace MyDmc.Api.Controllers
{
    [Route("api/platform/organization")]
    [ApiController]
    public class PlatformOrganizationController : ControllerBase
    {
        private const string DefaultPlatformLogoUrl = "/dmsagent-ai-horizontal-dark.png";
        private static readonly string[] AllowedLogoExtensions = new[] { ".png", ".jpg", ".jpeg", ".svg", ".webp" };
        private static readonly object FileLock = new();

        private readonly IWebHostEnvironment _env;
        private readonly ITenantLogoService? _logoService;

        public PlatformOrganizationController(IWebHostEnvironment env, ITenantLogoService? logoService = null)
        {
            _env = env;
            _logoService = logoService;
        }

        private bool IsSuperAdmin()
        {
            var role = (Request?.Headers["X-User-Role"].FirstOrDefault() ?? string.Empty).Trim();
            if (role.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase))
                return true;
            return User?.IsInRole("SuperAdmin") == true;
        }

        private string PlatformDataDir =>
            Path.Combine(_env.ContentRootPath ?? Directory.GetCurrentDirectory(), "App_Data", "Platform");

        private string ConfigPath => Path.Combine(PlatformDataDir, "organization.json");

        private string BrandingDir => Path.Combine(PlatformDataDir, "branding");

        private static JsonObject CreateDefaultProfile()
        {
            return new JsonObject
            {
                ["id"] = 0,
                ["slug"] = "platform",
                ["displayName"] = "DMSAgent.AI Platform",
                ["legalName"] = "DMSAgent.AI Technologies",
                ["planTier"] = "ControlPlane",
                ["status"] = "Active",
                ["defaultCurrency"] = "EUR",
                ["defaultTimezone"] = "Europe/Prague",
                ["defaultLocale"] = "en",
                ["isPrimaryDefault"] = false,
                ["isPlatform"] = true,
                ["publishedConfigVersion"] = 1,
                ["loginUrl"] = "/platform/login",
                ["smartAgentName"] = "DMSAgent.AI Smart Agent",
                ["branding"] = new JsonObject
                {
                    ["appTitle"] = "DMSAgent.AI — Platform Control Plane",
                    ["brandName"] = "DMSAgent.AI",
                    ["smartAgentName"] = "DMSAgent.AI Smart Agent",
                    ["subtitle"] = "AI-Powered Multi-Tenant Destination Management Platform",
                    ["logoUrl"] = DefaultPlatformLogoUrl,
                    ["primaryColor"] = "#06b6d4",
                    ["accentColor"] = "#3b82f6",
                    ["sidebarBg"] = "#0b0f19",
                    ["pdfHeaderText"] = "DMSAgent.AI Platform",
                    ["pdfFooterText"] = "DMSAgent.AI Control Plane",
                    ["isUnoClassic"] = false
                },
                ["domains"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["id"] = 1,
                        ["hostname"] = "admin.mydmc.ai",
                        ["domainType"] = "ControlPlane",
                        ["isPrimary"] = true,
                        ["isVerified"] = true,
                        ["cnameTarget"] = "gateway.mydmc.ai",
                        ["txtVerification"] = "mydmc-verify=platform"
                    }
                }
            };
        }

        private JsonObject LoadProfile()
        {
            lock (FileLock)
            {
                try
                {
                    if (System.IO.File.Exists(ConfigPath))
                    {
                        var json = System.IO.File.ReadAllText(ConfigPath);
                        var parsed = JsonNode.Parse(json)?.AsObject();
                        if (parsed != null)
                        {
                            // Ensure required defaults exist
                            parsed["slug"] = "platform";
                            parsed["isPlatform"] = true;
                            parsed["loginUrl"] = "/platform/login";
                            if (parsed["branding"] is not JsonObject)
                                parsed["branding"] = CreateDefaultProfile()["branding"]!.DeepClone();
                            if (parsed["domains"] is not JsonArray)
                                parsed["domains"] = CreateDefaultProfile()["domains"]!.DeepClone();
                            return parsed;
                        }
                    }
                }
                catch
                {
                    // Fall back to default profile if file is missing or corrupt
                }
                return CreateDefaultProfile();
            }
        }

        private void SaveProfile(JsonObject profile)
        {
            lock (FileLock)
            {
                Directory.CreateDirectory(PlatformDataDir);
                var json = profile.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
                System.IO.File.WriteAllText(ConfigPath, json);
            }
        }

        private void DeleteExistingLogoFiles()
        {
            if (!Directory.Exists(BrandingDir))
                return;

            foreach (var oldExt in AllowedLogoExtensions)
            {
                var oldPath = Path.Combine(BrandingDir, $"logo{oldExt}");
                if (System.IO.File.Exists(oldPath))
                {
                    try { System.IO.File.Delete(oldPath); } catch { }
                }
            }
        }

        [HttpGet]
        public IActionResult GetOrganization()
        {
            if (!IsSuperAdmin())
                return StatusCode(403, new { error = "Only Platform SuperAdmins can access Platform organization settings." });

            var profile = LoadProfile();
            return Content(profile.ToJsonString(), "application/json");
        }

        [HttpPut]
        public IActionResult UpdateOrganization([FromBody] UpdateOrganizationRequest req)
        {
            if (!IsSuperAdmin())
                return StatusCode(403, new { error = "Only Platform SuperAdmins can update Platform organization branding." });

            var profile = LoadProfile();
            var branding = profile["branding"]?.AsObject() ?? new JsonObject();
            var domains = profile["domains"]?.AsArray() ?? new JsonArray();

            if (!string.IsNullOrWhiteSpace(req.DisplayName)) profile["displayName"] = req.DisplayName.Trim();
            if (!string.IsNullOrWhiteSpace(req.LegalName)) profile["legalName"] = req.LegalName.Trim();
            if (!string.IsNullOrWhiteSpace(req.DefaultCurrency)) profile["defaultCurrency"] = req.DefaultCurrency.Trim().ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(req.DefaultTimezone)) profile["defaultTimezone"] = req.DefaultTimezone.Trim();
            if (!string.IsNullOrWhiteSpace(req.DefaultLocale)) profile["defaultLocale"] = req.DefaultLocale.Trim().ToLowerInvariant();

            var displayName = profile["displayName"]?.GetValue<string>() ?? "DMSAgent.AI Platform";
            var legalName = profile["legalName"]?.GetValue<string>() ?? "DMSAgent.AI Technologies";

            var smartAgentName = string.IsNullOrWhiteSpace(req.SmartAgentName)
                ? (branding["smartAgentName"]?.GetValue<string>() ?? "DMSAgent.AI Smart Agent")
                : req.SmartAgentName.Trim();

            branding["appTitle"] = string.IsNullOrWhiteSpace(req.AppTitle) ? displayName : req.AppTitle.Trim();
            branding["brandName"] = string.IsNullOrWhiteSpace(req.BrandName) ? "DMSAgent.AI" : req.BrandName.Trim();
            branding["smartAgentName"] = smartAgentName;
            branding["subtitle"] = req.Subtitle ?? "AI-Powered Multi-Tenant Destination Management Platform";
            branding["logoUrl"] = string.IsNullOrWhiteSpace(req.LogoUrl) ? DefaultPlatformLogoUrl : req.LogoUrl.Trim();
            branding["primaryColor"] = string.IsNullOrWhiteSpace(req.PrimaryColor) ? "#06b6d4" : req.PrimaryColor.Trim();
            branding["accentColor"] = string.IsNullOrWhiteSpace(req.AccentColor) ? "#3b82f6" : req.AccentColor.Trim();
            branding["sidebarBg"] = string.IsNullOrWhiteSpace(req.SidebarBg) ? "#0b0f19" : req.SidebarBg.Trim();
            branding["pdfHeaderText"] = req.PdfHeaderText ?? legalName;
            branding["pdfFooterText"] = req.PdfFooterText ?? displayName;
            branding["isUnoClassic"] = false;

            profile["smartAgentName"] = smartAgentName;
            profile["branding"] = branding;

            if (!string.IsNullOrWhiteSpace(req.CustomDomain))
            {
                var host = req.CustomDomain.Trim().ToLowerInvariant();
                var exists = domains.Any(d =>
                    string.Equals(d?["hostname"]?.GetValue<string>(), host, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                {
                    var nextId = domains.Select(d => d?["id"]?.GetValue<int>() ?? 0).DefaultIfEmpty(0).Max() + 1;
                    domains.Add(new JsonObject
                    {
                        ["id"] = nextId,
                        ["hostname"] = host,
                        ["domainType"] = "CustomDomain",
                        ["isPrimary"] = false,
                        ["isVerified"] = false,
                        ["cnameTarget"] = "gateway.mydmc.ai",
                        ["txtVerification"] = "mydmc-verify=platform"
                    });
                }
            }
            profile["domains"] = domains;

            var nextVersion = (profile["publishedConfigVersion"]?.GetValue<int>() ?? 1) + 1;
            profile["publishedConfigVersion"] = nextVersion;

            SaveProfile(profile);

            return Ok(new
            {
                success = true,
                id = 0,
                slug = "platform",
                displayName,
                smartAgentName,
                loginUrl = "/platform/login",
                publishedVersion = nextVersion
            });
        }

        [HttpPost("logo")]
        [RequestSizeLimit(2_097_152)]
        public async Task<IActionResult> UploadLogo(IFormFile? file, CancellationToken ct)
        {
            if (!IsSuperAdmin())
                return StatusCode(403, new { error = "Only Platform SuperAdmins can upload Platform logos." });

            if (file == null || file.Length == 0)
                return BadRequest(new { error = "Please select a logo image file." });

            string ext;
            byte[] bytes;

            if (_logoService != null)
            {
                var validation = await _logoService.ValidateAndSanitizeLogoAsync(file, ct);
                if (!validation.Ok)
                    return BadRequest(new { error = validation.Error ?? "Invalid logo file." });
                ext = validation.Extension;
                bytes = validation.Bytes;
            }
            else
            {
                if (file.Length > 2_097_152)
                    return BadRequest(new { error = "Logo file size must not exceed 2 MB." });

                ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
                if (!AllowedLogoExtensions.Contains(ext))
                    return BadRequest(new { error = "Allowed logo formats: PNG, JPG, SVG, WEBP." });

                await using var ms = new MemoryStream();
                await file.CopyToAsync(ms, ct);
                bytes = ms.ToArray();
            }

            Directory.CreateDirectory(BrandingDir);
            DeleteExistingLogoFiles();

            var targetPath = Path.Combine(BrandingDir, $"logo{ext}");
            await System.IO.File.WriteAllBytesAsync(targetPath, bytes, ct);

            var versionStamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var logoUrl = $"/api/platform/organization/logo/file?v={versionStamp}";

            var profile = LoadProfile();
            var branding = profile["branding"]?.AsObject() ?? new JsonObject();
            branding["logoUrl"] = logoUrl;
            profile["branding"] = branding;
            var nextVersion = (profile["publishedConfigVersion"]?.GetValue<int>() ?? 1) + 1;
            profile["publishedConfigVersion"] = nextVersion;
            SaveProfile(profile);

            return Ok(new { logoUrl, publishedVersion = nextVersion });
        }

        [HttpDelete("logo")]
        public IActionResult DeleteLogo()
        {
            if (!IsSuperAdmin())
                return StatusCode(403, new { error = "Only Platform SuperAdmins can remove Platform logos." });

            DeleteExistingLogoFiles();

            var profile = LoadProfile();
            var branding = profile["branding"]?.AsObject() ?? new JsonObject();
            branding["logoUrl"] = DefaultPlatformLogoUrl;
            profile["branding"] = branding;
            var nextVersion = (profile["publishedConfigVersion"]?.GetValue<int>() ?? 1) + 1;
            profile["publishedConfigVersion"] = nextVersion;
            SaveProfile(profile);

            return Ok(new { logoUrl = DefaultPlatformLogoUrl, publishedVersion = nextVersion });
        }

        [HttpGet("logo/file")]
        public IActionResult GetLogoFile()
        {
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Cache-Control"] = "public, max-age=3600";

            if (Directory.Exists(BrandingDir))
            {
                foreach (var ext in AllowedLogoExtensions)
                {
                    var candidate = Path.Combine(BrandingDir, $"logo{ext}");
                    if (System.IO.File.Exists(candidate))
                    {
                        var contentType = ext switch
                        {
                            ".png" => "image/png",
                            ".jpg" or ".jpeg" => "image/jpeg",
                            ".svg" => "image/svg+xml",
                            ".webp" => "image/webp",
                            _ => "application/octet-stream"
                        };
                        return PhysicalFile(candidate, contentType);
                    }
                }
            }

            var webRoot = _env.WebRootPath;
            if (string.IsNullOrWhiteSpace(webRoot))
                webRoot = Path.Combine(_env.ContentRootPath ?? Directory.GetCurrentDirectory(), "wwwroot");

            var fallbackPath = Path.Combine(webRoot, "dmsagent-ai-horizontal-dark.png");
            if (System.IO.File.Exists(fallbackPath))
                return PhysicalFile(fallbackPath, "image/png");

            return NotFound();
        }

        [HttpPost("verify-domain")]
        public IActionResult VerifyCustomDomain([FromBody] VerifyTenantDomainRequest req)
        {
            if (!IsSuperAdmin())
                return StatusCode(403, new { error = "Only Platform SuperAdmins can verify Platform domains." });

            var host = (req.Hostname ?? string.Empty).Trim().ToLowerInvariant();
            var profile = LoadProfile();
            var domains = profile["domains"]?.AsArray() ?? new JsonArray();

            JsonObject? match = null;
            foreach (var d in domains)
            {
                if (d is JsonObject obj &&
                    string.Equals(obj["hostname"]?.GetValue<string>(), host, StringComparison.OrdinalIgnoreCase))
                {
                    match = obj;
                    break;
                }
            }

            if (match == null)
                return NotFound(new { error = $"Domain '{host}' is not linked to the Platform." });

            match["isVerified"] = true;
            profile["domains"] = domains;
            SaveProfile(profile);

            return Ok(new { hostname = host, isVerified = true, status = "Verified" });
        }
    }
}
