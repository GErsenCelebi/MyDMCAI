# Excursion Package Hierarchy & Supplier Cost Reconciliation Architecture

**Feature Name:** Hierarchical Excursion Tour Packs with Granular Supplier AP Expense Splitting  
**Target Systems:** Uno ERP (`Uno_API` & `Uno_CRM`), Mobile Guide Sales Portal, Executive KPI Dashboard, AI Copilot, POHODA Accounting  
**Document Location:** `C:\Ersen\Projects_2025\Codex\UNO_ERP\Accounting_Integration\EXCURSION_PACKS_HIERARCHY_ARCHITECTURE.md`  
**Author:** Scrum Team Simulator (`DeliveryOrchestrator`, `ProductOwner`, `TechLead`, `BusinessAnalyst`, `FrontendLeadDeveloper`, `QAManager`)  
**Status:** PROPOSED & PENDING HUMAN-IN-THE-LOOP (HIL) APPROVAL  
**Date:** November 4, 2026  

---

## 1. Executive Summary & Business Rationale

### The Core Problem
Currently, Uno ERP handles excursions as a **flat, single-level catalog** (`Excursions` & `TourExcursionSales`). In commercial practice, destination management companies (DMCs) sell **Tour Packs / Bundles** to clients and passengers:
* **Day Tours Pack (€300)** &mdash; Comprising:
  1. *Karlovy Vary Full-Day Tour*
  2. *Dresden Historic City Tour*
  3. *Český Krumlov UNESCO Castle Tour*
* **Evening Tours Pack (€150)** &mdash; Comprising:
  1. *Czech Traditional Folklore Night*
  2. *Gypsy / Cigan Live Music & Banquet Night*

### The Reconciliation & Accounting Conflict
1. **On the Revenue / Client Billing Side:**
   - Entering a single line item (e.g., *"Day Tours Pack &mdash; 10 Pax @ €300 = €3,000"*) is simple, clean, and preferred for client invoices and passenger receipts.
2. **On the Expense / Accounts Payable (AP) Side (The Pain Point):**
   - A Tour Pack **does not have a single supplier**. It represents an operational umbrella over multiple distinct suppliers, venues, and tariffs:
     - *Czech Folklore Night* &rarr; Billed by supplier **Folklor Garden / Folklor House** (e.g., Dinner & Show tariff: €35/pax).
     - *Cigan Night* &rarr; Billed by supplier **Vada Restaurant / Music Venue** (e.g., Banquet tariff: €30/pax).
     - *Dresden Tour* &rarr; Billed by **Coach Operator** (€450 coach hire) + **Dresden Local Guide** (€180).
3. **The Resulting Breakdown in the Current System:**
   - Because excursions are flat, accountants cannot match incoming supplier invoices (e.g. bill from Folklor House or Vada) against the tour.
   - Profitability calculations are distorted because costs cannot be tracked at the component supplier level.
   - POHODA statutory accounting cannot generate accurate supplier cost center vouchers (`receivedInvoice`).

---

## 2. Multi-Agent Scrum Team Deliberation

### 🎭 Delivery Orchestrator
> *"This change introduces a hierarchical structure into a previously flat operational domain. We must ensure zero regression on existing flat excursion sales while cleanly exposing the multi-tier structure across Master Data, the Guide Mobile Matrix, Tour Services, Invoicing, and the Executive Dashboard."*

### 👔 Product Owner
> *"From a commercial perspective, tour packs are how DMCs win high basket sizes. The business requirement is strictly defined:*
> *1. Revenue can be sold, invoiced, and presented as a single bundled Pack price (e.g. €300).*
> *2. Expenses MUST automatically explode into separate, auditable cost lines per supplier (Folklor House, Vada, etc.) for flawless invoice matching and POHODA export.*
> *3. Attendance rosters must allow guides to check in passengers on the individual days the sub-tours occur."*

### 🏛️ Tech Lead
> *"Architecturally, we should NOT break the existing `Excursions` table. Instead, we introduce a first-class `ExcursionPackage` entity and a joining table `ExcursionPackageItem`. In `TourExcursionSales`, we add an optional `ExcursionPackageId`. When a pack is settled, the settlement pipeline auto-generates the single Revenue `TourService` and simultaneously explodes the underlying `ExcursionVendors` into itemized Expense `TourServices` (`IsRevenue = false`) tagged with the respective `VendorId`."*

