# UNO ERP — As-Built Main Architecture & Full-Stack Developer Playbook

> **Status:** Authoritative As-Built Reference (`feature/modernization`, `.NET 10.0` + `Next.js 16.2.9` + `React 19.2.7` + `TypeScript 6.0.3` + `MSSQL Server`)  
> **Repository Copy:** `C:\Ersen\Projects_2025\Uno_ERP\docs\MAIN_ARCHITECTURE_AND_DEVELOPER_GUIDE.md`  
> **Codex Blueprint Series:** `C:\Ersen\Projects_2025\Codex\UNO_ERP\modernization\00_` – `05_`  
> **Last Verified:** 30 Nov 2026 (`55/55` xUnit · `100%` Gateway/Ledger E2E · `141/141` `Full tests_20261129`)

---

## 1. End-to-End System Architecture (All-in-One Topology)

```mermaid
flowchart TD
    Browser["Web CRM Client\n(Next.js 16 Static SPA)"] -->|Bearer HMAC / Cookie| Edge
    Mobile["Guide Mobile Browser\n(Single-Page 2D Freeze-Pane)"] -->|Bearer HMAC / Cookie| Edge

    subgraph Edge ["Edge Tier — Uno.Gateway (YARP 2.3.0 · :8002 dev / IIS edge)"]
        GW_CORS["1. CORS (Exposes X-Archived-*, X-Correlation-Id)"]
        GW_RL["2. FixedWindow Rate Limiter\n(OperationalApi 600/m · TelemetryHeartbeat 1200/m)"]
        GW_AUTH["3. GatewayAuthMiddleware\n• Validates 2-part HMAC-SHA256 / uno_token cookie\n• Strips spoofed client headers\n• Injects X-User-*, X-Tenant-Id, X-Correlation-Id, X-Gateway-Key\n• Enforces Admin-only /api/debug-env"]
        GW_YARP["4. YARP Reverse Proxy Clusters\n• Standard API (30s) • Upload/AI/Reports (180s, 52MB)\n• Next.js 16 Static Rewrites"]
        GW_CORS --> GW_RL --> GW_AUTH --> GW_YARP
    end

    SharedSec["Uno.Common.Security\n(ICurrentUserContext · UnoHmacTokenValidator · UnoGatewayHeaders)"] -. shared lib .- Edge
    SharedSec -. shared lib .- CoreAPI

    subgraph CoreAPI ["Core Domain Tier — Uno_API (.NET 10.0 Modular Monolith · :8001)"]
        API_PIPE["HTTP Pipeline\nCORS → Next.js 16 RewriteOptions → StaticFiles (wwwroot)\n→ UnoApiAuthMiddleware (Gateway Trust OR Direct HMAC)\n→ Authorization → Controllers"]
        subgraph Contexts ["7 Logical Bounded Contexts (36 Active Controllers)"]
            BC_ID["1. Identity & Governance\nAuth · RolePermissions · FeatureFlags (18) · AuditLogs"]
            BC_OPS["2. Operations & Tours\nProjects · Tours · TourServices · Passengers\nTourCalendar · Checkpoints · ProjectItineraries"]
            BC_PROC["3. Procurement & Master Data\nHotels · Guides · Transports · Drivers · Vendors\nExcursions · ExcursionPackages · Clients · Statuses"]
            BC_FIN["4. Finance & DDD Ledger\nTourFinancialLedgerService · Invoices (AR/AP/PPD/VPD)\nInvoiceLines · CashflowMilestones · TourExcursionSales"]
            BC_REP["5. Reports & Telemetry\nReportsController (/user-hours + 3-sheet .xlsx)\nActivityController (10m idle · 1m dedup)"]
            BC_ING["6. Excel & Doc Ingestion\nTourImport · ExcelImport · ExcelMapping (TR/EN/DE/CZ)\nTourTemplates · TourAttachments"]
            BC_AI["7. AI Copilot & RAG (@01-AI_team)\nAIChat · AiKnowledgeItems (566+) · KBWatcher\nDeterministicPackageBuilder · RateHawk"]
        end
        MED["MediatR 12.5.0 Event Bus\n(5 Reactive Domain Events)"]
        API_PIPE --> Contexts
        Contexts <--> MED
    end

    GW_YARP -->|"HTTP + X-Gateway-Key"| API_PIPE
    Browser -. "Phase 1 Direct Mode\n(UseYarpApiGateway=false)" .-> API_PIPE

    subgraph DataTier ["Persistence, Caching & External Integrations"]
        SQL[("MSSQL Server (41 Tables)\n• 40 EF Core DbSet<> Entities\n• [dbo].[Uno_DistributedCache]\n• [dbo].[DomainEventOutboxMessages]")]
        GDrive["Google Drive API v3\n(Storage Archive & Attachments)"]
        ExtAI["Local Ollama LLM / RateHawk B2B / POHODA Win-1250 XML"]
    end

    Contexts --> SQL
    MED --> SQL
    BC_ING --> GDrive
    BC_AI --> ExtAI
```

