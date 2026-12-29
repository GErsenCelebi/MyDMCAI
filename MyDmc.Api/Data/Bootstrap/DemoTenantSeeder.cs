using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MyDmc.Api.Models;
using MyDmc.Api.Models.Platform;
using MyDmc.Api.Services.Ai;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Data.Bootstrap
{
    public sealed record DemoSeedSummary(
        int TenantId,
        string Slug,
        string LoginUrl,
        int UsersCount,
        int ProjectsCount,
        int ToursCount,
        int KbDocsCount,
        bool WasAlreadySeeded);

    /// <summary>
    /// Idempotent Sprint M10 Demo Tenant Seeder (#65).
    /// Provisions canonical `demo-dmc` (Demo DMC, Emerald/Indigo theme, custom SVG logo, Demo Smart Agent)
    /// with 5 role accounts, rich master data, 4 projects x 5-6 tours = 22 tours, Sprint M9 task templates/instances,
    /// daily plans, cashflow milestones, and 8 TenantPrivate AI KB documents with fp16 vectors.
    /// </summary>
    public static class DemoTenantSeeder
    {
        public const string CanonicalSlug = "demo-dmc";
        public const string CanonicalDisplayName = "Demo DMC";
        public const string CanonicalSmartAgentName = "Demo Smart Agent";
        public const string DefaultDemoPasswordKey = "DemoTenant:DefaultPassword";
        public const string DefaultDemoPasswordFallback = "Demo@MyDmc2027!";

        private const string DemoLogoSvg = @"<svg xmlns=""http://www.w3.org/2000/svg"" viewBox=""0 0 180 48"" role=""img"" aria-label=""Demo DMC"">
  <title>Demo DMC</title>
  <defs>
    <linearGradient id=""demoGrad"" x1=""0%"" y1=""0%"" x2=""100%"" y2=""100%"">
      <stop offset=""0%"" stop-color=""#10b981""/>
      <stop offset=""100%"" stop-color=""#6366f1""/>
    </linearGradient>
  </defs>
  <rect x=""4"" y=""4"" width=""40"" height=""40"" rx=""10"" fill=""url(#demoGrad)""/>
  <path d=""M24 11l6 13-6 13-6-13 6-13z"" fill=""#ffffff"" opacity=""0.95""/>
  <circle cx=""24"" cy=""24"" r=""3.5"" fill=""#064e3b""/>
  <text x=""54"" y=""24"" font-family=""system-ui,-apple-system,Segoe UI,Roboto,sans-serif"" font-size=""16"" font-weight=""800"" fill=""#10b981"">DEMO</text>
  <text x=""54"" y=""38"" font-family=""system-ui,-apple-system,Segoe UI,Roboto,sans-serif"" font-size=""10"" font-weight=""700"" letter-spacing=""2.2"" fill=""#6366f1"">DMC EUROPE</text>
</svg>";

        public static async Task<DemoSeedSummary> SeedCanonicalDemoTenantAsync(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantOnboardingOrchestrator onboarding,
            ITenantVectorIndexService vectors,
            string contentRootPath,
            IConfiguration configuration,
            ILogger logger,
            CancellationToken ct = default)
        {
            var demoPass = configuration[DefaultDemoPasswordKey];
            if (string.IsNullOrWhiteSpace(demoPass))
                demoPass = DefaultDemoPasswordFallback;

            var prov = await onboarding.ProvisionTenantAsync(new ProvisionTenantRequest
            {
                Slug = CanonicalSlug,
                DisplayName = CanonicalDisplayName,
                LegalName = "Demo Destination Management s.r.o.",
                PlanTier = "Enterprise",
                DefaultCurrency = "EUR",
                DefaultTimezone = "Europe/Prague",
                DefaultLocale = "en",
                AdminEmail = "admin@demo-dmc.com",
                AdminName = "Alex Demo (Admin)",
                AdminPassword = demoPass,
                AccountingAdapter = "GenericCsv",
                PrimaryColor = "#10b981",
                AccentColor = "#6366f1",
                SidebarBg = "#064e3b",
                LogoUrl = $"/api/tenant/logo/{CanonicalSlug}?v=1",
                SmartAgentName = CanonicalSmartAgentName,
                SeedDemoData = false
            }, "system-demo-seeder", ct);

            // Ensure bundled Demo DMC SVG logo exists in tenant branding jail
            var brandingDir = Path.Combine(contentRootPath, "App_Data", "Tenants", CanonicalSlug, "branding");
            Directory.CreateDirectory(brandingDir);
            var logoPath = Path.Combine(brandingDir, "logo.svg");
            if (!File.Exists(logoPath))
            {
                await File.WriteAllTextAsync(logoPath, DemoLogoSvg, Encoding.UTF8, ct);
            }

            // Ensure branding JSON points to the bundled SVG logo, Demo Smart Agent,
            // prepared EN/TR marketing videos, and pre-login Visitor Demo credentials (Manager access).
            var syncedVideos = SyncDemoMarketingVideos(contentRootPath, CanonicalSlug);
            using (tenantContext.BeginSuperAdminBypassScope("demo-branding-sync"))
            {
                var tenant = await db.PlatformTenants.FirstOrDefaultAsync(t => t.Id == prov.TenantId, ct);
                if (tenant != null)
                {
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
                    obj["appTitle"] = CanonicalDisplayName;
                    obj["brandName"] = CanonicalDisplayName;
                    obj["smartAgentName"] = CanonicalSmartAgentName;
                    obj["logoUrl"] = $"/api/tenant/logo/{CanonicalSlug}?v=1";
                    obj["primaryColor"] = "#10b981";
                    obj["accentColor"] = "#6366f1";
                    obj["sidebarBg"] = "#064e3b";
                    obj["isUnoClassic"] = false;
                    obj["tagline"] = "Explore the live DMSAgent.AI white-label workspace, watch English & Turkish product demos, or sign in with visitor Manager access.";
                    obj["landingVideos"] = syncedVideos;
                    obj["visitorDemoLogin"] = new JsonObject
                    {
                        ["enabled"] = true,
                        ["email"] = "manager@demo-dmc.com",
                        ["password"] = demoPass,
                        ["role"] = "Manager",
                        ["roleLabel"] = "Manager (Visitor Access)",
                        ["restrictionsNote"] = "Explore dashboards, tours, calendar, suppliers, reports, and AI Smart Agent. Workflow rules, RBAC permissions, task templates, and organization settings are locked to Administrators."
                    };
                    tenant.BrandingJson = obj.ToJsonString();
                    tenant.UpdatedAtUtc = DateTime.UtcNow;
                }

                // Enable Website.PublicLandingLive strictly for demo-dmc ONLY (never alters other tenants).
                const string websiteCapKey = "Website.PublicLandingLive";
                var existingOverride = await db.PlatformTenantFeatureOverrides
                    .FirstOrDefaultAsync(o => o.TenantId == prov.TenantId && o.CapabilityKey == websiteCapKey, ct);
                if (existingOverride == null)
                {
                    db.PlatformTenantFeatureOverrides.Add(new PlatformTenantFeatureOverride
                    {
                        TenantId = prov.TenantId,
                        CapabilityKey = websiteCapKey,
                        OverrideState = "ForceOn",
                        UpdatedBy = "system-demo-seeder",
                        UpdatedAtUtc = DateTime.UtcNow
                    });
                }
                else if (!string.Equals(existingOverride.OverrideState, "ForceOn", StringComparison.OrdinalIgnoreCase))
                {
                    existingOverride.OverrideState = "ForceOn";
                    existingOverride.UpdatedBy = "system-demo-seeder";
                    existingOverride.UpdatedAtUtc = DateTime.UtcNow;
                }

                await db.SaveChangesAsync(ct);
            }

            var summary = await SeedOperationalDataForTenantAsync(
                db, tenantContext, vectors, prov.TenantId, CanonicalSlug, CanonicalDisplayName, demoPass, ct);

            logger.LogInformation(
                "DemoTenantSeeder complete: Tenant #{TenantId} ({Slug}), Projects={Projects}, Tours={Tours}, Users={Users}, KB={KbDocs}, AlreadySeeded={AlreadySeeded}",
                summary.TenantId, summary.Slug, summary.ProjectsCount, summary.ToursCount, summary.UsersCount, summary.KbDocsCount, summary.WasAlreadySeeded);

            return summary;
        }

        private static JsonArray SyncDemoMarketingVideos(string contentRootPath, string demoSlug)
        {
            var catalog = new (string Id, string FileName, string Lang, string LangLabel, string Title, string Subtitle, string Duration, string Category, bool Featured)[]
            {
                ("dmsagent-flagship-en", "DMSAgent_AI_Flagship_Demo_1080p.mp4", "en", "English",
                    "DMSAgent.AI Flagship Product Demo",
                    "Full end-to-end DMC operations, itineraries, finance & AI Smart Agent walkthrough.",
                    "Full Demo", "Flagship", true),
                ("dmsagent-flagship-tr", "DMSAgent_AI_Flagship_Demo_TR_1080p.mp4", "tr", "Türkçe",
                    "DMSAgent.AI Kapsamlı Ürün Tanıtımı (Türkçe)",
                    "Uçtan uca DMC operasyonları, tur planlama, finans ve AI Smart Agent demosu.",
                    "Tam Demo", "Flagship", true),
                ("dmsagent-teaser-en", "DMSAgent_AI_60s_Teaser_1080p.mp4", "en", "English",
                    "DMSAgent.AI 60-Second Teaser",
                    "Quick executive overview in 60 seconds.",
                    "60s", "Teaser", false),
                ("dmsagent-teaser-tr", "DMSAgent_AI_60s_Teaser_TR_1080p.mp4", "tr", "Türkçe",
                    "DMSAgent.AI 60 Saniyelik Kısa Tanıtım (Türkçe)",
                    "60 saniyede hızlı platform özeti.",
                    "60 sn", "Teaser", false),
                ("demo-dmc-showcase-en", "Demo_DMC_Full_Product_Showcase_1080p.mp4", "en", "English",
                    "Demo DMC Full Product Showcase",
                    "White-label Demo DMC workspace walkthrough.",
                    "Showcase", "Showcase", false),
                ("demo-dmc-teaser-en", "Demo_DMC_60s_Social_Teaser_1080p.mp4", "en", "English",
                    "Demo DMC 60-Second Social Teaser",
                    "Short white-label highlight reel.",
                    "60s", "Teaser", false)
            };

            var sourceCandidates = new[]
            {
                Path.GetFullPath(Path.Combine(contentRootPath, "..", "UserManuals", "marketing")),
                Path.GetFullPath(Path.Combine(contentRootPath, "UserManuals", "marketing"))
            };
            var sourceDir = sourceCandidates.FirstOrDefault(Directory.Exists);
            var targetDir = Path.Combine(contentRootPath, "App_Data", "Tenants", demoSlug, "marketing");
            Directory.CreateDirectory(targetDir);

            var arr = new JsonArray();
            foreach (var v in catalog)
            {
                var targetFile = Path.Combine(targetDir, v.FileName);
                if (!string.IsNullOrWhiteSpace(sourceDir))
                {
                    var srcFile = Path.Combine(sourceDir, v.FileName);
                    if (File.Exists(srcFile))
                    {
                        var srcInfo = new FileInfo(srcFile);
                        if (!File.Exists(targetFile) || new FileInfo(targetFile).Length != srcInfo.Length)
                        {
                            File.Copy(srcFile, targetFile, overwrite: true);
                        }
                    }
                }

                // Register video metadata in BrandingJson so links work deterministically
                // when either tenant App_Data/marketing or local dev UserManuals/marketing has the file.
                arr.Add(new JsonObject
                {
                    ["id"] = v.Id,
                    ["language"] = v.Lang,
                    ["languageLabel"] = v.LangLabel,
                    ["title"] = v.Title,
                    ["subtitle"] = v.Subtitle,
                    ["duration"] = v.Duration,
                    ["category"] = v.Category,
                    ["featured"] = v.Featured,
                    ["fileName"] = v.FileName,
                    ["url"] = $"/api/public/media/{demoSlug}/{v.FileName}"
                });
            }

            return arr;
        }

        public static async Task<DemoSeedSummary> SeedOperationalDataForTenantAsync(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            ITenantVectorIndexService vectors,
            int tenantId,
            string slug,
            string displayName,
            string demoPassword,
            CancellationToken ct = default)
        {
            using var scope = tenantContext.BeginTenantScope(tenantId, slug, displayName, false);
            var emailDomain = slug == CanonicalSlug ? "demo-dmc.com" : $"{slug}.demo.local";

            // Ensure status & category catalogs exist (e.g. if called directly in unit tests)
            var projStatuses = await db.ProjectStatuses.IgnoreQueryFilters().Where(s => s.TenantId == tenantId).OrderBy(s => s.OrderIndex).ToListAsync(ct);
            if (projStatuses.Count == 0)
            {
                var names = new[] { "Draft", "Planning", "Active", "On Hold", "Completed", "Cancelled" };
                for (int i = 0; i < names.Length; i++)
                    db.ProjectStatuses.Add(new ProjectStatus { TenantId = tenantId, Name = names[i], OrderIndex = i + 1 });
                await db.SaveChangesAsync(ct);
                projStatuses = await db.ProjectStatuses.IgnoreQueryFilters().Where(s => s.TenantId == tenantId).OrderBy(s => s.OrderIndex).ToListAsync(ct);
            }

            var tourStatuses = await db.TourStatuses.IgnoreQueryFilters().Where(s => s.TenantId == tenantId).OrderBy(s => s.OrderIndex).ToListAsync(ct);
            if (tourStatuses.Count == 0)
            {
                var names = new[] { "Draft", "Proposal", "Confirmed", "In Progress", "Completed", "Cancelled" };
                for (int i = 0; i < names.Length; i++)
                    db.TourStatuses.Add(new TourStatus { TenantId = tenantId, Name = names[i], OrderIndex = i + 1 });
                await db.SaveChangesAsync(ct);
                tourStatuses = await db.TourStatuses.IgnoreQueryFilters().Where(s => s.TenantId == tenantId).OrderBy(s => s.OrderIndex).ToListAsync(ct);
            }

            var categories = await db.ServiceCategories.IgnoreQueryFilters().Where(c => c.TenantId == tenantId).ToListAsync(ct);
            if (categories.Count == 0)
            {
                var catSeed = new (string Name, string Type, string Class)[]
                {
                    ("Hotel", "Expense", "Standard"), ("Transport", "Expense", "Standard"),
                    ("Guide", "Expense", "Standard"), ("Excursion", "Revenue", "Extra"),
                    ("Invoiced Fee", "Revenue", "Extra")
                };
                foreach (var (n, t, c) in catSeed)
                    db.ServiceCategories.Add(new ServiceCategory { TenantId = tenantId, Name = n, Type = t, Classification = c, IsActive = true });
                await db.SaveChangesAsync(ct);
                categories = await db.ServiceCategories.IgnoreQueryFilters().Where(c => c.TenantId == tenantId).ToListAsync(ct);
            }

            // Ensure core 4 master data guides exist before creating guide user
            var guides = await db.Guides.IgnoreQueryFilters().Where(g => g.TenantId == tenantId).ToListAsync(ct);
            if (guides.Count == 0)
            {
                guides = new List<Guide>
                {
                    new() { TenantId = tenantId, Name = "Lukas Novak", Language = "EN, DE, CZ", PhoneNumber = "+420 601 100 101", DailyRate = 240m },
                    new() { TenantId = tenantId, Name = "Sophie Weber", Language = "EN, DE, FR", PhoneNumber = "+43 660 200 202", DailyRate = 260m },
                    new() { TenantId = tenantId, Name = "Balazs Kovacs", Language = "EN, HU, DE", PhoneNumber = "+36 30 300 303", DailyRate = 220m },
                    new() { TenantId = tenantId, Name = "Elena Rossi", Language = "EN, IT, ES", PhoneNumber = "+420 602 400 404", DailyRate = 250m }
                };
                db.Guides.AddRange(guides);
                await db.SaveChangesAsync(ct);
            }

            // Seed 5 demo role users idempotently
            var roleUsers = new (string Local, string Name, string Role, int? GuideId)[]
            {
                ("admin", $"{displayName} Admin", "Administrator", null),
                ("manager", $"{displayName} Operations Manager", "Manager", null),
                ("touradmin", $"{displayName} Tour Coordinator", "TourAdmin", null),
                ("accountant", $"{displayName} Finance Controller", "Accountant", null),
                ("guide", "Lukas Novak (Guide)", "Guide", guides.First().Id)
            };
            foreach (var (local, name, role, gId) in roleUsers)
            {
                var email = $"{local}@{emailDomain}";
                if (!await db.Users.IgnoreQueryFilters().AnyAsync(u => u.TenantId == tenantId && u.Email.ToLower() == email, ct))
                {
                    db.Users.Add(new User
                    {
                        TenantId = tenantId,
                        Email = email,
                        Name = name,
                        Password = demoPassword,
                        Role = role,
                        GuideId = gId,
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }
            await db.SaveChangesAsync(ct);

            // Seed 8 TenantPrivate AI KB Documents idempotently
            var kbDocs = new (string Key, string Ns, string Title, string Content)[]
            {
                ("demo-sop-booking", "SOP", $"{displayName} Group Booking & Allotment SOP",
                    $"{displayName} requires written hotel room-block confirmation 45 days before arrival, followed by final rooming list at T-14 days and coach manifest verification at T-7 days."),
                ("demo-hotel-contracts", "Hotels", $"{displayName} 2027 Central Europe Hotel Net Rates",
                    "Contracted 4-star net rates for 2027: Prague Grand Demo EUR 135 DBL / EUR 105 SGL, Vienna Hofburg Suite EUR 152 DBL, Budapest Danube Pearl EUR 118 DBL, Salzburg Mozart View EUR 148 DBL."),
                ("demo-guide-rules", "Operations", $"{displayName} Licensed Guide Assignment & Commission Policy",
                    "Only licensed local city guides are assigned to Prague Castle, Schönbrunn Palace, and Buda Castle. Standard daily guide fee ranges EUR 220-260 with 10% optional excursion commission."),
                ("demo-coach-corridors", "Transport", $"{displayName} Coach Routing & Driver Rest Compliance",
                    "All EU coach departures enforce Regulation 561/2006 rest intervals: maximum 4.5 hours continuous driving, 45-minute break, and minimum 11 hours daily rest."),
                ("demo-pricing-margins", "Finance", $"{displayName} Target Margin & Free Tour Leader Ratio",
                    "Standard group proposals target 20% gross margin with 1 free tour leader (DBL) per 20 paying passengers. Minimum profitable coach load is 24 pax."),
                ("demo-invoicing-vat", "Finance", $"{displayName} Deposit Schedule & EU TOMS VAT Guide",
                    "Clients pay 30% non-refundable deposit upon confirmation (T-45 days) and 70% balance at T-14 days. Package services follow EU Tour Operators Margin Scheme (TOMS)."),
                ("demo-cancellation-terms", "SOP", $"{displayName} Supplier Cutoff & Cancellation Penalty Matrix",
                    "Standard supplier release schedule: free cancellation until T-30 days, 50% penalty between T-29 and T-15 days, 100% penalty inside T-14 days unless force majeure applies."),
                ("demo-emergency-protocol", "Operations", $"{displayName} 24/7 On-Tour Incident & Escalation Protocol",
                    "Any flight delay over 2 hours, medical incident, or coach breakdown must be logged inside the tour record and escalated to the Operations Manager duty line within 15 minutes.")
            };
            foreach (var (key, ns, title, content) in kbDocs)
            {
                var exists = await db.AiVectorIndex.IgnoreQueryFilters()
                    .AnyAsync(v => v.TenantId == tenantId && v.SourceKey == key && v.VisibilityScope == "TenantPrivate", ct);
                if (!exists)
                {
                    await vectors.IngestTenantDocumentAsync(tenantId, ns, key, title, content, "{\"demoSeed\":true}", ct);
                }
            }

            // Idempotency check for operational dataset (4 projects, 22 tours)
            var existingProjects = await db.Projects.IgnoreQueryFilters().CountAsync(p => p.TenantId == tenantId, ct);
            var existingTours = await db.Tours.IgnoreQueryFilters().CountAsync(t => t.TenantId == tenantId, ct);
            if (existingProjects >= 4 && existingTours >= 22)
            {
                return new DemoSeedSummary(
                    tenantId,
                    slug,
                    $"/{slug}/login",
                    await db.Users.IgnoreQueryFilters().CountAsync(u => u.TenantId == tenantId, ct),
                    existingProjects,
                    existingTours,
                    await db.AiVectorIndex.IgnoreQueryFilters().CountAsync(v => v.TenantId == tenantId && v.VisibilityScope == "TenantPrivate", ct),
                    WasAlreadySeeded: true);
            }

            // Master Data: Clients (4)
            var clients = await db.Clients.IgnoreQueryFilters().Where(c => c.TenantId == tenantId).ToListAsync(ct);
            if (clients.Count == 0)
            {
                clients = new List<Client>
                {
                    new() { TenantId = tenantId, Name = "Meridian Group Travel UK", Location = "London, UK", ContactName = "Claire Bennett", Email = "claire@meridian-demo.example", Phone = "+44 20 7946 0101", DefaultCurrency = "EUR", DepositPct = 30m },
                    new() { TenantId = tenantId, Name = "Nordwind Journeys GmbH", Location = "Hamburg, DE", ContactName = "Markus Richter", Email = "m.richter@nordwind-demo.example", Phone = "+49 40 5550 0202", DefaultCurrency = "EUR", DepositPct = 30m },
                    new() { TenantId = tenantId, Name = "Pacific Horizon Tours", Location = "Boston, US", ContactName = "Hannah Kim", Email = "hannah@pacifichorizon-demo.example", Phone = "+1 617 555 0303", DefaultCurrency = "EUR", DepositPct = 35m },
                    new() { TenantId = tenantId, Name = "Soleil Voyages France", Location = "Lyon, FR", ContactName = "Julien Moreau", Email = "j.moreau@soleil-demo.example", Phone = "+33 4 7200 0404", DefaultCurrency = "EUR", DepositPct = 30m }
                };
                db.Clients.AddRange(clients);
                await db.SaveChangesAsync(ct);
            }

            // Master Data: Hotels (6)
            var hotels = await db.Hotels.IgnoreQueryFilters().Where(h => h.TenantId == tenantId).ToListAsync(ct);
            if (hotels.Count == 0)
            {
                hotels = new List<Hotel>
                {
                    new() { TenantId = tenantId, Name = "Grand Demo Palace Prague", Location = "Prague", StarRating = 4, SingleRoomRate = 105m, SinglePaxRate = 105m, DoubleRoomRate = 135m, DoublePaxRate = 67.5m, TwinRoomRate = 135m, TwinPaxRate = 67.5m, TripleRoomRate = 175m, TriplePaxRate = 58.3m, PricingBasis = "Room" },
                    new() { TenantId = tenantId, Name = "Hofburg Courtyard Vienna", Location = "Vienna", StarRating = 4, SingleRoomRate = 120m, SinglePaxRate = 120m, DoubleRoomRate = 152m, DoublePaxRate = 76m, TwinRoomRate = 152m, TwinPaxRate = 76m, TripleRoomRate = 198m, TriplePaxRate = 66m, PricingBasis = "Room" },
                    new() { TenantId = tenantId, Name = "Danube Pearl Budapest", Location = "Budapest", StarRating = 4, SingleRoomRate = 92m, SinglePaxRate = 92m, DoubleRoomRate = 118m, DoublePaxRate = 59m, TwinRoomRate = 118m, TwinPaxRate = 59m, TripleRoomRate = 155m, TriplePaxRate = 51.6m, PricingBasis = "Room" },
                    new() { TenantId = tenantId, Name = "Mozart View Salzburg", Location = "Salzburg", StarRating = 4, SingleRoomRate = 115m, SinglePaxRate = 115m, DoubleRoomRate = 148m, DoublePaxRate = 74m, TwinRoomRate = 148m, TwinPaxRate = 74m, TripleRoomRate = 192m, TriplePaxRate = 64m, PricingBasis = "Room" },
                    new() { TenantId = tenantId, Name = "Bavaria Garden Munich", Location = "Munich", StarRating = 4, SingleRoomRate = 118m, SinglePaxRate = 118m, DoubleRoomRate = 154m, DoublePaxRate = 77m, TwinRoomRate = 154m, TwinPaxRate = 77m, TripleRoomRate = 200m, TriplePaxRate = 66.6m, PricingBasis = "Room" },
                    new() { TenantId = tenantId, Name = "Hallstatt Lakefront Lodge", Location = "Hallstatt", StarRating = 4, SingleRoomRate = 132m, SinglePaxRate = 132m, DoubleRoomRate = 168m, DoublePaxRate = 84m, TwinRoomRate = 168m, TwinPaxRate = 84m, TripleRoomRate = 215m, TriplePaxRate = 71.6m, PricingBasis = "Room" }
                };
                db.Hotels.AddRange(hotels);
                await db.SaveChangesAsync(ct);
            }

            // Master Data: TransportCompanies (3) & Drivers (4)
            var transports = await db.TransportCompanies.IgnoreQueryFilters().Where(t => t.TenantId == tenantId).ToListAsync(ct);
            if (transports.Count == 0)
            {
                transports = new List<TransportCompany>
                {
                    new() { TenantId = tenantId, Name = "Bohemia Express Coaches", ContactName = "Petr Kral", Email = "ops@bohemia-demo.example", Phone = "+420 222 100 100", FleetSize = 18, DailyRate = 640m },
                    new() { TenantId = tenantId, Name = "AlpenLinie Charter GmbH", ContactName = "Stefan Hofer", Email = "fleet@alpenlinie-demo.example", Phone = "+43 1 555 2200", FleetSize = 12, DailyRate = 710m },
                    new() { TenantId = tenantId, Name = "Danube Coach Lines", ContactName = "Gabor Nagy", Email = "booking@danubecoach-demo.example", Phone = "+36 1 555 3300", FleetSize = 10, DailyRate = 590m }
                };
                db.TransportCompanies.AddRange(transports);
                await db.SaveChangesAsync(ct);

                db.Drivers.AddRange(
                    new Driver { TenantId = tenantId, Name = "Tomas Dvorak", PhoneNumber = "+420 603 111 111", DailyRate = 120m, TransportCompanyId = transports[0].Id },
                    new Driver { TenantId = tenantId, Name = "Jan Svoboda", PhoneNumber = "+420 603 222 222", DailyRate = 120m, TransportCompanyId = transports[0].Id },
                    new Driver { TenantId = tenantId, Name = "Andreas Gruber", PhoneNumber = "+43 664 333 333", DailyRate = 135m, TransportCompanyId = transports[1].Id },
                    new Driver { TenantId = tenantId, Name = "Zoltan Toth", PhoneNumber = "+36 20 444 444", DailyRate = 115m, TransportCompanyId = transports[2].Id }
                );
                await db.SaveChangesAsync(ct);
            }

            // Master Data: Vendors (5) & Excursions (5)
            var vendors = await db.Vendors.IgnoreQueryFilters().Where(v => v.TenantId == tenantId).ToListAsync(ct);
            if (vendors.Count == 0)
            {
                vendors = new List<Vendor>
                {
                    new() { TenantId = tenantId, Name = "Vltava Cruises Demo", ServiceType = "Boat Cruise", Email = "sales@vltava-demo.example" },
                    new() { TenantId = tenantId, Name = "Prague Castle Tickets Desk", ServiceType = "Entrance", Email = "groups@castle-demo.example" },
                    new() { TenantId = tenantId, Name = "Vienna Concert Hall Agency", ServiceType = "Cultural", Email = "tickets@vienna-demo.example" },
                    new() { TenantId = tenantId, Name = "Budapest Thermal Baths Partner", ServiceType = "Wellness", Email = "groups@thermal-demo.example" },
                    new() { TenantId = tenantId, Name = "Salzkammergut Boat Co.", ServiceType = "Excursion", Email = "info@salzkammergut-demo.example" }
                };
                db.Vendors.AddRange(vendors);
                await db.SaveChangesAsync(ct);

                db.Excursions.AddRange(
                    new Excursion { TenantId = tenantId, Name = "Vltava Dinner Cruise", Type = "Optional", Price = 32m, SalePrice = 58m, VendorId = vendors[0].Id },
                    new Excursion { TenantId = tenantId, Name = "Prague Castle Guided Visit", Type = "Optional", Price = 24m, SalePrice = 45m, VendorId = vendors[1].Id },
                    new Excursion { TenantId = tenantId, Name = "Mozart & Strauss Evening Concert", Type = "Optional", Price = 42m, SalePrice = 75m, VendorId = vendors[2].Id },
                    new Excursion { TenantId = tenantId, Name = "Danube Evening Illuminations", Type = "Optional", Price = 18m, SalePrice = 38m, VendorId = vendors[3].Id },
                    new Excursion { TenantId = tenantId, Name = "Hallstatt Lake Boat & Salt Mine", Type = "Optional", Price = 36m, SalePrice = 64m, VendorId = vendors[4].Id }
                );
                await db.SaveChangesAsync(ct);
            }

            // Treasury Accounts (2)
            if (!await db.TreasuryAccounts.IgnoreQueryFilters().AnyAsync(a => a.TenantId == tenantId, ct))
            {
                db.TreasuryAccounts.AddRange(
                    new TreasuryAccount { TenantId = tenantId, Code = "DEMO-EUR-BANK", Name = $"{displayName} EUR Operating Bank", AccountType = TreasuryAccountType.BankAccount, Currency = "EUR", BankName = "Demo Bank Europe", OpeningBalance = 125000m, CurrentBalance = 125000m, MinimumBufferThreshold = 25000m },
                    new TreasuryAccount { TenantId = tenantId, Code = "DEMO-EUR-SAFE", Name = $"{displayName} Prague Cash Safe", AccountType = TreasuryAccountType.PhysicalSafe, Currency = "EUR", OpeningBalance = 8500m, CurrentBalance = 8500m, MinimumBufferThreshold = 2000m }
                );
                await db.SaveChangesAsync(ct);
            }

            // Sprint M9 Task Templates (5)
            var templates = await db.TourPhaseTaskTemplates.IgnoreQueryFilters().Where(t => t.TenantId == tenantId).ToListAsync(ct);
            if (templates.Count == 0)
            {
                templates = new List<TourPhaseTaskTemplate>
                {
                    new() { TenantId = tenantId, TourStatusCode = "PROPOSAL", TaskCode = "QUOTE_CHECK", Title = "Verify Hotel & Coach Proposal Margin", AssignedRoleKey = "Manager", DeadlineRuleType = "HoursAfterStatusChange", DeadlineOffsetValue = 24, Priority = "High", SortOrder = 1 },
                    new() { TenantId = tenantId, TourStatusCode = "CONFIRMED", TaskCode = "HOTEL_BLOCK", Title = "Lock Final Hotel Room Block", AssignedRoleKey = "TourAdmin", DeadlineRuleType = "DaysBeforeArrival", DeadlineOffsetValue = 30, IsMandatoryForNextTransition = true, Priority = "High", SortOrder = 1 },
                    new() { TenantId = tenantId, TourStatusCode = "CONFIRMED", TaskCode = "DEPOSIT_INV", Title = "Issue 30% Client Deposit Invoice", AssignedRoleKey = "Accountant", DeadlineRuleType = "DaysAfterStatusChange", DeadlineOffsetValue = 3, Priority = "High", SortOrder = 2 },
                    new() { TenantId = tenantId, TourStatusCode = "IN_PROGRESS", TaskCode = "GUIDE_CHECKIN", Title = "Confirm Day-1 Airport Meet & Greet", AssignedRoleKey = "Guide", DeadlineRuleType = "DaysBeforeArrival", DeadlineOffsetValue = 1, Priority = "Medium", SortOrder = 1 },
                    new() { TenantId = tenantId, TourStatusCode = "COMPLETED", TaskCode = "FINAL_RECON", Title = "Close Supplier Bills & Guide Settlement", AssignedRoleKey = "Accountant", DeadlineRuleType = "DaysAfterReturn", DeadlineOffsetValue = 7, Priority = "Medium", SortOrder = 1 }
                };
                db.TourPhaseTaskTemplates.AddRange(templates);
                await db.SaveChangesAsync(ct);
            }

            // Helper lookups
            int CatId(string name) => categories.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id ?? categories.First().Id;
            int ProjStatusId(string name) => projStatuses.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id ?? projStatuses.First().Id;
            int TourStatusId(string name) => tourStatuses.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id ?? tourStatuses.First().Id;

            // 4 Projects x (6, 5, 6, 5) = 22 Tours
            var projectSpecs = new (string Code, string Desc, int ClientIdx, DateTime Start, DateTime End, decimal Budget, string Status, int TourCount, string Route, string[] Cities)[]
            {
                ("DEMO-PRJ-01", "Central Europe Imperial Spring 2027", 0, new DateTime(2027, 4, 1), new DateTime(2027, 5, 31), 240000m, "Active", 6,
                    "Prague - Vienna - Budapest", new[] { "Prague", "Vienna", "Budapest" }),
                ("DEMO-PRJ-02", "Alpine Lakes & Bavaria Summer 2027", 1, new DateTime(2027, 6, 10), new DateTime(2027, 8, 25), 215000m, "Active", 5,
                    "Munich - Salzburg - Hallstatt", new[] { "Munich", "Salzburg", "Hallstatt" }),
                ("DEMO-PRJ-03", "Danube Heritage Autumn Series 2027", 2, new DateTime(2027, 9, 5), new DateTime(2027, 10, 30), 260000m, "Planning", 6,
                    "Budapest - Vienna - Prague", new[] { "Budapest", "Vienna", "Prague" }),
                ("DEMO-PRJ-04", "Christmas Markets VIP Winter 2027", 3, new DateTime(2027, 11, 26), new DateTime(2027, 12, 22), 195000m, "Active", 5,
                    "Vienna - Salzburg - Munich", new[] { "Vienna", "Salzburg", "Munich" })
            };

            var statusCycle = new[] { "Confirmed", "In Progress", "Proposal", "Draft", "Completed", "Cancelled" };
            var firstNames = new[] { "Emma", "Liam", "Sophia", "Noah", "Olivia", "Lucas", "Mia", "Ethan" };
            var lastNames = new[] { "Smith", "Muller", "Dubois", "Rossi", "Novak", "Horvath", "Weber", "Brown" };

            int globalTourIdx = 0;
            for (int pi = 0; pi < projectSpecs.Length; pi++)
            {
                var spec = projectSpecs[pi];
                var proj = await db.Projects.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.ProjectCode == spec.Code, ct);
                if (proj == null)
                {
                    proj = new Project
                    {
                        TenantId = tenantId,
                        ProjectCode = spec.Code,
                        ClientId = clients[spec.ClientIdx % clients.Count].Id,
                        StartDate = spec.Start,
                        EndDate = spec.End,
                        Description = spec.Desc,
                        ApproxBudget = spec.Budget,
                        BaseCurrency = "EUR",
                        ProjectStatusId = ProjStatusId(spec.Status)
                    };
                    db.Projects.Add(proj);
                    await db.SaveChangesAsync(ct);
                }

                for (int ti = 0; ti < spec.TourCount; ti++)
                {
                    globalTourIdx++;
                    var tourCode = $"DEMO-T{globalTourIdx:00}";
                    var existingTour = await db.Tours.IgnoreQueryFilters()
                        .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.TourCode == tourCode, ct);
                    if (existingTour != null) continue;

                    var arrival = spec.Start.AddDays(ti * 8);
                    var departure = arrival.AddDays(6);
                    var pax = 26 + ((globalTourIdx * 3) % 16);
                    var baseFeePerPax = 840m + (pi * 45m) + (ti * 15m);
                    var totalRev = pax * baseFeePerPax;
                    var statusName = statusCycle[(globalTourIdx - 1) % statusCycle.Length];

                    var tour = new Tour
                    {
                        TenantId = tenantId,
                        ProjectId = proj.Id,
                        TourCode = tourCode,
                        Destination = spec.Route,
                        ArrivalDate = arrival,
                        EndDate = departure,
                        Pax = pax,
                        Adults = pax,
                        Children = 0,
                        Infants = 0,
                        AdultRate = baseFeePerPax,
                        BaseFee = totalRev,
                        TotalFee = totalRev,
                        GuideCommission = 10.00m,
                        TourStatusId = TourStatusId(statusName),
                        ArrivalFlight = $"OS{310 + globalTourIdx}",
                        ArrivalAirport = spec.Cities[0] == "Prague" ? "PRG" : spec.Cities[0] == "Munich" ? "MUC" : "VIE",
                        DepartureFlight = $"OS{410 + globalTourIdx}",
                        DepartureAirport = spec.Cities[^1] == "Budapest" ? "BUD" : spec.Cities[^1] == "Prague" ? "PRG" : "MUC",
                        Notes = $"{displayName} seeded group departure ({spec.Route})."
                    };
                    db.Tours.Add(tour);
                    await db.SaveChangesAsync(ct);

                    var primaryHotel = hotels[(pi + ti) % hotels.Count];
                    var primaryTransport = transports[pi % transports.Count];
                    var primaryGuide = guides[(pi + ti) % guides.Count];
                    var hotelTotal = (pax / 2) * primaryHotel.DoubleRoomRate * 3;
                    var transportTotal = primaryTransport.DailyRate * 6;
                    var guideTotal = primaryGuide.DailyRate * 6;

                    db.TourServices.AddRange(
                        new TourService { TenantId = tenantId, TourId = tour.Id, ServiceCategoryId = CatId("Hotel"), Description = $"{primaryHotel.Name} (3 Nights)", Quantity = pax / 2, UnitPrice = primaryHotel.DoubleRoomRate, TotalAmount = hotelTotal, HotelId = primaryHotel.Id, RoomType = "Double", RoomCount = pax / 2, TotalNights = 3, StartDate = arrival, EndDate = arrival.AddDays(3), IncludeGuideRoom = false, IncludeDriverRoom = false, DblEbCount = 0, DblEbRate = 0m, IsRevenue = false },
                        new TourService { TenantId = tenantId, TourId = tour.Id, ServiceCategoryId = CatId("Transport"), Description = $"{primaryTransport.Name} Coach", Quantity = 6, UnitPrice = primaryTransport.DailyRate, TotalAmount = transportTotal, TransportCompanyId = primaryTransport.Id, ServiceDate = arrival, ServiceEndDate = departure, IncludeGuideRoom = false, IncludeDriverRoom = false, DblEbCount = 0, DblEbRate = 0m, IsRevenue = false },
                        new TourService { TenantId = tenantId, TourId = tour.Id, ServiceCategoryId = CatId("Guide"), Description = $"Licensed Guide: {primaryGuide.Name}", Quantity = 6, UnitPrice = primaryGuide.DailyRate, TotalAmount = guideTotal, GuideId = primaryGuide.Id, ServiceDate = arrival, ServiceEndDate = departure, IncludeGuideRoom = false, IncludeDriverRoom = false, DblEbCount = 0, DblEbRate = 0m, IsRevenue = false },
                        new TourService { TenantId = tenantId, TourId = tour.Id, ServiceCategoryId = CatId("Invoiced Fee"), Description = "Package Fee (Per Pax)", Quantity = pax, UnitPrice = baseFeePerPax, TotalAmount = totalRev, IncludeGuideRoom = false, IncludeDriverRoom = false, DblEbCount = 0, DblEbRate = 0m, IsRevenue = true }
                    );

                    // 4 Sample passengers per tour
                    for (int px = 0; px < 4; px++)
                    {
                        db.Passengers.Add(new Passenger
                        {
                            TenantId = tenantId,
                            TourId = tour.Id,
                            FirstName = firstNames[(globalTourIdx + px) % firstNames.Length],
                            LastName = lastNames[(pi + px) % lastNames.Length],
                            Gender = px % 2 == 0 ? "F" : "M",
                            RoomType = "Double",
                            RoomNumber = (px / 2) + 1,
                            PaxType = "Adult",
                            Pax = 1,
                            PassportNo = $"DM{globalTourIdx:00}{px + 1}458"
                        });
                    }

                    // 3 Daily operational plan entries
                    for (int day = 1; day <= 3; day++)
                    {
                        var fromCity = spec.Cities[Math.Min(day - 1, spec.Cities.Length - 1)];
                        var toCity = spec.Cities[Math.Min(day, spec.Cities.Length - 1)];
                        db.TourDailyPlans.Add(new TourDailyPlan
                        {
                            TenantId = tenantId,
                            TourId = tour.Id,
                            DayNumber = day,
                            PlanDate = arrival.AddDays(day - 1),
                            RouteSegment = $"{fromCity} -> {toCity}",
                            FromCity = fromCity,
                            ToCity = toCity,
                            OvernightCity = toCity,
                            ProgramContent = day == 1 ? $"Arrival in {fromCity}, coach transfer & welcome dinner." : $"Morning guided city walk in {fromCity}, afternoon scenic drive to {toCity}.",
                            ActivityType = "Transfer & Sightseeing",
                            UpdatedBy = displayName
                        });
                    }

                    // Financial ledger & 2 cashflow milestones
                    db.TourFinancialLedgers.Add(new TourFinancialLedger
                    {
                        TenantId = tenantId,
                        TourId = tour.Id,
                        ContractedPackageRevenue = totalRev,
                        ContractedHotelCost = hotelTotal,
                        ContractedTransportCost = transportTotal,
                        ContractedGuideCost = guideTotal
                    });

                    db.CashflowMilestones.AddRange(
                        new CashflowMilestone
                        {
                            TenantId = tenantId,
                            TourId = tour.Id,
                            ProjectId = proj.Id,
                            Direction = CashflowDirection.Inflow,
                            Title = $"{tourCode} 30% Client Deposit",
                            MilestoneStage = "Deposit",
                            Amount = Math.Round(totalRev * 0.30m, 2),
                            Currency = "EUR",
                            DueDate = arrival.AddDays(-30),
                            Status = statusName is "Completed" or "In Progress" ? MilestoneStatus.Settled : MilestoneStatus.Pending,
                            IsSettled = statusName is "Completed" or "In Progress"
                        },
                        new CashflowMilestone
                        {
                            TenantId = tenantId,
                            TourId = tour.Id,
                            ProjectId = proj.Id,
                            Direction = CashflowDirection.Outflow,
                            Title = $"{tourCode} Hotel Room Block Prepayment",
                            MilestoneStage = "Prepayment",
                            Amount = Math.Round(hotelTotal * 0.50m, 2),
                            Currency = "EUR",
                            DueDate = arrival.AddDays(-21),
                            Status = statusName == "Completed" ? MilestoneStatus.Settled : MilestoneStatus.Pending,
                            IsSettled = statusName == "Completed"
                        }
                    );

                    // Sprint M9 Task Instances for Confirmed / In Progress tours
                    if (statusName is "Confirmed" or "In Progress")
                    {
                        var tpl = templates.FirstOrDefault(t => t.TourStatusCode == "CONFIRMED");
                        if (tpl != null)
                        {
                            db.TourTaskInstances.Add(new TourTaskInstance
                            {
                                TenantId = tenantId,
                                TourId = tour.Id,
                                ProjectId = proj.Id,
                                TemplateId = tpl.Id,
                                TourStatusCode = "CONFIRMED",
                                Title = tpl.Title,
                                AssignedRoleKey = tpl.AssignedRoleKey,
                                Status = statusName == "In Progress" ? "Completed" : "Open",
                                Priority = tpl.Priority,
                                OriginalDueAtUtc = arrival.AddDays(-30),
                                DueAtUtc = arrival.AddDays(-30),
                                IsMandatoryForNextTransition = tpl.IsMandatoryForNextTransition
                            });
                        }
                    }

                    await db.SaveChangesAsync(ct);
                }
            }

            return new DemoSeedSummary(
                tenantId,
                slug,
                $"/{slug}/login",
                await db.Users.IgnoreQueryFilters().CountAsync(u => u.TenantId == tenantId, ct),
                await db.Projects.IgnoreQueryFilters().CountAsync(p => p.TenantId == tenantId, ct),
                await db.Tours.IgnoreQueryFilters().CountAsync(t => t.TenantId == tenantId, ct),
                await db.AiVectorIndex.IgnoreQueryFilters().CountAsync(v => v.TenantId == tenantId && v.VisibilityScope == "TenantPrivate", ct),
                WasAlreadySeeded: false);
        }
    }
}