### 💻 Frontend Lead Developer
> *"In `GuideExcursionSalesPortal.tsx`, we enhance the sales matrix. Tour Packs will appear with a distinct bundle badge and expandable sub-excursion rows. Clicking the Pack checks all component tours for that passenger, with full mobile support for field guides."*

### 🛡️ QA Manager & E2E Test Manager
> *"Our Definition of Done requires automated Playwright E2E tests under `tests/e2e/`. We will author `test_excursion_pack_settlement_flow.py` to verify: Pack creation &rarr; Guide matrix selection &rarr; Bulk settlement &rarr; Verification of 1 Revenue line + separate Folklor House & Vada expense lines in Tour Services."*

---

## 3. Detailed Data Model Architecture

```mermaid
erDiagram
    ExcursionPackage ||--|{ ExcursionPackageItem : contains
    Excursion ||--|{ ExcursionPackageItem : "included in"
    Excursion ||--|{ ExcursionVendor : "supplied by"
    Vendor ||--|{ ExcursionVendor : provides
    Tour ||--|{ TourExcursionSale : records
    ExcursionPackage ||--o{ TourExcursionSale : "sold as"
    Excursion ||--o{ TourExcursionSale : "sold as individual"
    Tour ||--|{ TourService : generates
    Vendor ||--o{ TourService : "payable to"

    ExcursionPackage {
        int Id PK
        string Name "e.g. Day Tours Pack"
        string Code "e.g. PACK-DAY-300"
        decimal SalePrice "300.00 EUR"
        string Currency "EUR"
        string Destination "Prague / Central Europe"
        bool IsActive
    }

    ExcursionPackageItem {
        int Id PK
        int ExcursionPackageId FK
        int ExcursionId FK
        decimal RevenueAllocationPercentage "e.g. 33.33%"
        int DayNumber "Day 2, Day 3, etc."
        int DisplayOrder
    }

    Excursion {
        int Id PK
        string Name "e.g. Czech Folklore Night"
        string Code "PRG-FOLK"
        decimal StandaloneSalePrice "85.00 EUR"
        decimal DefaultCostPrice "35.00 EUR"
        int PrimaryVendorId FK
    }

    ExcursionVendor {
        int Id PK
        int ExcursionId FK
        int VendorId FK "e.g. Folklor House"
        decimal Cost "35.00 EUR"
        string ServiceType "Dinner & Show"
        string Notes
    }

    TourExcursionSale {
        int Id PK
        int TourId FK
        int PassengerId FK
        int ExcursionPackageId FK "Nullable (Set if Pack)"
        int ExcursionId FK "Nullable (Set if Standalone)"
        decimal UnitPrice "300.00 EUR"
        string PaymentMethod "Cash EUR"
        bool IsSettled
    }

    TourService {
        int Id PK
        int TourId FK
        int ServiceCategoryId "6 = Excursion"
        string Description "e.g. Folklor House (Czech Night)"
        decimal Quantity "10 Pax"
        decimal UnitPrice "35.00 EUR"
        decimal TotalAmount "350.00 EUR"
        bool IsRevenue "false for supplier expense"
        int VendorId FK "Folklor House ID"
        int ExcursionId FK
        int ExcursionPackageId FK
    }
```

### 3.1 Entity Specifications

#### Entity 1: `ExcursionPackage.cs`
```csharp
namespace Uno_API.Models
{
    public class ExcursionPackage
    {
        public int Id { get; set; }
        
        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty; // e.g. "Day Tours Pack", "Evening Tours Pack"
        
        [MaxLength(50)]
        public string Code { get; set; } = string.Empty; // e.g. "PACK-DAY-300"
        
        public string? Description { get; set; }
        
        [Column(TypeName = "decimal(18,2)")]
        public decimal SalePrice { get; set; } // e.g. 300.00 EUR
        
        [MaxLength(10)]
        public string Currency { get; set; } = "EUR";
        
        public string? Destination { get; set; } // "Prague", "Vienna", etc.
        public bool IsActive { get; set; } = true;
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
        
        // Navigation Properties
        public ICollection<ExcursionPackageItem> PackageItems { get; set; } = new List<ExcursionPackageItem>();
        [JsonIgnore]
        public ICollection<TourExcursionSale>? Sales { get; set; }
    }
}
```

