using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services.Storage;
using MyDmc.Common.Security;

namespace MyDmc.Api.Services.Platform
{
    public sealed class ProvisionTenantRequest
    {
        public string Slug { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string LegalName { get; set; } = string.Empty;
        public string PlanTier { get; set; } = "Growth"; // Starter | Growth | Enterprise
        public string DefaultCurrency { get; set; } = "EUR";
        public string DefaultTimezone { get; set; } = "Europe/Prague";
        public string DefaultLocale { get; set; } = "en";
        public string? CustomDomain { get; set; }
        public string AdminEmail { get; set; } = string.Empty;
        public string AdminName { get; set; } = "Tenant Admin";
        public string AdminPassword { get; set; } = "Welcome@MyDmc2027!";
        public string AccountingAdapter { get; set; } = "GenericCsv"; // GenericCsv | PohodaCz | XeroUk | DatevDe
        public string PrimaryColor { get; set; } = "#2563eb";
        public string AccentColor { get; set; } = "#0ea5e9";
        public string SidebarBg { get; set; } = "#0f172a";
        public string? LogoUrl { get; set; }
        public string? SmartAgentName { get; set; }
        public bool SeedDemoData { get; set; } = false;
    }

    public sealed record ProvisionTenantResult(
        int TenantId,
        string Slug,
        string DisplayName,
        string PlanTier,
        string PrimarySubdomain,
        string? CustomDomain,
        string AdminEmail,
        long ElapsedMs,
        bool WasAlreadyExistent,
        IReadOnlyList<string> CompletedSteps,
        string LoginUrl = "",
        string SmartAgentName = "");

    public interface ITenantOnboardingOrchestrator
    {
        Task<ProvisionTenantResult> ProvisionTenantAsync(ProvisionTenantRequest req, string actorEmail, CancellationToken ct = default);
    }

    /// <summary>
    /// 5-Step Idempotent Tenant Onboarding Saga (< 60s SLA, typically < 1s).
    /// Step 1: Create/reuse Platform_Tenants + Platform_TenantDomains
    /// Step 2: Bind PlanTier + Layer-3 Strategy Bindings
    /// Step 3: Seed default ProjectStatuses (6), TourStatuses (6), ServiceCategories (11), 5-Role RBAC & Published v1 Configs
    /// Step 4: Initialize jailed tenant storage App_Data/Tenants/{slug}/
    /// Step 5: Create initial TenantAdmin account + Platform_AuditLogs entry
    /// </summary>
    public class TenantOnboardingOrchestrator : ITenantOnboardingOrchestrator
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly ITenantStorageAdapter _storage;
        private readonly ILogger<TenantOnboardingOrchestrator> _logger;

        public TenantOnboardingOrchestrator(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantStorageAdapter storage,
            ILogger<TenantOnboardingOrchestrator> logger)
        {
            _db = db;
            _tenantContext = tenantContext;
            _storage = storage;
            _logger = logger;
        }

