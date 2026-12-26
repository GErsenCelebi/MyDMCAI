# RateHawk B2B Hotel Sourcing, Itinerary-to-Tour Instantiation & Two-Stage Booking Architecture

**Document Title:** Enterprise Architecture: Pure RateHawk B2B Hotel Sourcing, Automated Itinerary-to-Tour Instantiation, and HIL/Copilot-Gated Pre-Booking & Hard-Booking Workflows  
**Target Systems:** Uno ERP (`Uno_API` & `Uno_CRM`), Itinerary Copilot Agent, RateHawk B2B API v3 (Emerging Travel Group), POHODA Accounting  
**Document Locations:**
- Primary: `C:\Ersen\Projects_2025\Codex\UNO_ERP\RateHawk_Integration\RATEHAWK_HOTEL_BOOKING_INTEGRATION_ARCHITECTURE.md`
- Solution Mirror: `C:\Ersen\Projects_2025\Uno_ERP\docs\RATEHAWK_HOTEL_BOOKING_INTEGRATION_ARCHITECTURE.md`  
**Participating Teams:**
- **Scrum Team Simulator:** `DeliveryOrchestrator`, `ProductOwner`, `TechLead`, `BusinessAnalyst`, `FrontendLeadDeveloper`, `FSDeveloper`, `QAManager`, `E2ETestManager`
- **AI Engineering Team:** `@01-AI_team` (`ProductManager`, `AIEngineer`, `AIOps`, `DataScientist`, `RAG_Implementation_agent`)  
**Status:** HISTORICAL RATEHAWK B2B HARD-BOOKING SPECIFICATION — SUPERSEDED AT SOFT-BOOKING STAGE BY `v2.5 / SPRINT 16` (`DATAFORSEO` + `MASTER DATA` + `AI DAILY PLAN MANAGER`)  
**Date:** November 4, 2026 *(Updated December 13, 2026)*  

> [!IMPORTANT]
> **Architectural Supersession Notice (`v2.5` & `Sprint 16` — `2026-12-13`):**
> 1. **Soft-Booking Hotel Pricing (`Epic #161`):** Itinerary-stage Soft-Booking no longer depends on RateHawk API keys. Operators use either **`[✓] Use Existing Master Data Hotels Only (Metadata)`** (`[dbo].[Hotels]`, `0` external HTTP calls) or **`DataForSEO` Live Google Hotels API** (`POST /v3/business_data/google/hotel_searches/live`, `24h` cached in `[dbo].[Uno_DistributedCache]`, encrypted in `[dbo].[IntegrationProviderSettings]`). See [USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md](./USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md) and [SETUP_GUIDE_SOFT_BOOKING_HOTEL_PROVIDERS.md](./SETUP_GUIDE_SOFT_BOOKING_HOTEL_PROVIDERS.md).
> 2. **AI Daily Plan Manager (`RoutePlanTemplates` & `TourDailyPlans`):** Operational day-by-day `Parkur` & `Program` schedules on Tours are managed via `Select from Itinerary` and `Route-Guide Daily Plan` with **`0` `TourServices` mutations**. See [USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md](./USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md).
> 3. **RateHawk B2B Hard-Booking Isolation (`Epic #158`):** RateHawk ETG v3 transactional endpoints (`/hotel/prebook/` → `/order/booking/finish/`) remain strictly isolated to **Operational Tours** behind runtime feature flag **`RateHawkLiveHardBooking = false`** (Safety Lock ON by default).

---

## 1. Executive Summary & Core Architectural Directives

Following executive design review and operational requirements, the hotel sourcing and booking engine operates under four non-negotiable architectural mandates:

1. **Pure RateHawk B2B Sourcing (No Local DB Fallback):**
   - The secondary local database search fallback (`UnoDbContext.Hotels`) is **completely eliminated**.
   - No external or static hotel tables are accepted for pricing or inventory.
   - If an exact hotel match is unavailable, the AI Sourcing Engine executes a **90% similarity search exclusively via RateHawk B2B API** (relaxing geo-coordinates within 3–5 km, searching alternative properties in the same district, or comparing equivalent star rating/amenity tiers within RateHawk's live live region index).
2. **Zero Booking During Itinerary Preparation:**
   - The Itinerary phase (`ProjectItinerary`) is strictly an operational planning, route design, and financial quotation environment.
   - **No RateHawk holds, no pre-books, and zero live reservations are created while working on an itinerary.** All pricing displayed in itineraries represents live informational quotes.
3. **Automated "Save Itinerary as Tour" Engine:**
   - A dedicated workflow converts a planned `ProjectItinerary` into an official `Tour` record under the selected `Project`.
   - The tour instantiation copies destination schedules and automatically spawns unreserved hotel line items in `TourServices` (`ServiceCategoryId = 1`, `BookingStatus = "Quoted"`).
4. **Two-Stage Human-In-The-Loop (HIL) & AI Copilot Booking on Tours:**
   - Real reservations occur **only on the Tour level**, never on the itinerary.
   - **Stage 1 &mdash; Pre-Booking (Rate Lock & Inventory Hold):** Triggers RateHawk `/hotel/prebook/` to lock live rates and inventory for 20–30 minutes, gated by **HIL modal approval** or **Co-Pilot chat approval**.
   - **Stage 2 &mdash; Hard-Booking (Final Binding Commitment):** Executes RateHawk `/hotel/order/booking/form/` and `/finish/`, binds guest names/rooming lists, confirms charges against DMC credit balance, and downloads vouchers, strictly gated by **HIL modal approval** or **Co-Pilot chat approval**.

---

## 2. Multi-Agent Scrum Team & AI Team Deliberation

### 🎭 Delivery Orchestrator
> *"This revision establishes clean boundaries between planning and financial liability. Keeping the itinerary 100% booking-free prevents ghost allocations and API rate expirations. Shifting Pre-Book and Hard-Book exclusively to the Tour with explicit HIL or Copilot checkpoints provides bulletproof risk management."*

### 👔 Product Owner
> *"Commercial simplicity is preserved. An operator designs an itinerary, selects 3★ or 4★ hotel concepts, and saves it as a Tour under Project 5063. When the tour date approaches or the agency pays the tour deposit, the operator clicks 'Pre-Book' or tells Copilot 'Lock hotel rates for Tour 5051'. Once the rooming list is finalized, a second approval executes the Hard-Book."*

### 🏛️ Tech Lead
> *"We will strip out the `QueryUnoDbFallbackHotelsAsync` method from `RateHawkHotelService.cs`. Hotel searches will strictly query RateHawk B2B v3 endpoints. For fuzzy matching, `@01-AI_team` algorithms will re-query RateHawk with relaxed parameters (radius and star range). For the booking state machine on `TourService`, we introduce enum `HotelBookingStatus { Quoted = 0, PreBooked = 1, HardBooked = 2, Cancelled = 3 }`."*

### 🤖 @01-AI_team (`ProductManager` & `AIEngineer`)
> *"We will enhance both the UI and the AI Copilot (`AIChatDrawer`). The operator can execute HIL approvals in two ways:*
> *1. Traditional web modal with breakdown tables and 'Approve' button.*
> *2. Natural language via Copilot: 'Copilot, pre-book hotels for Tour TUR-PRJ5063-01' &rarr; Copilot displays an interactive confirmation card with cancellation cutoff and price drift &rarr; Operator clicks 'Confirm in Chat' or replies 'Yes'."*

### 💻 Frontend Lead Developer
> *"We will add two primary UI components:*
> *1. An explicit 'Save as Tour' action in the Itinerary header/card.*
> *2. A new 'Hotel Booking & Allotments' manager tab inside `TourDetailsPage.tsx` with live status badges (`Quoted`, `Pre-Booked [Expires in 18m]`, `Hard-Booked [PNR: 89412]`)."*

### 🛡️ QA Manager & E2E Test Manager
> *"Our Playwright E2E suite (`tests/e2e/test_ratehawk_tour_booking_lifecycle.py`) will validate the exact chain: Itinerary creation (assert 0 RateHawk orders) &rarr; Convert to Tour &rarr; Copilot/UI Pre-book (assert `book_hash` stored & 20m timer active) &rarr; Copilot/UI Hard-book (assert PNR and voucher received)."*

---

## 3. RateHawk B2B Production Setup & Authentication

### 3.1 Partner Portal Reference
- **Partner Account Email:** `evren@uno-dmc.cz`
- **Partner Account Password:** *(Stored exclusively in secure administrator secret vault — never stored in markdown or source control)*
- **Partner Portal:** `https://www.ratehawk.com/` (Emerging Travel Group Extranet)

### 3.2 Obtaining Programmatic API Keys
RateHawk API v3 communicates over HTTPS using **HTTP Basic Authentication**:
$$\text{Authorization: Basic } \text{Base64}(\text{API\_KEY\_ID} : \text{API\_KEY})$$

1. Log in to `https://www.ratehawk.com/` with the credentials above.
2. Open **Company Settings &rarr; API & B2B Integration**.
3. Generate/retrieve:
   - `RATEHAWK_KEY_ID`: Numerical or UUID identifier.
   - `RATEHAWK_API_KEY`: Secret alphanumeric authentication token.
   - `RATEHAWK_BASE_URL`: `https://api.ratehawk.com/api/b2b/v3` (Production).

---

## 4. Pure RateHawk Hotel Sourcing & 90% AI Similarity Engine

### 4.1 Elimination of Local DB Fallback
All code paths querying `UnoDbContext.Hotels` for fallback rates are deprecated and removed. RateHawk is the **exclusive, single source of truth** for all hotel availability, rates, and policies.

### 4.2 RateHawk 90% AI Similarity Search Strategy
When an exact hotel match (e.g., requested specific property or exact room quota) is unavailable in RateHawk for a destination city:

```mermaid
flowchart TD
    Req["Search Request (City, Dates, Star, Target Hotel)"] --> RHExact["RateHawk Query 1: Exact Match (Hotel ID / Explicit Name)"]
    RHExact -- "Available & Quota Met" --> ReturnResult["Return Exact RateHawk Hotel Options"]
    
    RHExact -- "Sold Out / No Inventory" --> AISimilarity["AI 90% Similarity Engine Triggered (RateHawk Only)"]
    
    AISimilarity --> Step1["Step A: RateHawk Geo-Radius Search (3-5 km around target coordinates)"]
    AISimilarity --> Step2["Step B: RateHawk Star & Amenity Filtering (Same star rating, Breakfast included)"]
    AISimilarity --> Step3["Step C: RateHawk High-Allotment Ranking (Sufficient rooms for Pax)"]
    
    Step1 & Step2 & Step3 --> RHAltQuery["RateHawk Query 2: POST /search/serp/geo/ or /region/"]
    RHAltQuery --> RankTop3["Rank Top 3 Nearest RateHawk Properties (Similarity >= 90%)"]
    RankTop3 --> DisplayFlag["Return with Flag: '90% RateHawk Alternative Match'"]
```

1. **Geo-Proximity Expansion:** Queries `POST /search/serp/geo/` centered on the target hotel or historic center within a $3.0\text{ km}$ to $5.0\text{ km}$ radius.
2. **Quality Tier Equivalency:** Restricts results strictly to properties matching the itinerary's specified star rating (e.g., 4-star) and board type (`BB - Bed & Breakfast`).
3. **Allotment Verification:** Ensures the candidate property has sufficient live room allotment for the group (`allotment >= roomsNeeded`).
4. **Transparency:** Marked in the API response and UI with:
   `Provenance: "RateHawk Live API (90% Similarity Match - Nearest 4★ Property: 1.2 km away)"`.

---

## 5. End-to-End 4-Phase System Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Phase1_Itinerary : Operator creates Itinerary in Project

    state Phase1_Itinerary {
        [*] --> DraftItinerary : Define Cities, Days, Pax
        DraftItinerary --> LiveRateHawkQuery : Query Live Rates (RateHawk Only)
        LiveRateHawkQuery --> DisplayQuotes : 3★ & 4★ Cost Estimates
        note right of DisplayQuotes : STRICTLY NO BOOKING OR HOLDS PLACED
    }

    Phase1_Itinerary --> Phase2_SaveAsTour : Operator / Copilot clicks "Save as Tour"

    state Phase2_SaveAsTour {
        [*] --> CreateTourRecord : INSERT into Tours (TourCode, Dates, Pax)
        CreateTourRecord --> CreateTourServices : INSERT TourServices (Category: Hotel, Status: Quoted)
        CreateTourServices --> LinkItinerary : Update Itinerary (Status: ConvertedToTour)
    }

    Phase2_SaveAsTour --> Phase3_PreBook : Operator / Copilot initiates Pre-Booking on Tour

    state Phase3_PreBook {
        [*] --> CallRHPrebook : Call RateHawk /hotel/prebook/
        CallRHPrebook --> HIL_Gate1 : Present Rate Lock & Cancellation Terms
        HIL_Gate1 --> ApprovePrebook : HIL Web Modal or Copilot "Confirm"
        ApprovePrebook --> LockTimer : book_hash active (20 min window)
        LockTimer --> TourServicePrebooked : TourService Status = "Pre-Booked"
    }

    Phase3_PreBook --> Phase4_HardBook : Operator / Copilot initiates Hard-Booking on Tour

    state Phase4_HardBook {
        [*] --> InputRoomingList : Enter Lead Guests / Rooming List
        InputRoomingList --> HIL_Gate2 : Review Final Price & Binding Terms
        HIL_Gate2 --> ApproveHardBook : HIL Web Modal or Copilot "Confirm"
        ApproveHardBook --> ExecuteBooking : POST /hotel/order/booking/form/ & finish/
        ExecuteBooking --> PollStatus : Poll /finish/status/ until OK
        PollStatus --> FinalizeTour : Store OrderId, PNR & Voucher URL
        FinalizeTour --> TourServiceHardBooked : TourService Status = "Hard-Booked"
    }

    Phase4_HardBook --> [*] : Tour Fully Operational & AP Invoice Ready
```

---

## 6. Detailed Phase Specifications

### Phase 1: Itinerary Generation & Hotel Quotation (Strictly No Booking)
* **Target Entity:** `ProjectItinerary` (Database table: `ProjectItineraries`).
* **Operational Scope:**
  - Operator defines itinerary route (e.g., Budapest &rarr; Vienna &rarr; Prague) under a selected Project.
  - Queries live rates using `RateHawkHotelService.SearchHotelsAsync` (pure RateHawk API).
  - Calculates estimated net cost per pax, target sell price, and gross margin percentage.
  - Produces dual-tier variants: Option A (3★) and Option B (4★).
* **Guarantees:**
  - **Zero RateHawk orders created.**
  - **Zero room holds or pre-book tokens locked.**
  - If hotel rates change before the itinerary is saved, the itinerary can simply be re-quoted on demand.

---

### Phase 2: Save Itinerary as Tour (Under Selected Project)
* **Trigger:**
  - UI Button: **"Save Itinerary as Tour"** on the Itinerary View.
  - Or AI Copilot command: *"Save Itinerary ITN-BVP-01 as a Tour under Project 5063"*.
* **Backend Endpoint:**
  - `POST /api/projectitineraries/{id}/save-as-tour`
  - Request Payload:
    ```json
    {
      "projectId": 5063,
      "tourStartDate": "2026-08-10",
      "pax": 32,
      "selectedVariant": "variant-4star",
      "tourName": "Central Europe Imperial Circuit 8D/7N"
    }
    ```
* **Database Execution (Single Transaction):**
  1. **Generate Tour Code:** `TUR-PRJ5063-{Seq:D2}` (e.g., `TUR-PRJ5063-04`).
  2. **Insert `Tour` Record:**
     - `ProjectId`: 5063
     - `TourCode`: `TUR-PRJ5063-04`
     - `Destination`: `Budapest → Vienna → Prague`
     - `ArrivalDate`: `2026-08-10`, `EndDate`: `2026-08-17`
     - `Pax`: 32 (Adults: 32)
     - `TourStatusId`: 1 (Draft / In Planning)
  3. **Insert Hotel `TourServices`:**
     - For each overnight city leg in the selected variant (e.g., Budapest 2 Nights, Vienna 2 Nights, Prague 3 Nights):
       - `TourId`: Generated `Tour.Id`
       - `ServiceCategoryId`: 1 (Accommodation / Hotel)
       - `VendorId`: ID of RateHawk / ETG supplier
       - `Description`: e.g. `Mercure Budapest Korona (4★, 16x Twin BB) - RateHawk Quoted`
       - `Quantity`: 16 rooms $\times$ 2 nights = 32 room-nights
       - `UnitPrice`: Quoted RateHawk nightly rate (e.g. €118.00)
       - `TotalAmount` (AP Expense): €3,776.00 (`IsRevenue = false`)
       - `RevenueAmount` (AR Sell): €4,720.00 (`IsRevenue = true`, 20% margin)
       - `BookingStatus`: `"Quoted"` (Unreserved)
       - `StartDate` / `EndDate`: Leg check-in and check-out dates
  4. **Update `ProjectItinerary`:**
     - Sets `Status = "ConvertedToTour"`
     - Sets `LinkedTourId = tour.Id`

---

### Phase 3: Tour Pre-Booking Pipeline (Rate Lock & Inventory Hold)
* **Trigger:**
  - On the Tour screen: Click **"Pre-Book Hotels"** in the Hotel Management tab.
  - Or via AI Copilot: *"Copilot, pre-book hotels for Tour TUR-PRJ5063-04"*.
* **RateHawk Endpoint Called:**
  - `POST /hotel/prebook/` with the hotel's `match_hash`.
* **RateHawk Response:**
  - `book_hash`: Active rate lock token (valid for 20–30 minutes).
  - `price_changed`: Boolean (`true` if rate drifted, `false` if unchanged).
  - `cancellation_policy`: Exact penalty deadlines and free cancellation cutoff.
* **HIL & AI Copilot Approval Gate (Gate 1):**

````carousel
```markdown
### 🛡️ Human-In-The-Loop Approval Modal: Pre-Book Rate Lock
**Tour:** TUR-PRJ5063-04 | **Project:** Orta Avrupa (5063) | **Pax:** 32 (16 Rooms)

| City & Hotel | Quoted Rate | Live Verified Rate | Price Drift | Free Cancellation Until |
| :--- | :--- | :--- | :--- | :--- |
| **Budapest:** Mercure Korona (4★) | €118.00 / nt | €118.00 / nt | €0.00 (0%) | 2026-08-01 23:59 UTC |
| **Vienna:** Austria Trend Savoyen (4★) | €145.00 / nt | €145.00 / nt | €0.00 (0%) | 2026-08-03 23:59 UTC |
| **Prague:** NH Prague City (4★) | €124.00 / nt | €126.00 / nt | +€2.00 (+1.6%) | 2026-08-05 23:59 UTC |

**Total Estimated Cost:** €12,512.00 (Variance: +€96.00)  
**Rate Lock Window:** Inventory and rates will be locked for **25 minutes**.

[ Decline / Abort ]                                [ ✅ Approve Pre-Booking ]
```
<!-- slide -->
```markdown
### 🤖 AI Copilot Interactive Approval: Pre-Book Rate Lock
**Copilot Prompt in `AIChatDrawer`:**
> "I have validated live rates with RateHawk for Tour **TUR-PRJ5063-04**.
> - **Budapest & Vienna:** Exact rate match (€0 slippage).
> - **Prague:** Slight rate adjustment of +€2/room-night (€96 total variance).
> - **Free Cancellation:** All properties free of penalty until **August 1, 2026**.
> 
> Would you like me to lock these rates now? The lock is valid for 25 minutes."

[ ❌ Reject ]                                     [ 🔒 Confirm & Lock Rates ]
```
````

* **Upon Approval:**
  - Updates each `TourService`:
    - `BookingStatus = "Pre-Booked"`
    - `RateHawkBookHash = book_hash`
    - `PreBookExpiresAt = DateTime.UtcNow.AddMinutes(25)`
    - `FreeCancellationDeadline = parsedDeadline`

---

### Phase 4: Tour Hard-Booking Pipeline (Final Binding Reservation)
* **Prerequisites:**
  - Status is `Pre-Booked` (or within active `book_hash` window).
  - Lead passenger names or preliminary rooming list entered.
  - Sufficient RateHawk credit balance.
* **Trigger:**
  - On the Tour screen: Click **"Execute Hard-Booking"**.
  - Or via AI Copilot: *"Copilot, execute hard-booking for Tour TUR-PRJ5063-04"*.
* **HIL & AI Copilot Approval Gate (Gate 2):**

````carousel
```markdown
### ⚠️ Human-In-The-Loop Binding Approval: Execute Hard-Booking
**WARNING:** This action is a binding commercial contract. Funds will be deducted from your RateHawk B2B credit line.

* **Tour:** TUR-PRJ5063-04 (Orta Avrupa BVP)
* **Total Net Payable:** **€12,512.00 EUR**
* **DMC Available Credit Balance:** €48,250.00 EUR (Sufficient)
* **Rooming List:** 16 Twin Rooms allocated (Lead Guest: *Mehmet Yilmaz*)
* **Cancellation Terms:** Free cancellation until **Aug 1, 2026**. After cutoff: 100% penalty (€12,512.00).

[ Cancel ]                                         [ 💳 Confirm & Hard-Book ]
```
<!-- slide -->
```markdown
### 🤖 AI Copilot Interactive Approval: Hard-Booking
**Copilot Prompt in `AIChatDrawer`:**
> "Ready to finalize hard-booking with RateHawk for **TUR-PRJ5063-04**.
> - Total cost of **€12,512.00** will be charged to your B2B credit limit.
> - Lead passenger is confirmed as **Mehmet Yilmaz**.
> - Rate includes **Free Cancellation until August 1, 2026**.
> 
> Please confirm to transmit the reservation to Emerging Travel Group."

[ ❌ Abort Booking ]                              [ 🚀 Confirm Hard-Booking ]
```
````

* **Execution Pipeline:**
  1. `POST /hotel/order/booking/form/` (Guest names, rooming distribution, meal plan).
  2. `POST /hotel/order/booking/finish/` (initiates live supplier confirmation).
  3. Asynchronous status poller queries `POST /hotel/order/booking/finish/status/` every 3 seconds (max 60s) until `"status": "ok"`.
  4. Calls `POST /hotel/order/info/` to retrieve:
     - RateHawk Order ID (e.g. `9845210`)
     - Hotel Confirmation PNR (e.g. `MERC-BUD-7821`)
     - PDF Voucher Download URL.
  5. **Persistence on `TourService` & Active Storage:**
     - `BookingStatus = "Hard-Booked"`
     - `SupplierConfirmationNumber = "MERC-BUD-7821"`
     - `RateHawkOrderId = 9845210`
     - `VoucherUrl = "https://ratehawk.com/api/b2b/v3/voucher/9845210.pdf"`
     - **Storage Sync:** The downloaded PDF voucher is automatically saved into `{ProjectCode}/{TourCode}/Invoice/Voucher_RateHawk_9845210.pdf` via the active environment storage provider (`LocalStorageService` on Local Disk, or `GoogleDriveStorageService` on Production).
  6. **Tour Status Update:**
     - Updates `Tour.TourStatusId = 2` (Confirmed / Booked).
     - Automatically logs AP liabilities for POHODA invoice reconciliation.

---

## 7. Data Model Schema Updates

### 7.1 `TourService.cs` Schema Additions
To track the multi-stage booking lifecycle and RateHawk metadata, the following additive nullable fields are introduced to `TourServices`:

```csharp
public enum HotelBookingStatus
{
    Quoted = 0,         // Unreserved quote from Itinerary
    PreBooked = 1,      // Rate locked via /hotel/prebook/ (20-30 min window)
    HardBooked = 2,     // Binding reservation confirmed with PNR and Order ID
    Cancelled = 3       // Cancelled with RateHawk
}

// In TourService.cs:
public HotelBookingStatus BookingStatus { get; set; } = HotelBookingStatus.Quoted;
public string? RateHawkHotelId { get; set; }
public string? RateHawkBookHash { get; set; }
public DateTime? PreBookExpiresAt { get; set; }
public int? RateHawkOrderId { get; set; }
public string? SupplierConfirmationNumber { get; set; } // Hotel PNR
public string? VoucherUrl { get; set; }
public DateTime? FreeCancellationDeadline { get; set; }
public bool IsNonRefundable { get; set; } = false;
```

### 7.2 `ProjectItinerary.cs` Schema Additions
```csharp
// In ProjectItinerary.cs:
public int? LinkedTourId { get; set; } // Populated when saved as a Tour
[JsonIgnore]
public Tour? LinkedTour { get; set; }
```

---

## 8. Proposed GitHub Work Item Backlog (11 Stories)

Following strict UI and API separation:

```
[FEATURE]: RateHawk B2B Hotel Sourcing, Itinerary-to-Tour Engine & Two-Stage HIL Booking
 ├── [Backend]    US-RH-01: Pure RateHawk B2B API Client Service (No Local DB Fallback)
 ├── [Backend]    US-RH-02: RateHawk Multi-Leg Hotel Search & 90% AI Similarity Sourcing API
 ├── [Backend]    US-RH-03: "Save Itinerary as Tour" Core Instantiation Engine & TourServices Spawner
 ├── [Backend]    US-RH-04: RateHawk Pre-Booking API, Rate Lock & Cancellation Policy Extractor
 ├── [Backend]    US-RH-05: RateHawk Hard-Booking Pipeline, Async Poller & Voucher Generator
 ├── [Frontend]   US-RH-06: Itinerary "Save as Tour" Action & Configuration Modal
 ├── [Frontend]   US-RH-07: Tour Details "Hotel Booking & Allotment Manager" Tab
 ├── [Frontend]   US-RH-08: HIL Approval Modals for Pre-Booking & Hard-Booking Workflows
 ├── [@01-AI_team] US-RH-09: AI Copilot Interactive Pre-Book & Hard-Book Approval Dialogs
 ├── [Backend]    US-RH-10: POHODA AP Supplier Matching for RateHawk Hotel Invoices
 └── [QA/E2E]     US-RH-11: Playwright E2E Test Suite for Complete Itinerary-to-Hard-Book Lifecycle
```

### Detailed Stories Summary

#### Story 1: `[Backend]` US-RH-01: Pure RateHawk API Client Service
- Purge `QueryUnoDbFallbackHotelsAsync` and static DB lookups.
- Implement `RateHawkClientService.cs` with HTTP Basic Auth (`<KEY_ID>:<API_KEY>`).
- Endpoint: `GET /api/ratehawk/account-status` (Credit balance, environment: Sandbox/Production).

#### Story 2: `[Backend]` US-RH-02: Multi-Leg Hotel Search & 90% AI Similarity Engine
- Endpoint: `POST /api/ratehawk/search-itinerary`.
- Queries RateHawk B2B region/geo endpoints for all itinerary overnight cities.
- Injects 90% geo-radius similarity search if exact property has zero quota.

#### Story 3: `[Backend]` US-RH-03: "Save Itinerary as Tour" Instantiation Engine
- Endpoint: `POST /api/projectitineraries/{id}/save-as-tour`.
- Instantiates `Tour` record under `ProjectId`.
- Spawns unreserved `TourServices` (`BookingStatus = "Quoted"`) with estimated AP expenses and AR revenues.
- Links `ProjectItinerary.LinkedTourId`.

#### Story 4: `[Backend]` US-RH-04: RateHawk Pre-Booking API & Rate Lock
- Endpoint: `POST /api/tours/{tourId}/hotels/{serviceId}/prebook`.
- Calls RateHawk `/hotel/prebook/`, returns `book_hash`, expiry timer, and cancellation deadline.
- Updates `TourService.BookingStatus = "PreBooked"`.

#### Story 5: `[Backend]` US-RH-05: RateHawk Hard-Booking Pipeline & Async Poller
- Endpoint: `POST /api/tours/{tourId}/hotels/{serviceId}/hard-book`.
- Calls RateHawk `/hotel/order/booking/form/` and `/finish/`.
- Background status poller checks `/finish/status/` until `ok`.
- Saves `RateHawkOrderId`, hotel PNR, and PDF voucher link.

#### Story 6: `[Frontend]` US-RH-06: Itinerary "Save as Tour" Action Modal
- In `ProjectItinerariesView.tsx`, add primary action button *"Save as Tour"*.
- Modal allows selecting start date, pax count, and 3★ vs 4★ package variant.
- Navigates seamlessly to the newly instantiated Tour upon creation.

#### Story 7: `[Frontend]` US-RH-07: Tour Details Hotel Manager Tab
- In `TourDetailsPage.tsx`, add *"Hotels & Accommodations"* manager.
- Displays cards for each hotel leg with live status chips: `Quoted (Unreserved)`, `Pre-Booked (Rate Locked)`, `Hard-Booked (Confirmed)`.
- Displays RateHawk Order ID and direct "Download Voucher" PDF button.

#### Story 8: `[Frontend]` US-RH-08: HIL Approval Modals (Pre-Book & Hard-Book)
- **Modal 1 (Pre-Book):** Displays rate drift, 25-minute countdown, and cancellation policy milestones.
- **Modal 2 (Hard-Book):** Binding contract confirmation, lead guest selection, credit line charge summary, and two-step confirmation toggle.

#### Story 9: `[@01-AI_team]` US-RH-09: AI Copilot Interactive Approval Dialogs
- Add Copilot intent handlers in `AIChatDrawer.tsx`:
  - *"Pre-book hotels for Tour {Code}"* &rarr; Renders Pre-Book confirmation card.
  - *"Hard-book hotels for Tour {Code}"* &rarr; Renders Hard-Book confirmation card.
- Allows operators to approve or abort bookings entirely within the Copilot chat stream.

#### Story 10: `[Backend]` US-RH-10: POHODA AP Supplier Matching for RateHawk
- Match incoming RateHawk monthly invoices (`receivedInvoice`) against `TourServices` using `RateHawkOrderId`.
- Export reconciled hotel liabilities to POHODA XML format.

#### Story 11: `[QA/E2E]` US-RH-11: Automated Playwright E2E Suite
- File: `tests/e2e/test_ratehawk_tour_booking_lifecycle.py` (Rule 5 compliance).
- Complete lifecycle test: Itinerary generation &rarr; Assert 0 bookings &rarr; Convert to Tour &rarr; HIL Pre-Book &rarr; HIL Hard-Book &rarr; Verify PNR, voucher, and `TourService` record persistence.

---

## 9. Next Steps & Human-In-The-Loop (HIL) Decision Gate

> [!IMPORTANT]
> **Human-In-The-Loop Approval Gate**:
> This document incorporates all your directives:
> 1. Removal of local DB search fallback (strictly RateHawk 90% AI similarity).
> 2. Zero booking on itineraries (pure planning and quotation).
> 3. Automated "Save Itinerary as Tour" engine.
> 4. Two-stage Pre-Booking and Hard-Booking on Tours with HIL and AI Copilot approval gates.
> 
> Per your instructions, no issues have been posted to GitHub yet. Once you grant **HIL approval**, we will push the Feature Epic and 11 child User Stories directly to GitHub Project #6.