#### Entity 2: `ExcursionPackageItem.cs`
```csharp
namespace Uno_API.Models
{
    public class ExcursionPackageItem
    {
        public int Id { get; set; }
        
        public int ExcursionPackageId { get; set; }
        public ExcursionPackage? ExcursionPackage { get; set; }
        
        public int ExcursionId { get; set; }
        public Excursion? Excursion { get; set; }
        
        // Optional revenue weight for internal P&L or VAT margin allocation
        [Column(TypeName = "decimal(5,2)")]
        public decimal RevenueAllocationPercentage { get; set; } = 0m; 
        
        public int? DefaultDayNumber { get; set; } // Suggested itinerary day
        public int DisplayOrder { get; set; } = 0;
    }
}
```

#### Entity 3: `TourExcursionSale.cs` (Updated)
```csharp
// Added fields:
public int? ExcursionPackageId { get; set; }
public ExcursionPackage? ExcursionPackage { get; set; }

// Allow ExcursionId to be nullable when selling a full package:
public int? ExcursionId { get; set; }
```

#### Entity 4: `TourService.cs` (Updated)
```csharp
// Added tracking fields for package lineage and supplier linking:
public int? ExcursionPackageId { get; set; }
public int? VendorId { get; set; }
public Vendor? Vendor { get; set; }
```

---

## 4. Operational Workflow & Financial Calculation Pipeline

```mermaid
sequenceDiagram
    autonumber
    actor Guide as Tour Guide (Mobile Portal)
    participant UI as GuideExcursionSalesPortal
    participant API as TourExcursionSalesController
    participant DB as UnoDbContext
    participant Acc as Invoicing & POHODA

    Guide->>UI: Selects "Evening Tours Pack (€150)" for 10 Passengers
    UI->>UI: Checks Czech Night + Cigan Night attendance
    Guide->>UI: Clicks "Submit Bulk Settlement (Cash EUR)"
    UI->>API: POST /api/tours/{id}/excursion-sales/bulk-settlement
    
    rect rgb(240, 248, 255)
    Note over API,DB: 1. Record Passenger Sales
    API->>DB: Insert 10x TourExcursionSale (PackageId=EveningPack, UnitPrice=150)
    end

    rect rgb(245, 255, 245)
    Note over API,DB: 2. Generate Revenue TourService
    API->>DB: Insert TourService (IsRevenue=true, Name="Evening Tours Pack", Qty=10, Price=150, Total=1500)
    end

    rect rgb(255, 245, 245)
    Note over API,DB: 3. Explode Supplier AP Expenses
    API->>DB: Query ExcursionVendors for Czech Night & Cigan Night
    API->>DB: Insert TourService (IsRevenue=false, Vendor="Folklor House", Qty=10, Price=35, Total=350)
    API->>DB: Insert TourService (IsRevenue=false, Vendor="Vada Venue", Qty=10, Price=30, Total=300)
    end

    API-->>UI: 200 OK (Settlement Confirmed)
    UI-->>Guide: Renders Green Voucher Badge + Commission Breakdown
    
    rect rgb(255, 250, 240)
    Note over Acc,DB: 4. Accounting & POHODA Invoice Matching
    Acc->>DB: Match incoming bill from Folklor House (€350) against TourService #812
    Acc->>DB: Match incoming bill from Vada (€300) against TourService #813
    end
```

### Mathematical Example: "Evening Tours Pack" (10 Passengers)

1. **Revenue Generation (`IsRevenue = true`):**
   $$\text{Total Gross Revenue} = 10 \times €150.00 = €1,500.00$$
   *Created in `TourServices`:* `[Revenue] Evening Tours Pack | Qty: 10 | Rate: €150.00 | Total: €1,500.00`

2. **Guide Commission Calculation:**
   $$\text{Guide Commission (10\%)} = €1,500.00 \times 10\% = €150.00$$

