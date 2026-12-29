using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services
{
    public sealed record FeatureFlagDefinition(
        string Key,
        string DisplayName,
        string Description,
        int? IssueNumber,
        string Layer,
        string Category,
        bool DefaultEnabled);

    public static class FeatureFlagKeys
    {
        public const string CategoryRelease29112026 = "Release29112026";
        public const string CategoryModernization = "Modernization";

        // 12 Production 29112026 Baseline Flags (Default: true)
        public const string Fix72_CanonicalBaseFeeSync = "Fix72_CanonicalBaseFeeSync";
        public const string Fix73_BaseFeeCardReconciliation = "Fix73_BaseFeeCardReconciliation";
        public const string Fix74_InvoicedFeeModalPaxFix = "Fix74_InvoicedFeeModalPaxFix";
        public const string Fix75_StructuredServicePaxAndGuards = "Fix75_StructuredServicePaxAndGuards";
        public const string Fix76_DisableRoomingAutoHotels = "Fix76_DisableRoomingAutoHotels";
        public const string Fix77_RoomingUploadAndHotelUiGuards = "Fix77_RoomingUploadAndHotelUiGuards";
        public const string Fix78_HotelStaffDatesAndCalendarDedup = "Fix78_HotelStaffDatesAndCalendarDedup";
        public const string Fix79_StaffStayModalAndHotelPillsDedup = "Fix79_StaffStayModalAndHotelPillsDedup";
        public const string Fix80_CalendarTimezoneAndExcursionCrud = "Fix80_CalendarTimezoneAndExcursionCrud";
        public const string TourCalendar_CursorFollowPopup = "TourCalendar_CursorFollowPopup";
        public const string TourHeader_HotelCostPerPaxCard = "TourHeader_HotelCostPerPaxCard";
        public const string TourHeader_ExcursionCostPerPaxCard = "TourHeader_ExcursionCostPerPaxCard";

        // 6 Modernization Architecture Flags (Issue #109 / GAP-01 Unified 18-Flag Catalog)
        public const string UseYarpApiGateway = "UseYarpApiGateway";
        public const string RateHawkLiveHardBooking = "RateHawkLiveHardBooking";
        public const string PohodaMServerDirectSync = "PohodaMServerDirectSync";
        public const string AiCopilotV2Engine = "AiCopilotV2Engine";
        public const string SqlServerDistributedCache = "SqlServerDistributedCache";
        public const string ModularFrontendCrud = "ModularFrontendCrud";

        // Extended Modernization & Sprints 9–15 Flags (Issue #134-#160)
        public const string InvoiceTab_UniversalAttachmentPreview = "InvoiceTab_UniversalAttachmentPreview";
        public const string CashFlow_Phase1_ArApPlans = "CashFlow_Phase1_ArApPlans";
        public const string CashFlow_Phase2_TreasuryOpex = "CashFlow_Phase2_TreasuryOpex";
        public const string CashFlow_Phase3_ForecastRadar = "CashFlow_Phase3_ForecastRadar";
        public const string CashFlow_Phase4_ScenarioSimulator = "CashFlow_Phase4_ScenarioSimulator";
        public const string CashFlow_AiCopilotE2E = "CashFlow_AiCopilotE2E";
        public const string RateHawk_SoftBookingItinerary = "RateHawk_SoftBookingItinerary";
        public const string WebsiteLive = "WebsiteLive";
        public const string CashFlow_StrictFinancialCloseGate = "CashFlow_StrictFinancialCloseGate";

        public static readonly IReadOnlyList<FeatureFlagDefinition> Release29112026Definitions =
            new List<FeatureFlagDefinition>
            {
                new(
                    Fix72_CanonicalBaseFeeSync,
                    "Canonical Base Tour Fee Sync",
                    "Sync Tour.BaseFee and Tour.TotalFee strictly from canonical primary Category-8 Base Tour Fee rows; fix AdultRate double-multiplication and Copilot fee inversion.",
                    72,
                    "Backend",
                    CategoryRelease29112026,
                    true),
                new(
                    Fix73_BaseFeeCardReconciliation,
                    "Base Fee Card Reconciliation",
                    "Reconcile Tour Detail Base Fee KPI card strictly with canonical Base Tour Fee rows.",
                    73,
                    "Frontend",
                    CategoryRelease29112026,
                    true),
                new(
                    Fix74_InvoicedFeeModalPaxFix,
                    "Invoiced Fee Modal Pax Fix",
                    "Use structured Adult/Child/Infant pax inputs and prevent zero-quantity overwrites in Invoiced Fee modal.",
                    74,
                    "Frontend",
                    CategoryRelease29112026,
                    true),
                new(
                    Fix75_StructuredServicePaxAndGuards,
                    "Structured Service Pax & Guards",
                    "Persist structured Adult/Child/Infant counts on TourServices, compute weighted pax totals server-side, reject <= 0 invoiced fee pax, and preserve SourceType on PUT.",
                    75,
                    "Backend",
                    CategoryRelease29112026,
                    true),
                new(
                    Fix76_DisableRoomingAutoHotels,
                    "Disable Rooming Auto Hotels",
                    "Disable hardcoded Hotel Canada/Allegro/Olympik auto-generation on rooming import and auto-generate-hotels endpoint; infer destination from tour code prefix.",
                    76,
                    "Backend",
                    CategoryRelease29112026,
                    true),
                new(
                    Fix77_RoomingUploadAndHotelUiGuards,
                    "Rooming Upload & Hotel UI Guards",
                    "Surface rooming upload hotel notices and guard hotel auto-generation UI actions.",
                    77,
                    "Frontend",
                    CategoryRelease29112026,
                    true),
                new(
                    Fix78_HotelStaffDatesAndCalendarDedup,
                    "Hotel Staff Dates & Calendar Dedup",
                    "Enforce AccountingClosed guard on service mutations, normalize/sync hotel dates and TotalNights, block duplicate hotel rooms, and deduplicate calendar hotel stays and guide assignments.",
                    78,
                    "Backend",
                    CategoryRelease29112026,
                    true),
                new(
                    Fix79_StaffStayModalAndHotelPillsDedup,
                    "Staff Stay Modal & Hotel Pills Dedup",
                    "Fix staff stay modal date persistence and deduplicate hotel pills in Tour Detail / Calendar UI.",
                    79,
                    "Frontend",
                    CategoryRelease29112026,
                    true),
                new(
                    Fix80_CalendarTimezoneAndExcursionCrud,
                    "Calendar Timezone & Excursion CRUD",
                    "Fix calendar local timezone date formatting and excursion CRUD handling in UI.",
                    80,
                    "Frontend",
                    CategoryRelease29112026,
                    true),
                new(
                    TourCalendar_CursorFollowPopup,
                    "Tour Calendar Cursor-Following Popup",
                    "Position the Tour Calendar hover details popup dynamically at the mouse cursor with viewport edge clamping instead of centering it on screen.",
                    null,
                    "Frontend",
                    CategoryRelease29112026,
                    true),
                new(
                    TourHeader_HotelCostPerPaxCard,
                    "Tour Header Hotel Cost / Pax Card",
                    "Display Hotel Cost / Pax (and Total Hotel Cost) in the Tour Detail header KPI bar in place of the Guide Commission card.",
                    null,
                    "Frontend",
                    CategoryRelease29112026,
                    true),
                new(
                    TourHeader_ExcursionCostPerPaxCard,
                    "Tour Header Excursion Cost / Pax Card",
                    "Display Excursion Cost / Pax (and Total Excursion Cost) from Services Cost & Revenue Breakdown between Hotel Cost / Pax and Σ Cost / Pax.",
                    null,
                    "Frontend",
                    CategoryRelease29112026,
                    true)
            };

        public static readonly IReadOnlyList<FeatureFlagDefinition> ModernizationDefinitions =
            new List<FeatureFlagDefinition>
            {
                new(
                    UseYarpApiGateway,
                    "YARP API Gateway Routing",
                    "Routes client API traffic through MyDmc.Gateway (YARP Reverse Proxy) with centralized HMAC validation and X-Gateway-Key cluster verification.",
                    102,
                    "Gateway",
                    CategoryModernization,
                    false),
                new(
                    RateHawkLiveHardBooking,
                    "RateHawk Live Hard Booking",
                    "Turned off by default — awaiting API_Key details (RATEHAWK_KEY_ID & RATEHAWK_API_KEY) from RateHawk. Enables live DMC credit debits on RateHawk B2B API once credentials are configured; forces staging-safe dry-run tokens while disabled.",
                    105,
                    "Backend",
                    CategoryModernization,
                    false),
                new(
                    PohodaMServerDirectSync,
                    "POHODA mServer Direct Sync",
                    "Gates direct HTTP POHODA mServer sync (port 3880). Falls back to Windows-1250 XML export when disabled.",
                    103,
                    "Backend",
                    CategoryModernization,
                    false),
                new(
                    AiCopilotV2Engine,
                    "AI Copilot V2 Deterministic Engine",
                    "Activates sub-4-second DeterministicPackageBuilder + parallel tool pipeline for Itinerary Copilot proposals.",
                    105,
                    "Backend",
                    CategoryModernization,
                    true),
                new(
                    SqlServerDistributedCache,
                    "SQL Server Distributed Cache",
                    "Activates MonsterASP SQL Server IDistributedCache ([dbo].[Uno_DistributedCache]) with graceful in-memory fallback.",
                    103,
                    "Backend",
                    CategoryModernization,
                    true),
                new(
                    ModularFrontendCrud,
                    "Modular Frontend CRUD Core",
                    "Incrementally activates generic typed <DataTable<T>> and useGenericCrud<T> on eligible CRM catalog screens.",
                    104,
                    "Frontend",
                    CategoryModernization,
                    false)
            };

        public static readonly IReadOnlyList<FeatureFlagDefinition> Sprint9To15Definitions =
            new List<FeatureFlagDefinition>
            {
                new(
                    InvoiceTab_UniversalAttachmentPreview,
                    "Invoice Tab Universal Attachment Preview",
                    "Opens Excel (.xlsx/.xls/.csv), PDF, Image, and Text attachments in an embedded in-app preview modal on the Tour Invoices tab instead of triggering browser downloads.",
                    null,
                    "Frontend",
                    CategoryModernization,
                    false),
                new(
                    CashFlow_Phase1_ArApPlans,
                    "Cash Flow P1: AR/AP Sub-Ledgers & Payment Plans",
                    "Activates Counterparty AR/AP payment terms, Payment Plan templates, Umbrella Deposit Pool drawdowns, Finance & Invoices UI, Project Finance 8-card cockpit & Reports R1–R3.",
                    134,
                    "Backend",
                    CategoryModernization,
                    true),
                new(
                    CashFlow_Phase2_TreasuryOpex,
                    "Cash Flow P2: Treasury Safe/Bank & OPEX",
                    "Activates Multi-Currency Bank/Cash Treasury Accounts, Guide Cash-to-Safe Handover, Bank CSV/ABO Import, OPEX Overhead with Payroll Confidentiality RBAC & Reports R4–R5.",
                    135,
                    "Backend",
                    CategoryModernization,
                    true),
                new(
                    CashFlow_Phase3_ForecastRadar,
                    "Cash Flow P3: FX, Calendar & Deficit Radar",
                    "Activates ČNB/ECB FX Snapshots, Daily/Weekly/Monthly Liquidity Calendar (R6), 30/60/90/180/365d Rolling Forecast & Deficit Early-Warning Radar (R7).",
                    136,
                    "Backend",
                    CategoryModernization,
                    true),
                new(
                    CashFlow_Phase4_ScenarioSimulator,
                    "Cash Flow P4: What-If Scenario Simulator",
                    "Activates non-destructive What-If Cash-Flow Scenario Simulator Studio (R8) with Baseline vs. Simulated curves and Smart Agent liquidity tools.",
                    137,
                    "Backend",
                    CategoryModernization,
                    true),
                new(
                    CashFlow_AiCopilotE2E,
                    "Cash Flow & Treasury AI Copilot",
                    "Activates multilingual Cash-Flow AI Copilot intent routing, 8-domain live SQL grounding, R1–R8 instant report recommender, proactive digest banner & zero-leakage RBAC sentinel.",
                    153,
                    "Backend",
                    CategoryModernization,
                    true),
                new(
                    RateHawk_SoftBookingItinerary,
                    "RateHawk Soft-Booking Itinerary & EU AI Routes",
                    "Activates stateless RateHawk /multicomplete & /serp/region soft-booking matrix, Elastic TPL->DBL+SGL split, EU EC 561/2006 route solver & ProjectItinerary snapshots.",
                    58,
                    "Backend",
                    CategoryModernization,
                    true),
                new(
                    WebsiteLive,
                    "Public Website Landing Page (WebsiteLive)",
                    "Per-tenant switch controlling whether root '/' renders the white-label public homepage (ON) or redirects straight to /{slug}/login (OFF by default).",
                    76,
                    "Fullstack",
                    CategoryModernization,
                    false),
                new(
                    CashFlow_StrictFinancialCloseGate,
                    "Strict Financial Close Gate",
                    "Enforces ALL_FINANCIAL_ITEMS_SETTLED guard before completing a tour (OFF by default across all tenants).",
                    80,
                    "Fullstack",
                    CategoryModernization,
                    false)
            };

        public static readonly IReadOnlyList<FeatureFlagDefinition> AllDefinitions =
            Release29112026Definitions.Concat(ModernizationDefinitions).ToList();

        public static readonly IReadOnlyList<FeatureFlagDefinition> FullCatalogDefinitions =
            Release29112026Definitions.Concat(ModernizationDefinitions).Concat(Sprint9To15Definitions).ToList();

        private static readonly HashSet<string> ModernizationKeySet =
            new(ModernizationDefinitions.Concat(Sprint9To15Definitions).Select(d => d.Key), StringComparer.OrdinalIgnoreCase);

        public static bool IsModernizationKey(string? key) =>
            !string.IsNullOrWhiteSpace(key) && ModernizationKeySet.Contains(key.Trim());

        public static FeatureFlagDefinition? FindDefinition(string? key) =>
            string.IsNullOrWhiteSpace(key)
                ? null
                : FullCatalogDefinitions.FirstOrDefault(d => d.Key.Equals(key.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public interface IFeatureFlagService
    {
        bool IsEnabled(string key);
        Task<bool> IsEnabledAsync(string key);
        Task<bool> IsEnabledForContextAsync(string key, string? role, string? tenantId);
        Task<Dictionary<string, bool>> GetAllFlagsMapAsync();
        Task<List<FeatureFlag>> GetAllFlagsAsync();
        Task<FeatureFlag?> SetFlagAsync(string key, bool isEnabled, string updatedBy);
        Task<FeatureFlag?> SetFlagAsync(string key, bool isEnabled, string updatedBy, string? allowedRoles, string? allowedTenants);
    }

    public class FeatureFlagService : IFeatureFlagService
    {
        private readonly MyDmcDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IDistributedCache? _distributedCache;

        private const string DistributedCacheSnapshotKey = "uno:featureflags:snapshot:v1";

        private static volatile ConcurrentDictionary<string, FeatureFlag> _cache = new(StringComparer.OrdinalIgnoreCase);
        private static volatile bool _cacheLoaded = false;
        private static long _cacheLoadedAtTicks = DateTime.MinValue.Ticks;
        private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);
        private static readonly object _syncLock = new();

        public FeatureFlagService(
            MyDmcDbContext context,
            IConfiguration configuration,
            IDistributedCache? distributedCache = null)
        {
            _context = context;
            _configuration = configuration;
            _distributedCache = distributedCache;
        }

        public static void InvalidateCache()
        {
            lock (_syncLock)
            {
                _cacheLoaded = false;
                _cacheLoadedAtTicks = DateTime.MinValue.Ticks;
                _cache = new ConcurrentDictionary<string, FeatureFlag>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private bool IsCacheExpired()
        {
            if (!_cacheLoaded) return true;
            var loadedAt = new DateTime(System.Threading.Interlocked.Read(ref _cacheLoadedAtTicks), DateTimeKind.Utc);
            return (DateTime.UtcNow - loadedAt) > CacheTtl;
        }

        private void EnsureCacheLoadedSync()
        {
            if (!IsCacheExpired()) return;

            lock (_syncLock)
            {
                if (!IsCacheExpired()) return;

                try
                {
                    var flags = _context.FeatureFlags.AsNoTracking().ToList();
                    ReplaceCache(flags);
                }
                catch
                {
                    // Fallback gracefully to IConfiguration if FeatureFlags table is unavailable
                }
            }
        }

        private async Task EnsureCacheLoadedAsync()
        {
            if (!IsCacheExpired()) return;

            try
            {
                var flags = await _context.FeatureFlags.AsNoTracking().ToListAsync();
                lock (_syncLock)
                {
                    ReplaceCache(flags);
                }
            }
            catch
            {
                // Fallback gracefully to IConfiguration if FeatureFlags table is unavailable
            }
        }

        private static void ReplaceCache(IEnumerable<FeatureFlag> flags)
        {
            var next = new ConcurrentDictionary<string, FeatureFlag>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in flags)
            {
                if (!string.IsNullOrWhiteSpace(f.Key))
                {
                    next[f.Key] = f;
                }
            }
            _cache = next;
            _cacheLoaded = true;
            System.Threading.Interlocked.Exchange(ref _cacheLoadedAtTicks, DateTime.UtcNow.Ticks);
        }

        private bool ResolveDefault(string key)
        {
            var configVal = _configuration.GetValue<bool?>($"FeatureFlags:{key}");
            if (configVal.HasValue) return configVal.Value;
            var def = FeatureFlagKeys.FindDefinition(key);
            return def?.DefaultEnabled ?? false;
        }

        private bool ResolveFromCacheOrConfig(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;

            var snapshot = _cache;
            if (snapshot.TryGetValue(key, out var cachedFlag))
            {
                return cachedFlag.IsEnabled;
            }

            return ResolveDefault(key);
        }

        public bool IsEnabled(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            EnsureCacheLoadedSync();
            return ResolveFromCacheOrConfig(key);
        }

        public async Task<bool> IsEnabledAsync(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            await EnsureCacheLoadedAsync();
            return ResolveFromCacheOrConfig(key);
        }

        public async Task<bool> IsEnabledForContextAsync(string key, string? role, string? tenantId)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            await EnsureCacheLoadedAsync();

            var snapshot = _cache;
            if (!snapshot.TryGetValue(key, out var flag))
            {
                return ResolveDefault(key);
            }

            if (!flag.IsEnabled)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(flag.AllowedRoles))
            {
                var allowedRoles = flag.AllowedRoles
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                if (allowedRoles.Length > 0)
                {
                    if (string.IsNullOrWhiteSpace(role) ||
                        !allowedRoles.Any(r => r.Equals(role.Trim(), StringComparison.OrdinalIgnoreCase)))
                    {
                        return false;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(flag.AllowedTenants))
            {
                var allowedTenants = flag.AllowedTenants
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                if (allowedTenants.Length > 0)
                {
                    if (string.IsNullOrWhiteSpace(tenantId) ||
                        !allowedTenants.Any(t => t.Equals(tenantId.Trim(), StringComparison.OrdinalIgnoreCase)))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public async Task<List<FeatureFlag>> GetAllFlagsAsync()
        {
            var flags = await _context.FeatureFlags
                .AsNoTracking()
                .OrderBy(f => f.Category == FeatureFlagKeys.CategoryModernization ? 1 : 0)
                .ThenBy(f => f.IssueNumber ?? int.MaxValue)
                .ThenBy(f => f.Key)
                .ToListAsync();

            // Normalize Category for any pre-modernization row that lacks an explicit category value
            foreach (var f in flags)
            {
                if (string.IsNullOrWhiteSpace(f.Category))
                {
                    f.Category = FeatureFlagKeys.IsModernizationKey(f.Key)
                        ? FeatureFlagKeys.CategoryModernization
                        : FeatureFlagKeys.CategoryRelease29112026;
                }
            }

            lock (_syncLock)
            {
                ReplaceCache(flags);
            }

            return flags;
        }

        public async Task<Dictionary<string, bool>> GetAllFlagsMapAsync()
        {
            var flags = await GetAllFlagsAsync();
            var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            foreach (var def in FeatureFlagKeys.AllDefinitions)
            {
                map[def.Key] = ResolveDefault(def.Key);
            }

            foreach (var f in flags)
            {
                if (!string.IsNullOrWhiteSpace(f.Key))
                {
                    map[f.Key] = f.IsEnabled;
                }
            }

            return map;
        }

        public Task<FeatureFlag?> SetFlagAsync(string key, bool isEnabled, string updatedBy)
        {
            return SetFlagAsync(key, isEnabled, updatedBy, allowedRoles: null, allowedTenants: null);
        }

        public async Task<FeatureFlag?> SetFlagAsync(
            string key,
            bool isEnabled,
            string updatedBy,
            string? allowedRoles,
            string? allowedTenants)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;

            var normalizedKey = key.Trim().ToLowerInvariant();
            var flag = await _context.FeatureFlags
                .FirstOrDefaultAsync(f => f.Key.ToLower() == normalizedKey);

            if (flag == null) return null;

            flag.IsEnabled = isEnabled;
            if (allowedRoles != null)
            {
                flag.AllowedRoles = string.IsNullOrWhiteSpace(allowedRoles) ? null : allowedRoles.Trim();
            }
            if (allowedTenants != null)
            {
                flag.AllowedTenants = string.IsNullOrWhiteSpace(allowedTenants) ? null : allowedTenants.Trim();
            }
            flag.UpdatedAt = DateTime.UtcNow;
            flag.UpdatedBy = string.IsNullOrWhiteSpace(updatedBy) ? "System" : updatedBy.Trim();

            await _context.SaveChangesAsync();

            var allFlags = await _context.FeatureFlags.AsNoTracking().ToListAsync();
            lock (_syncLock)
            {
                ReplaceCache(allFlags);
            }

            // Invalidate distributed cache snapshot if registered
            if (_distributedCache != null)
            {
                try
                {
                    await _distributedCache.RemoveAsync(DistributedCacheSnapshotKey);
                }
                catch
                {
                    // Non-fatal if cache store is unavailable in offline/dev mode
                }
            }

            return flag;
        }
    }
}
