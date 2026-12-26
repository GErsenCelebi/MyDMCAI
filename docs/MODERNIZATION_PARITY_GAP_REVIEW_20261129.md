# 04 — BA & PO Production `29112026` Parity Gap Review & Modernization Specification Addendum

**Document Type:** Authoritative Business Analyst (BA) & Product Owner (PO) Parity Audit & Spec Addendum  
**Audited Production Baseline:** `release/prod_20261129` / `master` at commit `7eb5828fa138d5ee3c9de53fa6937bacb07a0b04`  
**Cross-Referenced Specifications:**
- `C:\Ersen\Projects_2025\Codex\UNO_ERP\modernization\00_CONSOLIDATED_MODERNIZATION_SPECIFICATION.md`
- `C:\Ersen\Projects_2025\Codex\UNO_ERP\modernization\01_Executive_Summary_and_Architecture_Blueprint.md`
- `C:\Ersen\Projects_2025\Codex\UNO_ERP\modernization\02_End_to_End_Domain_Model_and_Financial_Ledger.md`
- `C:\Ersen\Projects_2025\Codex\UNO_ERP\modernization\03_Frontend_Modular_Architecture_and_Typed_Core.md`

**Synchronized Locations:**
- Repository Spine: `C:\Ersen\Projects_2025\Uno_ERP\docs\MODERNIZATION_PARITY_GAP_REVIEW_20261129.md`
- Architecture Codex: `C:\Ersen\Projects_2025\Codex\UNO_ERP\modernization\04_BA_PO_Production_20261129_Parity_Addendum.md`

**GitHub Project #6 Backlog:** `GErsenCelebi/UNO_ERP` — Issues `#102` through `#127` (26 strictly separated work items)  
**Review Date:** November 30, 2026  
**Approval Gate Status:** **BA Definition of Ready (DoR) & PO Scope Sign-Off APPROVED — Binding Pre-Implementation Addendum**

---

## 1. Executive Verdict & Baseline Reality Check

### 1.1 Audit Verdict
Before modernization implementation begins on `feature/modernization`, the joint Business Analyst & Product Owner team conducted a complete forensic audit of the live Production `29112026` release (`commit 7eb5828`, incorporating commits `4be82fb` through `7eb5828`) across **all 37 backend controllers**, **all 36 EF Core `DbSet<>` models**, **all 20 Next.js route/client files**, **all 12 live production Feature Flags**, **Auth DI / HMAC-SHA256 middleware**, **Google Drive storage**, **AI KB (515 items)**, **open defects `#72`–`#82`**, and the **`tests_20261129` verification baseline (28/28 APIs, 29/29 UI screens)**.

**Finding:** The original Modernization Specifications (`00_`–`03_`) establish an excellent target SaaS architecture (YARP API Gateway, Modular Monolith bounded contexts, `TourFinancialLedger`, strongly-typed `InvoiceLine`, SQL Server Distributed Cache, MassTransit SQL Outbox, and typed frontend core). **However, because the original specification predates the final Production `29112026` feature wave, implementing `00_`–`03_` verbatim would cause 15 critical production parity gaps (`GAP-01` through `GAP-15`)**, including breaking live user sessions (2-part HMAC tokens), dropping `X-User-Name` in `AuditLogs`, colliding with the live 12-flag `[FeatureFlags]` table, 404ing `/reports`, `/api/activity/*`, `/api/excelmapping/*`, and Next.js 16 static deep links, stripping `X-Archived-*` retention headers, overstating POHODA PPD cash vouchers with Credit Card / Agency Office sales, destroying Guide Mobile 2D Freeze-Pane ergonomics, and regressing Boss-reported Fixes `#72`–`#82`.

This Addendum **formally amends and binds** the Modernization Specification (`00_`–`03_`) so that **100% of Production `29112026` capabilities are preserved, integrated, and gated by the full `tests_20261129` zero-regression suite**.

### 1.2 Runtime & Tech Stack Reality Correction
The original specification cited `.NET 8/9` and `Next.js 14+`. Production `7eb5828` runs on newer LTS/current toolchains that modernization MUST target directly:

| Stack Layer | Original Spec (`00_`–`03_`) | Production `7eb5828` Verified Reality | Binding Modernization Target |
|---|---|---|---|
| **Backend SDK** | `.NET 8/9` | **`.NET 10.0`** (`Uno_API.csproj`: `<TargetFramework>net10.0</TargetFramework>`) | **`.NET 10.0`** across `Uno.Gateway`, `Uno.Common.Security`, `Uno.Domain.*`, `Uno_API` |
| **ORM / Data** | EF Core MSSQL | `Microsoft.EntityFrameworkCore.SqlServer 10.0.9`, `ClosedXML 0.105.0`, `Google.Apis.Drive.v3 1.77.0.4301` | Preserve exact NuGet baseline + `.NET 10`-compatible `Yarp.ReverseProxy`, `MediatR`, `Microsoft.Extensions.Caching.SqlServer`, `Microsoft.FeatureManagement.AspNetCore` |
| **Frontend Stack** | `Next.js 14+` | **`Next.js 16.2.9`** (`output: 'export'`, `--webpack`), **`React 19.2.7`**, **`TypeScript 6.0.3`**, `Tailwind CSS 3.4.1`, `Recharts 3.8.1`, `@dnd-kit/*` | Target **Next.js 16.2.9 + React 19.2.7 + TS 6.0.3** static export (`out/` -> `wwwroot/`) |
| **Auth Token Format** | Standard 3-part JWT | **Custom 2-part HMAC-SHA256** (`payloadBase64Url.sigBase64Url`, 30-day TTL via `TokenService.cs`), accepted in `Authorization: Bearer`, `X-Auth-Token`, and `uno_token` cookie | Gateway validates **2-part HMAC-SHA256** (preserving live sessions) AND supports standard JWT seamlessly |
| **Active Backend API Surface** | "35+ flat controllers" | **37 controllers** (36 active operational + 1 legacy `WeatherForecastController`), **28 monitored Prod availability endpoints** | Explicit YARP routing for **all 36 active controllers** (including dual `/api/excursion-packages`) |
| **Active Frontend Surface** | Mentions 4 sample pages | **20 route/client files** (16 URL routes + 4 split `.client.tsx` modules), **29 verified UI workflow screenshots**, **14 IIS static rewrite rules** | Full route parity + 14 Next.js 16 RSC/HTML rewrite rules preserved in `Uno.Gateway` |

---

## 2. Complete Production `29112026` Parity Gap Matrix (`GAP-01` – `GAP-15`)