        public async Task<ProvisionTenantResult> ProvisionTenantAsync(
            ProvisionTenantRequest req, string actorEmail, CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            var steps = new List<string>();

            var slug = NormalizeSlug(req.Slug);
            if (string.IsNullOrWhiteSpace(slug) || slug.Length < 2)
                throw new ArgumentException("Tenant slug must contain at least 2 alphanumeric characters.");
            if (string.IsNullOrWhiteSpace(req.DisplayName))
                throw new ArgumentException("DisplayName is required.");
            if (string.IsNullOrWhiteSpace(req.AdminEmail) || !req.AdminEmail.Contains('@'))
                throw new ArgumentException("Valid AdminEmail is required.");

            var planTier = req.PlanTier is "Starter" or "Growth" or "Enterprise" ? req.PlanTier : "Growth";
            var primarySubdomain = $"{slug}.mydmc.ai";

            using var bypass = _tenantContext.BeginSuperAdminBypassScope("onboarding-saga");

            // Step 1: Create or reuse Platform_Tenants & domains
            var existing = await _db.PlatformTenants.FirstOrDefaultAsync(t => t.Slug == slug, ct);
            bool alreadyExisted = existing != null;

            var smartAgentName = string.IsNullOrWhiteSpace(req.SmartAgentName)
                ? TenantLogoService.DeriveDefaultSmartAgentName(req.DisplayName)
                : req.SmartAgentName.Trim();

            var brandingJson = JsonSerializer.Serialize(new
            {
                appTitle = req.DisplayName.Trim(),
                brandName = req.DisplayName.Trim(),
                smartAgentName,
                subtitle = "Destination Management Workspace",
                logoUrl = string.IsNullOrWhiteSpace(req.LogoUrl) ? TenantLogoService.DefaultFallbackLogoUrl : req.LogoUrl.Trim(),
                primaryColor = string.IsNullOrWhiteSpace(req.PrimaryColor) ? "#2563eb" : req.PrimaryColor.Trim(),
                accentColor = string.IsNullOrWhiteSpace(req.AccentColor) ? "#0ea5e9" : req.AccentColor.Trim(),
                sidebarBg = string.IsNullOrWhiteSpace(req.SidebarBg) ? "#0f172a" : req.SidebarBg.Trim(),
                pdfHeaderText = req.LegalName ?? req.DisplayName,
                pdfFooterText = req.DisplayName.Trim(),
                isUnoClassic = false
            });

            PlatformTenant tenant;
            if (existing == null)
            {
                tenant = new PlatformTenant
                {
                    Slug = slug,
                    DisplayName = req.DisplayName.Trim(),
                    LegalName = string.IsNullOrWhiteSpace(req.LegalName) ? req.DisplayName.Trim() : req.LegalName.Trim(),
                    PlanTier = planTier,
                    Status = "Active",
                    IsPrimaryDefault = false,
                    DefaultCurrency = string.IsNullOrWhiteSpace(req.DefaultCurrency) ? "EUR" : req.DefaultCurrency.Trim().ToUpperInvariant(),
                    DefaultTimezone = string.IsNullOrWhiteSpace(req.DefaultTimezone) ? "Europe/Prague" : req.DefaultTimezone.Trim(),
                    DefaultLocale = string.IsNullOrWhiteSpace(req.DefaultLocale) ? "en" : req.DefaultLocale.Trim().ToLowerInvariant(),
                    LegacyStorageFallbackEnabled = false,
                    BrandingJson = brandingJson,
                    PublishedConfigVersion = 1,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _db.PlatformTenants.Add(tenant);
                await _db.SaveChangesAsync(ct);
            }
            else
            {
                tenant = existing;
            }

            if (!await _db.PlatformTenantDomains.AnyAsync(d => d.Hostname == primarySubdomain, ct))
            {
                _db.PlatformTenantDomains.Add(new PlatformTenantDomain
                {
                    TenantId = tenant.Id,
                    Hostname = primarySubdomain,
                    DomainType = "Subdomain",
                    IsPrimary = true,
                    IsVerified = true,
                    CreatedAtUtc = DateTime.UtcNow
                });
            }

            string? normalizedCustom = null;
            if (!string.IsNullOrWhiteSpace(req.CustomDomain))
            {
                normalizedCustom = req.CustomDomain.Trim().ToLowerInvariant();
                if (!await _db.PlatformTenantDomains.AnyAsync(d => d.Hostname == normalizedCustom, ct))
                {
                    _db.PlatformTenantDomains.Add(new PlatformTenantDomain
                    {
                        TenantId = tenant.Id,
                        Hostname = normalizedCustom,
                        DomainType = "CustomDomain",
                        IsPrimary = false,
                        IsVerified = false,
                        CreatedAtUtc = DateTime.UtcNow
                    });
                }
            }
            await _db.SaveChangesAsync(ct);
            steps.Add("1.TenantAndDomain");

            // Step 2: Bind Strategy Adapters
            var stratBindings = new[]
            {
                ("IAccountingExportAdapter", string.IsNullOrWhiteSpace(req.AccountingAdapter) ? "GenericCsv" : req.AccountingAdapter.Trim()),
                ("IHotelSourcingAdapter", planTier == "Starter" ? "MasterDataOnly" : "DataForSeo"),
                ("IFxRateProviderAdapter", "EcbFx")
            };
            foreach (var (contract, strategyKey) in stratBindings)
            {
                if (!await _db.PlatformTenantStrategyBindings.AnyAsync(b => b.TenantId == tenant.Id && b.ContractName == contract, ct))
                {
                    _db.PlatformTenantStrategyBindings.Add(new PlatformTenantStrategyBinding
                    {
                        TenantId = tenant.Id,
                        ContractName = contract,
                        StrategyKey = strategyKey,
                        IsActive = true,
                        UpdatedBy = actorEmail,
                        UpdatedAtUtc = DateTime.UtcNow
                    });
                }
            }
            await _db.SaveChangesAsync(ct);
            steps.Add("2.PlanAndStrategyBindings");

            // Step 3: Seed default operational catalogs & 5-role RBAC strictly under the new TenantId
            using (_tenantContext.BeginTenantScope(tenant.Id, tenant.Slug, tenant.DisplayName, false))
            {
                if (!await _db.ProjectStatuses.AnyAsync(s => s.TenantId == tenant.Id, ct))
                {
                    var pStatuses = new[] { "Draft", "Planning", "Active", "On Hold", "Completed", "Cancelled" };
                    for (int i = 0; i < pStatuses.Length; i++)
                    {
                        _db.ProjectStatuses.Add(new ProjectStatus { TenantId = tenant.Id, Name = pStatuses[i], OrderIndex = i + 1 });
                    }
                }

                if (!await _db.TourStatuses.AnyAsync(s => s.TenantId == tenant.Id, ct))
                {
                    var tStatuses = new[] { "Draft", "Proposal", "Confirmed", "In Progress", "Completed", "Cancelled" };
                    for (int i = 0; i < tStatuses.Length; i++)
                    {
                        _db.TourStatuses.Add(new TourStatus { TenantId = tenant.Id, Name = tStatuses[i], OrderIndex = i + 1 });
                    }
                }

                if (!await _db.ServiceCategories.AnyAsync(s => s.TenantId == tenant.Id, ct))
                {
                    var cats = new (string Name, string Type, string Class)[]
                    {
                        ("Hotel", "Expense", "Standard"), ("Flight", "Expense", "Standard"),
                        ("Transport", "Expense", "Standard"), ("Guide", "Expense", "Standard"),
                        ("Driver", "Expense", "Standard"), ("Excursion", "Revenue", "Extra"),
                        ("Tour Package Fee", "Revenue", "Extra"), ("Invoiced Fee", "Revenue", "Extra"),
                        ("Parking", "Expense", "Other"), ("Tips", "Expense", "Other"),
                        ("City Tax", "Revenue", "Other")
                    };
                    foreach (var (name, type, cls) in cats)
                    {
                        _db.ServiceCategories.Add(new ServiceCategory { TenantId = tenant.Id, Name = name, Type = type, Classification = cls, IsActive = true });
                    }
                }

                if (!await _db.PlatformTenantRolePermissions.AnyAsync(r => r.TenantId == tenant.Id, ct))
                {
                    var defaultRoles = new (string Role, string Screen, bool V, bool E, bool U, bool D, bool MaskPayroll)[]
                    {
                        ("Administrator", "Dashboard", true, true, true, true, false),
                        ("Administrator", "Projects", true, true, true, true, false),
                        ("Administrator", "Tours", true, true, true, true, false),
                        ("Administrator", "Finance & Treasury", true, true, true, true, false),
                        ("Administrator", "Payroll Detail", true, true, true, true, false),
                        ("Administrator", "Master Data", true, true, true, true, false),
                        ("Manager", "Dashboard", true, false, false, false, true),
                        ("Manager", "Projects", true, true, true, false, true),
                        ("Manager", "Tours", true, true, true, false, true),
                        ("Manager", "Finance & Treasury", true, false, false, false, true),
                        ("Manager", "Payroll Detail", false, false, false, false, true),
                        ("Manager", "Master Data", true, true, true, false, true),
                        ("Accountant", "Dashboard", true, false, false, false, false),
                        ("Accountant", "Projects", true, false, false, false, false),
                        ("Accountant", "Tours", true, false, false, false, false),
                        ("Accountant", "Finance & Treasury", true, true, true, false, false),
                        ("Accountant", "Payroll Detail", true, true, true, false, false),
                        ("TourAdmin", "Dashboard", true, false, false, false, true),
                        ("TourAdmin", "Projects", true, true, true, false, true),
                        ("TourAdmin", "Tours", true, true, true, false, true),
                        ("Guide", "Tours", true, true, true, false, true)
                    };
                    foreach (var (r, s, v, e, u, d, mask) in defaultRoles)
                    {
                        _db.PlatformTenantRolePermissions.Add(new PlatformTenantRolePermission
                        {
                            TenantId = tenant.Id,
                            RoleName = r,
                            ScreenKey = s,
                            CanView = v,
                            CanEntry = e,
                            CanUpdate = u,
                            CanDelete = d,
                            MaskPayrollDetail = mask
                        });
                    }
                }

                // Seed Published v1 Branding config
                if (!await _db.PlatformTenantConfigurations.AnyAsync(c => c.TenantId == tenant.Id && c.ConfigDomain == "Branding", ct))
                {
                    _db.PlatformTenantConfigurations.Add(new PlatformTenantConfiguration
                    {
                        TenantId = tenant.Id,
                        ConfigDomain = "Branding",
                        Version = 1,
                        Status = "Published",
                        PayloadJson = brandingJson,
                        Checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(brandingJson))).ToLowerInvariant(),
                        PublishedBy = actorEmail,
                        PublishedAtUtc = DateTime.UtcNow,
                        CreatedAtUtc = DateTime.UtcNow
                    });
                }

                await _db.SaveChangesAsync(ct);
            }
            steps.Add("3.DefaultCatalogsAndRbac");

