# Strict Financial Close Gate, Expandable Bottom Done-Audit Footer & 4-Tier Smart Invoice ↔ Expense Matching

**Prepared by:** `@NebukadnezzarTeam` & `@Enterprise-DAI` (`@01-AI_team`)  
**Target Projects (Dual Artifacts Created):**
- **Platform (`MyDMCAI` — Project #12):** [Sprint M12 Milestone (`#12`)](https://github.com/GErsenCelebi/MyDMCAI/milestone/12) · Issues [`#79`](https://github.com/GErsenCelebi/MyDMCAI/issues/79)–[`#83`](https://github.com/GErsenCelebi/MyDMCAI/issues/83) (**28 SP**, toggle: **`Finance.StrictFinancialCloseGate`**, default **`false`**)
- **Local Deployment Candidate (`UNO_ERP` — Project #6):** [Sprint 18 Milestone (`#10`)](https://github.com/GErsenCelebi/UNO_ERP/milestone/10) · Issues [`#180`](https://github.com/GErsenCelebi/UNO_ERP/issues/180)–[`#184`](https://github.com/GErsenCelebi/UNO_ERP/issues/184) (**28 SP**, toggle: **`CashFlow_StrictFinancialCloseGate`**, default **`false`**)

---

## 1. Answer to Your Question — Why Current Tasks + Status Links Cannot Enforce This

Your instinct is **100% accurate**:
1. **No line-level closure state exists:** `TourService.cs` has no `FinancialCloseStatus`, `DoneMethod`, or `MarkedDoneBy*` columns.
2. **Existing checkpoints don't verify actual settlement:**
   - `TourStatusCheckpointsController.cs` (`L105–108`) checks `REVENUE_EXPENSE_RECONCILED` via `tour.TourServices.Any()` — it passes as soon as a tour has *any* service line, even with 0% paid/collected.
   - `WorkflowStateMachineEngine.cs` (`L519–528`) checks `ALL_SUPPLIER_COSTS_RECONCILED` only for `TotalAmount < 0`.
3. **Human role tasks ≠ financial enforcement:** A role-based task (`ALL_MANDATORY_PHASE_TASKS_COMPLETED`) can ask an `Accountant` to review financials, **but** ticking that task done does not verify whether every Expense, Revenue, and Cashflow milestone is actually closed, cannot warn proactively per line, and cannot track *who* closed *which* item.

---

## 2. Locked Design Decisions

1. **Toggleable ON / OFF (Default `OFF`):**
   - `MyDMCAI`: Per-tenant 2D capability **`Finance.StrictFinancialCloseGate`** (default `false`).
   - `UNO_ERP`: Feature Flag **`CashFlow_StrictFinancialCloseGate`** (default `false`).
2. **Hybrid Cashflow-Driven Closure + Anyone Can Mark Done:**
   - **Invoices are `Done` by default on upload** (`IsFinanciallyDone = true`) with full uploader attribution (`UploadedByUserId`, `UploadedByName`, `UploadedByRole`, `UploadedAtUtc`).
   - **Auto-Done from Cashflow:** When a linked `CashflowMilestone` reaches `Settled` (`RemainingBalance == 0`), the linked `TourService` auto-transitions to `Done` (`DoneMethod = CashflowAutoSettled`).
   - **Auto-Done from Invoice Link:** Linking an uploaded `Invoice` to a `TourService` auto-transitions the `TourService` to `Done` (`DoneMethod = InvoiceAutoLinked`).
   - **Anyone on the Tour can manually mark any Expense/Revenue `Done`** (`DoneMethod = Manual`), recording `MarkedDoneByUserId`, `MarkedDoneByName`, `MarkedDoneByRole`, `MarkedDoneAtUtc`, `DoneNotes`, plus `AuditLogs` (with audited **Undo/Re-open** and optional **`Waived`** reason for approved minor disputes).
3. **Pre-Completion `Financial Review` Status Gate:** Optional additive status lane (`In Progress → Financial Review → Completed`) and hard guard **`ALL_FINANCIAL_ITEMS_SETTLED`** blocking `→ Completed` while any Expense/Revenue line remains `Open`.
4. **Expandable Bottom-of-Screen Financial Closure Audit Footer:** Sticky collapsible bar at the bottom of the Tour screen (`Finances: X/Y Done · €Z Open · N Invoices (Done)`), expanding into a full attribution table showing **who marked which line Done** and **who uploaded which Invoice**.

---

## 3. End-to-End Flow Diagram

```mermaid
flowchart LR
    INV["Upload Invoice\n(Default: Done ✓\n+ Uploader Recorded)"]
    CF["Settle CashflowMilestone\n(RemainingBalance = 0)"]
    MAN["Any Tour User Clicks\n'Mark Done' on Line\n(+ Actor, Role, Timestamp)"]
    MATCH["4-Tier Smart Matcher\n(e.g. Folklore Garden ↔ Czech Night)\nTier 1 Manual → Tier 2 Alias Memory\n→ Tier 3 Heuristics → Tier 4 AI"]
    TS["TourService Line\n(Open | Done | Waived\n+ Audit Attribution)"]
    FOOTER["Expandable Bottom Audit Footer\n(X/Y Done • €Z Open • Who Did What)"]
    GATE{"Flag ON?\nALL_FINANCIAL_ITEMS_SETTLED"}
    COMP["Tour → Completed ✓"]

    INV --> MATCH --> TS
    CF --> TS
    MAN --> TS
    TS --> FOOTER --> GATE
    GATE -->|"0 Open Items"| COMP
    GATE -->|">= 1 Open Item\n(Block + Auto-Expand Footer)"| FOOTER
```

---

## 4. Database Schema Additions (Additive & Backward-Compatible)

> On `MyDMCAI`, all new tables implement `ITenantScopedEntity` (4-Ring `TenantId` isolation). On `UNO_ERP`, they deploy cleanly via idempotent startup SQL patches without `TenantId`.

### 4.1 `TourServices` (New Columns)
| Column | Type | Default | Purpose |
| :--- | :--- | :--- | :--- |
| `FinancialCloseStatus` | `nvarchar(20)` | `'Open'` | `Open` · `Done` · `Waived` |
| `DoneMethod` | `nvarchar(30)?` | `NULL` | `Manual` · `CashflowAutoSettled` · `InvoiceAutoLinked` · `Waived` |
| `MarkedDoneByUserId` | `int?` | `NULL` | User who marked Done (or triggered settlement) |
| `MarkedDoneByName` | `nvarchar(150)?` | `NULL` | Cached display name for fast footer rendering |
| `MarkedDoneByRole` | `nvarchar(80)?` | `NULL` | Role at time of marking Done |
| `MarkedDoneAtUtc` | `datetime2?` | `NULL` | Exact UTC timestamp |
| `DoneNotes` | `nvarchar(500)?` | `NULL` | Mandatory for `Waived`, optional for `Manual` |
| `LinkedInvoiceId` | `int?` | `NULL` | Fast pointer for 1:1 primary invoice |

### 4.2 `Invoices` (New Columns)
| Column | Type | Default | Purpose |
| :--- | :--- | :--- | :--- |
| `IsFinanciallyDone` | `bit` | `1` (`true`) | Invoices default to **Done** upon upload |
| `UploadedByUserId` | `int?` | `NULL` | User who uploaded/created the Invoice |
| `UploadedByName` | `nvarchar(150)?` | `NULL` | Display name in Bottom Audit Footer |
| `UploadedByRole` | `nvarchar(80)?` | `NULL` | Uploader's role |
| `UploadedAtUtc` | `datetime2?` | `NULL` | Exact upload timestamp |

### 4.3 `[dbo].[TourServiceInvoiceLinks]` (1:1, 1:N, N:1 Join Table)
| Column | Type | Purpose |
| :--- | :--- | :--- |
| `Id`, (`TenantId`), `TourId`, `TourServiceId`, `InvoiceId` | `int` | Supports 1 invoice covering 2 services, or deposit + final invoice covering 1 service |
| `AllocatedAmount` | `decimal(18,2)` | Amount allocated from invoice to this expense/revenue line |
| `MatchMethod` | `nvarchar(30)` | `Manual` · `AliasMemory` · `VendorHeuristic` · `AiSemantic` |
| `ConfidenceScore` | `decimal(5,4)` | `0.0000`–`1.0000` |
| `LinkedByUserId`, `LinkedByName`, `LinkedAtUtc` | Audit | Full attribution |

### 4.4 `[dbo].[Finance_InvoiceServiceAliases]` (Self-Learning Memory)
| Column | Type | Purpose |
| :--- | :--- | :--- |
| `Id`, (`TenantId`) | `int` | Scoped strictly per tenant in `MyDMCAI` |
| `NormalizedSupplierName` | `nvarchar(200)` | e.g., `folklore garden sro` |
| `SupplierVatId` | `nvarchar(60)?` | Exact legal VAT ID match when available |
| `NormalizedInvoiceKeyword` | `nvarchar(200)?` | Optional line-item keyword |
| `TargetServiceKeyword` | `nvarchar(200)` | e.g., `czech night` |
| `TargetServiceCategoryId` | `int?` | Optional category boost |
| `DefaultVendorId` | `int?` | Optional Master Data vendor link |
| `HitCount`, `ConfidenceWeight`, `LearnedFromUserId`, `LastUsedUtc` | Metrics | Strengthens confidence every time a match is confirmed |

---

## 5. How **"Folklore Garden" Invoice ↔ "Czech Night" Expense** Matching Works

**No upfront manual specification table is required** — the system uses a **4-Tier Self-Learning Matching Engine** (`IInvoiceExpenseMatcherService`):

1. **Tier 1 — Manual 1-Click Link (First Time Only):**
   - Upload `"Folklore Garden s.r.o. — €1,440"` invoice on Tour A.
   - Invoice is automatically marked **`Done`** (with uploader name/role/timestamp).
   - Select `"Czech Night"` from the Tour's open expenses inside the Upload modal (with **`Remember this match for future tours`** checked by default).
   - The system creates the `TourServiceInvoiceLinks` row, auto-marks `"Czech Night"` as **`Done` (`InvoiceAutoLinked`)**, calculates variance in `TourFinancialLedger`, and **automatically writes an alias**:
     `folklore garden sro  ➔  czech night  (HitCount = 1)`
2. **Tier 2 — Deterministic Alias Memory (Every Future Tour — 0 AI Tokens):**
   - On Tour B, upload another `"Folklore Garden s.r.o."` invoice.
   - Engine checks `(SupplierVatId | NormalizedSupplierName)` in `Finance_InvoiceServiceAliases` and **instantly suggests `"Czech Night"` (`98% · Alias Memory`)** for 1-click confirmation (or auto-link).
3. **Tier 3 — Master Data + Amount / Date Heuristics (Unseen Alias, Known Vendor/Amount):**
   - Scores remaining open `TourService` rows by matching `VendorId` / `HotelId` / `GuideId` / `TransportCompanyId`, amount within **`±3%` or `±€15`**, tour date window, and service category.
4. **Tier 4 — `@Enterprise-DAI` Semantic Fallback (Completely New Supplier & Name):**
   - Uses tenant-isolated semantic similarity to rank the top candidate open `TourService` lines with a clear reason. Clicking **`Confirm & Learn Alias`** promotes the link straight into **Tier 2**, so the system never pays AI tokens twice for the same supplier.

---

## 6. Expandable Bottom-of-Screen Financial Closure Audit Footer

- **Collapsed Bar (Always visible when docked on Tour Detail):**
  > `Finances: 7/9 Done · €1,420.00 Open · 4 Invoices (All Done ✓) · Gate: Blocked (2 Open)   [Expand Audit Trail ▾]`
- **Expanded Attribution Panel (3 Tabs: `Expenses` · `Revenues` · `Invoices`):**

| Line / Document | Type | Planned | Actual / Inv. | Status | Method | By Whom (Role) | When | Action |
| :--- | :---: | :---: | :---: | :---: | :--- | :--- | :--- | :--- |
| Hotel Prague (2N) | Expense | €4,200 | €4,200 | `Done ✓` | `Auto · Cashflow` | System (via `Martin`) | `28 Dec 10:12` | `Undo` |
| Czech Night | Expense | €1,400 | €1,440 | `Done ✓` | `Auto · Invoice` | `Deniz Evren` (`Manager`) | `28 Dec 11:05` | `View Link` |
| Coach Transfer | Expense | €850 | — | `Open` | — | — | — | **`Mark Done`** |
| Client Final Balance | Revenue | €12,500 | — | `Open` | — | — | — | **`Mark Done`** |
| `INV-FG-2026-088` | Invoice | — | €1,440 | `Done ✓` | `Uploaded` | `Tuana` (`TourAdmin`) | `28 Dec 11:04` | `Linked → Czech Night` |

- Attempting to move a Tour to `Completed` while `Flag = ON` and any item is `Open` returns `HTTP 400`, lists exact open items, and **automatically expands** this footer.

---

## 7. Dual GitHub Traceability Matrix

| Scope | `MyDMCAI` (Project #12 · Sprint M12) | `UNO_ERP` (Project #6 · Sprint 18) | SP |
| :--- | :--- | :--- | :---: |
| **Epic** | [`#79`](https://github.com/GErsenCelebi/MyDMCAI/issues/79) `[EPIC-M12]` | [`#180`](https://github.com/GErsenCelebi/UNO_ERP/issues/180) `[EPIC]` | **28** |
| **Backend — Flag, Attribution, Cashflow Sync & Gate** | [`#80`](https://github.com/GErsenCelebi/MyDMCAI/issues/80) `M12-BE-01` | [`#181`](https://github.com/GErsenCelebi/UNO_ERP/issues/181) `[BE-STORY]` | **8** |
| **Backend/AI — 4-Tier Invoice↔Expense Matcher** | [`#81`](https://github.com/GErsenCelebi/MyDMCAI/issues/81) `M12-AI-01` | [`#182`](https://github.com/GErsenCelebi/UNO_ERP/issues/182) `[BE-STORY]` | **7** |
| **Frontend — Expandable Bottom Footer & Linker UI** | [`#82`](https://github.com/GErsenCelebi/MyDMCAI/issues/82) `M12-FE-01` | [`#183`](https://github.com/GErsenCelebi/UNO_ERP/issues/183) `[FE-STORY]` | **8** |
| **QA — xUnit + Playwright E2E Suite** | [`#83`](https://github.com/GErsenCelebi/MyDMCAI/issues/83) `M12-QA-01` | [`#184`](https://github.com/GErsenCelebi/UNO_ERP/issues/184) `[QA-STORY]` | **5** |
