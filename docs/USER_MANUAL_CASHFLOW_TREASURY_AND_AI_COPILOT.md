# UNO ERP — Cash Flow, Multi-Currency Treasury, Reports `R1`–`R8` & AI Liquidity Copilot Manual

- **Platform:** UNO ERP (`v2.5` · Release `20261210`)
- **Feature Flags:** `CashFlow_Phase1_ArApPlans`, `CashFlow_Phase2_TreasuryOpex`, `CashFlow_Phase3_ForecastRadar`, `CashFlow_Phase4_ScenarioSimulator`, `CashFlow_AiCopilotE2E`
- **Target Roles:** `Administrator`, `Accountant`, `Manager` *(plus Tour-scoped AR/AP milestone visibility for `TourAdmin`)*
- **Architectural Boundary:** **100% Independent Native Liquidity Engine** — zero schema, service, or UI dependency on Stormware POHODA.

---

## 1. Role & Confidentiality Matrix (5-Role RBAC)

| Capability / Screen | `Administrator` | `Accountant` | `Manager` | `TourAdmin` | `Guide` |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Tour `Finance & Invoices` Payment Plans** | Full CRUD | Full CRUD | View & Approve | Assigned Tours | Blocked (`403`) |
| **Project `Finance` 8-Card Cockpit & Umbrella Deposit Pool** | Full CRUD | Full CRUD | View | Assigned Projects | Blocked (`403`) |
| **`/finance` Bank & Safe Treasury + CSV/ABO Import (`R4`)** | Full CRUD | Full CRUD | Read-Only | Blocked (`403`) | Blocked (`403`) |
| **Guide Cash-to-Safe Handover Verification** | Verify & Settle | Verify & Settle | Read-Only | Blocked (`403`) | Submit Own Tour Sales |
| **OPEX Non-Payroll Categories (Rent, Tax, SaaS)** | Full CRUD | Full CRUD | Read-Only | Blocked (`403`) | Blocked (`403`) |
| **OPEX `Salaries & Payroll` Confidentiality (`R5`)** | **Itemized Detail** | **Itemized Detail** | **Locked Monthly Lump-Sum Only** | Blocked (`403`) | Blocked (`403`) |
| **Liquidity Calendar (`R6`), Forecast (`R7`) & What-If (`R8`)** | Full Access | Full Access | Full Access | Blocked (`403`) | Blocked (`403`) |
| **Cash-Flow AI Copilot & 1-Click `.xlsx` Reports** | Full (`R1`–`R8`) | Full (`R1`–`R8`) | Full (`R5` Payroll Masked) | Blocked (`403`) | Blocked (`403`) |

---

## 2. Step-by-Step Operational Workflows

### 2.1 Setting Up Client & Supplier Payment Terms
1. Open **`Master Data`** (`/master-data`) and select **`Clients`**, **`Hotels`**, **`Transport Companies`**, **`Vendors`**, or **`Guides`**.
2. Edit any counterparty record to configure:
   - **Default Currency** (`EUR`, `CZK`, `TRY`, or `USD`) and **Payment Terms Days** (e.g., `14`).
   - **Deposit %**, **Deposit Due Days Before Arrival** (e.g., `45` days for Hotels, `30` days for B2B Agencies), and **Balance Due Days Before Arrival** (e.g., `7` days).
   - **IBAN / SWIFT-BIC / VAT Number** and **Credit Limit (€)** (for Clients).

### 2.2 Generating Booking AR & Supplier AP Payment Plans on a Tour
1. Navigate to **`Projects → [Project] → [Tour] → Tab 6: Finance & Invoices`**.
2. Inspect the **Tour Cash Liquidity Strip** (`Client Cash Collected vs. Revenue`, `Supplier Cash Paid vs. Direct Costs`, `Net Cash Position Today`) and the **Tour Cash Mini-Timeline**.
3. Click **`Generate Payment Plan`**:
   - **Client AR Installments:** Applies a template (e.g., *Standard B2B 30% Deposit / 40% T-30d / 30% T-7d*) against canonical Tour Revenue and binds the parent Project's `ClientId`. If Tour `Pax` or `BaseFee` changes later, an amber **Unscheduled AR Delta** banner lets you rebalance the final installment in one click.
   - **Supplier AP Schedule:** Groups confirmed `TourServices` (`Hotels`, `Transport`, `Vendors`, `Guides`) and schedules prepayment/balance milestones automatically from each supplier's default maturity rules.