---

## 2. Solution & Repository Structure

| Project / Folder | Runtime / Stack | Purpose |
| :--- | :--- | :--- |
| `Uno.Common.Security/` | `.NET 10.0` Class Library | Shared security contracts (`ICurrentUserContext`, `CurrentUserContext`, `UnoGatewayHeaders`, `UnoHmacTokenValidator`) referenced by both `Uno.Gateway` and `Uno_API`. |
| `Uno.Gateway/` | `.NET 10.0` + `Yarp.ReverseProxy 2.3.0` | Edge reverse proxy: TLS/auth termination, anti-spoof header stripping & injection, rate limiting, 52MB/180s upload/AI clusters, Next.js 16 rewrites, `/gateway/health`. |
| `Uno_API/Uno_API/` | `.NET 10.0` ASP.NET Core + EF Core `10.0.9` + `MediatR 12.5.0` | Core backend API (36 active controllers), DDD Financial Ledger, SQL Distributed Cache, Outbox, 18-flag engine, AI RAG engine, and static SPA host (`wwwroot/`). |
| `Uno_API/Uno_API.Tests/` | `xUnit` + EF InMemory (`55` tests) | Unit & integration tests covering controllers, passenger age rules, reports RBAC/SUMs, gateway auth, 18 flags, DDD ledger, MediatR events, 1% reconciliation, and PPD XML. |
| `Uno_CRM/` | `Next.js 16.2.9` + `React 19.2.7` + `TS 6.0.3` + Tailwind | Static-exported (`output: 'export'`) Enterprise SPA synced to `Uno_API/Uno_API/wwwroot` on build. |
| `tests/e2e/` | Python `Playwright` + `requests` | Includes immutable baseline suite `Full tests_20261129/` (`141/141`), `test_modernization_gateway_flow.py`, and all feature-specific E2E suites. |
| `docs/` | Markdown & Additive SQL | Parity gap review, MonsterASP deploy runbook, standalone additive SQL migration (`20261130_Modernization_Additive_Migration.sql`), and this architecture guide. |

---

## 3. Dependency Injection (DI) Container & Middleware Pipeline ("All Injected Pieces")

### 3.1 Exact HTTP Middleware Execution Order

**In `Uno.Gateway/Program.cs` (Edge):**
1. `UseCors("GatewayCors")` — exposes `X-Archived-*`, `X-Correlation-Id`, `X-Gateway-Proxy`, `Content-Disposition`.
2. `UseRateLimiter()` — `OperationalApi` (600 req/min/user) & `TelemetryHeartbeat` (1200 req/min/IP).
3. `UseMiddleware<GatewayAuthMiddleware>()` — validates 2-part HMAC token (`Bearer` / `X-Auth-Token` / `uno_token` cookie), strips any client `X-User-*` / `X-Gateway-Key` spoof headers, injects verified identity + `X-Gateway-Key`, guards `/api/debug-env` (Admin only).
4. Optional `UseRewriter(AddNextJs16StaticRewrites())` + `UseStaticFiles()` (when `ServeLocalStaticSpa=true`).
5. `MapGet("/gateway/health")` → `MapReverseProxy()`.

**In `Uno_API/Program.cs` (Core API):**
1. `UseCors("AllowAll")` — exposes `X-Archived-*`, `X-Correlation-Id`, `X-Gateway-Proxy`, `Content-Disposition`.
2. `UseRewriter(RewriteOptions)` — 30+ Next.js 16 RSC (`.txt`) & clean HTML page rewrite rules.
3. `UseDefaultFiles()` → `UseStaticFiles()` (serves `wwwroot/` SPA + `wwwroot/KB/`).
4. `UseMiddleware<UnoApiAuthMiddleware>()` — **Dual-Mode Auth**:
   - **Gateway Mode:** If `X-Gateway-Key` matches configured `Gateway:ClusterSecret` (constant-time `FixedTimeEquals`), trusts verified Gateway identity headers & populates `ClaimsPrincipal`.
   - **Direct Mode (Phase 1 / Local `:8001`):** Validates 2-part HMAC-SHA256 token directly via `IUnoTokenValidator`, overwrites `X-User-*` headers (anti-spoof BUG-68), sets `ClaimsPrincipal`, and always echoes `X-Correlation-Id`.
5. `UseAuthorization()` → `MapControllers()` → `MapOpenApi()` → `MapFallbackToFile("index.html")` + Admin-guarded `/api/debug-env`.

### 3.2 Complete Backend DI Registration Table (`Uno_API/Program.cs`)