            // Step 4: Initialize tenant jailed storage folder
            using (_tenantContext.BeginTenantScope(tenant.Id, tenant.Slug, tenant.DisplayName, false))
            {
                try { _storage.GetTenantRootPath(); }
                catch (Exception ex) { _logger.LogWarning(ex, "Storage init warning for tenant {Slug}", tenant.Slug); }
            }
            steps.Add("4.TenantStorageJail");

            // Step 5: Create initial TenantAdmin account + Platform Audit Log
            var cleanAdminEmail = req.AdminEmail.Trim().ToLowerInvariant();
            if (!await _db.Users.AnyAsync(u => u.TenantId == tenant.Id && u.Email.ToLower() == cleanAdminEmail, ct))
            {
                _db.Users.Add(new User
                {
                    TenantId = tenant.Id,
                    Email = cleanAdminEmail,
                    Name = string.IsNullOrWhiteSpace(req.AdminName) ? "Tenant Admin" : req.AdminName.Trim(),
                    Password = string.IsNullOrWhiteSpace(req.AdminPassword) ? "Welcome@MyDmc2027!" : req.AdminPassword.Trim(),
                    Role = "Administrator",
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                });
            }

            _db.PlatformAuditLogs.Add(new PlatformAuditLog
            {
                ActorEmail = actorEmail,
                ActorRole = "SuperAdmin",
                Action = alreadyExisted ? "TENANT_REPROVISION_IDEMPOTENT" : "TENANT_PROVISIONED",
                TargetTenantId = tenant.Id,
                Reason = $"Provisioned {tenant.DisplayName} ({tenant.Slug}) on {planTier}",
                MetadataJson = JsonSerializer.Serialize(new { tenant.Slug, planTier, primarySubdomain, customDomain = normalizedCustom }),
                TimestampUtc = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            steps.Add("5.TenantAdminAndAudit");

            var loginUrl = $"/{tenant.Slug}/login";
            sw.Stop();
            return new ProvisionTenantResult(
                tenant.Id,
                tenant.Slug,
                tenant.DisplayName,
                tenant.PlanTier,
                primarySubdomain,
                normalizedCustom,
                cleanAdminEmail,
                sw.ElapsedMilliseconds,
                alreadyExisted,
                steps,
                loginUrl,
                smartAgentName);
        }

        private static string NormalizeSlug(string raw)
        {
            var s = (raw ?? string.Empty).Trim().ToLowerInvariant();
            s = Regex.Replace(s, @"[^a-z0-9-]+", "-");
            s = Regex.Replace(s, @"-+", "-").Trim('-');
            return s;
        }
    }
}
