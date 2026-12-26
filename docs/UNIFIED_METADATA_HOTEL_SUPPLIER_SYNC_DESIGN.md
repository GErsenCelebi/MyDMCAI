# Unified Metadata Hotel Catalog Sync (`RH` / `DFS` / `Contracted`) & Manual Itinerary Selection — Sprint 17 Blueprint

**Prepared by:** `@NebukadnezzarTeam`, `@Enterprise-DAI` (`@01-AI_team`), and `@QuantumAI`  
**Target Iteration:** **`Sprint 17 (Next Sprint — Ready)`** (`GErsenCelebi/UNO_ERP` Issues `#167`–`#170`, mirrored into `GErsenCelebi/MyDMCAI` `#21`)  
**Feature Flag:** `MetadataHotelCatalog_SupplierSync` (Default: `true` for read/badges & manual region sync; optional background 30-day schedule toggle)

> [!IMPORTANT]
> **Single Unified Metadata Rule:** All hotels — directly contracted DMC properties, **DataForSEO (`DFS`)** regional hotels, and **RateHawk (`RH`)** properties — reside in **one single `[dbo].[Hotels]` Metadata table** (`Master Data → Hotels`), distinguished by explicit source flags/badges (`CONTRACTED`, `DFS`, `RH`, `CONTRACTED+RH`, etc.) and persistent supplier IDs (`RateHawkHid`, `DataForSeoHotelId`).

---

## 1. End-to-End Architecture & Lifecycle Flow

```mermaid
flowchart LR
    subgraph Suppliers ["1. Regional Supplier Feeds"]
        DFS["DataForSEO Google Hotels\n• Passive Soft-Booking Harvest\n• 1-Click Regional Prefetch\n• Optional 30d Refresh"]
        RH["RateHawk ETG v3\n• /hotel/info/incremental_dump\n• /search/serp/region\n• Filtered to 3★–5★ Touring Cities"]
    end

    subgraph UnifiedMetadata ["2. Unified Master Data ([dbo].[Hotels])"]
        SYNC["IMetadataHotelCatalogSyncService\n• De-dup by Supplier ID or\n  (City + FoldedName + Stars)\n• Protects HasDirectContract Rates"]
        DB[("[dbo].[Hotels]\n• Badges: CONTRACTED | RH | DFS\n• RateHawkHid & DataForSeoHotelId\n• Benchmark Room & Pax Rates")]
    end

    subgraph ManualAndTour ["3. Manual Itinerary ➔ Supplier Booking"]
        MIT["Project → Itineraries (Manual / Edit)\n• Unified City + Star + Badge Picker\n• Instant <5ms Metadata Autocomplete\n• Optional '⚡ Refresh Live Rate'"]
        TS["Tour → Services (Booking Stage)\n• Carries HotelId + RateHawkHid\n• 1-Click 'Book via RateHawk' or\n  Direct Contract Reservation"]
    end

    DFS --> SYNC
    RH --> SYNC
    SYNC --> DB
    DB --> MIT --> TS
```

---

## 2. Additive `[dbo].[Hotels]` Schema Extension (100% Backward-Compatible)

All existing `HotelId` foreign keys across `TourServices`, `ProjectItineraries`, and `MasterDataHotelPriceProvider` remain untouched while `[dbo].[Hotels]` gains supplier provenance and regional indexing columns:

| Column | Type | Default | Purpose |
| :--- | :--- | :---: | :--- |
| `SupplierSource` | `nvarchar(30)` | `'CONTRACTED'` | Primary badge code: `'CONTRACTED'`, `'DFS'`, `'RH'`, `'RH_DFS'`, `'CONTRACTED_RH'`, `'CONTRACTED_DFS'` |
| `HasDirectContract` | `bit` | `1` *(for existing rows)* | **Rate Shield:** When `1`, supplier sync attaches `RH`/`DFS` IDs & benchmark reference without overwriting negotiated `Single/Double/Twin/Triple` contract rates |
| `IsRateHawkSynced` | `bit` | `0` | Renders the **`[RH]`** badge in Master Data, Manual Itinerary, and Tour Services pickers |
| `IsDataForSeoSynced` | `bit` | `0` | Renders the **`[DFS]`** badge in Master Data, Manual Itinerary, and Tour Services pickers |
| `RateHawkHid` | `bigint NULL` | `NULL` | Exact RateHawk ETG v3 numeric `hid` used by `/search/serp/hotels/` and `RateHawkHardBookingModal` |
| `RateHawkHotelSlug` | `nvarchar(180) NULL` | `NULL` | RateHawk string hotel identifier (`id`) for deep-linking & static info lookup |
| `DataForSeoHotelId` | `nvarchar(120) NULL` | `NULL` | Persistent Google/DataForSEO `hotel_identifier` (`ChgI...`) for live `hotel_info/live/advanced` rate refresh |
| `CityNormalized` | `nvarchar(100) NULL` | `NULL` | Indexed normalized city key (e.g., `seville`, `prague`, `vienna`) for `< 5 ms` regional filtering |
| `CountryCode` | `nvarchar(10) NULL` | `NULL` | ISO-2 country code (`CZ`, `AT`, `HU`, `ES`, `IT`, `GB`, `DK`, ...) |
| `RegionCode` | `nvarchar(60) NULL` | `NULL` | Maps directly to `EuTourCorridorOntology.json` macro-regions (`IBERIA`, `CENTRAL_EUROPE`, `NORDICS_UK`, ...) |
| `ReviewScore` | `decimal(4,2) NULL` | `NULL` | Guest review score (`0–10` normalized) displayed in manual selection cards |
| `LastBenchmarkDblRateEur` | `decimal(18,2) NULL` | `NULL` | Latest supplier DBL room/night EUR benchmark (`Single`/`Twin`/`Triple` auto-derived for non-contracted `RH`/`DFS` rows) |
| `LastSupplierSyncAtUtc` | `datetime2 NULL` | `NULL` | Timestamp of last `RH` or `DFS` regional sync / passive harvest |