3. **Exploded Supplier Expenses (`IsRevenue = false`):**
   * **Sub-Tour 1: Czech Folklore Night**
     - Supplier: **Folklor Garden / Folklor House** (Tariff: €35.00/pax)
     - Expense Created: `[Expense] Czech Folklore Night - Folklor House | Qty: 10 | Rate: €35.00 | Total: €350.00 | VendorId: 42`
   * **Sub-Tour 2: Cigan / Gypsy Night**
     - Supplier: **Vada Restaurant & Stage** (Tariff: €30.00/pax)
     - Expense Created: `[Expense] Cigan Night - Vada Venue | Qty: 10 | Rate: €30.00 | Total: €300.00 | VendorId: 48`
   $$\text{Total Direct Supplier Costs} = €350.00 + €300.00 = €650.00$$

4. **Net Tour Profit & Margin Contribution:**
   $$\text{Net Operating Profit} = \text{Gross Revenue (€1,500)} - \text{Supplier Costs (€650)} - \text{Commission (€150)} = €700.00 \quad (46.7\% \text{ Net Margin})$$

---

## 5. Comprehensive Impact Matrix Across All System Layers

| Layer / Screen | Current Behavior | New Hierarchical Behavior | Impact Severity |
| :--- | :--- | :--- | :--- |
| **Master Data (`/master-data`)** | Flat CRUD for `Excursions` and `ExcursionVendors`. | New **"Tour Packs / Bundles"** manager tab. Allows creating packs, adding component excursions, defining bundle sale price, and viewing projected package margin. | **Medium** |
| **Excel Import Engine (`TourImportController.cs`)** | Scans row 3 headers and only queries flat `Excursions`. Generates 1 generic expense with no `VendorId`. | **Dual Lookup & Supplier Explosion:** Matches `ExcursionPackages` first; generates 1 clean bundle Revenue line and explodes itemized Expense lines for each vendor (Folklor House, Vada) with exact `VendorId`. | **High** |
| **Guide Sales Portal (`GuideExcursionSalesPortal.tsx`)** | Matrix columns display only individual excursions. | Matrix headers feature **Tour Pack Badges** (e.g. `[PACK] Day Tours - €300`). Selecting a pack checks all component tours for the passenger with an expandable drill-down. | **High** |
| **Tour Services Tab (`activeTab === 'services'`)** | Only creates revenue lines; expenses for excursions must be keyed manually. | **Automatic Bi-directional Sync:** Creates 1 Revenue line for the Pack and **automatically generates itemized expense lines** for Folklor House, Vada, etc. with linked `VendorId`. | **High** |
| **Tour Invoices Tab (`activeTab === 'invoice'`)** | Client invoice shows flat lines. Supplier bills cannot be matched to excursion venues. | Client invoice bills the clean Pack name (`Day Tours Pack`). Supplier Invoice matching matches bills directly against Folklor House and Vada expense records. | **High** |
| **C-Suite KPI Dashboard (`/dashboard/executive`)** | Ranks excursion revenue naively without deducting vendor tariffs. | Accurately calculates **True Net Margin** by subtracting exploded supplier costs from excursion pack revenue. | **Medium** |
| **Tour Calendar Tab & Master Calendar** | Excursions schedule as single independent blocks. | Component excursions inside a pack schedule on their respective itinerary days (e.g. Czech Night on Day 2, Cigan Night on Day 4). | **Medium** |
| **AI Copilot (`AIChatDrawer` & RAG)** | AI only understands individual excursions. | AI Copilot can answer: *"What are our supplier liabilities for the Evening Pack on Tour 5051?"* &rarr; Returns Folklor House (€350) + Vada (€300). | **Low** |
| **POHODA Accounting Integration** | Client invoice export. | Generates client `issuedInvoice` for the pack, and distinct `receivedInvoice` records for Folklor House and Vada for supplier payment reconciliation. | **Medium** |

---

## 6. Excel Import & Ingestion Architecture (`TourImportController.cs`)