| Lifetime | Service Interface / Type | Implementation | Responsibility |
| :---: | :--- | :--- | :--- |
| **Scoped** | `UnoDbContext` | EF Core SQL Server (`EnableRetryOnFailure`) | All 40 entities + automatic `AuditLogs` change-tracking interceptor reading `X-User-*` headers. |
| **Scoped** | `ICurrentUserContext` | `CurrentUserContext` (`Uno.Common.Security`) | Clean typed access to `UserId`, `TenantId`, `UserRole`, `Email`, `UserName`, `GuideId`, `CorrelationId`, `IsAdmin`, `IsManager`, `IsTourAdmin`, `IsGuide`. |
| **Scoped** | `IFeatureFlagService` | `FeatureFlagService` | Unified 18-flag SQL store with 30s thread-safe cache, role/tenant scoping (`IsEnabledForContextAsync`), and fallback to `appsettings.json`. |
| **Scoped** | `ITourFinancialLedgerService` | `TourFinancialLedgerService` | Recalculates `TourFinancialLedger`, runs 1% AR/AP invoice reconciliation, backfills `LinesJson`, and builds POHODA PPD Cash-only XML. |
| **Scoped** | `IMediator` (`MediatR 12.5.0`) | Registered from `UnoDbContext` assembly | Dispatches 5 reactive domain events to handlers + writes SQL Outbox rows. |
| **Singleton** | `IDistributedCache` | `AddDistributedSqlServerCache` (`[dbo].[Uno_DistributedCache]`) | MonsterASP-safe distributed caching (gracefully falls back to `AddDistributedMemoryCache` if disabled or in unit tests). |
| **Singleton** | `IUnoTokenValidator` & `ITokenService` | `UnoHmacTokenValidator` / `TokenService` | 2-part HMAC-SHA256 30-day token signing & constant-time verification. |
| **Singleton** | `IExcelSchemaResolverService` | `ExcelSchemaResolverService` | Multilingual (TR/EN/DE/CZ) Excel header & canonical value tagging engine. |
| **Scoped** | `IStorageService` | `StorageService` | Local + structured project/tour file storage & diagnostics. |
| **Singleton** | `IGoogleDriveStorageService` | `GoogleDriveStorageService` | Google Drive v3 folder provisioning & invoice/attachment sync. |
| **Hosted** | `IHostedService` | `KnowledgeBaseWatcherService` | Watches `UserManuals/` & `wwwroot/KB/` (2s debounce) keeping 566+ AI KB items synced. |
| **Scoped / HTTP** | `IKnowledgeRetrievalService`, `ITourProjectLookupService`, `ILocalLlmService`, `IRateHawkHotelService`, `DeterministicPackageBuilder`, `IItineraryToolDispatcher`, `IItineraryCopilotAgentService` | AI Copilot V2 & RAG pipeline | Sub-4s deterministic itinerary package builder, BM25 KB retrieval, Ollama LLM, RateHawk B2B staging/live adapter. |
| **Framework** | `IFeatureManager` | `Microsoft.FeatureManagement` | Standard .NET feature management integration. |

---

## 4. API Structure (All 36 Active Controllers by Bounded Context)