4. To record a partial or full payment against any milestone, click **`Settle / Allocate`** (`MilestoneSettlementDrawer`), choose the Bank or Safe account, enter the settled amount and value date, and click **`Confirm Settlement`**.

### 2.3 Managing Master Agency Umbrella Deposits on a Project
When a B2B partner agency sends a single seasonal lump-sum wire covering multiple departures:
1. Open **`Projects → [Project] → Finance Tab`** (`ProjectFinanceCockpitTab`).
2. Click **`Master Agency Deposit Pool`** (`MasterDepositPoolModal`).
3. Record the umbrella deposit receipt (e.g., `€50,000 Series Deposit`) and allocate drawdowns across specific child Tour deposit milestones (`SourceUmbrellaMilestoneId`). The 8-card cockpit tracks remaining unallocated pool balance automatically without double-counting inflows in Rolling Forecasts (`R7`).

### 2.4 Bank Accounts, Physical HQ Safes & Bank CSV / Czech ABO (`.gpc`) Import
1. Navigate to **`Finance & Treasury`** (`/finance`) → **`Treasury` Tab**.
2. Review live cards for every `EUR`, `CZK`, `TRY`, and `USD` Bank Account and Physical Office Safe (cards highlight amber/red if `CurrentBalance` approaches or drops below `MinimumBufferThreshold`).
   - *Physical Safe Safeguard:* Physical safes enforce `AllowOverdraft = false`; any cash payout exceeding physical cash on hand is rejected (`HTTP 422`).
3. **Importing a Bank Statement (`.csv` / `.gpc` / `.abo`):**
   - Click **`Import Bank Statement`** (`BankCsvImportWizardModal`).
   - **Step 1:** Choose the target Bank Account and upload a Czech/EU bank CSV or ABO `.gpc` file (Raiffeisenbank, ČSOB, KB, Česká spořitelna, Fio).
   - **Step 2:** Review parsed rows. Previously uploaded lines are automatically badged **`Duplicate Skipped`** via deterministic SHA-256 hashing (`ExternalTransactionHash`), and wires matching an Invoice or `VariableSymbol` show green auto-match suggestions.
   - **Step 3:** Click **`Commit & Allocate`** to update account balances and settle matched AR/AP items atomically.

### 2.5 Verifying Guide On-Tour Physical Cash into the HQ Safe
1. On `/finance`, switch to the **`Guide Cash` Tab** (`GuideCashHandoverQueue`).
2. Each completed tour with `"Cash EUR"` excursion sales displays:
   $$\text{Expected Net Safe Handover} = \text{Gross Cash EUR Excursion Sales} - \text{Guide Commission}$$
   *(Credit Card POS and Agency Office sales are automatically excluded so non-cash sales never inflate physical safe cash).*
3. Count the physical envelope, select the target HQ Physical Safe (e.g., *Prague Office EUR Safe*), enter any discrepancy note if applicable, and click **`Verify Physical Cash into Office Safe`**. An internal `TreasuryTransaction` (`InternalVoucherNo`) increments the HQ Safe immediately.

### 2.6 Managing Corporate OPEX & Confidential Payroll
1. On `/finance`, open the **`OPEX` Tab** (`OpexManagerPanel`).
2. `Administrator` and `Accountant` users can create **Recurring Monthly Templates** (*Office Rent*, *VAT & Corporate Taxes*, *Social Security*, *IT & SaaS*, *Salaries & Payroll*), click **`Generate Monthly Schedule`**, and mark items **`Paid`** against a Bank or Safe account.
3. **Payroll Confidentiality Rule:** When a `Manager` views `/finance?tab=opex`, Report `R5`, `.xlsx` exports, or asks Uno Smart Agent, all `IsPayrollConfidential = true` rows collapse into a single locked **`🔒 Aggregated Monthly Payroll`** total—zero employee names or individual salary figures are ever transmitted.