### 6.1 The Current Gap in Excel Import
In `TourImportController.cs` (lines 1015–1100), the import engine parses the `ExcursionSales` (or `ExcusionSales`) worksheet from incoming tour workbooks:
- **Current Mechanism**:
  ```csharp
  // Currently matches ONLY against Excursions
  var dbEx = await _context.Excursions.FirstOrDefaultAsync(e => e.TourCode != null && e.TourCode.ToLower() == excHeader.ToLower());
  if (dbEx == null)
  {
      dbEx = await _context.Excursions.FirstOrDefaultAsync(e => e.Name.ToLower() == excHeader.ToLower());
  }
  // Generates 1 Revenue Line and 1 flat Expense Line without any VendorId!
  ```
- **The Problems**:
  1. If an agency template contains a bundled pack column (e.g. `Day Tours Pack` or `Evening Tours`), the importer fails to match it against standalone excursions or requires a dummy excursion.
  2. The generated expense line has **`VendorId = null`** and uses a single flat cost (`dbEx.Price`), completely hiding Folklor House, Vada, transport suppliers, and local guides.

### 6.2 The New Hierarchical Excel Ingestion Pipeline
When reading column headers in row 3 of the `ExcursionSales` worksheet:

```mermaid
flowchart TD
    Col["Excel Column Header (e.g. 'Day Tours Pack' or 'PRG-FOLK')"] --> CheckPack{"Match ExcursionPackage?\n(Code or Name)"}
    
    CheckPack -- "Yes (Tour Pack)" --> CreatePackRev["Create 1 Revenue TourService\n- Description: Package Name\n- UnitPrice: Excel Price or SalePrice\n- ExcursionPackageId: Package.Id\n- IsRevenue: true"]
    CreatePackRev --> ExplodeVendors["Iterate Package.PackageItems -> Excursion -> ExcursionVendors"]
    ExplodeVendors --> CreateExpVendor1["Create Expense Line: Folklor House\n- UnitPrice: 35.00 EUR\n- VendorId: 42\n- IsRevenue: false"]
    ExplodeVendors --> CreateExpVendor2["Create Expense Line: Vada Venue\n- UnitPrice: 30.00 EUR\n- VendorId: 48\n- IsRevenue: false"]
    
    CheckPack -- "No (Standalone)" --> CheckStandAlone{"Match Excursion?\n(TourCode or Name)"}
    CheckStandAlone -- "Yes" --> CreateStdRev["Create 1 Revenue TourService\n- ExcursionId: Excursion.Id\n- IsRevenue: true"]
    CreateStdRev --> CreateStdExp["Create Supplier Expense Line(s)\n- VendorId: Excursion.PrimaryVendorId\n- IsRevenue: false"]
    CheckStandAlone -- "No" --> CreateUnmapped["Fallback: Unmapped Excursion Revenue Line"]
```

### 6.3 Technical Implementation Specification for `TourImportController.cs`
1. **Preload Active Packages with Item Hierarchies**:
   ```csharp
   var activePackages = await _context.ExcursionPackages
       .Include(p => p.PackageItems)
           .ThenInclude(pi => pi.Excursion)
               .ThenInclude(e => e.ExcursionVendors)
                   .ThenInclude(ev => ev.Vendor)
       .Where(p => p.IsActive)
       .ToListAsync();
   ```
2. **Dual-Lookup Logic**:
   - Check if `excHeader` matches `p.Code` or `p.Name` in `activePackages`.
   - If matched as an `ExcursionPackage`:
     - **Revenue Service**: Insert 1 `TourService` with `ExcursionPackageId = package.Id`, `IsRevenue = true`, `Description = package.Name`, `UnitPrice = price`, `TotalAmount = price * qty`.
     - **Supplier AP Expense Explosion**:
       ```csharp
       foreach (var item in package.PackageItems)
       {
           var vendors = item.Excursion.ExcursionVendors.ToList();
           if (vendors.Any())
           {
               foreach (var ev in vendors)
               {
                   var tsCost = new TourService
                   {
                       TourId = tour.Id,
                       ServiceCategoryId = 6, // Excursion
                       Description = $"{package.Name}: {item.Excursion.Name} - {ev.Vendor?.Name ?? "Supplier"}",
                       UnitPrice = ev.CostPrice,
                       Quantity = qty,
                       TotalAmount = ev.CostPrice * qty,
                       StartDate = eDate,
                       EndDate = eDate,
                       ServiceDate = eDate,
                       IsRevenue = false,
                       VendorId = ev.VendorId,
                       ExcursionId = item.ExcursionId,
                       ExcursionPackageId = package.Id
                   };
                   _context.TourServices.Add(tsCost);
               }
           }
           else
           {
               // Fallback to standalone default cost if no specific vendor defined
               var tsCost = new TourService
               {
                   TourId = tour.Id,
                   ServiceCategoryId = 6,
                   Description = $"{package.Name}: {item.Excursion.Name} (Direct Cost)",
                   UnitPrice = item.Excursion.Price,
                   Quantity = qty,
                   TotalAmount = item.Excursion.Price * qty,
                   StartDate = eDate,
                   EndDate = eDate,
                   ServiceDate = eDate,
                   IsRevenue = false,
                   ExcursionId = item.ExcursionId,
                   ExcursionPackageId = package.Id
               };
               _context.TourServices.Add(tsCost);
           }
       }
       ```
