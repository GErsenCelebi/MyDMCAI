# MyDMC.ai — Enterprise Multi-Tenant SaaS Re-Architecture Blueprint (`UnoERP` ➔ `MyDMC.ai`)

- **Target GitHub Repository:** [GErsenCelebi/MyDMCAI](https://github.com/GErsenCelebi/MyDMCAI)
- **Target GitHub Projects Hub:** [GErsenCelebi/MyDMCAI Projects](https://github.com/GErsenCelebi/MyDMCAI/projects)
- **Target GitHub Wiki:** [GErsenCelebi/MyDMCAI Wiki](https://github.com/GErsenCelebi/MyDMCAI/wiki)
- **Co-Engineered & Assigned Federated Teams:**
  - **`@NebukadnezzarTeam`** (`DeliveryOrchestrator`, `TechLead`, `ProductOwner`, `BusinessAnalyst`, `ScrumMaster`, `FSDeveloper`, `FrontendLeadDeveloper`, `FrontendDesigner`, `QAManager`, `E2ETestManager`, `Test_Automation_Engineer`)
  - **`@Enterprise-DAI` (`@01-AI_team`)** (`Orchestrator`, `@ProductManager`, `@AIEngineer`, `@DataScientist`, `RAG_Implementation_agent`, `Vector_index_tuning_agent`, `@AIOps`, `@TokenFinOpsEconomist`, `frontend-design`, `Data_story_Telling_Agent`)

---

## 1. Strategic Vision — From Single-Company `UnoERP` to the `MyDMC.ai` Multi-Tenant Platform

**MyDMC.ai** transforms the proven `.NET 10` + Next.js 16 + YARP + SQL `fp16` Vector RAG core of `UnoERP` into an **AI-native, multi-tenant B2B Destination Management Company (DMC) SaaS Platform**.

Any new DMC company anywhere in Europe or globally (**Tenant #001 = Uno DMC Czechia**, **Tenant #002 = Iberian / Nordic DMC**, **Tenant #003 = UK / Alpine / Anatolian DMC**, etc.) can be provisioned in **under 60 seconds** on the same unified platform while operating with:
1. **100% Mathematical Data & AI Isolation** (Triple-Lock: YARP Cryptographic JWT Tenant Binding + EF Core Global Query Filters + MSSQL Row-Level Security `SESSION_CONTEXT(N'TenantId')`).
2. **Its Own 2D Capability Matrix & Feature-Flag Overrides** (independent subscription tier defaults + per-DMC feature toggles, quotas, and customizable 5-role RBAC matrix).
3. **Its Own Pluggable Domain Adapters** (independent Base Currency, Central-Bank FX feed, Statutory Accounting plugin such as `POHODA`, `Xero`, `QuickBooks`, `DATEV`, `Logo`, or `Generic CSV`, independent `MasterData / DataForSEO / SerpApi / RateHawk ETG v3` hotel credentials, and jailed cloud storage root `MyDMCAI_Storage/{TenantSlug}/`).
4. **Its Own Private AI Memory + Shared European Domain Brain** (`PlatformShared` 20-region EU Corridor Graph & `EC 561/2006` compliance + strictly isolated `TenantPrivate` hotel contracts, SOPs, and learned route templates, governed by `@TokenFinOpsEconomist` monthly token quotas and optional Enterprise BYOK).

![MyDMC.ai Multi-Tenant Platform Re-Architecture](diagrams/01_MyDMCAI_MultiTenant_Platform_Architecture.png)

---

## 2. Triple-Lock Multi-Tenant Core Architecture (`@NebukadnezzarTeam`)

### 2.1 Edge Tenant Resolution (`MyDmc.Gateway` YARP ➔ `MyDmc.Api`)
1. **Host & Custom CNAME Resolution (`[platform].[TenantDomains]`, cached 10m in `[dbo].[MyDmc_DistributedCache]`):**
   - Wildcard SaaS subdomain: `{tenantSlug}.mydmc.ai` (e.g., `uno-dmc.mydmc.ai`, `nordic-trails.mydmc.ai`).
   - White-label custom domain CNAME: `erp.partner-dmc.com` mapped to `TenantId`.
   - Platform Control Plane: `admin.mydmc.ai` (`SuperAdmin` scope only).
2. **Cryptographic JWT Anti-Spoofing Gate:**
   - Every authenticated token embeds `tid` (`Guid TenantId`), `tslug`, `p_role` (`SuperAdmin` | `None`), and `t_role` (`Administrator` | `Accountant` | `Manager` | `TourAdmin` | `Guide`).
   - Any mismatch between Host / `X-Tenant-Id` and JWT `tid` immediately terminates with **`HTTP 403 TenantBoundaryViolation`** (unless `p_role == "SuperAdmin"` carries a time-boxed, audit-logged `ImpersonationSessionId`).
3. **Single Static Next.js 16 SPA Build (IIS & Cloud Native):**
   - Preserves `<StaticWebAssetsEnabled>false</StaticWebAssetsEnabled>` and a single `BeforeBuild;ComputeFilesToPublish` MSBuild target. On load, the SPA calls `GET /api/tenant/bootstrap` to hydrate tenant logo, color palette, active feature flags, base currency, and enabled navigation modules—supporting **unlimited DMC tenants with zero per-tenant frontend builds**.

### 2.2 Application & Database Isolation (`ITenantScopedEntity` + MSSQL RLS)
- **Lock 1 — EF Core Global Query Filters & Write Interceptor:**
  - Every operational entity (`Project`, `ProjectItinerary`, `Tour`, `TourService`, `Booking`, `Passenger`, `RoutePlanTemplate`, `TourDailyPlan`, `TourFinancialLedger`, `Invoice`, `CashflowMilestone`, `PaymentAllocation`, `TreasuryAccount`, `TreasuryTransaction`, `GuideCashHandover`, `OpexExpenseItem`, `CashFlowScenario`, `Hotel`, `Guide`, `TransportCompany`, `Driver`, `Vendor`, `Excursion`, `ExcursionPackage`, `AuditLog`) implements `ITenantScopedEntity { Guid TenantId { get; set; } }`.
  - `MyDmcDbContext` applies `HasQueryFilter(e => e.TenantId == _tenantContext.TenantId)` automatically, while `TenantWriteSaveChangesInterceptor` stamps `TenantId` on `Added` rows and blocks cross-tenant mutations.
- **Lock 2 — MSSQL Row-Level Security (`CREATE SECURITY POLICY`):**
  - `TenantDbConnectionInterceptor` runs `EXEC sys.sp_set_session_context @key=N'TenantId', @value=@tid, @read_only=1;` on every opened `SqlConnection`.
  - SQL Server `FILTER PREDICATE` and `BLOCK PREDICATE` policies enforce tenant isolation at the database engine level—even across raw SQL, ClosedXML report queries, and financial aggregations.
- **Zero-Data-Loss Migration for `Uno DMC` (`Tenant #001`):**
  - Idempotent seed script creates **`Tenant #001: Uno DMC Czechia`** (`Slug = "uno-dmc"`, `BaseCurrency = "EUR"`, `AccountingAdapter = "PohodaXml"`), backfills all existing rows, and builds composite indexes `(TenantId, Id)` and `(TenantId, TourCode)`.

---

## 3. 2D Tenant Capability Matrix & 3-Level Feature-Flag Hierarchy

Every DMC company on **MyDMC.ai** operates under a deterministic **3-Level Feature & Entitlement Evaluator** (`ITenantCapabilityService`):

$$\text{EffectiveEnabled}(T, F, R) = \text{GlobalKillSwitch}(F) \land \big(\text{TenantOverride}(T, F) ?? \text{PlanDefault}(\text{Plan}(T), F)\big) \land \text{TenantRoleAllowed}(T, F, R)$$

![MyDMC.ai 2D Tenant Capability & AI Matrix](diagrams/02_MyDMCAI_2D_Tenant_Capability_and_AI_Matrix.png)

### Example Multi-DMC Configuration Matrix on the Same Platform

| Matrix Dimension | Tenant #001: **Uno DMC (Prague)** | Tenant #002: **Nordic & UK Trails DMC** | Tenant #003: **Mediterranean Boutique DMC** |
| :--- | :--- | :--- | :--- |
| **Domain & Branding** | `uno-dmc.mydmc.ai` · Uno Blue Theme | `nordic.mydmc.ai` · Fjord Teal Theme | `erp.med-dmc.es` (CNAME) · Terra Amber |
| **Plan Tier** | `Enterprise AI DMC` | `Growth DMC` | `Starter DMC` *(+ Soft-Booking Add-On)* |
| **Base Currency & FX Feed** | `EUR` + `CZK` · **ČNB + ECB** | `GBP` + `EUR` · **Bank of England + ECB** | `EUR` + `USD` · **ECB** |
| **Tax & Accounting Plugin** | **POHODA XML** (`§89 ZDPH` Czech TOMS) *(Flag-gated)* | **Xero REST API** (UK TOMS Margin Scheme) | **Generic ERP CSV / XLSX** (EU TOMS) |
| **Hotel Soft-Booking Source** | `Master Data` + **`DataForSEO`** (`24h` cache) | `Master Data` + **`DataForSEO`** (`24h` cache) | `Master Data` + **`SerpApi`** |
| **Hotel Live Hard-Booking** | **RateHawk ETG v3** *(BYO-Key, Safety Lock)* | `OFF` *(Locked)* | `OFF` *(Locked)* |
| **Cash-Flow & Treasury Flags** | Phases `1 + 2 + 3 + 4` (`R1–R8` + What-If) | Phases `1 + 2 + 3` (`R1–R7` Forecast Radar) | Phase `1` (`R1–R3` AR/AP & Umbrella Pool) |
| **AI Copilot Modules** | `Itinerary` + `Vision Daily Plans` + `CashFlow` + `Excel` | `Itinerary` + `Vision Daily Plans` + `CashFlow` | `Itinerary` (Deterministic) + `Excel Mapper` |
| **Cloud Document Vault** | `GoogleDrive` (`MyDMCAI_Storage/uno-dmc/`) | `S3 / Cloudflare R2` (`MyDMCAI_Storage/nordic/`) | `IIS Local Disk` (`MyDMCAI_Storage/med-dmc/`) |

---

## 4. Pluggable Zero-Coupling Tenant Adapter Architecture

All country- or vendor-specific integrations resolve dynamically per tenant via `ITenantAdapterFactory` using AES-256-GCM / DataProtection encrypted secrets in `[platform].[TenantIntegrationSecrets]`:
1. **`IHotelSourcingAdapter`:** `MasterDataContractAdapter` (tenant's own `[dbo].[Hotels]`), `DataForSeoHotelAdapter`, `SerpApiGoogleHotelsAdapter`, and `RateHawkEtgV3Adapter` (tenant's own B2B key pair; Soft-Booking `€0` liability vs. independent `RateHawkLiveHardBooking` safety lock).
2. **`IAccountingExportAdapter` & `ITaxSchemeCalculator`:** Core Finance & Cash-Flow **never** hardcodes POHODA. It emits a neutral `AccountingJournalBatchDto` consumed by the tenant's chosen plugin: `NoOp / GenericCsvXlsxAdapter`, `StormwarePohodaXmlAdapter` (Czechia), `XeroRestAdapter` (UK/Global), `QuickBooksOnlineAdapter`, `DatevCsvAdapter` (DACH), or `LogoTigerXmlAdapter` (Turkey).
3. **`IFxRateProviderAdapter`:** `EcbEuroFxAdapter`, `CnbCzAdapter`, `BoeUkAdapter`, `TcmbTrAdapter`.
4. **`ITenantStorageAdapter`:** Path-jailed `MyDMCAI_Storage/{TenantSlug}/{ProjectCode}/{TourCode}/{Import|Invoice}/` across `LocalDisk`, `GoogleDrive`, and `S3CompatibleBlob`.

---

## 5. `@Enterprise-DAI` Zero-Leakage Multi-Tenant AI, `fp16` Vector RAG & Token FinOps

1. **Dual-Scope `fp16` SQL Vector Index (`[ai].[AiVectorIndex]`, `VARBINARY(1536)` + `.NET 10` SIMD `TensorPrimitives`):**
   - **`VisibilityScope = 'PlatformShared'` (`TenantId IS NULL`):** Shared pan-European intelligence (`EuTourCorridorOntology.json` 22+ macro-regions / 350+ cities, `EC 561/2006` coach rest-break laws, core MyDMC.ai SOPs) cached once in RAM for all tenants.
   - **`VisibilityScope = 'TenantPrivate'` (`TenantId = @SessionTenantId`):** Strictly isolated per DMC—private hotel rates, SOP manuals, custom `ExcelFieldTags`, and learned `ConfirmedRouteTemplates` / `RoutePlanTemplates` enforced by **both** EF Core filters and MSSQL RLS (`[ai].[fn_AiTenantReadPredicate]`).
2. **`@TokenFinOpsEconomist` Usage Ledger & Zero-Downtime Tier-0 Degradation:**
   - `[ai].[TenantAiUsageLedger]` meters tokens and vision pages per `(TenantId, CapabilityKey)`.
   - At **`80%`** monthly quota: displays amber FinOps warning to `TenantAdmin`.
   - At **`100%`** monthly quota (when not on Enterprise BYOK): degrades gracefully to **Tier-0 Deterministic C# Engines** (`EuTourCorridorSolver`, `DeterministicCashFlowNarrator`, `BM25+fp16 Local RAG`)—**0 downtime and 0 `HTTP 429` disruptions to live tours**.

---

## 6. Federated Implementation Roadmap (`Sprints M1–M6` · `30` GitHub Work Items in `GErsenCelebi/MyDMCAI`)

Every Epic is decomposed strictly into **`[Backend]`**, **`[Frontend]`**, and **`[QA]`** stories with `<= 120m` sub-tasks and explicit `@NebukadnezzarTeam` & `@Enterprise-DAI` agent assignments:

| Sprint Milestone | Epic | Child Stories (`[Backend]` / `[Frontend]` / `[QA]`) | Assigned Federated Agents | SP |
| :--- | :--- | :--- | :--- | :-: |
| **M1 — Multi-Tenant Core & RLS** | **Epic `#1`:** Multi-Tenant Data Isolation, `ITenantContext`, YARP Resolver & MSSQL RLS | `#2 [Backend]` Platform Schema & YARP Tenant Resolver (`8`)<br>`#3 [Backend]` `ITenantScopedEntity`, Seed `Uno DMC` & MSSQL RLS (`13`)<br>`#4 [Frontend]` `MyDMC.ai` Shell & `/api/tenant/bootstrap` (`8`)<br>`#5 [QA]` Cross-Tenant RLS Penetration & Playwright E2E (`5`) | **Nebuchadnezzar:** `DeliveryOrchestrator`, `TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager`, `Test_Automation_Engineer` | **34** |
| **M2 — Control Plane & Onboarding** | **Epic `#6`:** SuperAdmin Control Plane, 1-Click Tenant Onboarding Saga & White-Label DMC Workspace | `#7 [Backend]` Control Plane APIs, `TenantOnboardingOrchestrator` & Impersonation (`13`)<br>`#8 [Frontend]` `SuperAdmin` Portal & Onboarding Wizard (`8`)<br>`#9 [Frontend]` `TenantAdmin` White-Label Branding & Tax Settings (`6`)<br>`#10 [QA]` 60-Second Second-DMC Onboarding E2E (`5`) | **Nebuchadnezzar:** `ProductOwner`, `BusinessAnalyst`, `FSDeveloper`, `FrontendLeadDeveloper`, `FrontendDesigner`, `E2ETestManager` | **32** |
| **M3 — 2D Capability Matrix & RBAC** | **Epic `#11`:** 2D Tenant Capability Matrix, 3-Layer Feature Flags, Quotas & Tenant RBAC | `#12 [Backend]` 3-Layer `ITenantCapabilityService`, Quotas & `TenantRolePermissions` (`13`)<br>`#13 [Frontend]` `SuperAdmin` 2D Matrix Grid & `TenantAdmin` Usage/RBAC UI (`11`)<br>`#14 [QA]` Flag Precedence, Quota Guard & Multi-Role Matrix E2E (`5`) | **Nebuchadnezzar:** `TechLead`, `ProductOwner`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager`, `Test_Automation_Engineer` | **29** |
| **M4 — Pluggable DMC Adapters** | **Epic `#15`:** Pluggable Accounting (`POHODA`/`Xero`/`CSV`), Central-Bank FX & Jailed Cloud Storage | `#16 [Backend]` AES-256 `TenantIntegrationSecrets` & Jailed `ITenantStorageAdapter` (`8`)<br>`#17 [Backend]` `IAccountingExportAdapter` (`POHODA`/`Xero`/`DATEV`/`CSV`) & `IFxRateProviderAdapter` (`13`)<br>`#18 [Frontend]` `TenantAdmin` Integrations & Connector Marketplace (`/settings/integrations`) (`8`)<br>`#19 [QA]` Path-Jail Security & Multi-Country Accounting/FX E2E (`5`) | **Nebuchadnezzar:** `TechLead`, `BusinessAnalyst`, `FSDeveloper`, `FrontendLeadDeveloper`, `Test_Automation_Engineer` | **34** |
| **M5 — Multi-Tenant AI & Sourcing** | **Epic `#20`:** `@Enterprise-DAI` Multi-Tenant `fp16` Vector RAG, Token FinOps, BYOK & Hotel Sourcing | `#21 [Backend]` Per-Tenant `IHotelSourcingAdapter` (`MasterData`/`DataForSEO`/`SerpApi`/`RateHawk`) (`8`)<br>`#22 [Backend]` Dual-Scope `fp16` `[ai].[AiVectorIndex]`, AI RLS & Two-Tier Cache (`8`)<br>`#23 [Backend]` 4-Flag Tenant AI Matrix, Token FinOps Ledger & `ITenantLlmRouter` (`8`)<br>`#24 [Frontend]` Tenant AI Control Center, BYOK Vault, FinOps Gauge & Private KB Studio (`6`)<br>`#25 [QA]` 25-Case Adversarial Cross-Tenant Prompt-Injection & Multi-Tenant AI E2E (`5`) | **`@Enterprise-DAI`:** `Orchestrator`, `@ProductManager`, `@AIEngineer`, `RAG_Implementation_agent`, `Vector_index_tuning_agent`, `@TokenFinOpsEconomist`, `@AIOps`, `frontend-design`, `Data_story_Telling_Agent`<br>**Nebuchadnezzar:** `FSDeveloper`, `Test_Automation_Engineer` | **35** |
| **M6 — Billing, Cutover & Certification** | **Epic `#26`:** SaaS Billing, GDPR Archive/Offboarding, CI/CD & Multi-DMC Production Cutover | `#27 [Backend]` Subscription Billing Webhooks, Tenant `.zip` Export & GDPR Offboarding (`8`)<br>`#28 [Backend]` Multi-Tenant GitHub Actions CI/CD & MonsterASP/Cloud Deploy Profiles (`5`)<br>`#29 [Frontend]` `TenantAdmin` Billing, Plan Upgrade & Data Portability Portal (`8`)<br>`#30 [QA]` 3-DMC Parallel Certification (`Uno DMC` + `Nordic/UK DMC` + `Iberia DMC`) (`5`) | **Nebuchadnezzar:** `DeliveryOrchestrator`, `ScrumMaster`, `TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager`, `E2ETestManager`<br>**`@Enterprise-DAI`:** `@AIOps` | **26** |
| **TOTAL PLATFORM ROADMAP** | **6 Epics + 24 Strictly Separated Stories (`30` Issues)** | **`13 [Backend]` · `5 [Frontend]` · `6 [QA]`** | **100% Assigned (`@NebukadnezzarTeam` + `@Enterprise-DAI`)** | **190 SP** |