| Bounded Context | Controllers & Key Routes | Notable Security / Parity Rules |
| :--- | :--- | :--- |
| **1. Identity & Governance** | `AuthController` (`/api/auth/login`, `/users`), `RolePermissionsController` (`/api/rolepermissions`), `FeatureFlagsController` (`/api/featureflags`, `?includeModernization=true`, `/all`, `PUT /{key}`), `AuditLogsController` (`/api/auditlogs`) | Login whitelisted; `PUT /featureflags/{key}` & `/api/debug-env` strictly Admin-only (`403` others); default `GET /api/featureflags` preserves exact 12 Prod flags in `items`/`flags` + additive `modernizationItems` (6) & `allItems` (18). |
| **2. Operations & Tours** | `ProjectsController` (`/api/projects`, `/storage-audit`), `ToursController` (`/api/tours`, `/{id}/ledger`, `/{id}/ledger/recalculate`, `/{id}/cashflow-milestones`), `TourServicesController` (`/api/tourservices`), `PassengersController` (`/api/passengers`), `TourCalendarController` (`/api/tourcalendar`), `TourStatusCheckpointsController` (`/api/tourstatuscheckpoints`), `ProjectItinerariesController` (`/api/projectitineraries`, `/{id}/instantiate-tour`), `BookingsController` (`/api/bookings`), `DashboardController` (`/api/dashboard/analytics`, `/overview`, `/executive-kpis`, `/executive-summary`) | `GET /api/tours` enforces 30-day Completed/Cancelled retention filter (`includeArchived=false`) exposing `X-Archived-*` headers; `DashboardController` preserves `ProjectId` on every `tourLeague` row + enriches with ledger profit/margin; Guides blocked (`403`) on Projects & Dashboards. |
| **3. Procurement & Master Data** | `ClientsController`, `HotelsController`, `GuidesController`, `DriversController`, `TransportCompaniesController`, `VendorsController`, `ExcursionsController`, `ExcursionVendorsController`, `ExcursionPackagesController` (`/api/excursionpackages` & `/api/excursion-packages`), `ServiceCategoriesController`, `ProjectStatusesController`, `TourStatusesController` | Dual route alias on `ExcursionPackagesController`; `TourServices` enforces Fix #72 canonical Base Fee, Fix #75 structured Adult/Child/Infant pax, Fix #78 `AccountingClosed` mutation lock & 409 duplicate hotel room guard. |
| **4. Finance, DDD Ledger & POHODA** | `InvoicesController` (`/api/invoices`, `/{id}/reconcile`, `/backfill-lines`, `/tour/{tourId}/pohoda-ppd-preview`), `TourExcursionSalesController` (`/api/tourexcursionsales`), plus Ledger/Milestone routes on `ToursController` | `TourExcursionSales` enforces `SourceType='ExcursionSalesSync'` isolation & Cash/Card/Agency split; POHODA PPD strictly isolates physical `Cash EUR` only (`GAP-05`); `Reconcile` enforces `0%` Clean / `<=1%` UnderGrace / `>1%` Flagged. |
| **5. Reports & Activity Telemetry** | `ActivityController` (`/api/activity/heartbeat`, `/end`), `ReportsController` (`/api/reports/user-hours`, `/user-hours/export`) | Heartbeat open to all authenticated roles with DB unique index `(UserEmail, MinuteBucketUtc)` dedup & Europe/Prague bucketing; Reports strictly `Administrator` & `Manager` (`403` for `TourAdmin`/`Guide`); 3-sheet ClosedXML `.xlsx` export. |
| **6. Excel & Document Ingestion** | `TourImportController` (`/api/tourimport/dynamic-import`, rooming/tour imports), `ExcelImportController`, `ExcelMappingController` (10 endpoints: `/definitions`, `/tags`, `/values`, `/test-headers`, `/test-values`), `TourTemplatesController`, `TourAttachmentsController` | Routed through YARP 180s/52MB cluster; Fix #76 disables hardcoded auto-hotels on rooming-only uploads; publishes `TourServiceModifiedEvent` / `PassengerManifestChangedEvent` on commit. |
| **7. AI Copilot & RAG (`@01-AI_team`)** | `AIChatController` (`/api/ai/chat`, `/upload-inquiry`, `/inspect-excel`, `/apply-variant`, `/save-to-project`), `AiKnowledgeItemsController` (`/api/aiknowledgeitems`, `/upload-md`, `/sync-repository`, `/test-search`) | 566+ KB items; gated by `AiCopilotV2Engine` (default `true`) & `RateHawkLiveHardBooking` (default `false` staging-safe). |

---

## 5. Database Architecture (41 SQL Server Tables)

### 5.1 Core Domain & Financial ER Diagram

```mermaid
erDiagram
    PROJECT ||--o{ PROJECT_ITINERARY : "designs / quotes"
    PROJECT ||--o{ TOUR : "executes"
    PROJECT_ITINERARY ||--o{ TOUR : "OriginItineraryId (nullable FK)"

    TOUR ||--o{ TOUR_SERVICE : "contracted AP / base AR"
    TOUR ||--o{ PASSENGER : "rooming & pax manifest"
    TOUR ||--o{ TOUR_EXCURSION_SALE : "on-tour Cash / Card / Agency"
    TOUR ||--|| TOUR_FINANCIAL_LEDGER : "1:1 real-time financial truth"
    TOUR ||--o{ CASHFLOW_MILESTONE : "Inflow / Outflow schedule"
    TOUR ||--o{ INVOICE : "AR / AP / PPD / VPD"

    INVOICE ||--o{ INVOICE_LINE : "strongly typed (+ LinesJson)"
    INVOICE_LINE }o--|| TOUR_SERVICE : "TourServiceId (1% reconcile)"
```