3. **Passenger Roster Integration**:
   - For each passenger row marked with checkmarks (`✓`, `1`, `True`) under a pack column, automatically create a `TourExcursionSale` record with `ExcursionPackageId = package.Id` and `PassengerName = passengerName`.

---

## 7. Data Integrity, Migration & Backward Compatibility Audit

A critical architectural mandate is that **no historical data is broken, corrupted, or invalidated**. Here is the formal verification audit:

### 7.1 Database Schema Evolution (100% Additive)
| Table | Change | Impact on Existing Records |
| :--- | :--- | :--- |
| `Excursions` | None. Existing columns (`Id`, `Name`, `TourCode`, `Price`, `SalePrice`, `VendorId`) remain completely untouched. | **Zero Impact**. All historical standalone excursions remain fully functional. |
| `ExcursionVendors` | None. Primary keys, foreign keys, and vendor tariffs remain intact. | **Zero Impact**. |
| `ExcursionPackages` | **New Table**. | **Zero Impact**. Existing tables do not depend on it. |
| `ExcursionPackageItems` | **New Table**. | **Zero Impact**. |
| `TourExcursionSales` | Add nullable column `ExcursionPackageId INT NULL`. Foreign key with `ON DELETE SET NULL`. | **Zero Impact**. All thousands of historical sales have `ExcursionPackageId = NULL` and retain their `ExcursionId`. |
| `TourServices` | Add nullable columns `ExcursionPackageId INT NULL` and `VendorId INT NULL`. | **Zero Impact**. Historical tour service lines retain existing values with `ExcursionPackageId = NULL`. |

### 7.2 Safety of Historical Tours, Invoices & Accounts
1. **Existing Tours & P&L**:
   - Past tours already have calculated and finalized `TourServices`. The system does **not** retroactively re-run calculations on closed tours. Their revenue, costs, and margins remain identical to the cent.
2. **Historical Invoices**:
   - `Invoices` in Uno ERP store frozen JSON snapshots in `LinesJson` and static financial totals (`TotalAmount`, `TaxAmount`, `Currency`). No invoice lines are dynamically recalculated from excursion definitions.
3. **Standalone Excursions Coexistence**:
   - Agencies and guides that do not use tour packs will continue to use standalone excursions exactly as before. Standalone and hierarchical pack models coexist side-by-side seamlessly.
4. **POHODA Accounting Backward Compatibility**:
   - Historical export batches (`PohodaExportBatch`) reference immutable service IDs. The POHODA export engine checks `if (ts.ExcursionPackageId.HasValue)`: if null, it uses legacy mapping; if present, it applies the new split supplier vouchers.

---

## 8. Proposed GitHub Work Item Hierarchy (For Future HIL Approval)

When approved, the feature will be logged on GitHub Project #6 ([`GErsenCelebi/UNO_ERP`](https://github.com/GErsenCelebi/UNO_ERP)) with strict UI and API separation:

```
[FEATURE]: Hierarchical Tour Packs & Granular Supplier Expense Splitting (AP)
 ├── [Backend]  US-EXP-01: ExcursionPackage Database Schema, Models & EF Core Migrations
 ├── [Backend]  US-EXP-02: Excursion Packages CRUD Controller & Component Mapping APIs
 ├── [Frontend] US-EXP-03: Master Data Tour Pack Builder & Bundle Configuration UI
 ├── [Frontend] US-EXP-04: Guide Sales Portal Matrix Hierarchy & Tour Pack Selection UI
 ├── [Backend]  US-EXP-05: Bulk Settlement Pipeline: Exploding Supplier AP Expenses into TourServices
 ├── [Frontend] US-EXP-06: Tour Services & Invoices Tab Granular Supplier Expense Reconciliation View
 ├── [Backend]  US-EXP-08: Excel Import Engine Dual Package Matching & Supplier AP Explosion
 └── [QA/E2E]   US-EXP-07: Playwright Automated E2E Test Suite for Tour Pack Settlement & Expense Verification
```

### Detailed Stories Summary

#### Story 1: `[Backend]` US-EXP-01: ExcursionPackage Database Schema & EF Core Migrations
- Create `ExcursionPackage` and `ExcursionPackageItem` models.
- Add `ExcursionPackageId` to `TourExcursionSale` and `TourService` as nullable foreign keys.
- Generate and execute EF Core migration.

#### Story 2: `[Backend]` US-EXP-02: Excursion Packages CRUD Controller
- Implement `ExcursionPackagesController.cs` in `Uno_API/Controllers/`.
- Endpoints: `GET /api/excursion-packages`, `POST /api/excursion-packages`, `PUT /api/excursion-packages/{id}`, `DELETE /api/excursion-packages/{id}`.
- Include package items with component excursion pricing and vendor details.

#### Story 3: `[Frontend]` US-EXP-03: Master Data Tour Pack Builder UI
- In `/master-data`, add "Tour Packs" tab.
- Modal to select component excursions (Karlovy Vary, Dresden, Cesky Krumlov), set bundle price (€300), and view combined vendor costs and projected margin.

#### Story 4: `[Frontend]` US-EXP-04: Guide Sales Portal Matrix Hierarchy
- In `GuideExcursionSalesPortal.tsx`, support Tour Pack columns.
- Clicking a pack for a passenger auto-allocates the bundle price (€150) and marks component excursion attendance.

#### Story 5: `[Backend]` US-EXP-05: Bulk Settlement Pipeline with AP Expense Explosion
- In `TourExcursionSalesController.cs` (`bulk-settlement`):
  - Retain single Revenue `TourService` for the bundle name.
  - Query all `ExcursionVendors` for each component excursion.
  - Insert/update itemized Expense `TourServices` (`IsRevenue = false`, linked to `VendorId` e.g. Folklor House, Vada).

#### Story 6: `[Frontend]` US-EXP-06: Services & Invoice Tab Expense Reconciliation
- In Tour Details `services` and `invoice` tabs:
  - Display supplier expense lines grouped by excursion pack.
  - Allow matching received supplier invoices against Folklor House and Vada.

#### Story 7: `[Backend]` US-EXP-08: Excel Import Engine Dual Package Matching & Supplier AP Explosion
- In `TourImportController.cs` (`ExcursionSales` tab processing):
  - Add dual-lookup: check `ExcursionPackages` by code/name first, fallback to `Excursions`.
  - On package match, generate 1 bundle revenue `TourService` and explode itemized supplier expense `TourServices` with `VendorId` (Folklor House, Vada).
  - Map passenger checkmarks to `TourExcursionSale` records with `ExcursionPackageId`.

#### Story 8: `[QA/E2E]` US-EXP-07: Playwright Automated E2E Test Suite
- Script: `tests/e2e/test_excursion_pack_settlement_flow.py` (Rule 5 compliance).
- Automate pack creation &rarr; Excel import / Guide portal selection &rarr; Settlement &rarr; Verify separate Folklor House and Vada expense lines in Tour Services.

---

## 9. Next Steps & Human-In-The-Loop (HIL) Decision Gate

> [!IMPORTANT]
> **Human-In-The-Loop Approval Gate**:
> Per your instructions, no issues have been posted to GitHub yet. 
> Please review this architecture proposal. Once you grant **HIL approval**, we will:
> 1. Log the Feature Epic and 8 child User Stories directly on GitHub Project #6 / `GErsenCelebi/UNO_ERP`.
> 2. Ensure all specifications and acceptance criteria are turn-key ready for implementation in your dedicated development session.