---

## 3. Analytical Reports Catalog (`R1`–`R8`) & Forecasting Guide

Open **`Reports & Analytics Hub`** (`/reports`) to access all 8 liquidity workspaces (each with **1-Click `.xlsx` Export**):

| Code | Report Tab | Operational Use Case |
| :-: | :--- | :--- |
| **`R1`** | **Customer AR & Aging** | Identify overdue agencies (`1–15d`, `16–30d`, `31–60d`, `60+d`), credit-limit breaches, and unbilled scheduled tour installments. |
| **`R2`** | **Supplier AP Maturity** | Plan weekly payment runs across Hotels, Transport, Vendors, and Guides before allotment cancellation deadlines hit. |
| **`R3`** | **Cash Variance** | Audit Planned Due Date & Amount vs. Actual Value Date & Settled Amount (`±Days` collection slippage and FX variance). |
| **`R4`** | **Treasury Position** | Consolidated EUR liquidity across all Bank Accounts, Physical Safes, and pending Guide Cash-in-Transit. |
| **`R5`** | **Corporate Cash Flow & OPEX** | Company-wide Operating Cash Margin (`Tour Gross Profit - Monthly OPEX Burn`) with automatic `Manager` payroll aggregation. |
| **`R6`** | **Liquidity Calendar** | Daily, Weekly, and Monthly grid of inflows, supplier maturities, and OPEX due dates with projected End-of-Day cash and milestone date rescheduling. |
| **`R7`** | **Rolling Forecast & Deficit Radar** | `30 / 60 / 90 / 180 / 365`-day cash projection using ČNB/ECB FX snapshots (`EUR` consolidated or per-currency `EUR/CZK/TRY/USD`). Toggle **"Include Proposal Tours at 50% Weight"** and inspect **Deficit Early-Warning Alerts** flagging exact dates where cash drops below `€0` or Safety Buffer. |
| **`R8`** | **What-If Scenario Studio** | Non-destructive sandbox: drag sliders for **AR Collection Delay (`days`)**, **Supplier AP Deferral (`days`)**, **CZK/USD FX Shock (`%`)**, **OPEX Delta (`%`)**, and **Proposal Conversion (`%`)** to compare **Baseline vs. Simulated Cash Curves** and save named scenarios without touching live ledgers. |

---

## 4. Using Uno Smart Agent for Cash-Flow Intelligence (`EN / TR / CS / DE`)

Open **Uno Smart Agent (`AIChatDrawer`)** from any screen (`Administrator`, `Accountant`, or `Manager`):
- **Proactive Screen Liquidity Digest:** Opening the drawer on `/finance`, `/reports`, Project Finance, or Tour Finance displays instant live alerts (e.g., overdue AR count, deficit radar breaches, pending Guide cash).
- **Multilingual Sample Prompts:**
  - **English:** *"Show overdue customer AR and recommend the best report"*, *"Do we have any liquidity deficit in the next 90 days?"*, *"What if client collections are delayed by 21 days?"*
  - **Turkish:** *"Gecikmiş müşteri alacakları ve kasa bakiyemiz nedir?"*, *"Önümüzdeki 60 günde nakit açığı var mı?"*
  - **Czech:** *"Jaký je výhled cash flow a zůstatky pokladny na 90 dní?"*
  - **German:** *"Gibt es eine Liquiditätslücke in den nächsten 90 Tagen?"*
- **1-Click Action Cards:** Click **`Open Filtered Report`** on any returned `R1`–`R8` card to jump directly to `/reports` with filters pre-applied, or click **`Download .xlsx`** to stream the authenticated Excel workbook immediately.