### 5.2 Complete 41-Table Inventory
- **Core Operations (12):** `Clients`, `Projects`, `ProjectStatuses`, `ProjectItineraries`, `Tours` *(+ `OriginItineraryId`)*, `TourStatuses`, `TourStatusCheckpoints`, `ServiceCategories`, `TourServices`, `Passengers`, `Bookings`, `TourAttachments`.
- **Master Data & Procurement (9):** `Hotels`, `Guides`, `TransportCompanies`, `Drivers`, `Vendors`, `Excursions`, `ExcursionVendors`, `ExcursionPackages`, `ExcursionPackageItems`.
- **Finance & DDD Modernization (8):** `Invoices` *(+ `Type`, `ExchangeRateToCzk`, `ReconciliationStatus`, `VarianceNotes`, `NeedsRecalculation`)*, `InvoiceLines`, `TourFinancialLedgers`, `CashflowMilestones`, `TourExcursionSales`, `Collections`, `SalesTrackers`, `DomainEventOutboxMessages`.
- **Identity, Telemetry & Governance (6):** `Users`, `RolePermissions`, `AuditLogs`, `FeatureFlags` *(+ `Category`, `AllowedRoles`, `AllowedTenants`)*, `UserActivitySessions`, `UserActivityMinuteBuckets`.
- **AI & Multilingual Excel Engine (5):** `AiKnowledgeItems`, `ExcelFieldDefinitions`, `ExcelFieldTags`, `ExcelFieldAllowedValues`, `ExcelFieldValueTags`.
- **Infrastructure Cache (1):** `[dbo].[Uno_DistributedCache]` (`Microsoft.Extensions.Caching.SqlServer`).

### 5.3 Reactive Domain Event Flow (MediatR 12.5.0 + SQL Outbox)

```mermaid
sequenceDiagram
    autonumber
    participant Ctrl as Controller (TourServices / Passengers / ExcursionSales / Invoices / Tours)
    participant Bus as MediatR 12.5.0 Bus
    participant Handler as DomainEventHandler
    participant Ledger as TourFinancialLedgerService
    participant DB as SQL Server (Ledgers + Outbox + Cache)

    Ctrl->>DB: Commit Entity Change (TourService / Sale / Pax / Invoice)
    Ctrl->>Bus: Publish Event (e.g. TourServiceModifiedEvent)
    Bus->>Handler: Handle(notification)
    Handler->>Ledger: RecalculateLedgerAsync(tourId, reason, correlationId)
    Ledger->>DB: Upsert TourFinancialLedgers + Flag draft AP Invoices (if cost changed)
    Handler->>DB: Insert DomainEventOutboxMessages + Invalidate Uno_DistributedCache key
```

---

## 6. Frontend Modular Architecture (`Uno_CRM` — Next.js 16.2.9)

### 6.1 Global Provider & Shell Stack (`src/app/layout.tsx` & `src/components/AppLayout.tsx`)

```
RootLayout
 └── ThemeProvider (Dark / Light class persistence)
      └── AuthProvider (session, 2-part HMAC token, global window.fetch Auth DI, uno-erp-logout event)
           └── FeatureFlagsProvider (18-flag unified catalog: 12 Prod + 6 Modernization)
                └── AppLayout (Sidebar + Topbar + Mobile Off-Canvas Drawer)
                     ├── ActivityTracker (10m idle timeout · Page Visibility API · 60s heartbeat · keepalive end)
                     ├── Page Content (20 Next.js App Router Routes)
                     └── AIChatDrawer (Floating "Uno Smart Agent")
```

### 6.2 Strongly-Typed Modular Core Abstractions

| File | Export(s) | Purpose & Pattern |
| :--- | :--- | :--- |
| [apiConfig.ts](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/lib/apiConfig.ts) | `getApiUrl()`, `getGatewayUrl()`, `isGatewayModeActive()`, `setGatewayMode()` | Resolves API base URL dynamically (same-origin `/api`, local `:8001/api`, or YARP Gateway `:8002/api` when `UseYarpApiGateway` is active). |
| [crudClient.ts](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/lib/api/crudClient.ts) | `CrudClient<T, TCreate, TUpdate>` | Type-safe REST client (`getAll`, **`getAllWithHeaders`** returning `X-Archived-*` & `X-Correlation-Id`, `getById`, `create`, `update`, `delete`) with auto `X-Correlation-Id` UUID header. |
| [useGenericCrud.ts](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/lib/hooks/useGenericCrud.ts) | `useGenericCrud<T>(options)` | Standardized React state manager (`items`, `loading`, `saving`, `error`, `headers`, `archivedMeta`, `refresh`, `createItem`, `updateItem`, `deleteItem`). |
| [useIdentity.ts](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/lib/hooks/useIdentity.ts) | `useIdentity()` | Reactive identity & RBAC hook layered atop `useAuth()` + lazy module-cached `/api/rolepermissions` (`isAdmin`, `isManager`, `isTourAdmin`, `isGuide`, `canAccessReports`, `canEditFinances`, `canManageFeatureFlags`, `hasScreenAccess()`). |
| [DataTable.tsx](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/components/common/DataTable.tsx) | `<DataTable<T>>`, `ColumnDef<T>` | Enterprise reusable grid: instant search, multi-type column sorting, currency/date/badge formatters, UTF-8 BOM CSV export, pagination, dark/light theme parity (`data-testid="modular-data-table"`). |
| [numericInput.ts](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/lib/numericInput.ts) | `sanitizeNumericInput()`, `parseSafeNumber()` | Fix #82 helper eliminating sticky leading `'0'` prepending across numeric form inputs. |
| [FeatureFlagsContext.tsx](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/context/FeatureFlagsContext.tsx) | `FEATURE_FLAGS`, `useFeatureFlags()`, `useFeatureFlag(key)` | Unified 18-flag client cache + live optimistic toggle for Admin control panel. |
| [TourFinancialLedgerPanel.tsx](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/components/finance/TourFinancialLedgerPanel.tsx) | `<TourFinancialLedgerPanel>`, `<ReconciliationStatusBadge>` | Reference implementation combining `useGenericCrud`, `<DataTable>`, `useIdentity`, `sanitizeNumericInput`, POHODA PPD XML preview & AR/AP reconciliation. |

