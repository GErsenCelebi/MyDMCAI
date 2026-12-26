# UNO ERP & CRM — Release Notes (Version 2.5 · Release `20261210`)
**Modernized YARP Architecture, Cash Flow & Treasury Suite (`R1–R8`), `@Enterprise-DAI` Cash-Flow AI Copilot, EU-Wide RateHawk Soft/Hard Booking & Full Regression Evidence**

- **Release Version:** `Uno_ERP v2.5 (20261210)` *(Supersedes `v1.4 / 20261129` & `v1.3 / 20261026`)*
- **Target Environments:** Local Development (`Uno.Gateway` `:8001` / `Uno_API` `:5193` / `Uno_CRM` `:3001`) & Production (`uno-dmc.cz` · MonsterASP Shared Windows IIS + SQL Server `db63111.databaseasp.net`)
- **Delivered By:** **`@NebukadnezzarTeam`** (`DeliveryOrchestrator`, `ProductOwner`, `BusinessAnalyst`, `TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `Test_Automation_Engineer`, `E2ETestManager`, `QAManager`), **`@Enterprise-DAI`** (`@01-AI_team`), and **`@QuantumAI`** (`AIBenchmarkingTeam`)
- **Automated Quality Gate:** **`167 / 167` (`100.0%` PASS)** across 4 verification partitions (`45` API/SecOps, `35` Playwright UI Workflows, `6` Mobile Guide Viewports, `81` Backend xUnit Tests + `@QuantumAI` `160`-Case 4-Cohort EU Route Benchmark)

---

## 1. Executive Release Summary

Release **`20261210` (`v2.5`)** transforms **UNO ERP** from a tour-level accrual profitability and operations platform into a **full-lifecycle European DMC Operational, Liquidity, Treasury & AI Decision Intelligence Platform**, while maintaining **100% additive, zero-data-loss database compatibility** and **zero coupling between Cash-Flow and Stormware POHODA**.

### Five Major Pillars Delivered in `v2.5`
1. **Cash Flow, Multi-Currency Treasury & Corporate OPEX Suite (`Sprints 09–10, 12–13` · `#134`–`#152`):**
   - Unified Counterparty AR/AP Sub-Ledgers across `Clients`, `Hotels`, `TransportCompanies`, `Vendors`, and `Guides`.
   - Automated Booking Deposit / Interim / Final Payment Plan Engine + Project-Level **Umbrella Agency Deposit Pool** drawdowns.
   - Overhauled **Tour `Finance & Invoices` Tab** (Cash Liquidity Strip, Payment Plan Generator, Supplier AP Scheduler, Cash Mini-Timeline) and **Project `Finance` 8-Card Cockpit**.
   - **Multi-Currency Bank & Physical Safe Treasury (`/finance`)** supporting `EUR`, `CZK`, `TRY`, and `USD` accounts, physical HQ safe overdraft protection, **Guide Cash-to-HQ-Safe Handover Queue** (strictly excluding non-cash POS/Agency sales, with **zero POHODA coupling**), and SHA-256 deduplicated **Czech ABO (`.gpc`) & CSV Bank Statement Import**.
   - **Corporate OPEX & Recurring Overhead Engine** with strict **5-Role Payroll Confidentiality RBAC** (`Administrator` and `Accountant` view itemized payroll; `Manager` receives a single locked aggregated monthly total; `TourAdmin` and `Guide` receive `HTTP 403`).
   - **ČNB/ECB FX Rate Snapshots**, **Interactive Liquidity Calendar (`R6`)**, **30/60/90/180/365-Day Rolling Forecast & Deficit Early-Warning Radar (`R7`)**, and **Non-Destructive What-If Scenario Simulator Studio (`R8`)**, plus ClosedXML `.xlsx` exports across all 8 financial reports (`R1`–`R8`).
2. **`@Enterprise-DAI` Cash-Flow & Treasury AI Copilot (`Sprints 12–13` · `#153`–`#157`):**
   - 4-Language (`EN / TR / CS / DE`) live SQL-grounded liquidity Q&A inside **Uno Smart Agent (`AIChatDrawer`)** with zero LLM arithmetic hallucination.
   - Instant **`R1`–`R8` Report Recommendation Cards** with pre-filtered deep-links, 1-click `.xlsx` downloads, **Proactive Screen Liquidity Digest Banners**, MonsterASP-compatible **`[dbo].[AiVectorIndex]` (`fp16` `System.Half` + `.NET 10` SIMD `TensorPrimitives.CosineSimilarity`)**, and adversarial payroll prompt-injection protection.
3. **EU-Wide AI Itinerary Soft-Booking (`DataForSEO` / `Master Data`, `Sprint 14 & 16` · `#58`–`#64, #161`–`#164`) & Safety-Locked Hard-Booking Lifecycle (`Sprint 15` · `#158, #63, #159, #160`):**
   - **Stage-1 EU-Wide AI Route Mastery & Hotel Source Toggle (`RateHawk_SoftBookingItinerary = true`):** 20 European macro-regions (`350+` pre-verified EU cities, multilingual gazetteer, `Open-Jaw ⇄ Circular Loop` topology, `Seasonality Date Anchor`, `EC 561/2006` coach driving hours compliance) + **`[✓] Use Existing Master Data Hotels Only (Metadata)`** checkbox pausing for operator confirmation before querying hotels.
   - **Stage-2 Read-Only `3 × (3★ & 4★)` Dual-Pricing Matrix (`Master Data` OR `DataForSEO` Live Google Hotels):** Uses `[dbo].[Hotels]` (`0` external calls) when checked, or **DataForSEO Live Google Hotels API** (`POST /v3/business_data/google/hotel_searches/live`, `24h` SQL cached, zero RateHawk API key dependency) when unchecked—computing statistical **`DBL / TPL / SGL` (`78% / 16% / 6%`)** splits with **`@QuantumAI`'s Elastic `1 TPL → 1 DBL + 1 SGL` fallback**, displaying both **`€/Room/Night`** and **`€/Pax/Night`**, and saving 1-click Soft-Booking Snapshots to `ProjectItineraries` with **zero financial or cancellation commitment**.
   - **Tour-Lifecycle Hard-Booking (`RateHawkLiveHardBooking = false` default Safety Lock):** 3-step transactional booking (`prebook → form → finish`), idempotent `PartnerOrderId`, 5-day free-cancellation penalty guard, voucher tracking, and automatic `HOTEL:RATEHAWK` Cash-Flow Supplier AP milestone accrual when unlocked by an Administrator.
4. **Executive Dashboard Recharts P&L Analytics, Universal Attachment Preview & UX Hardening (`#21, #22, #24, #26, #33, #43, #48, #50, #81, #82`):**
   - Interactive Recharts Tour Revenue/Cost/Profit bar & cost-split pie charts + sortable P&L drill-down table on `/dashboard`.
   - `<NumericInput />` component eliminating leading-zero keyboard input friction across 50+ numeric fields (`#82`), auto-populated Pax & Transport `dailyRate` unit defaults (`#33`), embedded in-app Excel/PDF/Image attachment preview modal, and automated CI/CD regression runner (`scripts/run_ci_pipeline.ps1`).
5. **Enterprise Modernization Core (`v1.4` → `v2.5` Foundation · `#102`–`#131`):**
   - `Uno.Gateway` YARP Reverse Proxy with HMAC-SHA256 & `X-Gateway-Key` cluster security, DDD `TourFinancialLedger` with MediatR 5-event domain bus, SQL Server Distributed Cache (`[dbo].[Uno_DistributedCache]`), 25-flag runtime `FeatureFlagService`, Tour Packs, Dynamic Excel Tagging, 30-day completed tour retention filter, and persistent per-tour Excursion Catalog selection (`#128`–`#131`).

---

## 2. Sprint-by-Sprint Changelog & Commit Traceability

| Release Epoch / Commit | Scope & Closed/Delivered Work Items | Key Architectural & Functional Additions |
| :--- | :--- | :--- |
| **`7eb5828` / `cdf1bd5`**<br>*Baseline `20261129` (`v1.4`)* | Fixes `#72`–`#80`, Tour Packs, Dynamic Excel Tagging, `515`-item AI KB sync | Canonical Category-8 Base Tour Fee sync, structured Adult/Child/Infant service pax, rooming auto-hotel disablement, `AccountingClosed` mutation guard, Tour Calendar cursor-follow popup & Export Modal, 12 `Release29112026` runtime feature flags. |
| **`45d829c` → `ffabc60`**<br>*Modernization Core* | `#102`–`#131` | `Uno.Gateway` YARP proxy, `TourFinancialLedger`, MediatR domain events, `[dbo].[Uno_DistributedCache]`, strongly-typed `<DataTable<T>>`, MonsterASP single-target SPA MSBuild deployment, per-tour Excursion Catalog selection persistence. |
| **`e6c71ea`**<br>*Sprint 09 — Cash Flow P1* | `#81, #82, #134, #138`–`#142` | First-class **`Accountant`** RBAC role; Counterparty payment terms & `UnifiedCounterpartyKey`; `PaymentPlanTemplates`, `PaymentPlanInstallmentRules` & `PaymentAllocations` (including Project Umbrella Deposit Pool); Tour `Finance & Invoices` tab overhaul; Project `Finance` 8-card cockpit; Reports **`R1` (AR Aging)**, **`R2` (AP Maturity)**, **`R3` (Cash Variance)**; `<NumericInput />` fix (`#82`). |
| **`dacba10`**<br>*Sprint 10 — Cash Flow P2 & RBAC* | `#33, #48, #50, #135, #143`–`#146` | `/finance` **Finance, Treasury & Corporate OPEX Hub**; `TreasuryAccounts`, `TreasuryTransactions`, `BankImportBatches` (CSV & Czech `.gpc`/ABO SHA-256 idempotent import, VariableSymbol auto-match); `GuideCashHandovers` (physical Cash EUR only, zero POHODA coupling); `OpexCategories`, `OpexRecurringTemplates`, `OpexExpenseItems` with `Manager` Payroll lump-sum masking; Reports **`R4`** & **`R5`**; User Management RBAC hardening (`#48, #50`); Transport `dailyRate` auto-calc (`#33`). |
| **`ca8d6c4` & `a35cf26`**<br>*Sprint 12 — Cash Flow P3 & AI BE* | `#43, #136, #147`–`#149, #154, #155` | `FxRateSnapshots` (ČNB/ECB EUR/CZK/TRY/USD); **Liquidity Calendar (`R6`)** (Daily/Weekly/Monthly + milestone reschedule); **30/60/90/180/365d Rolling Cash-Flow Forecast & Deficit Radar (`R7`)** (`50%` optional Proposal Tour weighting); `@Enterprise-DAI` `CashFlowCopilotService` (EN/TR/CS/DE SQL grounding, `R1`–`R8` Report Recommender, Proactive Digest API, additive `575+` KB expansion & `[dbo].[AiVectorIndex]` `fp16` SIMD recall); Tour lifecycle E2E (`#43`). |
| **`fcb14d1`**<br>*Sprint 13 — Cash Flow P4 & AI UI* | `#24, #137, #150`–`#153, #156, #157` | `CashFlowScenarios` & **What-If Scenario Simulator Studio (`R8`)** (non-destructive AR delay, AP deferral, FX shock, OPEX delta & Proposal conversion sliders with Baseline vs. Simulated dual curves); `AIChatDrawer` Cash-Flow Intelligence Mode & 1-click `.xlsx` downloads; 5-role adversarial Payroll prompt-injection SecOps suite (`#157`); `/api/dashboard/kpi-pnl-summary` (`#24`). |
| **`9ec04aa`**<br>*Sprint 14 — RateHawk Soft-Booking* | `#58`–`#62, #64` | Feature flag `RateHawk_SoftBookingItinerary`; 20-Region / 350-City `EuTourCorridorSolver` (`EC 561/2006`, `OPEN_JAW` vs `CIRCULAR_LOOP`, homonym `country_code` guard); Stage-1 editable confirmation card; `SemaphoreSlim(6)` RateHawk `/serp/region` gateway with `78/16/6` + **Elastic `1 TPL → 1 DBL + 1 SGL`** fallback & `3 × (3★ & 4★)` dual `€/Room/Night` + `€/Pax/Night` matrix; 1-click `ProjectItineraries` snapshot; `@QuantumAI` `160`-case 4-cohort benchmark. |
| **`007767b`**<br>*Sprint 15 — Hard-Booking, Charts & CI* | `#21, #22, #26, #63, #158`–`#160` | Safety-locked `RateHawkHardBookingController` & `RateHawkHardBookingModal` (`RateHawkLiveHardBooking = false` default, idempotent `PartnerOrderId`, 5-day free-cancellation guard, automatic `HOTEL:RATEHAWK` Cash-Flow AP accrual); `DashboardPnlAnalyticsPanel` Recharts & sortable P&L table (`#21, #22`); automated CI pipeline (`scripts/run_ci_pipeline.ps1`, `#26`). |

> [!NOTE]
> **Stormware POHODA Statutory Isolation (`Sprint 11` · `#65`–`#71`):** By explicit architectural rule, **zero** Cash-Flow, Treasury, OPEX, Forecast, or AI Copilot features depend on Stormware POHODA. POHODA statutory `Windows-1250` XML export and mServer sync are isolated behind their own dedicated `Modernization` flags (`Pohoda_StatutoryXmlExport` and `PohodaMServerDirectSync`, both default `false`).

---

## 3. Complete Runtime Feature-Flag Governance Catalog (`25` Flags)

Administrators can toggle any feature flag live at **`Settings → Feature Flags`** (`/settings`) without redeploying binaries. All 12 `Release29112026` baseline flags remain strictly preserved (`TC-UI-32` compliant), while all Modernization and Sprint 09–15 flags live under the `Modernization` category:

| Category | Feature Flag Key | Layer | Default | Operational Behavior |
| :--- | :--- | :---: | :---: | :--- |
| `Release29112026` | `Fix72_CanonicalBaseFeeSync` .. `Fix80_CalendarTimezoneAndExcursionCrud` *(9 flags)* | BE / FE | `true` | Canonical Category-8 Base Fee sync, structured Adult/Child/Infant pax, rooming auto-hotel suppression, `AccountingClosed` lock, staff stay dedup, timezone-safe calendar & excursion CRUD. |
| `Release29112026` | `TourCalendar_CursorFollowPopup`, `TourHeader_HotelCostPerPaxCard`, `TourHeader_ExcursionCostPerPaxCard` *(3 flags)* | FE | `true` | Cursor-following Tour Calendar hover card and Tour Detail header `Hotel Cost / Pax` & `Excursion Cost / Pax` KPI cards. |
| `Modernization` | `UseYarpApiGateway` | Gateway | `false` | Routes traffic via `Uno.Gateway` YARP Reverse Proxy with centralized HMAC & `X-Gateway-Key` cluster verification. |
| `Modernization` | `AiCopilotV2Engine` | BE | `true` | Sub-4-second deterministic + hybrid AI Itinerary Copilot & tool dispatcher. |
| `Modernization` | `SqlServerDistributedCache` | BE | `true` | MonsterASP SQL Server `[dbo].[Uno_DistributedCache]` with automatic in-memory fallback. |
| `Modernization` | `ModularFrontendCrud` | FE | `false` | Generic typed `<DataTable<T>>` and `useGenericCrud<T>` catalog components. |
| `Modernization` | `InvoiceTab_UniversalAttachmentPreview` | FE | `false` | Embedded in-app preview modal for `.xlsx/.xls/.csv`, PDF, Image, and Text invoice attachments. |
| `Modernization` | **`CashFlow_Phase1_ArApPlans`** | BE / FE | `true` | Counterparty AR/AP payment terms, Payment Plan templates, Umbrella Deposit Pool, Tour `Finance & Invoices` overhaul, Project 8-Card Cockpit & Reports `R1`–`R3`. |
| `Modernization` | **`CashFlow_Phase2_TreasuryOpex`** | BE / FE | `true` | `/finance` Multi-Currency Bank/Safe Treasury, Guide Cash-to-Safe Handover, Bank CSV/ABO Import, OPEX & Payroll Confidentiality RBAC & Reports `R4`–`R5`. |
| `Modernization` | **`CashFlow_Phase3_ForecastRadar`** | BE / FE | `true` | ČNB/ECB FX Snapshots, Liquidity Calendar (`R6`), 30–365d Rolling Forecast & Deficit Early-Warning Radar (`R7`). |
| `Modernization` | **`CashFlow_Phase4_ScenarioSimulator`** | BE / FE | `true` | Non-destructive What-If Cash-Flow Scenario Simulator Studio (`R8`). |
| `Modernization` | **`CashFlow_AiCopilotE2E`** | BE / FE | `true` | Multilingual (`EN/TR/CS/DE`) Cash-Flow AI Copilot, `R1`–`R8` instant report cards, 1-click `.xlsx` downloads, proactive screen digests & RBAC Payroll Sentinel. |
| `Modernization` | **`RateHawk_SoftBookingItinerary`** | BE / FE | `true` | Zero-commitment EU-Wide Stage-1 Route Confirmation (`20` regions, `EC 561/2006`) + Stage-2 RateHawk `3 × (3★ & 4★)` Dual-Pricing (`€/Room/Night` + `€/Pax/Night`) & `ProjectItineraries` snapshots. |
| `Modernization` | **`RateHawkLiveHardBooking`** | BE / FE | **`false`** | **Safety Lock ON by default:** Blocks live financial RateHawk `/commit` charges (`HTTP 403`) until explicitly enabled by an Administrator. |
| `Modernization` | **`PohodaMServerDirectSync`** *(+ `Pohoda_StatutoryXmlExport`)* | BE / FE | **`false`** | Dedicated Stormware POHODA statutory integration flags (100% decoupled from Cash-Flow). |

---

## 4. Additive Database Schema & Zero-Downtime Deployment Summary

All database migrations in [20261130_Modernization_Additive_Migration.sql](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/sql/20261130_Modernization_Additive_Migration.sql) and [20261210_Sprints_9_15_Additive_Migration.sql](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/sql/20261210_Sprints_9_15_Additive_Migration.sql) (also executed idempotently on `Uno_API` startup) use strict `IF NOT EXISTS` / `COL_LENGTH(...) IS NULL` guards with **zero `DROP` or destructive `DELETE` statements**:

- **New Tables Added:** `TourFinancialLedgers`, `Uno_DistributedCache`, `DomainOutboxMessages`, `FeatureFlags`, `PaymentPlanTemplates`, `PaymentPlanInstallmentRules`, `PaymentAllocations`, `TreasuryAccounts`, `BankImportBatches`, `TreasuryTransactions`, `GuideCashHandovers`, `OpexCategories`, `OpexRecurringTemplates`, `OpexExpenseItems`, `FxRateSnapshots`, `CashFlowScenarios`, `ConfirmedRouteTemplates`, `AiVectorIndex`.
- **Extended Existing Tables:** `Clients`, `Hotels`, `TransportCompanies`, `Vendors`, `Guides` (default currency, payment terms, deposit %, IBAN/BIC, VAT, credit limit); `Invoices` & `CashflowMilestones` (nullable `TourId`, `ProjectId`, `UnifiedCounterpartyKey`, `SettledAmount`, `MilestoneStage`, `ProbabilityWeightPct`, FX rates); `ProjectItineraries` (Soft-Booking snapshot & room-mix JSON); `TourServices` (RateHawk Hard-Booking voucher, `PartnerOrderId`, cancellation deadline & AP milestone link); `RolePermissions` (`Accountant` role seeded).
- **IIS / MonsterASP SPA Deployment Compliance:** `Uno_API.csproj` enforces `<StaticWebAssetsEnabled>false</StaticWebAssetsEnabled>` with a single-execution `BuildSpaTarget` (`BeforeBuild;ComputeFilesToPublish` + `<SpaHasBuilt>true</SpaHasBuilt>`) and `.pubxml` `<AllowUntrustedCertificate>true</AllowUntrustedCertificate>` targeting the exact IIS site root.

---

## 5. Verification & Security Sign-Off

| Verification Partition (`tests/e2e/Full tests_20261129`) | Cases | Passed | Failed | Pass Rate |
| :--- | :---: | :---: | :---: | :---: |
| **P1 — API Contract, Financial Invariants & 5-Role SecOps/RBAC Matrix** | `45` | `45` | `0` | **`100.0%`** |
| **P2 — Full UI Screens & Interactive Workflows (Playwright Chromium & Firefox)** | `35` | `35` | `0` | **`100.0%`** |
| **P3 — Mobile Guide Excursion Sales Portal & Responsive Viewports** | `6` | `6` | `0` | **`100.0%`** |
| **P4 — Backend xUnit Suite (`Uno_API.Tests` incl. Cash-Flow, RBAC & `@QuantumAI` `160`-Case EU Benchmark)** | `81` | `81` | `0` | **`100.0%`** |
| **TOTAL RELEASE VERIFICATION** | **`167`** | **`167`** | **`0`** | **`100.0%`** |

- **Companion End-User Documentation:**
  - [USER_MANUAL_V2_5_COMPLETE_GUIDE.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_V2_5_COMPLETE_GUIDE.md) — Complete Role-by-Role Operational User Manual
  - [USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md) — Unified Project Itineraries, Route-Guide Importer & AI Daily Plan Manager Manual
  - [USER_MANUAL_CASHFLOW_TREASURY_AND_AI_COPILOT.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_CASHFLOW_TREASURY_AND_AI_COPILOT.md) — Dedicated Cash Flow, Treasury, Reports `R1`–`R8` & AI Copilot Handbook
  - [USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md) — EU-Wide AI Itinerary & DataForSEO / Master-Data Soft & Hard-Booking Operator Guide
  - [PROCESS_FLOW_ITINERARY_AND_RATEHAWK_GUIDE.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/PROCESS_FLOW_ITINERARY_AND_RATEHAWK_GUIDE.md) — Visual Process Flows & Wire-Level API Payloads