---

## 3. Sync Mechanics & Contract-Rate Protection Rules

1. **Passive Harvesting (`€0` Extra API Cost):**
   - Whenever `DataForSeoGoogleHotelsProvider` or `RateHawkHotelService` executes a live city search during Soft-Booking, the background harvester upserts the returned `3★–5★` properties into `[dbo].[Hotels]` asynchronously.
2. **1-Click Regional Prefetch & Scheduled 30-Day Sync (`POST /api/hotels/supplier-sync`):**
   - Operators open **`Master Data → Hotels → 🔄 Fetch Supplier Hotels (RH / DFS)`**, select an **EU Region / Corridor** (or specific cities), choose star ratings (`3★`, `4★`, `5★`) and provider (`DataForSEO`, `RateHawk`, or `Both`), and sync top regional hotels directly into `[dbo].[Hotels]`.
   - Optional background hosted job refreshes regional catalogs every `30` days (`~$0.34` total across 85 EU touring cities on DataForSEO; free incremental dump on RateHawk).
3. **3-Tier De-Duplication & Contract Rate Shield:**
   - **Match Tier 1:** Exact `RateHawkHid` or `DataForSeoHotelId`.
   - **Match Tier 2:** Same `CityNormalized` + `StarRating` + folded hotel name similarity `>= 0.92`.
   - **Shield Invariant:** If a matched row has `HasDirectContract = 1`, its negotiated `SingleRoomRate` / `DoubleRoomRate` / `TwinRoomRate` / `TripleRoomRate` are **never overwritten** — only `RateHawkHid`, `DataForSeoHotelId`, `LastBenchmarkDblRateEur`, and the `RH` / `DFS` badge flags are enriched.

---

## 4. Manual Itinerary Selection & Downstream Supplier Booking Flow

1. **Master Data → Hotels (`Uno_CRM/src/app/master-data/page.tsx`):**
   - Filter bar pills: **`All Hotels`** | **`Contracted`** | **`RH (RateHawk)`** | **`DFS (DataForSEO)`** + City / Region / Star filters.
   - Visual badges on every row (`[Contracted]` Emerald, `[RH]` Amber, `[DFS]` Sky Blue) + Supplier ID chip + `🔄 Fetch Regional Hotels` modal.
2. **Manual Itinerary Builder (`Project → Itineraries → + New / Edit Manual Itinerary`):**
   - Day/Stop hotel dropdown queries `[dbo].[Hotels]` by overnight `City` + `StarRating`, displaying `[Contracted]`, `[RH]`, and `[DFS]` hotels together in one instant dropdown with nightly `Room` / `Pax` rates and review scores.
   - Optional **`⚡ Refresh Live Supplier Rate`** button beside any selected `RH` or `DFS` hotel fetches exact date pricing via its stored `RateHawkHid` or `DataForSeoHotelId`.
3. **Operational Booking (`Tour → Services`):**
   - Converting a Project Itinerary (or manually adding a hotel service on a Tour) binds `HotelId` + supplier reference (`RateHawkHid` / `DataForSeoHotelId`).
   - Clicking **`Book via RateHawk`** (`RateHawkHardBookingModal`, gated by `RateHawkLiveHardBooking`) immediately uses `Hotel.RateHawkHid` to pull live room-rate tokens and complete the supplier booking without re-searching by hotel name.

---

## 5. Sprint 17 (`Next Sprint — Ready`) Backlog Breakdown (`21 SP`)

| Issue | Layer & SP | Title | Assigned Team & Lead Agents |
| :---: | :---: | :--- | :--- |
| **`#167`** | **`[FEATURE]`**<br>`21 SP` *(Rollup)* | **Unified Metadata Hotel Catalog Sync (`RH` / `DFS` / `Contracted` Badges, Supplier IDs, Manual Itinerary Picker & Supplier Booking Continuity)** | `@NebukadnezzarTeam` & `@Enterprise-DAI`<br>`ProductOwner`, `TechLead`, `@AIEngineer` |
| **`#168`** | **`[Backend]`**<br>`8 SP` | **Additive `[dbo].[Hotels]` Supplier Columns (`RH`/`DFS` Flags & IDs), `IMetadataHotelCatalogSyncService` (Passive Harvest + Regional Prefetch + Contract Rate Shield) & Live Single-Hotel Rate Refresh API** | `@NebukadnezzarTeam` & `@Enterprise-DAI`<br>`FSDeveloper`, `TechLead`, `@AIEngineer` |
| **`#169`** | **`[Frontend]`**<br>`8 SP` | **Master Data Hotels `RH`/`DFS`/`Contracted` Badge Filters, `🔄 Fetch Regional Hotels` Modal, Manual Itinerary Unified Hotel Picker & `⚡ Refresh Live Rate` Action** | `@NebukadnezzarTeam`<br>`FrontendLeadDeveloper`, `FrontendDesigner` |
| **`#170`** | **`[QA]`**<br>`5 SP` | **xUnit De-Duplication & Contract-Rate-Shield Invariants + Playwright E2E (`tests/e2e/metadata-hotel-supplier-sync.spec.ts`)** | `@QuantumAI` & `@NebukadnezzarTeam`<br>`Test_Automation_Engineer`, `E2ETestManager`, `QAManager` |
