# MyDMC.ai — Master Multi-Tenant Architecture, JSON Workflow Engine, MonsterASP Deployment, Feature-Flag Matrix & 8-Sprint Development Plan

**Prepared by:** `@NebukadnezzarTeam` (Platform, ERP, UI & QA) & `@Enterprise-DAI` (`@01-AI_team` — Multi-Tenant AI, Shared Skills & Vector RAG)  
**Target Repositories & Boards:** [GErsenCelebi/MyDMCAI](https://github.com/GErsenCelebi/MyDMCAI) · [MyDMC.ai GitHub Wiki](https://github.com/GErsenCelebi/MyDMCAI/wiki) · [MyDMC.ai Project V2 Board (`#12`)](https://github.com/users/GErsenCelebi/projects/12)  
**Founding Production Baseline:** `Uno DMC Czechia` (`Tenant #001`, seamless invisible cutover on MonsterASP `site84253` / `uno-dmc.cz`)

> [!IMPORTANT]
> **Core Engineering Mandate:** `MyDMC.ai` transforms `UnoERP` into a multi-tenant DMC SaaS platform **without introducing microservices/container deployment complexity on MonsterASP**, **without breaking or altering Day-1 live operations for current UNO users**, and **without coupling tenant-specific hotfixes to platform-wide releases**.

---

## 1. Overall System Architecture: MonsterASP Single-Host Modular Monolith & 4-Ring Isolation

![MyDMC.ai MonsterASP Single-Host Modular Monolith & 4-Ring Tenant Isolation](diagrams/01_MyDMCAI_MultiTenant_Platform_Architecture.png)

### 1.1 Why a Single-Deployable Modular Monolith (Zero External YARP / Redis / Qdrant Daemons)
MonsterASP shared Windows IIS hosting provides a **single IIS site root (`site84253`), a single `w3wp.exe` `InProcess` AppPool, and a shared MSSQL database**. Requiring an external YARP proxy process, Redis container, or Qdrant vector daemon would create immediate deployment friction.

Instead, `MyDMC.ai` packages the entire platform into **one ASP.NET Core 10 Modular Monolith (`MyDmc.Host` / `Uno_API`)** serving both `/api/*` and the static-exported Next.js 16 white-label SPA (`wwwroot/*`):

1. **In-Process `TenantResolutionMiddleware` (4-Step Deterministic Chain, 10m Cache TTL):**
   - **Step 1 — Custom Domain Lookup:** Matches `HttpContext.Request.Host` against `[dbo].[Platform_TenantDomains]` (e.g., `uno-dmc.cz`, `ops.nordic-dmc.co.uk`, `erp.iberia-dmc.es`).
   - **Step 2 — Subdomain Extraction:** `{tenantSlug}.mydmc.ai` resolves the active DMC workspace (`admin.mydmc.ai` resolves the `SuperAdmin` Control Plane).
   - **Step 3 — Primary Host Fallback (`Invisible UNO Cutover`):** Direct requests to `site84253.siteasp.net` or unmapped primary UNO hostnames automatically resolve to **`Tenant #001` (`Uno DMC Czechia`, `IsPrimaryDefault = 1`)**.
   - **Step 4 — Cryptographic JWT `tid` Anti-Spoof Guard:** Authenticated requests verify `jwt.tid == resolvedTenant.TenantId` (`HTTP 403 TenantBoundaryViolation` on mismatch; `SuperAdmin` support requires an audited, time-boxed `ImpersonationSessionId`).
2. **4-Ring Shared-MSSQL Tenant Isolation (100% Portable Even Without Schema / RLS DDL Rights):**
   - **Portable Table Naming (`[dbo].[Platform_*]` & `[dbo].[Ai_*]`):** Avoids `CREATE SCHEMA` permission failures on restricted shared MSSQL logins.
   - **Ring 1 — EF Core Global Query Filters:** Every `ITenantScopedEntity` automatically enforces `e => e.TenantId == _tenantContext.TenantId`.
   - **Ring 2 — `TenantSaveChangesInterceptor` (Write Firewall):** Auto-stamps `TenantId` on `Added` rows and throws `TenantSecurityException` on any cross-tenant `Modified`/`Deleted` mutation.
   - **Ring 3 — `TenantDapperGuard` (Raw SQL Firewall):** Wraps all analytical/report queries with mandatory `@TenantId` binding, enforced in CI via `BanUnguardedExecuteSqlRawTests`.
   - **Ring 4 — Opportunistic MSSQL Row-Level Security (`CREATE SECURITY POLICY`):** Startup checks `HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'ALTER ANY SECURITY POLICY')`; when permitted, activates kernel-level `SESSION_CONTEXT(N'TenantId')` RLS automatically, and when running on restricted shared MSSQL, logs `Rings 1-3 Active` with zero migration failure.

---

## 2. Seamless "Invisible Cutover" for Current `UNO_ERP` (`Tenant #001`)

When `MyDMC.ai` deploys to MonsterASP Production, **current UNO staff continue working uninterrupted**:

| Operational Dimension | How Seamless Continuity is Guaranteed on Day 1 |
| :--- | :--- |
| **URLs & Bookmarks** | `uno-dmc.cz` and `site84253.siteasp.net` map directly to `Tenant #001` (`Slug = "uno-dmc"`). Existing user logins, bookmarks, and deep links (`/projects`, `/tours`, `/cashflow`, `/metadata`) remain identical. |
| **100% Data & ID Preservation** | `UnoTenant001CutoverSeeder` additively backfills `TenantId = 1` across all existing `Projects`, `ProjectItineraries`, `Tours`, `TourDailyPlans`, `TourServices`, `Passengers`, `Invoices`, `CashflowMilestones`, `TreasuryAccounts`, `Hotels`, `Guides`, `Vendors`, `Users`, and `AuditLogs` while preserving every primary key `Id`. |
| **Zero File Migration Downtime** | `ITenantStorageAdapter` writes new uploads to `App_Data/Tenants/uno-dmc/{Project}/{Tour}` (safe from `wwwroot` wipes) and transparently falls back to legacy `wwwroot/Storage/{Project}/{Tour}` on read so every historical PDF, voucher, and Excel manifest opens instantly. |
| **Exact UNO Workflows & UI** | `UnoClassicCompatibilityPreset.json` is pre-published as `v1` for `Tenant #001`, seeding UNO's exact slate/blue theme, 6 Tour Statuses, Project Statuses, 10 Checkpoints, 11 Service Categories, `10%` Guide Commission rule, Central/EU Corridors, Dashboard KPIs, and Stormware **POHODA XML** adapter. |

---

## 3. Anti-Coupling Dependency Architecture: Tenant Hotfixes vs. Platform Fixes

![MyDMC.ai 3-Layer Hotfix Isolation, JSON Workflows & Shared AI Skills](diagrams/03_MyDMCAI_JSON_Workflow_AntiCoupling_and_MonsterASP.png)

To ensure **fixing an urgent issue for a single DMC never destabilizes other tenants (or requires a full redeploy)** while **platform bugfixes upgrade all DMCs cleanly without merge conflicts**, `MyDMC.ai` enforces a strict **3-Layer Override & Extension Architecture**:

```mermaid
flowchart LR
    L1["Layer 1: Immutable PlatformCore\n• C# Engines & Next.js Renderers\n• Embedded *.schema.json + *.default.json\n• Platform bugfixes upgrade ALL DMCs"]
    L2["Layer 2: RFC 7396 JSON Merge Patch (~85% Fixes)\n• [dbo].[Platform_TenantConfigurations]\n• [dbo].[Ai_TenantSkillOverlays]\n• Live in <30s • 1-Click Version Rollback\n• ZERO C# Edit • ZERO MonsterASP Redeploy"]
    L3["Layer 3: Keyed-DI Strategy Plugins (~15% Fixes)\n• [dbo].[Platform_TenantStrategyBindings]\n• Isolated PohodaCz / XeroUk / DatevDe / RateHawk\n• Zero impact on sibling tenant adapters"]

    L1 -->|"Merged at runtime via\nITenantConfigurationComposer"| L2 -->|"Dispatches statutory/API hooks\nvia [FromKeyedServices]"| L3
```

> [!TIP]
> **CI Anti-Corrosion Gate (`ZeroHardcodedTenantBranchArchTests`):** Any `if (tenantSlug == "uno-dmc")` or hardcoded `TenantId == 1` branch inside `PlatformCore` controllers, services, or React components automatically fails the build. All tenant variation must flow through **Layer-2 JSON Overlays** or **Layer-3 Keyed-DI Strategies**.

---

## 4. JSON Configuration-Driven Workflows, Status State Machine, Service Maps & Dashboards

All previously hardcoded UNO workflows (`MainServicesHelper.cs`, `TourStatusCheckpointsController.cs`, and `DashboardController.cs`) become **JSON-configured per tenant** and editable in **4 No-Code Tenant Admin Studios**:

### 4.1 E2E Business Process: Project & Tour Statuses + Transition Dependencies (`/settings/workflows`)
Managed via `WorkflowStateMachineConfig` and executed by `IWorkflowStateMachineEngine`:
- **Custom Status Definitions:** Each tenant defines its own `Project` and `Tour` status nodes (`code`, localized `label`, badge `color`, `semanticStage`: `PRE_SALES | QUOTED | COMMITTED | OPERATING | CLOSED | CANCELLED`, `editable`, `locksFinancials`, `includeInArAp`, `includeInCalendar`).
- **Composable Transition Pre-Condition Guards (`preConditionGuards[]`):**
  - `REQUIRED_FIELDS` (e.g., `["ProjectId", "Destination", "ArrivalDate", "EndDate"]` — flights are optional for coach-only DMCs, mandatory for air-charter DMCs!)
  - `REQUIRED_SERVICE_TYPES` (replaces `MainServicesHelper.cs` — e.g., `["ACCOMMODATION", "COACH_TRANSPORT", "GUIDE"]`)
  - `ITINERARY_APPROVED` (requires an approved `ProjectItinerary` quote before advancing Project to `CONFIRMED`)
  - `MIN_PACKAGE_REVENUE` & `MIN_DEPOSIT_SETTLED_PCT` (checks AR `PaymentAllocations` / `CashflowMilestones` deposit threshold)
  - `ALL_SUPPLIER_COSTS_RECONCILED` & `ACCOUNTING_CLOSED` (required before moving `OPERATING ➔ COMPLETED/CLOSED`)
  - `SLA_WARNING_RULES` (configurable pre-departure / post-return warning days & `AMBER`/`ROSE` severity)
- **Atomic Post-Transition Outbox Events (`postTransitionEvents[]`):**
  - `AUTO_SPAWN_DEPARTURE_TOURS_FROM_ITINERARY`, `LOCK_BASELINE_BUDGET`, `ENSURE_AR_AP_PAYMENT_MILESTONES`, `NOTIFY_ROLES`, `WRITE_AUDIT_TRAIL`.

### 4.2 Dynamic Status-Driven Dashboards (`/settings/dashboards`)
Replaces hardcoded `TourStatusId == 1 || 2 || 6` checks in `DashboardController.cs` with `DashboardConfigJson` (`/api/dashboard/dynamic`):
- Aggregates **Tour & Project Funnels**, **Committed Revenue/Expense Rollups**, **Gantt Timelines**, **Blocked Transition Queues**, and **SLA Warning Radars** dynamically using each status's `semanticStage` (`PRE_SALES`/`QUOTED` vs. `COMMITTED`/`OPERATING`/`CLOSED`) and role-based widget layouts.

### 4.3 Configurable Itinerary, Service Maps & Dynamic Metadata (`/settings/service-maps` & `/settings/metadata`)
1. **`ItineraryWorkflowConfig`:** Tenant-defined corridors, statistical rooming splits (`DBL`/`SGL`/`TPL`), pax vehicle brackets (`Sprinter 19`, `Coach 50`, free tour-leader ratio), margin floors by star tier (`3★`/`4★`/`5★`), day-plan templates, and hotel sourcing waterfall (`MasterData ➔ DataForSEO ➔ RateHawkEtgV3`).
2. **`ServiceMapConfig`:** Tenant-defined DMC Service Categories (`ACCOMMODATION`, `COACH_TRANSPORT`, `GUIDE`, `RESTAURANT`, `ENTRANCE_TICKET`, `CRUISE_FERRY`, `FLIGHT`, `MICE_VENUE`, `CITY_TAX`, `PACKAGE_FEE`) mapped to supplier catalogs, pricing formulas (`PER_ROOM_NIGHT`, `PER_PAX`, `FLAT_GROUP`), guide/driver room rules, VAT/TOMS tax buckets, voucher templates, and GL account codes.
3. **`MetadataSchemaConfig`:** Adds `CustomFieldsJson` to core entities + `[dbo].[TenantCatalogItems]` for tenant-created lookup tables, custom validation rules, dynamic `<DataTable>` columns, and self-learning Excel import header aliases.

---

## 5. `@Enterprise-DAI`: Shared Platform AI Skills over Strictly Isolated Tenant Data

**Mandate:** *"AI capabilities must be securely split from a data point of view, while skills and capabilities remain available to every tenant."*

### 5.1 7 Stateless Shared Platform Skills (`[dbo].[Ai_PlatformSkillRegistry]`)
All AI capabilities pioneered in `UnoERP` are registered once as **stateless `IPlatformAiSkill` handlers** available to every tenant (governed by 2D Feature Flags + Token FinOps quotas):
1. **`ItineraryCopilotSkill`** — Multi-tier package costing, margin synthesis & quote persistence.
2. **`DynamicCorridorSolverSkill`** — EU/Global corridor solver + `EC 561/2006` coach driving hours validation.
3. **`SoftBookingProjectorSkill`** — Statistical `DBL/TPL/SGL` room-mix + `DataForSEO` / `RateHawk` `3★ & 4★` budget projection.
4. **`AiDailyPlanManagerSkill`** — Day-by-day sightseeing CRUD, route reordering & hotel night auto-rebalancing.
5. **`CashFlowTreasuryCopilotSkill`** — 10-domain multilingual AR/AP/Treasury/Forecast Q&A + `R1`–`R8` `.xlsx` report recommender.
6. **`RouteGuideDocExtractorSkill`** — Multimodal PDF/DOCX route-guide, voucher & Excel schema extraction.
7. **`WorkflowStatusAdvisorSkill`** — Evaluates the tenant's live **JSON Workflow State Machine** to answer *"Why can't Tour X advance to Confirmed?"* with deep links to resolve missing guards.

### 5.2 6 Strictly Split Tenant Data Planes + Schema-Aware Hydration (`TenantSchemaPromptHydrator`)
- **Zero Cross-Tenant Bleed Across 6 Planes:** (1) Operational SQL (`TenantId` filtered), (2) `VARBINARY(1536)` `fp16` Vector Index (`PlatformShared` EU Ontology `UNION` active `TenantId` private SOPs, ranked via `.NET 10` SIMD `TensorPrimitives.CosineSimilarity` in `< 8 ms`), (3) Tenant-prefixed `96 MB`-capped `IMemoryCache`, (4) Jailed `App_Data/Tenants/{Slug}/Uploads/`, (5) Chat & Excel active-learning memory, and (6) AES-256-GCM BYOK & FinOps ledger.
- **`TenantSchemaPromptHydrator`:** Compiles the active tenant's 6 JSON schemas into `TenantSemanticBindings` (for deterministic SQL tools) and a compact `< 260-token` YAML context block (for LLM prompts) — eliminating all hardcoded UNO status/category IDs.
- **Zero-Redeploy AI Hotfixes (`[dbo].[Ai_TenantSkillOverlays]`):** Per-tenant terminology, prompt guardrails, room-mix parameters, and few-shot overrides apply in `< 30 seconds` with 1-click version rollback.

---

## 6. 2D Feature-Flag & Tenant Capability Matrix

![MyDMC.ai 2D Tenant Capability & AI Matrix](diagrams/02_MyDMCAI_2D_Tenant_Capability_and_AI_Matrix.png)

### 6.1 3-Layer Deterministic Flag Evaluation Formula
Every API endpoint (`[RequiresTenantCapability("...")]`), JSON workflow hook, AI skill, and Next.js UI module evaluates:

$$\text{Effective}(T, F, R) = \text{GlobalKillSwitch}(F) \land \big(\text{TenantOverride}(T, F) \;\text{??}\; \text{PlanDefault}(\text{Tier}(T), F)\big) \land \text{TenantRoleAllowed}(T, F, R)$$

### 6.2 Reference Multi-DMC Capability Matrix (`Uno DMC` vs. New DMC Archetypes)

| Capability / Feature Flag Key | Tier Default (`Starter` / `Growth` / `Enterprise`) | Tenant `#001`: **Uno DMC Czechia** (`Enterprise`) | Tenant `#002`: **Nordic & UK DMC** (`Growth`) | Tenant `#003`: **Iberia MICE DMC** (`Enterprise`) |
| :--- | :---: | :---: | :---: | :---: |
| **`Core.JsonWorkflowStateMachine`** | ✅ / ✅ / ✅ | ✅ (`UnoClassic` 6-Status) | ✅ (4-Status Land/Air) | ✅ (7-Status MICE Approval) |
| **`Core.JsonServiceMapsAndMetadata`** | ✅ / ✅ / ✅ | ✅ (`11` UNO Categories) | ✅ (`Coach/Ferry/Hotel`) | ✅ (`Venue/AV/Catering/Hotel`) |
| **`Core.DynamicStatusDashboards`** | ✅ / ✅ / ✅ | ✅ (UNO Executive & Gantt) | ✅ (Ops Margin Funnel) | ✅ (MICE Pipeline Radar) |
| **`Sourcing.MetadataHotelsOnly`** | ✅ / ✅ / ✅ | ✅ (Toggleable per Quote) | ✅ (Toggleable per Quote) | ✅ (Toggleable per Quote) |
| **`Sourcing.DataForSeoSoftBooking`** | ❌ / ✅ / ✅ | ✅ **ON** (Primary Soft-Book) | ✅ **ON** (Primary Soft-Book) | ✅ **ON** (Fallback Soft-Book) |
| **`Sourcing.RateHawkLiveHardBooking`** | ❌ / ❌ / ✅ | ❌ **OFF** (Staged Flag) | ❌ **OFF** | ✅ **ON** (Tenant ETG Key) |
| **`Finance.CashFlowAndTreasury30_60_90`** | ❌ / ✅ / ✅ | ✅ **ON** (Zero POHODA dep.) | ✅ **ON** (`GBP`/`EUR` BoE FX) | ✅ **ON** (`EUR` ECB FX) |
| **`Finance.WhatIfScenarioSimulator`** | ❌ / ❌ / ✅ | ✅ **ON** | ❌ **OFF** (Upgrade Upsell) | ✅ **ON** |
| **`Accounting.PohodaXmlAdapter`** | ❌ / ❌ / Opt-In | ✅ **ON** (Isolated Plugin) | ❌ **OFF** (Hidden in UI) | ❌ **OFF** (Hidden in UI) |
| **`Accounting.XeroOrDatevOrCsvAdapter`** | `CSV` / `Xero` / `All` | `CSV` + `POHODA` | ✅ **`XeroUkAdapter`** | ✅ **`DatevDe` + `CSV`** |
| **`AI.SharedSkillsSuite` (`7` Skills)** | `2` / `5` / `7` Skills | ✅ **All 7 Skills ON** | ✅ **5 Skills ON** | ✅ **All 7 Skills + BYOK** |

---

## 7. MonsterASP IIS Deployment & Operations Architecture

### 7.1 Zero-Friction MonsterASP Build & WebDeploy Invariants
`MyDMC.ai` preserves and hardens the proven `MonsterASP_Modernized.pubxml` single-site deployment pipeline:
1. **`Uno_API.csproj` Single-Execution SPA Pipeline:**
   - `<StaticWebAssetsEnabled>false</StaticWebAssetsEnabled>` disables Visual Studio asset hash caching and `.NET` compression crashes.
   - Single `<Target Name="BuildUnoCrmTarget" BeforeTargets="BeforeBuild;ComputeFilesToPublish">` guarded by `'$(UnoCrmHasBuilt)' != 'true'` builds the static Next.js 16 white-label bundle once (`npm run build`), copies `out\*` and `KB\*` into `wwwroot\`, and dynamically refreshes `<Content Remove="wwwroot\**" />` + `<Content Include="wwwroot\**" CopyToPublishDirectory="PreserveNewest" />` (never using `BeforePublish`, avoiding `MSB4006`).
2. **`MonsterASP_Modernized.pubxml` WebDeploy Profile:**
   - `<AllowUntrustedCertificate>true</AllowUntrustedCertificate>` prevents silent SSL certificate rotation failures on shared IIS hosts.
   - `<DeployIisAppPath>site84253</DeployIisAppPath>` targets the **exact IIS site root** (never appending `/wwwroot`).
   - `<EnableMsDeployAppOffline>true</EnableMsDeployAppOffline>` + `<TakeAppOffline>true</TakeAppOffline>` cleanly releases `Uno_API.dll` file locks during publish.
3. **Memory, Storage & Multi-Domain Binding on MonsterASP:**
   - **AppPool RAM Guard:** Vector & config caches enforce `SizeLimit` (`<= 96 MB` RAM) backed by `[dbo].[Uno_DistributedCache]`.
   - **Safe Upload Root:** Tenant files live under `App_Data/Tenants/{TenantSlug}/` (`<ExcludeApp_Data>false</ExcludeApp_Data>` preserves existing server files while `SkipExtraFilesOnServer=true` keeps deploys fast and non-destructive).
   - **Adding a New DMC Domain:** Add the new DMC's domain/subdomain in MonsterASP's IIS Domain Alias panel and create the tenant in `/platform/tenants` (`< 60 seconds`, zero code rebuild or redeploy!).

---

## 8. Master 8-Sprint Development Plan (`Sprints M1–M8` · `49` Issues · `297 SP`)

All `49` issues (`8` Epics + `41` strictly separated `[Backend]`, `[Frontend]`, and `[QA]` stories) are published in [GErsenCelebi/MyDMCAI/issues](https://github.com/GErsenCelebi/MyDMCAI/issues) and tracked on [GitHub Project V2 Board `#12`](https://github.com/users/GErsenCelebi/projects/12) with `<= 120-minute` atomic sub-tasks:

| Sprint & Target Window | Epic & Scope Focus | Issues (`#1`–`#49`) | Story Points | Lead Teams & Agents |
| :--- | :--- | :--- | :---: | :--- |
| **Sprint M1**<br>`Jan 2027 (W1–W2)` | **MonsterASP Single-Host Core, 4-Ring Shared-MSSQL Isolation & UNO Invisible Cutover** | `#1` (Epic), `#2` (BE), `#3` (BE), `#4` (FE), `#5` (QA), `#31` (BE UNO Preset), `#32` (QA Cutover Parity) | **44 SP** | `@NebukadnezzarTeam`<br>`TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager` |
| **Sprint M2**<br>`Jan 2027 (W3–W4)` | **SuperAdmin Control Plane, `<60s` DMC Onboarding & 3-Layer Hotfix Anti-Coupling Engine** | `#6` (Epic), `#7` (BE), `#8` (FE), `#9` (FE), `#10` (QA), `#33` (BE RFC 7396 Composer), `#34` (QA Anti-Coupling) | **43 SP** | `@NebukadnezzarTeam`<br>`ProductOwner`, `TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager` |
| **Sprint M3**<br>`Feb 2027 (W1–W2)` | **2D Tenant Capability Matrix, 3-Layer Feature-Flag Hierarchy, Quotas & Per-Tenant RBAC** | `#11` (Epic), `#12` (BE), `#13` (FE), `#14` (QA) | **29 SP** | `@NebukadnezzarTeam`<br>`TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager` |
| **Sprint M4**<br>`Feb 2027 (W3–W4)` | **JSON Configuration-Driven Domain Workflows: Itinerary, Service Maps & Metadata Tables** | `#35` (Epic), `#36` (BE Itinerary/ServiceMap), `#37` (BE Metadata), `#38` (FE ServiceMap UI), `#39` (FE Metadata UI), `#40` (QA) | **33 SP** | `@NebukadnezzarTeam`<br>`BusinessAnalyst`, `TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager` |
| **Sprint M5**<br>`Mar 2027 (W1–W2)` | **JSON E2E Business Process, Project/Tour Status State Machine, Transition Guards & Dynamic Dashboards** | `#41` (Epic), `#42` (BE State Machine & Dynamic Dashboard API), `#43` (FE Workflow Studio), `#44` (FE Dashboard Composer), `#45` (QA) | **31 SP** | `@NebukadnezzarTeam`<br>`ProductOwner`, `BusinessAnalyst`, `TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager` |
| **Sprint M6**<br>`Mar 2027 (W3–W4)` | **Layer-3 Pluggable Adapters: Statutory Accounting (`POHODA`/`Xero`/`DATEV`/`CSV`), FX & Jailed Storage** | `#15` (Epic), `#16` (BE Vault/Storage), `#17` (BE Accounting/FX), `#18` (FE Marketplace), `#19` (QA) | **34 SP** | `@NebukadnezzarTeam`<br>`TechLead`, `BusinessAnalyst`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager` |
| **Sprint M7**<br>`Apr 2027 (W1–W2)` | **`@Enterprise-DAI` Shared Platform AI Skills (`7` Skills), 6-Plane Data Split, JSON Prompt Hydrator & Live Overlays** | `#20` (Epic), `#21`–`#25` (Sourcing, `fp16` RAG, FinOps, AI UI, SecOps), `#46` (BE Skill Registry & Hydrator), `#47` (BE Overlays), `#48` (FE Overlay Studio), `#49` (QA) | **57 SP** | `@Enterprise-DAI` & `@NebukadnezzarTeam`<br>`Orchestrator`, `@AIEngineer`, `RAG_Implementation_agent`, `@TokenFinOpsEconomist`, `@AIOps` |
| **Sprint M8**<br>`Apr 2027 (W3–W4)` | **SaaS Subscription Billing, GDPR `.zip` Portability, MonsterASP WebDeploy CI/CD & Multi-DMC Cutover** | `#26` (Epic), `#27` (BE Billing/GDPR), `#28` (BE MonsterASP CI/CD), `#29` (FE Billing UI), `#30` (QA 3-DMC + UNO Cutover Cert) | **26 SP** | `@NebukadnezzarTeam` & `@Enterprise-DAI`<br>`DeliveryOrchestrator`, `ScrumMaster`, `TechLead`, `QAManager`, `@AIOps` |
| **TOTAL** | **8 Sequential Sprints (`M1`–`M8`)** | **`8` Epics + `41` `[Backend]`/`[Frontend]`/`[QA]` Stories (`49` Total)** | **`297 SP`** | **100% Assigned, Sized & Estimated** |