### 6.3 Protected Bespoke Screens (DO NOT Replace with Generic `<DataTable>`)
- **Guide Excursion Sales Mobile Matrix** ([GuideExcursionSalesPortal.tsx](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/components/GuideExcursionSalesPortal.tsx) & `/guide/tours/[tourId]`): Custom 2D Excel freeze-pane sticky geometry, `>= 44px` touch cells, docked mobile summary bar, and `'All'`/`Cash EUR`/`Credit Card`/`Agency Office` split.
- **Single-Tour Itinerary Export Modal** ([TourPlanExportModal.tsx](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/app/projects/[id]/tours/[tourId]/TourPlanExportModal.tsx)): High-DPI 2x PNG + Vector PDF export strictly scoped to single-tour `?tab=calendar`.
- **Global Tour Calendar** (`/tour-calendar`): Custom multi-month Gantt with `TourCalendar_CursorFollowPopup` (no global export button).
- **Reports & Analytics Hub** (`/reports` — [UserHoursReportPanel.tsx](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/app/reports/UserHoursReportPanel.tsx)): Custom 3-level expandable hierarchy (User → Module & Daily SUMs → Sessions & Exact Routes) + Grand SUM footer.

---

## 7. Developer Playbook: How to Add a New Feature (End-to-End Guide)

Follow this exact recipe whenever adding a new module (example: **`SupplierContract`**) so it stays 100% compliant with Gateway routing, RBAC, DDD events, Feature Flags, MonsterASP IIS hosting, and automated QA.

### Part A — Backend Guide (7 Steps)

#### Step A1: Create the Domain Model (`Uno_API/Uno_API/Models/SupplierContract.cs`)
```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Uno_API.Models
{
    public class SupplierContract
    {
        [Key]
        public int Id { get; set; }
        public int VendorId { get; set; }
        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;
        [Column(TypeName = "decimal(18,2)")]
        public decimal AgreedRate { get; set; }
        public DateTime ValidUntilUtc { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
```

#### Step A2: Register `DbSet<>` & Additive Idempotent SQL Patch
1. Add `public DbSet<SupplierContract> SupplierContracts { get; set; } = null!;` in [UnoDbContext.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Data/UnoDbContext.cs) and configure indexes/decimals in `OnModelCreating`.
2. Add an idempotent `IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'SupplierContracts') CREATE TABLE ...` patch in [Program.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Program.cs) **AND** in a new versioned SQL script under `docs/sql/`.
   > **Golden Rule:** Never use `DROP TABLE` / `DROP COLUMN`. `Program.cs` automatically escapes `{`/`}` for `ExecuteSqlRaw`, and never include `GO` inside a `Program.cs` C# patch string.

#### Step A3: Create the Controller with Injected `ICurrentUserContext`, `IFeatureFlagService` & Optional `IMediator`
```csharp
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Uno.Common.Security;
using Uno_API.Data;
using Uno_API.Models;
using Uno_API.Services;

namespace Uno_API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SupplierContractsController : ControllerBase
    {
        private readonly UnoDbContext _context;
        private readonly ICurrentUserContext _currentUser;
        private readonly IFeatureFlagService _flags;
        private readonly IMediator? _mediator; // Optional default=null keeps direct xUnit tests simple

        public SupplierContractsController(
            UnoDbContext context,
            ICurrentUserContext currentUser,
            IFeatureFlagService flags,
            IMediator? mediator = null)
        {
            _context = context;
            _currentUser = currentUser;
            _flags = flags;
            _mediator = mediator;
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<SupplierContract>>> GetAll()
        {
            if (_currentUser.IsGuide)
                return StatusCode(403, new { error = "Guides cannot access supplier contracts." });

            return Ok(await _context.SupplierContracts.AsNoTracking().OrderByDescending(x => x.Id).ToListAsync());
        }

        [HttpPost]
        public async Task<ActionResult<SupplierContract>> Create([FromBody] SupplierContract dto)
        {
            if (!_currentUser.IsAdmin && !_currentUser.IsManager)
                return StatusCode(403, new { error = "Administrator or Manager role required." });

            _context.SupplierContracts.Add(dto);
            await _context.SaveChangesAsync(); // Automatically logged to AuditLogs via UnoDbContext!
            return CreatedAtAction(nameof(GetAll), new { id = dto.Id }, dto);
        }
    }
}
```
*(Because `UnoDbContext.SaveChangesAsync` inspects `X-User-*` headers populated by `UnoApiAuthMiddleware` / `Uno.Gateway`, every mutation is automatically audited in `[AuditLogs]`!)*