| Gap ID | Production `29112026` Capability (`commit 7eb5828`) | Original Spec (`00_`–`03_`) Coverage | Impact if Unaddressed | Binding Modernization Addendum Requirement | GitHub Project #6 Issues |
|---|---|---|---|---|---|
| **`GAP-01`** | **Runtime Feature Flags Engine** (12 live flags in `appsettings.json` & `[dbo].[FeatureFlags]`, `FeatureFlagService`, `FeatureFlagsController`, `FeatureFlagsContext`, Master Data tab, `AuditLogs`) | **CONFLICT / MISSED**: Designed an incompatible `[identity].[FeatureFlags]` (`FeatureKey`, `LastModifiedUtc`) with only 6 new flags; omitted all 12 live 29112026 flags (`Fix72`–`Fix80`, `TourCalendar_CursorFollowPopup`, `TourHeader_HotelCostPerPaxCard`, `TourHeader_ExcursionCostPerPaxCard`). | Live Production Fixes `#72`–`#80` and Tour Header/Calendar UI toggles silently break or reset to OFF; Master Data Feature Flags tab breaks. | **Unify into 18-Flag Catalog** (12 Prod 29112026 flags default `true` + 6 Modernization flags) via additive evolution of `[FeatureFlags]` (adding `AllowedRoles`, `AllowedTenants`) keeping `Key`, `DisplayName`, `IssueNumber`, `Layer`, `UpdatedBy`, `GET/PUT /api/featureflags`, Admin RBAC & `AuditLogs`. | `#102`, `#109`, `#111`, `#112` |
| **`GAP-02`** | **Custom 2-Part HMAC-SHA256 Auth Middleware, 30-Day `uno_token` Cookie & UTF-8 `X-User-Name` Header** (`TokenService.cs`, `UnoApiAuthMiddleware.cs`, `AuthContext.tsx`, `UnoDbContext.cs` L256-265) | **INCOMPATIBLE / INCOMPLETE**: Assumed standard JWT Bearer only; omitted `X-User-Name` (URI-escaped UTF-8 for `Ç/ş/ğ`), `X-Auth-Token`, `uno_token` cookie (30-day TTL), dev-only `local-session-*` guard, and `/api/debug-env` auth gate. | Active user sessions return HTTP 401; `AuditLogs`, `ActivityController`, and `FeatureFlagsController` lose Turkish UTF-8 names and fall back to hardcoded `"G. Ersen Çelebi"`; BUG-65–68 SecOps regressions. | YARP Gateway validates **2-part HMAC-SHA256** + future JWT across `Authorization: Bearer`, `X-Auth-Token`, & `uno_token` cookie; strips spoofed `X-User-*`; injects all 8 verified headers **including URI-escaped `X-User-Name`** + `X-Gateway-Key`; enforces 401 on `/api/debug-env` & Production rejection of `local-session-*`. | `#102`, `#108`, `#110`, `#112`, `#119` |
| **`GAP-03`** | **Reports & Analytics Hub (`/reports`) & Activity Telemetry Engine** (`ActivityController`, `ReportsController`, `UserActivitySessions`, `UserActivityMinuteBuckets`, `ActivityTracker.tsx`, `UserHoursReportPanel.tsx`, Prague TZ, ClosedXML `.xlsx`) | **COMPLETELY MISSED**: Zero mention in `00_`–`03_` of activity heartbeats (10m idle, 1m UTC bucket dedup, 15m session split), `/api/activity/*`, `/api/reports/*`, or `/reports` Hub. | `/reports` 404s via YARP; employee active-hours tracking stops; `GET /api/reports/user-hours` (Prod API #16) and `test_reports_user_hours.py` fail. | Route `/api/activity/**` and `/api/reports/**` through YARP (unbuffered `.xlsx` export, rate-limit exemption for 60s heartbeats); preserve `UserActivitySessions` & `UserActivityMinuteBuckets` unique index + `keepalive: true` `pagehide`/`uno-erp-logout` delivery; wire future Tour P&L & Guide Commission tabs on `/reports` to `TourFinancialLedger`. | `#102`, `#107`, `#113`, `#121`, `#122` |
| **`GAP-04`** | **Tour Packs / Excursion Bundles & 3-Way Automated Settlement Sync** (`ExcursionPackagesController` dual routes, `ExcursionPackage`, `ExcursionPackageItem`, `ExcursionSalesSyncService`, `TourExcursionSalesController`, `TourPacksPanel.tsx`) | **UNDER-SPECIFIED**: Listed only as 2 words ("Excursion Packs") in Procurement diagram. Missed dual route `api/excursion-packages`, `RevenueAllocationPercentage`, `IsCustomPrice`, `SourceType='ExcursionSalesSync'` isolation, `UPDLOCK/HOLDLOCK`, `ConfirmClearAll` wipe guard, and €0.00 3-way parity assertion. | Resetting/settling excursions wipes historical `ManualEntry` `TourServices`; child 50% / infant €0 arrival-date pricing breaks; `/api/excursion-packages` 404s. | Route BOTH `/api/excursionpackages/**` and `/api/excursion-packages/**` + `/api/tours/{tourId}/excursion-sales/**` via YARP; preserve `ExcursionSalesSyncService` 3-way horizontal=vertical=TourServices verification, `SourceType` isolation, `UPDLOCK/HOLDLOCK`, and emit `ExcursionSaleRecordedEvent` to update `TourFinancialLedger`. | `#102`, `#103`, `#107`, `#114`, `#116`, `#117` |
| **`GAP-05`** | **Excursion Sales Multi-Method Payment Modes (`All`, `Cash EUR`, `Credit Card`, `Agency Office`) & Financial Ledger / POHODA PPD Split** (`#83`–`#85`, `TourExcursionSale.PaymentMethod`, `GuideExcursionSalesPortal.tsx`) | **MISSED**: `TourFinancialLedger` only included flat `OptionalExcursionRevenue` and `GuideCommissionsPayable`, omitting payment-method separation and physical cash vs. non-cash POHODA PPD rules. | Guide physical cash handover calculation breaks; POHODA Cash Receipt Voucher (PPD) erroneously posts Credit Card POS & Agency Office pre-paid revenue into physical cash drawer! | Extend `TourFinancialLedger` with `CashExcursionRevenue`, `CreditCardExcursionRevenue`, `AgencyOfficeExcursionRevenue`, and `NetCashHandover`; restrict POHODA `CashReceiptVoucher` (PPD) strictly to `Cash EUR`; preserve `'All'` filter, method isolation, and Slim Breakdown Bar UI (`#83`–`#85`). | `#103`, `#114`, `#115`, `#116`, `#117`, `#121` |
| **`GAP-06`** | **Dynamic Multilingual Excel Schema & Value-Tagging Engine & Multi-Tour Import** (`ExcelMappingController` 10 endpoints, 4 SQL tables, `ExcelSchemaResolverService` 1,394 LOC TR/EN/DE/CZ, `TourImportController` 173KB `/dynamic-import`, `TourTemplatesController`) | **COMPLETELY MISSED**: Zero mention in `00_`–`03_` of `ExcelMappingController`, the 4 tagging SQL tables, multilingual value normalization, `TourTemplatesController`, or multi-tour dynamic import. | `GET /api/excelmapping/definitions` & `/values` (Prod APIs #17–#18) fail via YARP; Excel Import Hub & Tagging Studio fail; multi-tour Excel uploads timeout or skip `TourFinancialLedger` sync. | Route `/api/excelmapping/**`, `/api/tourimport/**`, `/api/excelimport/**`, `/api/tourtemplates/**` through YARP (50 MB body limit, 120s timeout); keep all 4 tagging tables intact; wire cache invalidation to `SqlServerDistributedCache`; emit MediatR ledger recalculation events post-import. | `#102`, `#105`, `#107`, `#113`, `#124`, `#125` |
| **`GAP-07`** | **Guide Mobile 2D Excel Freeze-Pane Matrix, 44px Touch Targets & Docked Drawer** (`#86`–`#89`, `GuideExcursionSalesPortal.tsx`, `/guide/tours/[tourId]`) | **MISSED / CONFLICT**: `03_` proposed migrating list screens to generic `<DataTable<T>>` without exempting the bespoke 2D sticky passenger-vs-excursion/pack matrix and standalone mobile Guide view. | Replacing the Guide matrix with `<DataTable<T>>` destroys mobile usability on iPhone 14 (390px) & Galaxy S24 (360px) and breaks `test_excursion_mobile_viewports.py`. | **Explicitly exempt** `GuideExcursionSalesPortal` and `/guide/tours/[tourId]` from `<DataTable<T>>` replacement; preserve 2D sticky CSS geometry (`top:0`, `left:0`, corner z-index lock), 44px touch targets, docked collapsible financial summary drawer, and mobile viewport E2E coverage. | `#104`, `#121`, `#122` |
| **`GAP-08`** | **30-Day Completed/Cancelled Tour Retention Filter & Custom Response Headers** (`#90`–`#93`, `ToursController.cs` L79-107, `Program.cs` L60, `tourRetention.ts`) | **MISSED**: YARP CORS spec omitted exposing `X-Archived-Count`, `X-Archived-Completed-Count`, `X-Archived-Cancelled-Count`, `X-Archive-Cutoff-Days`; `CrudClient<T>.getAll()` drops `Response.headers`. | Archive count badges (`Show older tours (+N archived)`) fail silently behind YARP or when migrated to `CrudClient<T>`. | Configure YARP CORS `WithExposedHeaders(...)` + response header passthrough for all 4 archive headers; extend `CrudClient<T>` with `getAllWithHeaders(): Promise<{ data: T[]; headers: Headers }>` and expose `lastHeaders` in `useGenericCrud<T>`. | `#102`, `#104`, `#110`, `#112`, `#118`, `#120`, `#122` |
| **`GAP-09`** | **Executive Cockpit Clickable Tour Links (`ProjectId`) & `TourFinancialLedger` Alignment** (`#98`–`#101`, `ExecutiveKpiDashboardDto.cs` L74, `DashboardController.cs`, `dashboard/executive/page.client.tsx`) | **PARTIAL / MISSED**: Diagnosed ad-hoc LINQ drift in `DashboardController` but missed `ExecutiveTourLeagueItemDto.ProjectId`, clickable `tour-league-link-{tourId}` / `margin-chart-tour-link-{tourId}` deep links, and synthetic €250/month-ratio fallbacks in `GetExecutiveKpis`. | Refactoring Executive KPIs could strip `ProjectId` (breaking deep links to `/projects/{projectId}/tours/{tourId}`) or diverge from Tour Detail header KPIs. | Source `DashboardController` (`analytics`, `overview`, `executive-kpis`, `executive-summary`) from `TourFinancialLedger` for zero-drift parity with Tour Detail, **strictly preserve `ProjectId`** on `ExecutiveTourLeagueItemDto`, and preserve all 3 clickable `<Link>` anchors in Executive Cockpit. | `#103`, `#104`, `#116`, `#117`, `#120`, `#122` |
| **`GAP-10`** | **Single-Tour Calendar Export Modal (`TourPlanExportModal`) & Global `/tour-calendar` Scope Boundary** (`commit 400870f`, `TourPlanExportModal.tsx`, `TourCalendarPage.tsx`, `TourCalendar_CursorFollowPopup`) | **MISSED**: Omitted `TourPlanExportModal` (Vector PDF `window.print()` + High-DPI 2x Canvas PNG + Cards/Table toggle) on single-tour `?tab=calendar`, AND omitted the stakeholder ruling prohibiting an export modal on global `/tour-calendar`. | Print CSS (`print:block`, `print:hidden`) or PNG canvas export regresses during UI refactoring; accidental export modal on `/tour-calendar` violates stakeholder scope. | Lock scope boundary: preserve `TourPlanExportModal` + `print:*` CSS strictly on `/projects/[id]/tours/[tourId]?tab=calendar`; keep global `/tour-calendar` export-free with `TourCalendar_CursorFollowPopup` and Fix `#78`/`#79`/`#80` dedup & timezone accuracy. | `#104`, `#121`, `#122` |
| **`GAP-11`** | **AI Knowledge Base 515-Item Sync, `KnowledgeBaseWatcherService`, Copilot V2 & Inquiry/Excel Ingestion (`@01-AI_team`)** (`commit 9901192`, `Program.cs` KB sync, `KnowledgeBaseWatcherService.cs`, `AiKnowledgeItemsController.cs`, `AIChatController.cs`, `ItineraryCopilot/*`) | **UNDER-SPECIFIED**: Mentioned RAG & `AiCopilotV2Engine` at high level, omitting 515-item startup sync threshold (`< 515`), `FileSystemWatcher` recursive `*.md` 2s debounce watcher, `upload-md`/`sync-repository`/`test-search`, `upload-inquiry` (`.docx/.pdf/.msg/.eml`), `inspect-excel`, `apply-variant`, `save-to-project`, and `Uno_API.csproj` KB copy targets. | Production KB drops below 515 items; SOP `.md` upload or RFP `.docx/.eml` ingestion fails; YARP timeouts cut off 3.2s+ RAG/Ollama responses. | Route `/api/ai/**` and `/api/aiknowledgeitems/**` via YARP (>= 120s timeout, 50 MB upload); preserve 515-item sync & `KnowledgeBaseWatcherService` with `SqlServerDistributedCache` invalidation; wire `AiCopilotV2Engine` & `RateHawkLiveHardBooking` flags cleanly with `@01-AI_team`. | `#102`, `#105`, `#107`, `#123`, `#125` |
| **`GAP-12`** | **Fixes `#72`–`#82` Domain & UI Invariants** (Canonical Cat-8 Base Fee `#72`/`#73`, Structured Adult/Child/Infant Pax & zero-wipe guard `#74`/`#75`, Disable Hardcoded Auto-Hotels `#76`/`#77`, `AccountingClosed` Lock + Hotel Date Sync + 409 Dedup `#78`/`#79`, DST-safe `YYYY-MM-DD` Calendar & Paired AP Delete `#80`, Leading-`'0'` Numeric Input Fix `#82`) | **COMPLETELY MISSED**: Original spec predated Fixes `#72`–`#82`; `TourFinancialLedger`, MediatR handlers, and `<DataTable>` forms did not incorporate these non-negotiable business rules. | Modernization refactor re-introduces critical P0/P1 Boss-reported financial corruption, calendar shift, placeholder hotel, and numeric input bugs. | Embed **all Fixes `#72`–`#82` invariants** directly into `TourFinancialLedger`, `TourService` commands, MediatR handlers, `TourImportController`, `TourCalendarController`, and shared frontend numeric input utilities; gate closure of `#72`–`#82` with `#81` + Modernization regression suite. | `#103`, `#104`, `#105`, `#114`, `#115`, `#116`, `#117`, `#118`, `#121`, `#122`, `#124`, `#125` |
| **`GAP-13`** | **Google Drive Bidirectional Storage, `TourAttachments`, 14 Next.js 16 IIS Static Rewrite Rules & MonsterASP MSBuild/WebDeploy Rules** (`GoogleDriveStorageService.cs`, `TourAttachmentsController.cs`, `ProjectsController.cs` storage routes, `Program.cs` L217-253, `Uno_API.csproj`) | **MISSED / DRIFT**: Cited `.NET 8/9`, omitted Google Drive folder provisioning & streaming attachment downloads, omitted all 14 Next.js 16 static export rewrite rules (`__next.*.txt`, deep-link `.html`), and omitted mandatory MSBuild `<StaticWebAssetsEnabled>false</StaticWebAssetsEnabled>` / single-build target & `<AllowUntrustedCertificate>true</AllowUntrustedCertificate>` root-path `.pubxml` rules. | Deep links (`/projects/6114/tours/5051`, `/reports`, `/guide/tours/5051`) 404 on IIS; invoice attachment downloads fail; Visual Studio/WebDeploy fails with `MSB4006`, SSL error, or nested `/wwwroot`. | Target `.NET 10.0` + `Next.js 16.2.9`; port all 14 Next.js 16 rewrite rules into `Uno.Gateway`; stream `/api/tours/{tourId}/attachments/**` & `/api/projects/storage-*` unbuffered; strictly enforce SPA MSBuild & MonsterASP `.pubxml` site-root deployment rules + additive zero-damage SQL scripts. | `#102`, `#105`, `#106`, `#107`, `#110`, `#112`, `#113`, `#124`, `#126` |
| **`GAP-14`** | **RBAC `RolePermissions` DB Matrix, Guide Isolation & `AuthProvider` Fetch DI Parity** (`RolePermissionsController.cs`, `Can.tsx`, `AuthContext.tsx`, `auth.ts`, `AppLayout.tsx`) | **PARTIAL**: `03_` `useIdentity()` hardcoded `tenantId: 'UNO-CENTRAL-01'` and only exposed `canEditProjects` and `canEditFinances`, bypassing `AuthProvider`, `RolePermissions` DB matrix (`CanView/CanEntry/CanUpdate/CanDelete`), `<Can>`, `withAuth`, `RequireAuth`, Guide tour isolation, Admin-only delete guards, and global `window.fetch` token DI. | Switching to bare `useIdentity()` breaks `/settings` Role Permissions matrix, Guide route boundaries, Admin-only delete buttons, cross-tab logout sync, and legacy fetch token injection. | Layer `useIdentity()` reactively over `AuthProvider`/`useAuth()` + `RolePermissions` cache; preserve all 4 roles (`Administrator`, `Manager`, `TourAdmin`, `Guide`), all helper flags (`canEditTours`, `canEditMasterData`, `canViewAuditLogs`, `canManageUsers`, `canDeleteProjects`, `canDeleteTours`, `canViewReports`), `<Can>`, `withAuth`, `RequireAuth`, and global fetch DI. | `#102`, `#104`, `#108`, `#119` |
| **`GAP-15`** | **Full `tests_20261129` Zero-Regression Gate** (`run_prod_test_suite.py`: 28/28 APIs + 29/29 UI Screens + 515 AI KB items, SecOps, 15+ release 29112026 delta E2E scripts, `Uno_API.Tests` xUnit suite) | **MISSED**: Milestone 4 specified only a single new smoke script (`tests/e2e/test_modernization_gateway_flow.py`), omitting the entire Production 29112026 regression suite. | Modernization passes a single gateway test while breaking live operational tabs, mobile viewports, Excel tagging, or reports. | Mandate a **Two-Tier Zero-Regression Gate** in Milestone 4: (1) New `tests/e2e/test_modernization_gateway_flow.py` + M1/M2/M3/AI suites, AND (2) **100% pass on the entire `tests_20261129` baseline** (`28/28 APIs`, `29/29 UI`, `515 KB`, SecOps, all 15 delta E2E specs, `dotnet test`) with zero test weakening (Constitution Rule #5). | `#106`, `#127` |

---

## 3. Complete 37-Controller YARP Gateway Route & Bounded Schema Matrix

Every single controller present in `C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API\Controllers\` at commit `7eb5828` is explicitly mapped below so **zero endpoints are orphaned** behind `Uno.Gateway`:

| # | Controller (`Uno_API/Controllers/`) | Production Route(s) | Bounded Context Cluster | Target Schema (Logical) | Special YARP / Parity Requirement |
|---:|---|---|---|---|---|
| 1 | `AuthController.cs` | `/api/auth/**` (`login`, `users`) | `1. Identity & Auth` | `[identity]` | `/api/auth/login` whitelisted (no token); issues 30-day 2-part HMAC-SHA256 token + `uno_token` cookie |
| 2 | `RolePermissionsController.cs` | `/api/rolepermissions/**` | `1. Identity & Auth` | `[identity]` | Screen-level `CanView/CanEntry/CanUpdate/CanDelete` matrix (`GAP-14`) |
| 3 | `AuditLogsController.cs` | `/api/auditlogs/**` | `1. Identity & Auth` | `[identity]` | Requires verified URI-escaped UTF-8 `X-User-Name`, `X-User-Email`, `X-User-Role` (`GAP-02`) |
| 4 | `FeatureFlagsController.cs` | `/api/featureflags/**` | `1. Identity & Auth` | `[identity]` | Unified 18-flag catalog; Admin-only `PUT` + `AuditLogs` + SQL cache invalidation (`GAP-01`) |
| 5 | `ActivityController.cs` | `/api/activity/**` (`heartbeat`, `end`) | `1. Identity & Auth` (Telemetry) | `[identity]` | Exempt 60s heartbeats from aggressive rate limiting; preserve `keepalive: true` (`GAP-03`) |
| 6 | `ReportsController.cs` | `/api/reports/**` (`user-hours`, `user-hours/export`) | `1. Identity & Auth` (Analytics) | `[identity]` / `[finance]` | Admin/Manager RBAC; disable proxy buffering for ClosedXML `.xlsx` export (`GAP-03`) |
| 7 | `ProjectsController.cs` | `/api/projects/**` (+ `storage-*`, `debug-env`, `diagnose-uploads`) | `2. Operations & Tours` | `[tours]` | Auth gate on `debug-env` & storage endpoints; Admin RBAC on `storage-cleanup` (`GAP-13`) |
| 8 | `ProjectStatusesController.cs` | `/api/projectstatuses/**` | `2. Operations & Tours` | `[tours]` | Master catalog CRUD |
| 9 | `ProjectItinerariesController.cs` | `/api/projectitineraries/**` (+ `duplicate`, `set-primary`) | `2. Operations & Tours` | `[tours]` | Feeds `Tours.OriginItineraryId` traceability (`02_` Section 5) |
| 10 | `ToursController.cs` | `/api/tours/**` (+ `notes`, `download-sales-template`, `accounting-closed`) | `2. Operations & Tours` | `[tours]` | **Expose 4 `X-Archived-*` headers via CORS** (`GAP-08`); Guide isolation; emits `TourAccountingClosedEvent` |
| 11 | `TourStatusesController.cs` | `/api/tourstatuses/**` | `2. Operations & Tours` | `[tours]` | Master catalog CRUD |
| 12 | `TourStatusCheckpointsController.cs` | `/api/tourstatuscheckpoints/**` (`evaluate`, `advance-status`, `warnings`) | `2. Operations & Tours` | `[tours]` | SLA transition gating |
| 13 | `TourServicesController.cs` | `/api/tourservices/**` (+ `auto-generate-hotels/{tourId}`) | `2. Operations & Tours` | `[tours]` | Enforces Fixes `#72`, `#75`, `#76`, `#78`; emits `TourServiceModifiedEvent` (`GAP-12`) |
| 14 | `TourCalendarController.cs` | `/api/tourcalendar/**` | `2. Operations & Tours` | `[tours]` | Fix `#78` hotel/guide deduplication + Guide RBAC |
| 15 | `TourExcursionSalesController.cs` | `/api/tours/{tourId}/excursion-sales/**` (`bulk-settlement`, `reset`) | `2. Operations & Tours` | `[tours]` | 3-way sync, `UPDLOCK/HOLDLOCK`, `SourceType` isolation, payment-method split -> Ledger (`GAP-04`, `GAP-05`) |
| 16 | `TourAttachmentsController.cs` | `/api/tours/{tourId}/attachments/**` (`view`, `download`, `sync-drive`) | `2. Operations & Tours` | `[tours]` | Unbuffered binary streaming + 50 MB upload + Google Drive sync (`GAP-13`) |
| 17 | `PassengersController.cs` | `/api/passengers/**` | `2. Operations & Tours` | `[tours]` | Fix `#72`/`#75` pax invariants; emits `PassengerManifestChangedEvent` |
| 18 | `BookingsController.cs` | `/api/bookings/**` (+ `sales-tracker`) | `2. Operations & Tours` | `[tours]` | Operational booking & sales tracker |
| 19 | `ClientsController.cs` | `/api/clients/**` | `2. Operations & Tours` | `[tours]` | Travel agency master catalog |
| 20 | `DashboardController.cs` | `/api/dashboard/**` (`analytics`, `overview`, `executive-kpis`, `executive-summary`) | `2. Operations & Tours` (Read Model) | `[tours]` / `[finance]` | Backed by `TourFinancialLedger`; preserve `ProjectId` on `ExecutiveTourLeagueItemDto`; Guide 403 (`GAP-09`) |
| 21 | `TourImportController.cs` | `/api/tourimport/**` (`dynamic-import`, `import`) | `2. Operations & Tours` (Ingestion) | `[tours]` | **50 MB upload, 120s timeout**; Google Drive streaming; Fix `#76` no auto-hotels; emits ledger events (`GAP-06`, `GAP-12`) |
| 22 | `ExcelImportController.cs` | `/api/excelimport/**` (`upload-tours`, `upload-passengers`) | `2. Operations & Tours` (Ingestion) | `[tours]` | 50 MB upload, 120s timeout; emits ledger events (`GAP-06`) |
| 23 | `ExcelMappingController.cs` | `/api/excelmapping/**` (10 header & value-tagging endpoints) | `2. Operations & Tours` (Ingestion) | `[tours]` | 4 SQL tagging tables (`ExcelField*`), TR/EN/DE/CZ synonyms + SQL cache invalidation (`GAP-06`) |
| 24 | `TourTemplatesController.cs` | `/api/tourtemplates/**` (`dynamic-import`, `tour-import`, `sales-import`, `generate-publish-templates`) | `2. Operations & Tours` (Ingestion) | `[tours]` | Unbuffered `.xlsx` template streaming (`GAP-06`) |
| 25 | `HotelsController.cs` | `/api/hotels/**` (+ `FixFields`) | `3. Procurement & Sourcing` | `[procurement]` | Preserves `Hotel.cs` Room vs. Pax pricing protection |
| 26 | `GuidesController.cs` | `/api/guides/**` | `3. Procurement & Sourcing` | `[procurement]` | Syncs with Guide user provisioning (`Program.cs`) |
| 27 | `DriversController.cs` | `/api/drivers/**` | `3. Procurement & Sourcing` | `[procurement]` | Master catalog CRUD |
| 28 | `TransportCompaniesController.cs` | `/api/transportcompanies/**` | `3. Procurement & Sourcing` | `[procurement]` | Master catalog CRUD |
| 29 | `VendorsController.cs` | `/api/vendors/**` | `3. Procurement & Sourcing` | `[procurement]` | Master catalog CRUD (linked by `TourServices.VendorId`) |
| 30 | `ExcursionsController.cs` | `/api/excursions/**` | `3. Procurement & Sourcing` | `[procurement]` | Master catalog CRUD |
| 31 | `ExcursionVendorsController.cs` | `/api/excursionvendors/**` | `3. Procurement & Sourcing` | `[procurement]` | Excursion-to-Vendor supplier cost mapping |
| 32 | `ExcursionPackagesController.cs` | `/api/excursionpackages/**` **AND** `/api/excursion-packages/**` | `3. Procurement & Sourcing` | `[procurement]` | **Dual route MUST both be forwarded by YARP** (`GAP-04`) |
| 33 | `ServiceCategoriesController.cs` | `/api/servicecategories/**` | `3. Procurement & Sourcing` | `[procurement]` | Category 8 = `Invoiced Fee`; Category 7 inactive |
| 34 | `InvoicesController.cs` | `/api/invoices/**` (+ new `/api/tours/{id}/financial-ledger`, `/api/tours/{id}/cashflow-milestones`) | `4. Finance & Statutory Accounting` | `[finance]` | Additive `InvoiceType`/`InvoiceLine`/`ReconciliationStatus` preserving `LinesJson` + `AccountingClosed` lock + PPD `Cash EUR`-only rule (`GAP-05`) |
| 35 | `AIChatController.cs` | `/api/ai/**` (`chat`, `upload-inquiry`, `inspect-excel`, `itinerary/apply-variant`, `itinerary/save-to-project`) | `5. AI Copilot` (`@01-AI_team`) | `[ai]` | **50 MB upload, 120s timeout**; `AiCopilotV2Engine` & `RateHawkLiveHardBooking` flags (`GAP-11`) |
| 36 | `AiKnowledgeItemsController.cs` | `/api/aiknowledgeitems/**` (`sync-repository`, `test-search`, `upload-md`) | `5. AI Copilot` (`@01-AI_team`) | `[ai]` | 515-item floor + `KnowledgeBaseWatcherService` + cache invalidation (`GAP-11`) |
| 37 | `WeatherForecastController.cs` | `/weatherforecast` | *Deprecated template* | *None* | Explicitly excluded from YARP production routes |
| *Inline* | `Program.cs` minimal endpoint | `GET /api/debug-env` | `1. Identity & Auth` | *Diagnostics* | Must remain behind Gateway auth (`401` anonymous) (`GAP-02`, `GAP-13`) |

---

## 4. Complete 20-File Next.js 16 Frontend Route & SPA Governance Matrix

All **20 App Router page/client files** (16 URL routes + 4 split `.client.tsx` files) in `Uno_CRM/src/app/` are governed by the following migration vs. preservation contract:

| # | URL Route | Source File(s) | Migration Strategy (`ModularFrontendCrud`) | Non-Negotiable Production `29112026` Preservation Rules |
|---:|---|---|---|---|
| 1 | `/` | `src/app/page.tsx` | Keep redirect shell | Respect `AuthProvider` role routing (`Guide -> /tours`, others -> `/dashboard`) |
| 2 | `/login` | `src/app/login/page.tsx` | Preserve slim viewport-fit layout | 30-day `uno_session` & `uno_token` cookies; fits laptop screen without scroll |
| 3 | `/dashboard` | `src/app/dashboard/page.tsx` | Consume ledger-backed overview API via `useIdentity()` | Preserve `DashboardClient`, `KPICards`, `ProjectGanttChart`, Guide 403 block |
| 4 | `/dashboard/executive` | `dashboard/executive/page.tsx` + `page.client.tsx` | Consume ledger-backed Executive KPIs | **Preserve all 3 clickable links** (`tour-league-link-{tourId}`, `margin-chart-tour-link-{tourId}`) using `ProjectId` (`GAP-09`) |
| 5 | `/projects` | `src/app/projects/page.tsx` | Adopt `CrudClient<Project>` behind flag; keep Kanban board | Keep `@dnd-kit` Kanban + prominent `ProjectCode` card title + Admin-only delete (`GAP-14`) |
| 6 | `/projects/[id]` | `projects/[id]/page.tsx` + `page.client.tsx` | Adopt `CrudClient.getAllWithHeaders()` for Tours tab | Preserve **30-day retention archive toggle** (`tourRetention.ts`), Project Dashboard, Finance, and `ProjectItinerariesTab` (`GAP-08`) |
| 7 | `/projects/[id]/tours/[tourId]` | `projects/[id]/tours/[tourId]/page.tsx` + `page.client.tsx` + `TourPlanExportModal.tsx` | Sync Header KPIs with `TourFinancialLedger` | Preserve **Single-Tour `TourPlanExportModal`** (PDF + 2x Canvas PNG on `?tab=calendar`), Header `Hotel Cost / Pax` & `Excursion Cost / Pax` cards, `AccountingClosed` switch, Fixes `#73`/`#74`/`#77`/`#79`/`#80`/`#82` (`GAP-10`, `GAP-12`) |
| 8 | `/tours` | `src/app/tours/page.tsx` | Adopt `CrudClient.getAllWithHeaders()` | Preserve Multi-Lane Kanban + **30-day Completed/Cancelled Retention Filter** (`Show older tours (+N archived)`) + global search over archived tours (`GAP-08`) |
| 9 | `/tour-calendar` | `src/app/tour-calendar/page.tsx` (`features/tourCalendar/TourCalendarPage.tsx`) | Preserve specialized calendar | **NO Export Modal on global `/tour-calendar`** (stakeholder scope boundary); preserve `TourCalendar_CursorFollowPopup` & Fix `#78`/`#79`/`#80` dedup/DST accuracy (`GAP-10`) |
| 10 | `/guide/tours/[tourId]` | `guide/tours/[tourId]/page.tsx` + `page.client.tsx` | **EXEMPT from `<DataTable<T>>`** | Preserve standalone mobile header + `GuideExcursionSalesPortal` **2D Excel Freeze-Pane Matrix**, 44px touch targets, docked mobile summary drawer, `'All'`/Payment Modes + Tour Packs (`GAP-05`, `GAP-07`) |
| 11 | `/master-data` | `src/app/master-data/page.tsx` + `TourPacksPanel.tsx` | Migrate standard catalog tabs to `<DataTable<T>>` behind `ModularFrontendCrud` | Preserve bespoke panels: **Feature Flags Admin Panel** (expanded to 18 flags), **`TourPacksPanel`**, **Excel Import Hub** (4 dropzones + Dynamic Value Tagging), **AI Knowledge Base** (`GAP-01`, `GAP-04`, `GAP-06`) |
| 12 | `/reports` | `src/app/reports/page.tsx` + `UserHoursReportPanel.tsx` | Preserve modular Reports Hub; wire `useIdentity()` | Admin & Manager `withAuth` gate; expandable daily/module/route/session SUMs; Prague TZ; `.xlsx` export; reserved Tour P&L & Guide Commissions slots (`GAP-03`) |
| 13 | `/finance` | `src/app/finance/page.tsx` | Adopt `<DataTable<T>>` + Ledger/Cashflow views behind flag | Preserve AR/AP/Cashflow views & `AccountingClosed` awareness |
| 14 | `/bookings` | `src/app/bookings/page.tsx` | Adopt `<DataTable<T>>` behind `ModularFrontendCrud` | Preserve room types summary & passenger manifest linkages |
| 15 | `/audit-logs` | `src/app/audit-logs/page.tsx` | Adopt `<DataTable<T>>` behind `ModularFrontendCrud` | Admin/Manager RBAC; UTF-8 Turkish actor names; Old/New JSON diff viewer |
| 16 | `/settings` | `src/app/settings/page.tsx` | Adopt `CrudClient<User>` for Users; preserve RolePermissions matrix | Preserve `RolePermissions` bulk-update matrix (`CanView/CanEntry/CanUpdate/CanDelete`) (`GAP-14`) |

### 4.1 Mandatory Preservation of Next.js 16 Static IIS Rewrite Rules (`Program.cs` L217–253)
When `Uno.Gateway` serves the exported SPA (`out/` -> `wwwroot/`) on MonsterASP IIS, it **MUST carry over all 14 `RewriteOptions` rules** for Next.js 16 App Router RSC segment `.txt` payloads (`__next.guide/tours/$d$tourId/__PAGE__.txt`, `__next.projects/$d$id/tours/$d$tourId/__PAGE__.txt`, etc.), legacy `_next/data/*`, and deep-link `.html` routes (`/login`, `/dashboard`, `/dashboard/executive`, `/guide/tours/{id}`, `/projects/{id}/tours/{tourId}`, `/projects/{id}`, `/master-data`, `/tour-calendar`, `/tours`, `/projects`, `/finance`, `/bookings`, `/settings`, `/reports`, `/audit-logs`).

---

## 5. Unified 18-Flag SQL Feature Flag Architecture (`GAP-01` Addendum)

Instead of creating a conflicting `[identity].[FeatureFlags]` table that breaks Production `29112026`, modernization **additively evolves** the live `[FeatureFlags]` table (`Id`, `Key`, `DisplayName`, `Description`, `IssueNumber`, `Layer`, `IsEnabled`, `UpdatedAt`, `UpdatedBy`) by adding two nullable governance columns:

```sql
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[FeatureFlags]') AND name = 'AllowedRoles')
    ALTER TABLE [FeatureFlags] ADD [AllowedRoles] NVARCHAR(255) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[FeatureFlags]') AND name = 'AllowedTenants')
    ALTER TABLE [FeatureFlags] ADD [AllowedTenants] NVARCHAR(MAX) NULL;
```

### Complete Unified 18-Flag Catalog

| # | Feature Key | Category | Layer | Issue # | Default (`7eb5828`+) | Purpose & Safety Gate |
|---:|---|---|---|---|:---:|---|
| 1 | `Fix72_CanonicalBaseFeeSync` | Prod 29112026 | Backend | `#72` | `true` | Canonical Cat-8 Base Tour Fee sync; blocks City Tax overwrite & Copilot fee inversion |
| 2 | `Fix73_BaseFeeCardReconciliation` | Prod 29112026 | Frontend | `#73` | `true` | Tour header Base Fee KPI card reconciliation + drift tooltip |
| 3 | `Fix74_InvoicedFeeModalPaxFix` | Prod 29112026 | Frontend | `#74` | `true` | Structured Adult/Child/Infant inputs in Invoiced Fee modal; zero-wipe guard |
| 4 | `Fix75_StructuredServicePaxAndGuards` | Prod 29112026 | Backend | `#75` | `true` | `AdultCount/ChildCount/InfantCount` weighted calc, `<= 0` rejection, `SourceType` preservation |
| 5 | `Fix76_DisableRoomingAutoHotels` | Prod 29112026 | Backend | `#76` | `true` | Disables hardcoded Hotel Canada/Allegro/Olympik auto-generation on rooming-only uploads |
| 6 | `Fix77_RoomingUploadAndHotelUiGuards` | Prod 29112026 | Frontend | `#77` | `true` | Sends `autoGenerateHotels=false` on rooming upload; guards legacy auto-hotel UI |
| 7 | `Fix78_HotelStaffDatesAndCalendarDedup` | Prod 29112026 | Backend | `#78` | `true` | `AccountingClosed` lock, hotel date/nights sync, HTTP 409 duplicate guard, calendar dedup |
| 8 | `Fix79_StaffStayModalAndHotelPillsDedup` | Prod 29112026 | Frontend | `#79` | `true` | Staff stay modal isolation, submit lock, 409 handling, deduplicated hotel pills |
| 9 | `Fix80_CalendarTimezoneAndExcursionCrud` | Prod 29112026 | Frontend | `#80` | `true` | DST-safe local `YYYY-MM-DD` calendar math, Flight/Excursion filter, paired AP delete |
| 10 | `TourCalendar_CursorFollowPopup` | Prod 29112026 | Frontend | `UI` | `true` | Cursor-following hover popup with viewport edge clamping on `/tour-calendar` |
| 11 | `TourHeader_HotelCostPerPaxCard` | Prod 29112026 | Frontend | `UI` | `true` | Hotel Cost / Pax KPI card in Tour Detail header |
| 12 | `TourHeader_ExcursionCostPerPaxCard` | Prod 29112026 | Frontend | `UI` | `true` | Excursion Cost / Pax KPI card in Tour Detail header |
| 13 | `UseYarpApiGateway` | Modernization | Gateway | `#102` | `false` | Routes traffic through `Uno.Gateway` & enforces downstream `X-Gateway-Key` |
| 14 | `RateHawkLiveHardBooking` | Modernization | Backend/AI | `#105` | `false` | Gates live DMC credit debits on RateHawk; staging tokens when `false` |
| 15 | `PohodaMServerDirectSync` | Modernization | Backend | `#65/#103` | `false` | Gates direct HTTP POHODA mServer sync (port 3880); Win-1250 XML fallback when `false` |
| 16 | `AiCopilotV2Engine` | Modernization | Backend/AI | `#105` | `true` | Toggles sub-4s `DeterministicPackageBuilder` vs. raw LLM ideation |
| 17 | `SqlServerDistributedCache` | Modernization | Backend | `#103` | `true` | Activates `[dbo].[Uno_DistributedCache]` (`IDistributedCache`) vs. in-memory fallback |
| 18 | `ModularFrontendCrud` | Modernization | Frontend | `#104` | `false` | Incrementally activates generic `<DataTable<T>>` / `useGenericCrud<T>` on CRM catalog pages |

---

## 6. Edge Auth, Downstream Header Injection & RBAC Parity Addendum (`GAP-02`, `GAP-14`)

### 6.1 Amended Downstream Header Contract (`Uno.Gateway` -> Microservices)
`00_` Section 3.2 is amended to **mandate `X-User-Name` (URI-escaped UTF-8)** and support all 3 Production token transports:
- **Accepted Client Token Transports:** `Authorization: Bearer <token>` | `X-Auth-Token: <token>` | `Cookie: uno_token=<token>` (30-day TTL).
- **Accepted Token Formats:** Production 2-part HMAC-SHA256 (`ITokenService` using `CryptographicOperations.FixedTimeEquals`) + Standard JWT Bearer. (`local-session-*` strictly prohibited when `ASPNETCORE_ENVIRONMENT=Production`.)
- **Stripped & Re-Injected Verified Downstream Headers (8 total):**
  1. `X-User-Id` (int)
  2. `X-Tenant-Id` (string, default `"UNO-CENTRAL-01"`)
  3. `X-User-Role` (`Administrator` | `Manager` | `TourAdmin` | `Guide`)
  4. `X-User-Email` (lowercased verified email)
  5. **`X-User-Name`** (**URI-escaped UTF-8**, e.g. `G.%20Ersen%20%C3%87elebi`, decoded via `Uri.UnescapeDataString` in `UnoDbContext.SaveChangesAsync`, `FeatureFlagsController`, `ActivityController`, `TourExcursionSalesController`)
  6. `X-User-Guide-Id` (int when `GuideId.HasValue`, else explicitly removed)
  7. `X-Correlation-Id` (UUID, also echoed to client response)
  8. `X-Gateway-Key` (shared cluster secret preventing direct downstream bypass when `UseYarpApiGateway=true`)

### 6.2 `ICurrentUserContext` & Frontend `useIdentity()` Parity
- `ICurrentUserContext` adds `string UserName { get; }` alongside `UserId`, `TenantId`, `UserRole`, `Email`, `GuideId`, `CorrelationId`.
- Frontend `useIdentity()` MUST wrap `useAuth()` (from `AuthContext.tsx`, retaining global `window.fetch` DI, `withAuth`, `RequireAuth`, cross-tab `storage` logout sync, and `uno-erp-logout` event for `ActivityTracker`) AND hydrate screen permissions from `GET /api/rolepermissions` so `<Can>` and `/settings` remain 100% authoritative.

---

## 7. Financial Ledger, Payment Modes & Fixes `#72`–`#82` Domain Invariants Addendum (`GAP-04`, `GAP-05`, `GAP-09`, `GAP-12`)

### 7.1 Extended `TourFinancialLedger` Contract (Payment-Mode & Tour-Pack Aware)
`02_` Section 3.1 `TourFinancialLedger` is amended with explicit payment-method revenue segregation so Guide physical cash handover and POHODA PPD vouchers reconcile to `€0.00`:

```csharp
// Added to Uno.Domain.Finance.TourFinancialLedger (100% additive):
public decimal CashExcursionRevenue { get; set; }          // TourExcursionSales where PaymentMethod == "Cash EUR"
public decimal CreditCardExcursionRevenue { get; set; }    // PaymentMethod == "Credit Card" (POS — non-cash)
public decimal AgencyOfficeExcursionRevenue { get; set; }  // PaymentMethod == "Agency Office" (Pre-paid — non-cash)
// Invariant: OptionalExcursionRevenue == CashExcursionRevenue + CreditCardExcursionRevenue + AgencyOfficeExcursionRevenue
public decimal NetCashHandover { get; set; }               // Physical cash envelope handover after guide commission
```

- **POHODA PPD Rule:** `InvoiceType.CashReceiptVoucher` (PPD) drafts generated from `ExcursionSaleRecordedEvent` MUST strictly sum `CashExcursionRevenue` (physical cash), NEVER inflating the cash register with `CreditCardExcursionRevenue` or `AgencyOfficeExcursionRevenue`.
- **Tour Packs 3-Way Sync Rule:** `TourExcursionSalesController.BulkSettlement` retains `UPDLOCK, HOLDLOCK` row locking, horizontal == vertical == derived `TourServices` AR revenue `€0.00` assertion, `ConfirmClearAll` empty-matrix wipe guard, `ExcursionPackageId` + `VendorId` linkage, Arrival-Date passenger age classification (`Infant = €0`, `Children = 50%`, `IsCustomPrice` override), and `DELETE /reset` strictly scoped to `SourceType == "ExcursionSalesSync"` (preserving `ManualEntry`).

### 7.2 Mandatory Fixes `#72`–`#82` Invariants Matrix
All open defect streams `#72`–`#82` (implemented behind the 12 Production 29112026 flags and pending master QA closure `#81`) are **binding non-negotiable invariants** in the modernized codebase:

| Issue # | Layer | Binding Invariant Preserved Across Modernization |
|:---:|:---:|---|
| **`#72` / `#73`** | BE + FE | `TourBaseFeeSyncHelper` identifies canonical primary Category-8 Base Tour Fee rows; secondary City Tax / Cat-1012 rows NEVER overwrite `Tour.BaseFee` / `Tour.TotalFee` / `TourFinancialLedger.ContractedPackageRevenue`; Tour Header Base Fee KPI reconciles canonically. |
| **`#74` / `#75`** | FE + BE | `TourService` persists structured `AdultCount`, `ChildCount`, `InfantCount`; server computes `Quantity = AdultCount + 0.5m * ChildCount`; rejects `Quantity <= 0` on Cat-8 Invoiced Fee (HTTP 400); preserves `SourceType` on `PUT`; modal never wipes pax to `0`. |
| **`#76` / `#77`** | BE + FE | Rooming-only Excel uploads (`autoGenerateHotels=false`) NEVER fabricate placeholder `Hotel Canada`, `Hotel Allegro`, or `Hotel Olympik`; destination inferred from tour code prefix (`PRG`/`PVB`/`BVP`). |
| **`#78` / `#79`** | BE + FE | `Tour.AccountingClosed == true` strictly blocks all `TourService`, `TourExcursionSale`, and `Invoice` mutations (HTTP 400/409); hotel `StartDate`/`ServiceDate` & `EndDate`/`ServiceEndDate` & `TotalNights` stay synced; duplicate hotel room rows return HTTP `409 Conflict`; staff stays never shadow guest hotel pills or duplicate calendar stays. |
| **`#80`** | FE | All calendar date math uses DST-safe local `YYYY-MM-DD` (never `.toISOString()` midnight UTC shifts); Category-2 Flights never classified as Excursions; deleting an Excursion removes paired AP Expense rows; Tour Packs deduplicated per day. |
| **`#82`** | FE | Shared numeric form inputs across `Uno_CRM` (including any `<DataTable>` inline/modal editors) strip leading `'0'` cleanly during keyboard editing (typing `33` after clearing `40` yields `33`, never `033`). |

---

## 8. Operational Telemetry, Ingestion, AI Copilot & MonsterASP Packaging Addendum (`GAP-03`, `GAP-06`, `GAP-08`, `GAP-10`, `GAP-11`, `GAP-13`)

1. **Reports & Activity Telemetry (`GAP-03`):**
   - `ActivityController` (`POST /api/activity/heartbeat`, `POST /api/activity/end`) preserves 1-minute UTC bucket deduplication (`IX_UserActivityMinuteBuckets_Email_Minute`), 15-minute idle session split, 60-second active increment cap, and `Europe/Prague` date normalization.
   - `ActivityTracker.tsx` preserves 10-minute idle threshold, 60s heartbeat, `visibilitychange`, `pagehide`, and `uno-erp-logout` beacons.
   - `ReportsController` preserves Admin/Manager RBAC (`403` for `TourAdmin`/`Guide`) and ClosedXML `.xlsx` export unbuffered through YARP.
2. **Dynamic Multilingual Excel Tagging (`GAP-06`):**
   - All 4 tables (`ExcelFieldDefinitions`, `ExcelFieldTags`, `ExcelFieldAllowedValues`, `ExcelFieldValueTags`) and all 10 `ExcelMappingController` endpoints stay intact with `EnsureTaxonomySeededAsync()`, `LastName` exclusion-token guard, and TR/EN/DE/CZ normalization.
   - `TourImportController` (`/dynamic-import`, `/import`) publishes MediatR `PassengerManifestChangedEvent` / `TourServiceModifiedEvent` on commit so imported tours immediately materialize accurate `TourFinancialLedger` rows.
3. **30-Day Retention Headers (`GAP-08`):**
   - `Uno.Gateway` CORS policy explicitly sets `.WithExposedHeaders("X-Archived-Count", "X-Archived-Completed-Count", "X-Archived-Cancelled-Count", "X-Archive-Cutoff-Days", "X-Correlation-Id", "Content-Disposition")`.
   - `CrudClient<T>` adds `getAllWithHeaders()` so `/tours` and `/projects/[id]` preserve exact archived lane counts.
4. **AI Copilot & 515-Item Knowledge Base (`GAP-11` — `@01-AI_team`):**
   - `Program.cs` startup sync preserves the `currentKbCount < 515` baseline synchronization from `wwwroot/KB/ai_knowledge_local_sync_495.json` (515 items).
   - `KnowledgeBaseWatcherService` continues recursive `*.md` monitoring with 2s debounce and invalidates both local and `SqlServerDistributedCache` retrieval entries.
   - `DeterministicPackageBuilder` (<4s SLA) and `RateHawkHotelService` (staging tokens when `RateHawkLiveHardBooking=false`) are coordinated with `@01-AI_team` (Project Rule #6).
5. **MonsterASP SPA MSBuild & WebDeploy Compliance (`GAP-13`):**
   - Host `.csproj` MUST retain `<StaticWebAssetsEnabled>false</StaticWebAssetsEnabled>`, a single `BeforeTargets="BeforeBuild;ComputeFilesToPublish"` SPA build target (never `BeforePublish`), `<UnoCrmHasBuilt>true</UnoCrmHasBuilt>` double-build guard, dynamic `Content Remove/Include wwwroot\**` with `CopyToPublishDirectory="PreserveNewest"`, and `wwwroot\KB\*` copy rules.
   - MonsterASP `.pubxml` MUST include `<AllowUntrustedCertificate>true</AllowUntrustedCertificate>` and site-root `<DeployIisAppPath>` (e.g., `site84253`, NEVER appending `/wwwroot`).
   - All SQL migrations MUST be 100% additive & idempotent (`IF NOT EXISTS`, zero `DROP TABLE` / `DROP COLUMN` / data-loss statements).

---

## 9. Mandatory Full `tests_20261129` Zero-Regression Release Gate (`GAP-15`)

No Modernization Milestone or Release PR may advance to HITL Merge/Deploy unless **BOTH** tiers pass at **100%** with zero test weakening (Constitution Rule #5) and archived visual evidence under `C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\test_runs\` (Project Rule #5):

### Tier 1 — New Modernization Verification Suites
1. `tests/e2e/test_modernization_m1_gateway.py` (37-controller YARP routing, HMAC anti-spoofing, 18 unified flags, 14 static deep-link rewrites, 4 `X-Archived-*` CORS headers).
2. `Uno_API/Uno_API.Tests/TourFinancialLedgerTests.cs` & `InvoiceReconciliationTests.cs` (Ledger parity to `€0.00`, payment-mode PPD isolation, 1% variance grace, 5 MediatR events, Fixes `#72/#75/#76/#78`).
3. `tests/e2e/test_modernization_m3_frontend_parity.py` (`ModularFrontendCrud` toggle, `<DataTable<T>>`, `CrudClient.getAllWithHeaders()`, `useIdentity()` 4-role RBAC, Fix `#82` numeric inputs).
4. `tests/e2e/test_modernization_ai_and_excel_parity.py` (515 KB floor, sub-4s Copilot V2, `RateHawkLiveHardBooking=false` safety, TR/EN/DE/CZ value tagging, post-import Ledger sync).
5. `tests/e2e/test_modernization_gateway_flow.py` (full cross-tier end-to-end journey specified in `00_` Section 10).

### Tier 2 — Mandatory Production `Full tests_20261129` Baseline (Zero Regression)
1. **Authoritative 4-Partition Full Baseline Suite (`tests/e2e/Full tests_20261129/run_full_tests_20261129.py` — 130/130 Mandatory 100% PASS):**
   - **Partition `P1` (`test_01_api_and_security_matrix.py` — 45/45 PASS):** All core & 29112026 API contracts (incl. 30-day retention `X-Archived-*`, dual `/excursionpackages` & `/excursion-packages`, 12/12 Prod flags enabled by default, ExcelMapping definitions/values, Executive KPIs `projectId`, AI KB `>= 495`/515+, Activity 1-min multi-tab dedup, Reports User Hours SUM invariants & 3-sheet `.xlsx` export) + 11 SecOps/RBAC tests (`TC-SEC-01`–`TC-SEC-11`, incl. `TourAdmin` 403 on `/api/reports/user-hours*` & `/api/projects/storage-audit`, `Guide` 403 on `/api/projects`, `/api/dashboard/*`, `/api/reports/*`, zero residual `qa.%` DB rows).
   - **Partition `P2` (`test_02_ui_full_screens_and_workflows.py` — 35/35 PASS):** All desktop screens, Executive Cockpit deep links, 30-day retention expand/collapse, Single-Tour Export Modal, Global `/tour-calendar`, `/reports` Hub, all Master Data tabs + Tour Packs + Feature Flags Admin + Audit Logs + Settings + Dark Theme.
   - **Partition `P3` (`test_03_mobile_guide_and_responsive.py` — 6/6 PASS):** iPhone 14 (`390x844`) & iPad Mini (`768x1024`) Guide Portal 2D Freeze-Pane scroll lock, 44px touch targets & expandable financial drawer.
   - **Partition `P4` (`test_04_backend_xunit_suite.py` — 44/44 PASS):** Full `dotnet test Uno_API/Uno_API.Tests` xUnit suite.
   - **Evidence Integrity:** `43` unique SHA-256 PNG screenshots + 4 non-empty partition JSON files + `FULL_TESTS_20261129_REPORT.md`.
2. **Master Prod Suite (`tests/e2e/run_prod_test_suite.py`):**
   - **Fold 1:** `28/28` Backend API Availability endpoints (`test_prod_api_availability.py`).
   - **Fold 2:** `29/29` UI Workflow Screens (`test_prod_app_ui.py`) with 29 captured PNGs and `RUN_REPORT.md`.
3. **Standalone SecOps & Release `29112026` Delta E2E Suites:**
   - `test_secops_unauthenticated_access.py`, `test_reports_user_hours.py`, `test_excursion_payment_modes.py`, `test_excursion_mobile_viewports.py`, `test_completed_tours_retention_filter.py`, `test_executive_tour_league_links.py`, `test_excel_value_tagging_engine.py`, `test_excel_tagging_engine.py`, `test_dynamic_multi_tour_import.py`, `test_excursion_pack_settlement_flow.py`, `test_single_tour_calendar_export.py`, `test_base_fee_card_reconciliation.py`, `test_invoiced_fee_modal.py`, `test_rooming_only_upload_no_auto_hotels.py`, `test_calendar_days_and_hotel_stays_integrity.py`, `test_calendar_cursor_popup_and_hotel_cost_card.py`, `test_kb_watcher_auto_sync.py`, `test_itinerary_copilot_e2e.py`.

---

## 10. GitHub Project #6 Modernization Backlog Traceability Matrix

All **26 work items** (`5 [FEATURE]`, `11 [BE-STORY]`, `5 [FE-STORY]`, `5 [QA-STORY]`) are logged in **GitHub Project #6 (`GErsenCelebi/UNO_ERP`)**, strictly separated by layer (Project Rule #3), equipped with machine-verifiable `[AC-01]`–`[AC-04]` Given/When/Then criteria (Constitution Rule #6), and atomically sized `<= 120 minutes` per story (Constitution Rule #8):

| Issue # | Type | Layer | Milestone | Project #6 Status | Parity Gaps Covered | Title |
|:---:|:---:|:---:|:---:|:---:|:---:|---|
| **`#102`** | `[FEATURE]` | Cross-Cutting | Milestone 1 | `Ready` | `GAP-01, 02, 08, 13, 14` | Modernization M1: YARP API Gateway, HMAC/Identity Injection, Unified 18-Flag Engine & Full 37-Controller 29112026 Route Parity |
| `#107` | `[BE-STORY]` | Backend | Milestone 1 | `Ready` | `GAP-03, 04, 06, 11, 13` | YARP API Gateway (`Uno.Gateway`) Scaffold, All 37-Controller Routes, Upload Timeouts & 14 Next.js 16 Static Rewrite Rules |
| `#108` | `[BE-STORY]` | Backend | Milestone 1 | `Ready` | `GAP-02, 14` | Centralized Gateway Auth Middleware (HMAC-SHA256 + 30-Day Cookie), `ICurrentUserContext` & Anti-Spoof UTF-8 Header Injection |
| `#109` | `[BE-STORY]` | Backend | Milestone 1 | `Ready` | `GAP-01` | Unified SQL Feature Flags Engine (12 Prod 29112026 Flags + 6 Modernization Flags, Role/Tenant Scoping & AuditLogs) |
| `#110` | `[BE-STORY]` | Backend | Milestone 1 | `Ready` | `GAP-08, 13` | YARP CORS & Header Passthrough for 30-Day Retention (`X-Archived-*`), `TourAttachments` Streaming & `/api/debug-env` Auth Gate |
| `#111` | `[FE-STORY]` | Frontend | Milestone 1 | `Ready` | `GAP-01, 02` | Gateway Base-URL Toggle, `FeatureFlagsContext` 18-Flag Catalog Upgrade & Master Data Feature Flags Control Panel |
| `#112` | `[QA-STORY]` | QA | Milestone 1 | `Ready` | `GAP-01, 02, 08, 13` | Automated API, SecOps & Playwright Verification for YARP Gateway, 37-Controller Routing, HMAC Anti-Spoof, 18 Flags & Retention Headers |
| **`#103`** | `[FEATURE]` | Backend | Milestone 2 | `Ready` | `GAP-03, 04, 05, 09, 12` | Modernization M2: DDD Financial Ledger Aggregate, Strongly-Typed AR/AP Invoices, MediatR Events, SQL Cache/Outbox & 29112026 Domain Invariants |
| `#113` | `[BE-STORY]` | Backend | Milestone 2 | `Backlog` | `GAP-03, 06, 13` | Bounded Context Module Scaffold, SQL Server Distributed Cache & MassTransit SQL Transactional Outbox on MonsterASP |
| `#114` | `[BE-STORY]` | Backend | Milestone 2 | `Backlog` | `GAP-04, 05, 12` | `TourFinancialLedger` Aggregate Root, Payment-Mode Excursion Breakdown, Tour Packs 3-Way Sync & Fixes 72/75/78 Invariants |
| `#115` | `[BE-STORY]` | Backend | Milestone 2 | `Backlog` | `GAP-05, 12` | Strongly-Typed `Invoice`/`InvoiceLine` (AR/AP/PPD/VPD), 1% Variance Reconciliation, `CashflowMilestones` & Legacy `LinesJson` Backfill |
| `#116` | `[BE-STORY]` | Backend | Milestone 2 | `Backlog` | `GAP-04, 05, 09, 12` | Reactive MediatR Domain Events (5-Event Catalog) & Executive Cockpit `TourFinancialLedger` + `ProjectId` Alignment |
| `#117` | `[QA-STORY]` | QA | Milestone 2 | `Backlog` | `GAP-04, 05, 09, 12` | xUnit & API Integration Test Suite for `TourFinancialLedger` Parity, AR/AP Reconciliation, Payment-Mode PPD Split & Fixes 72/75/76/78 Guards |
| **`#104`** | `[FEATURE]` | Frontend | Milestone 3 | `Ready` | `GAP-03, 05, 07, 08, 09, 10, 12, 14` | Modernization M3: Strongly-Typed Frontend Core (`CrudClient`, `useGenericCrud`, `DataTable`, `useIdentity`) with 100% 29112026 UX & Mobile Parity |
| `#118` | `[FE-STORY]` | Frontend | Milestone 3 | `Backlog` | `GAP-08, 12` | Strongly-Typed Core Library (`CrudClient` with Header Passthrough, `useGenericCrud`, `DataTable` & Fix 82 Numeric Input Helper) |
| `#119` | `[FE-STORY]` | Frontend | Milestone 3 | `Backlog` | `GAP-02, 14` | `useIdentity()` Hook Built on `AuthProvider` DI, `RolePermissions` DB Matrix & Full 4-Role RBAC Parity |
| `#120` | `[FE-STORY]` | Frontend | Milestone 3 | `Backlog` | `GAP-08, 09` | Flag-Gated `DataTable`/`CrudClient` Adoption for Master Data, 30-Day Retention Tours & Executive Cockpit Clickable Links |
| `#121` | `[FE-STORY]` | Frontend | Milestone 3 | `Backlog` | `GAP-03, 05, 07, 10, 12` | Preserve & Integrate Guide Mobile 2D Freeze-Pane, Single-Tour Export Modal, `/tour-calendar` Popup, `/reports` Hub & Fixes 73-82 UX |
| `#122` | `[QA-STORY]` | QA | Milestone 3 | `Backlog` | `GAP-03, 07, 08, 09, 10, 12` | Playwright Frontend Parity Suite for `ModularFrontendCrud`, Mobile 2D Freeze-Pane, Export Modal, Reports Hub, Executive Links & Fix 82 |
| **`#105`** | `[FEATURE]` | AI/Backend | Milestone 2–3 | `Ready` | `GAP-06, 11, 12, 13` | Modernization AI & Ingestion Parity: AI Copilot V2 Engine, 515-Item KB Auto-Sync Watcher & Dynamic Multilingual Excel Tagging through YARP (`@01-AI_team`) |
| `#123` | `[BE-STORY]` | Backend/AI | Milestone 2–3 | `Backlog` | `GAP-11` | AI Copilot Bounded Context (`@01-AI_team`): 515-Item KB Sync, Watcher, Inquiry Ingestion & `AiCopilotV2Engine` / RateHawk Flag Gates |
| `#124` | `[BE-STORY]` | Backend | Milestone 2–3 | `Backlog` | `GAP-06, 12, 13` | Dynamic Multilingual Excel Value-Tagging (10 Endpoints, 4 Tables), Multi-Tour Import Ledger Hook & Google Drive Streaming |
| `#125` | `[QA-STORY]` | QA | Milestone 2–3 | `Backlog` | `GAP-06, 11, 12` | Automated Verification of AI Copilot V2 SLA, 515-Item KB Watcher, Multilingual Excel Tagging & Fix 76 Rooming Guard |
| **`#106`** | `[FEATURE]` | DevOps/QA | Milestone 4 | `Ready` | `GAP-13, 15` | Modernization M4: MonsterASP IIS WebDeploy Packaging & Mandatory Full `tests_20261129` Zero-Regression Gate |
| `#126` | `[BE-STORY]` | DevOps/Backend | Milestone 4 | `Backlog` | `GAP-13` | MonsterASP IIS WebDeploy Packaging (SPA MSBuild Compliance, Root `.pubxml`) & Additive Zero-Damage Modernization SQL Migration |
| `#127` | `[QA-STORY]` | QA | Milestone 4 | `Backlog` | `GAP-15` | Modernization E2E Suite (`test_modernization_gateway_flow.py`) & Mandatory Full `tests_20261129` Zero-Regression Gate (28 APIs, 29 UI, 515 KB, Delta E2E & xUnit) |

### Sign-Off
- **Business Analyst:** All 15 parity gaps documented with exact code references and machine-verifiable `[AC-01]`–`[AC-04]` Given/When/Then criteria across all 21 executable child stories. **Definition of Ready (DoR): PASSED.**
- **Product Owner:** Scope boundaries locked (including global `/tour-calendar` export-free ruling, Guide Mobile 2D Freeze-Pane exemption from `<DataTable>`, Unified 18-Flag SQL catalog, and Full `tests_20261129` zero-regression release gate). **Sprint 1 (Milestone 1 — `#102`, `#107`–`#112`) APPROVED for immediate execution.**
