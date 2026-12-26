# UNO ERP & CRM — End-to-End Comprehensive User Manual (`Version 2.5`)

- **Platform:** UNO ERP — Travel Operations, Multi-Currency Treasury & AI Decision Intelligence Platform
- **Document Version:** `2.5 (Release 20261210)`
- **Audience:** `Administrator`, `Accountant`, `Manager`, `TourAdmin`, and `Guide`
- **Companion Specialized Manuals:**
  - [RELEASE_NOTES_20261210_V2_5.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/RELEASE_NOTES_20261210_V2_5.md)
  - [USER_MANUAL_CASHFLOW_TREASURY_AND_AI_COPILOT.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_CASHFLOW_TREASURY_AND_AI_COPILOT.md)
  - [USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md)

---

## Table of Contents
1. [Roles, Permissions & Navigation Overview](#1-roles-permissions--navigation-overview)
2. [Dashboards & Executive P&L Analytics (`/dashboard` & `/dashboard/executive`)](#2-dashboards--executive-pl-analytics-dashboard--dashboardexecutive)
3. [Master Data, Payment Terms & Dynamic Excel Import (`/master-data`)](#3-master-data-payment-terms--dynamic-excel-import-master-data)
4. [Projects Lifecycle, Itineraries & 8-Card Finance Cockpit (`/projects` & `/projects/[id]`)](#4-projects-lifecycle-itineraries--8-card-finance-cockpit-projects--projectsid)
5. [6-Tab Tour Operations Workspace (`/projects/[id]/tours/[tourId]`)](#5-6-tab-tour-operations-workspace-projectsidtourstourid)
6. [Global Tour Calendar & Tour Plan Exports (`/tour-calendar`)](#6-global-tour-calendar--tour-plan-exports-tour-calendar)
7. [Guide Portal & Mobile Excursion Sales (`/guide/tours/[tourId]`)](#7-guide-portal--mobile-excursion-sales-guidetourstourid)
8. [Finance, Multi-Currency Treasury & OPEX Hub (`/finance`)](#8-finance-multi-currency-treasury--opex-hub-finance)
9. [Reports & Analytics Hub (`User Hours` + Reports `R1`–`R8` at `/reports`)](#9-reports--analytics-hub-user-hours--reports-r1r8-at-reports)
10. [Uno Smart Agent (AI Copilot: Operations, Cash-Flow & EU RateHawk Itineraries)](#10-uno-smart-agent-ai-copilot-operations-cash-flow--eu-ratehawk-itineraries)
11. [System Administration, Feature Flags & Audit Logs (`/settings` & `/audit-logs`)](#11-system-administration-feature-flags--audit-logs-settings--audit-logs)

---

## 1. Roles, Permissions & Navigation Overview

UNO ERP enforces **5-Role Zero-Trust Role-Based Access Control (RBAC)** across both the React UI (`Uno_CRM`) and backend JWT/HMAC middleware (`Uno_API`):

| Role | Primary Operational Scope | Finance, Treasury & Payroll Visibility |
| :--- | :--- | :--- |
| **`Administrator`** | Full platform governance, User Accounts, Role Permissions, Feature Flags, Audit Logs, and Admin-only Project/Tour deletion. | Full access to AR/AP, Bank/Safe Treasury, itemized Payroll & OPEX, Forecast, What-If Simulator, Reports `R1`–`R8`, and RateHawk Hard-Booking toggle. |
| **`Accountant`** | Financial operations, AR/AP payment plans, invoice reconciliation, bank CSV/ABO statement import, Guide cash-to-safe verification, and OPEX management. | Full access to AR/AP, Bank/Safe Treasury, **itemized Payroll & OPEX**, Forecast, What-If Simulator, and Reports `R1`–`R8` (no destructive project/tour deletion). |
| **`Manager`** | Portfolio oversight, Executive KPI Cockpit, Project/Tour operations, Supplier planning, Liquidity Forecast, and What-If simulations. | Full AR/AP, Bank/Safe balances, Forecast & What-If; **Payroll in OPEX (`R5`) is masked into a single locked `"Aggregated Monthly Payroll"` summary total**. |
| **`TourAdmin`** | Day-to-day Tour & Project execution, Rooming imports, Services, Calendars, Itineraries, and RateHawk Soft-Booking quotes. | Tour/Project service budgeting & assigned operational milestones only; **blocked (`403`) from corporate `/finance` Treasury, Bank balances, and OPEX/Payroll**. |
| **`Guide`** | On-tour Passenger Manifests, Mobile Excursion Sales (`Cash EUR`, `Credit Card`, `Agency Office`), and own Commission/Cash Custody summary. | Scoped strictly to assigned Tours (`/guide/tours/[tourId]`); **blocked (`403`) from corporate dashboards, `/finance`, `/reports`, and `/settings`**. |

### Relational Hierarchy
```text
1. CLIENT (B2B Partner Agency — Default Currency, Credit Limit, Payment Terms)
   └── 2. PROJECT (Seasonal / Series Contract, e.g. PRJ-BVP2 — Umbrella Deposit Pool & Soft-Booking Itineraries)
        └── 3. TOUR (Individual Departure, e.g. PVB05072026 — Status Checkpoints & Accounting Seal)
             ├── 4. BOOKINGS & PASSENGERS (Adults / Children <12y `(CHD)` / Infants & SGL/DBL/TPL Rooming)
             └── 5. SERVICES, EXCURSION SALES, INVOICES & CASH-FLOW MILESTONES
```

---

## 2. Dashboards & Executive P&L Analytics (`/dashboard` & `/dashboard/executive`)

1. **Operational Overview & Tour P&L Analytics (`/dashboard`):**
   - **KPI Summary Cards:** Active Projects, Active Tours, En-Route Passengers, Upcoming Departures, and SLA/Missing-Service alerts.
   - **Tour P&L Analytics Panel (`DashboardPnlAnalyticsPanel`):**
     - **Recharts Bar Chart:** Compares `Revenue (€)`, `Direct Cost (€)`, and `Gross Profit (€)` across top tours.
     - **Cost vs. Profit Pie Chart:** Displays portfolio margin composition.
     - **Sortable P&L Detail Table:** Filter by Tour Status or search by `TourCode` / `ProjectCode` / `Destination`, sort by `Revenue`, `Cost`, `Profit`, `Margin %`, or `Pax`, and click any row to open that Tour's workspace.
   - **Project Gantt & Flexible Calendar:** Visualizes overlapping departures and today's active city stays.
2. **Executive KPI Cockpit (`/dashboard/executive`):**
   - Period-filterable strategic scorecard including Gross Margin %, Pax Throughput, On-Tour Excursion Yield, and **Live KPI #8 (Cash Collection Velocity)** backed directly by settled AR allocations.

---

## 3. Master Data, Payment Terms & Dynamic Excel Import (`/master-data`)

Navigate to **`Master Data`** (`/master-data`) to manage all foundational catalogs and batch Excel imports:

### 3.1 Catalog Tabs & Counterparty Financial Terms
- **Operational Catalogs:** `Clients`, `Hotels`, `Guides`, `Transport Companies`, `Drivers`, `Vendors`, `Excursions`, `Tour Packs` (bundled excursion packages with discount rules), `Project Statuses`, `Tour Statuses`, and `Service Categories`.
- **Counterparty Payment Terms (`Clients`, `Hotels`, `Transports`, `Vendors`, `Guides`):**
  - Configure `DefaultCurrency` (`EUR`/`CZK`/`TRY`/`USD`), `PaymentTermsDays` (e.g., `14`), `DepositPct` (e.g., `30%`), `DepositDueDaysBeforeArrival` (e.g., `45d` for Hotels, `30d` for Clients), `BalanceDueDaysBeforeArrival`, `BankAccountIban`, `BankSwiftBic`, `VatNumber`, and `CreditLimitEur` (Clients).
  - These defaults automatically drive one-click AR & AP installment schedules on Tours and Projects.
- **Numeric Editing (`<NumericInput />`):** Every rate, price, percentage, and quantity input supports natural keyboard clearing and typing without prepending leading zeros.

### 3.2 Resilient Batch & Dynamic Excel Import Hub
1. **Master Data Batch Upload:** Drop `MasterData_Import_Template.xlsx` to seed or update all 7 master catalogs in one transaction.
2. **Dynamic Multi-Project & Tour Tagging Import:** Upload partner operator workbooks (`UNO_Dynamic_Import_Template.xlsx`, rooming lists, or multi-tour sheets). The `ExcelSchemaResolverService` maps Turkish/English column variants (`Yolcu Soyadı`, `Oda Tipi`, `Doğum Tarihi`), ignores temporary `~$` Excel lock files, flags passengers `< 12` years old on arrival as **`(CHD)`**, and **never** injects hardcoded fallback hotels on rooming-only uploads.
3. **Completed Guide Excursion & Base Services Sales Import:** Re-upload `{ProjectCode}_{TourCode}_importSales.xlsx` to reconcile checked (`☑`) passenger excursions and base fees automatically.
4. **Card 5 — Project Itineraries & Route-Guide Import (`ImportProjectItineraryModal`):** Drag and drop multi-sheet route workbooks (`TourRoutes_2027.xlsx`, `UNO_Erasmus_Prag_Daily_Plan.xlsx`), `.csv`, `.pdf`, `.docx`, or seasonal route posters (`.jpeg` / `.png` parsed offline via Ollama Vision `qwen2.5vl:7b`) to preview recommended Project routes and import structured `ProjectItineraries` with `-V2` versioning (see [USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md)).

---

## 4. Projects Lifecycle, Itineraries & 8-Card Finance Cockpit (`/projects` & `/projects/[id]`)

Open **`Projects`** (`/projects`) to manage contracts across Kanban/Table views (**30-Day Completed Retention Filter** hides older completed items by default with a 1-click *"Show All Historical"* toggle). Inside a Project (`/projects/[id]`):

1. **Overview & Tours Tabs:** Edit contract dates/budget, inspect linked Tours, or create a new Tour (which automatically provisions `UNOERP_Storage/[Project]/[Tour]/Import` & `Invoice` folders on Google Drive).
2. **Itineraries Tab (`ProjectItinerariesTab`):**
   - **`🏨 EU Soft-Booking (DataForSEO / Master Data)`:** Design multi-city European itineraries across 20 macro-regions (`350+` cities), toggle **`[✓] Use Existing Master Data Hotels Only`** (`0` external calls) vs. **Live `DataForSEO` Google Hotels** (`24h` SQL cached), compare `3 × (3★ & 4★)` hotel options (`€/Room/Night` and `€/Pax/Night`), and save zero-commitment snapshots.
   - **`Import from Route Guide`:** Ingest multi-sheet Excel/CSV/PDF/DOCX/Poster route guides directly into `ProjectItineraries` with project tour matching and automatic `-V2` versioning.
   - **`+ Add Itinerary` / `Instantiate as Tour`:** Build custom or preset day schedules, duplicate seasonal variants, or convert an approved itinerary into a `Draft` Tour with `Quoted` hotel service lines.
3. **Finance Tab (`ProjectFinanceCockpitTab` — 8-Card Cockpit):**
   - **Row 1 (Accrual P&L):** `Target Budget`, `Contracted Gross Revenue`, `Contracted Direct Costs`, `Projected Gross Margin (€ & %)`.
   - **Row 2 (Cash Liquidity):** `Client AR Collected / Scheduled`, `Supplier AP Paid / Payable`, `Project Net Cash Balance Today`, and `Peak Working-Capital Exposure`.
   - **Master Agency Umbrella Deposit Pool (`MasterDepositPoolModal`):** Record a seasonal lump-sum deposit from a partner agency (e.g., `€50,000`) and draw/allocate portions down to individual child Tours.

---

## 5. 6-Tab Tour Operations Workspace (`/projects/[id]/tours/[tourId]`)

The Tour Header displays live KPI pills (`Base Fee`, `Hotel Cost / Pax`, `Excursion Cost / Pax`, `Σ Cost / Pax`, `Net Profit`) plus the **Status Checkpoint Widget** governing status transitions (`Draft → Proposal → Confirmed → In Progress → Completed`).

| Tab | Step-by-Step Operational Guide |
| :--- | :--- |
| **1. Tour Info** | Manage Arrival/Departure dates, structured Pax counts (`Adults / Children / Infants`), destination, notes, and airline flight numbers (auto-normalized to ICAO for 1-click **FlightAware** / **FlightRadar24** live tracking). |
| **2. Calendar (`Tour Calendar & Operating Itinerary` + AI Daily Plan Manager)** | • **`Select from Itinerary` (`TourItineraryDailyPlanModal`):** Link any same-project or cross-project `ProjectItinerary` (`Auto / Forward / Reversed` direction, manual-edit protection, `0` `TourServices` touched).<br>• **`Route-Guide Daily Plan` (`RouteGuideUploadModal`):** Batch-match seasonal route guides (`.xlsx`/`.jpeg`/`.pdf`/`.docx`) with mojibake repair, `(VIE-BER)` IATA overrides, and `Exact / Reversed / Adapted (±1–2N)` badges.<br>• **Inline `🗺️ Parkur` Editor & `Export Tour Plan`:** Replaces generic `"Leisure Day"` boxes with editable daily `Parkur` & `Program` cards (`Manual` lock badge) and exports combined services + daily schedule to PDF/PNG. |
| **3. Services** | Add/edit **Base Tour Fees (Category 8)**, **Hotels**, **Transport** (auto-populates Master `dailyRate` & Pax defaults), **Guides**, and **Restaurants/Museums**. When `RateHawkLiveHardBooking` is enabled, confirmed hotel rows can launch the **RateHawk Live Hard-Booking Console**. Mutations lock automatically once `AccountingClosed = true`. |
| **4. Bookings & Rooming** | View/edit room allocations (`SGL / DBL / TPL`), inspect `(CHD)` age badges, upload updated rooming sheets, or click **Download Sale File for Passenger List** (`_importSales.xlsx`). |
| **5. Excursion Sales** | Select per-tour active excursions & **Tour Packs** (selection persists across reloads), record passenger sales by payment mode (**`Cash EUR`**, **`Credit Card`**, **`Agency Office`**), apply discounts, and compute Guide Commissions automatically. |
| **6. Finance & Invoices** | • **Accrual Ledger & Accounting Audit Seal:** Reconciles contracted services vs. billed invoices (1% grace) and seals closed tours.<br>• **Cash Liquidity Strip & Mini-Timeline:** Shows `AR Collected %`, `AP Paid %`, `Net Cash Today`, and pre-departure cash dips.<br>• **1-Click Payment Plan Generator & Supplier AP Scheduler:** Generates Deposit/Interim/Final client milestones (with Revenue-Drift rebalance warnings) and supplier prepayment schedules, settled via `MilestoneSettlementDrawer`.<br>• **Cloud Invoice Storage & Attachment Preview:** Syncs PDFs/XLSX with Google Drive `Invoice/` and previews attachments inline when `InvoiceTab_UniversalAttachmentPreview` is enabled. |

---

## 6. Global Tour Calendar & Batch Route-Guide Daily Plans (`/tour-calendar`)

- Displays all active tours across a multi-week horizontal timeline color-coded by status and current overnight city.
- Click **`Import Route-Guide`** in the top toolbar to launch the **AI Daily Plan Manager** across all upcoming seasonal tours in one batch Preview → Confirm workflow (zero financial `TourServices` mutations).
- Hovering any bar displays a cursor-clamped summary popup (Hotels, Guide, Transport, Pax, Flight), and clicking opens the Tour Detail workspace directly.

---

## 7. Guide Portal & Mobile Excursion Sales (`/guide/tours/[tourId]`)

Optimized for smartphones and tablets in the field:
1. Guides log in and land directly on their assigned Tour(s).
2. In **Excursion Sales**, tap passengers/rooms to assign single excursions or **Tour Packs** and select the exact payment method (`Cash EUR`, `Credit Card`, or `Agency Office`).
3. The portal displays live **Gross Cash EUR Collected**, **Guide Commission Earned**, and **Net Physical Cash EUR to Hand Over to HQ Safe** (`Cash EUR - Commission`, strictly excluding Credit Card POS and Agency Office sales).

---

## 8. Finance, Multi-Currency Treasury & OPEX Hub (`/finance`)

*(Accessible to `Administrator`, `Accountant`, and `Manager`; see [USER_MANUAL_CASHFLOW_TREASURY_AND_AI_COPILOT.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_CASHFLOW_TREASURY_AND_AI_COPILOT.md) for deep-dive workflows.)*

- **`Treasury` Tab (`TreasuryAccountsCockpit`):** Manage `EUR`, `CZK`, `TRY`, and `USD` Bank Accounts and Physical HQ Safes (`AllowOverdraft = false` prevents negative physical safe cash), post inflows/outflows/internal FX transfers, and launch the **3-Step Bank CSV / Czech ABO (`.gpc`) Import Wizard** (`BankCsvImportWizardModal`).
- **`Guide Cash` Tab (`GuideCashHandoverQueue`):** Verify physical tour cash envelopes into the HQ Safe (`InternalVoucherNo` — zero dependency on Stormware POHODA).
- **`OPEX` Tab (`OpexManagerPanel`):** Manage recurring monthly overhead templates (Rent, Taxes, SaaS, Payroll) and mark items paid from Treasury accounts (`Manager` sees Payroll aggregated; `Admin`/`Accountant` see itemized rows).
- **`Forecast` & `What-If` Tabs:** Direct access to the 30–365d Rolling Cash-Flow Forecast & Deficit Radar (`R7`) and Non-Destructive What-If Scenario Simulator (`R8`).

---

## 9. Reports & Analytics Hub (`User Hours` + Reports `R1`–`R8` at `/reports`)

Every report in `/reports` supports interactive filtering and **1-Click `.xlsx` Excel Export**:
- **User Application Hours:** Operational time-tracking analytics by user and module.
- **`R1` — Customer AR & Aging:** Receivable aging (`Not Due`, `1–15d`, `16–30d`, `31–60d`, `60+d`), credit-limit alerts & unbilled milestones.
- **`R2` — Supplier AP Maturity:** Unified payable schedule across Hotels, Transport, Vendors, and Guides (`Overdue`, `0–7d`, `8–14d`, `15–30d`, `31+d`).
- **`R3` — Cash Variance:** Planned milestone dates/amounts vs. actual settled value dates/amounts (`±Days` slippage).
- **`R4` — Treasury Position:** Bank, HQ Safe, and Guide Cash-in-Transit ledger & buffer health.
- **`R5` — Corporate Cash Flow & OPEX:** Tour Gross Profit minus OPEX burn (`Manager` payroll auto-masked in both UI and `.xlsx`).
- **`R6` — Liquidity Calendar:** Daily / Weekly / Monthly payment & collection calendar with end-of-day projected balances.
- **`R7` — Rolling Forecast & Deficit Radar:** 30/60/90/180/365-day liquidity curve, `50%` Proposal Tour toggle, and breach early-warning alerts.
- **`R8` — What-If Scenario Studio:** Interactive AR delay, AP deferral, FX shock, OPEX delta & Proposal conversion stress-testing sandbox.

---

## 10. Uno Smart Agent (AI Copilot: Operations, Cash-Flow & EU RateHawk Itineraries)

Click the **Uno Smart Agent** button (bottom-right on any screen) to open `AIChatDrawer`:
1. **Operational & Document Ingestion Q&A:** Ask SOP questions in English or Turkish, upload `.xlsx` rooming/sales files for validation, or ingest client `.docx / .pdf / .msg / .eml` briefings.
2. **Cash-Flow & Treasury Intelligence Mode (`EN / TR / CS / DE`):**
   - Automatically displays a **Proactive Screen Liquidity Digest** when opened on financial tabs.
   - Answers live liquidity questions (*"Which clients have overdue EUR receivables?"*, *"Önümüzdeki 90 günde nakit açığı var mı?"*, *"What if AR collections slip by 20 days?"*) with `100%` SQL-grounded numbers, **inline `R1`–`R8` Report Cards**, and **1-Click `.xlsx` Export buttons**.
3. **EU-Wide Soft-Booking Itinerary Mode (`DataForSEO` / `Master Data`):**
   - Prompt any European tour (*"Generate an Andalusian tour for 5 nights min 3 cities for 36 pax with 3★ and 4★ hotel alternatives"*), confirm/edit the **Stage-1 Day-by-Day EU Cities, `DBL/TPL/SGL` Split & `[✓] Existing Master Data Hotels Only` vs. `Live DataForSEO` Toggle**, and save your chosen **Stage-2 `3 × (3★ & 4★)` (`€/Room/Night` + `€/Pax/Night`)** option directly to a Project Itinerary.

---

## 11. System Administration, Feature Flags & Audit Logs (`/settings` & `/audit-logs`)

- **User Accounts & Role Permissions (`/settings`):** Provision users across `Administrator`, `Accountant`, `Manager`, `TourAdmin`, and `Guide`, and manage screen-level `CanView / CanEntry / CanUpdate / CanDelete` matrices.
- **Runtime Feature Flags (`/settings`):** Toggle any of the `25` platform flags (`Release29112026` & `Modernization`) with instant distributed-cache invalidation and full `UpdatedBy` tracking.
- **Immutable Audit Logs (`/audit-logs` & Entity Audit Sections):** Every create, update, status transition, accounting seal, treasury settlement, feature-flag toggle, and blocked RBAC/AI security probe is recorded with timestamp, actor, and field diff.