#### Step A4: Publish a MediatR Event (If Financial / Tour State Changes)
If your new feature changes tour costs, revenue, or bookings, publish the matching `INotification` from [TourDomainEvents.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Services/DomainEvents/TourDomainEvents.cs):
```csharp
if (_mediator != null)
    await _mediator.Publish(new TourServiceModifiedEvent(tourId, "SupplierContractApplied", _currentUser.CorrelationId));
```
That automatically recalculates `TourFinancialLedger`, records a `DomainEventOutboxMessage`, and invalidates SQL Distributed Cache!

#### Step A5: Optional Feature Flag (Safe Rollout / Kill-Switch)
- Add the new key under **`Modernization`** (or a new non-`Release29112026` category!) in `FeatureFlagKeys` ([FeatureFlagService.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Services/FeatureFlagService.cs)) and `FEATURE_FLAGS` ([FeatureFlagsContext.tsx](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/context/FeatureFlagsContext.tsx)).
- **Important:** Do **not** alter the 12 `Release29112026` flags in default `GET /api/featureflags` `items`/`flags` so `Full tests_20261129` (`TC-API-16` & `TC-UI-32`) stays 100% green!

#### Step A6: Check YARP Gateway Routing (`Uno.Gateway/appsettings.json`)
- Standard JSON CRUD endpoints under `/api/**` are **automatically proxied** by the catch-all `/api/{**catch-all}` route (`30s` timeout, `OperationalApi` rate limiter).
- Only add a dedicated YARP route in [Uno.Gateway/appsettings.json](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno.Gateway/appsettings.json) if your endpoint needs **large file uploads (>30MB), unbuffered streaming, or >30s timeouts** (point it to cluster `uno-api-longrunning`).

#### Step A7: Add Strongly-Typed Backend xUnit Tests
Add test cases in `Uno_API/Uno_API.Tests/` testing:
- Happy-path CRUD & mathematical invariants,
- Negative RBAC (`403` for `Guide` / `TourAdmin`),
- Run `dotnet test "C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API.Tests\Uno_API.Tests.csproj" -p:BuildUnoCrmOnBuild=false`.

---

### Part B — Frontend Guide (7 Steps)

#### Step B1: Create the Modular Page (`Uno_CRM/src/app/supplier-contracts/page.tsx`)
Use **`useGenericCrud<T>`**, **`<DataTable<T>>`**, **`useIdentity()`**, **`withAuth`**, and **`sanitizeNumericInput`**:
```tsx
"use client";

import React, { useState } from 'react';
import AppLayout from '@/components/AppLayout';
import { withAuth } from '@/context/AuthContext';
import { useGenericCrud } from '@/lib/hooks/useGenericCrud';
import { useIdentity } from '@/lib/hooks/useIdentity';
import { DataTable, ColumnDef } from '@/components/common/DataTable';
import { sanitizeNumericInput, parseSafeNumber } from '@/lib/numericInput';

interface SupplierContractDto {
  id: number;
  vendorId: number;
  title: string;
  agreedRate: number;
  validUntilUtc: string;
}

function SupplierContractsPage() {
  const { isAdmin, isManager } = useIdentity();
  const { items, loading, saving, createItem, deleteItem } =
    useGenericCrud<SupplierContractDto>({ endpoint: '/suppliercontracts' });

  const [rateText, setRateText] = useState('0');

  const columns: ColumnDef<SupplierContractDto>[] = [
    { key: 'title', header: 'Contract Title', sortable: true },
    { key: 'agreedRate', header: 'Agreed Rate', format: 'currency', sortable: true, align: 'right' },
    { key: 'validUntilUtc', header: 'Valid Until', format: 'date', sortable: true },
  ];

  return (
    <AppLayout>
      <div className="p-6 space-y-4">
        <h1 className="text-xl font-bold text-slate-900 dark:text-white">Supplier Contracts</h1>
        <DataTable<SupplierContractDto>
          data={items}
          columns={columns}
          loading={loading}
          searchPlaceholder="Search contracts..."
          exportFileName="supplier_contracts"
        />
        {(isAdmin || isManager) && (
          <input
            type="text"
            inputMode="decimal"
            value={rateText}
            onChange={(e) => setRateText(sanitizeNumericInput(e.target.value, true))}
            onBlur={() => setRateText(String(parseSafeNumber(rateText, 0)))}
          />
        )}
      </div>
    </AppLayout>
  );
}

export default withAuth(SupplierContractsPage, { roles: ['Administrator', 'Manager'] });
```

#### Step B2: Register Static Export URL Rewrite Rules (MANDATORY for New Top-Level Routes!)
Because `Uno_CRM` builds as a Next.js static export (`out/*.html` → `Uno_API/Uno_API/wwwroot/`), **every new route** (e.g. `/supplier-contracts`) MUST have a rewrite rule added in **BOTH**:
1. [Uno_API/Uno_API/Program.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Program.cs#L870-L886):
   ```csharp
   .AddRewrite(@"^supplier-contracts/?$", "supplier-contracts.html", skipRemainingRules: true)
   ```
2. [Uno.Gateway/Extensions/NextJsStaticRewriteExtensions.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno.Gateway/Extensions/NextJsStaticRewriteExtensions.cs) (identical rule).
*(For dynamic routes like `/supplier-contracts/[id]`, add `generateStaticParams() { return [{ id: '1' }]; }` in `page.tsx`, split interactive logic into `page.client.tsx`, and add both `.txt` RSC and `.html` rewrite rules matching `/projects/[id]`.)*

#### Step B3: Wire Navigation & RBAC (`Uno_CRM/src/components/Sidebar.tsx`)
- Add the link conditionally using `useIdentity()` / `user.role` (e.g., strictly hiding restricted links from `Guide` / `TourAdmin`) and give it a stable `data-testid="sidebar-<feature>-link"`.

#### Step B4: Use `getAllWithHeaders()` When Reading Response Headers
For endpoints returning custom headers (like `X-Archived-*` on `/api/tours`), `useGenericCrud` automatically exposes `archivedMeta` and `headers`, or call `client.getAllWithHeaders(params)` directly.

#### Step B5: Build & Sync Static Bundle
```powershell
Set-Location "C:\Ersen\Projects_2025\Uno_ERP\Uno_CRM"
npx tsc --noEmit --ignoreDeprecations 6.0
$env:NEXT_BUILD='true'; npm run build
```
*(Automatically runs `postbuild` copying `out\*` into `Uno_API\Uno_API\wwwroot`.)*

#### Step B6: Add Playwright E2E Test Under `tests/e2e/` (Project Rule #5)
Save a strongly-typed Playwright script in `C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\test_<feature>.py` testing:
- API contract + RBAC `401`/`403` negative cases,
- Live UI render & CRUD interaction (both direct `:8001` and via YARP `:8002`),
- Clean deletion of ephemeral test data in `finally:`.

#### Step B7: Run Mandatory Zero-Regression Gate Before Closing GitHub Stories
1. Re-run `dotnet test "C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API.Tests\Uno_API.Tests.csproj" -p:BuildUnoCrmOnBuild=false`.
2. Re-run **`python "C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\Full tests_20261129\run_full_tests_20261129.py" --base-url http://localhost:8001`** → must pass **100%** with zero regressions!
3. Re-run `python "C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\test_modernization_gateway_flow.py"`.

---

## 8. Quick Index of All Existing Architecture Documents

| Document | Path | Focus |
| :--- | :--- | :--- |
| **This Guide (As-Built All-in-One)** | [MAIN_ARCHITECTURE_AND_DEVELOPER_GUIDE.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/MAIN_ARCHITECTURE_AND_DEVELOPER_GUIDE.md) | Complete implemented architecture, DI, APIs, 41 tables, FE patterns & BE/FE "How to Add New" playbook |
| **Codex Mirror (Part 5 of Series)** | [05_AS_BUILT_MAIN_ARCHITECTURE_AND_DEV_GUIDE.md](file:///C:/Ersen/Projects_2025/Codex/UNO_ERP/modernization/05_AS_BUILT_MAIN_ARCHITECTURE_AND_DEV_GUIDE.md) | Identical as-built reference stored alongside Parts `00_`–`04_` in Codex |
| **Consolidated Modernization Spec** | [00_CONSOLIDATED_MODERNIZATION_SPECIFICATION.md](file:///C:/Ersen/Projects_2025/Codex/UNO_ERP/modernization/00_CONSOLIDATED_MODERNIZATION_SPECIFICATION.md) | Original high-level modernization blueprint & 170h effort plan |
| **BA & PO 29112026 Parity Addendum** | [MODERNIZATION_PARITY_GAP_REVIEW_20261129.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/MODERNIZATION_PARITY_GAP_REVIEW_20261129.md) | All 15 Production `29112026` parity gaps (`GAP-01`–`GAP-15`) & GitHub `#102`–`#127` mapping |
| **MonsterASP Production Runbook** | [MONSTERASP_MODERNIZATION_DEPLOY_RUNBOOK.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/MONSTERASP_MODERNIZATION_DEPLOY_RUNBOOK.md) | WebDeploy profiles, additive SQL migration & instant rollback procedure |
