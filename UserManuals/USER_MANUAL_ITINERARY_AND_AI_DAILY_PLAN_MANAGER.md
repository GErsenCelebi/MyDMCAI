# UNO ERP v2.5 — Complete User Manual: Project Itineraries, EU Soft-Booking (`DataForSEO` / `Master Data`) & AI Daily Plan Manager

- **Platform:** UNO ERP (`v2.5` · Updated `2026-12-13`)
- **Co-Engineered & Audited By:** `@NebukadnezzarTeam`, `@Enterprise-DAI` (`@01-AI_team`), and `@QuantumAI`
- **Mirror Locations:**
  - `docs/USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md`
  - `UserManuals/USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md`
  - `UserManuals/Projects/04_Project_Itineraries_SoftBooking_and_RouteGuide_Import.md`
  - `UserManuals/Tours/07_AI_Daily_Plan_Manager_and_Operating_Itinerary_Guide.md`
- **Companion Visual Process Flows & Setup Guides:**
  - [PROCESS_FLOW_ITINERARY_AND_RATEHAWK_GUIDE.md](./PROCESS_FLOW_ITINERARY_AND_RATEHAWK_GUIDE.md)
  - [USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md](./USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md)
  - [SETUP_GUIDE_SOFT_BOOKING_HOTEL_PROVIDERS.md](./SETUP_GUIDE_SOFT_BOOKING_HOTEL_PROVIDERS.md)

---

## 1. Executive Overview — How Project Itineraries & AI Daily Plan Manager Work Together

UNO ERP separates **Commercial Quotation / Itinerary Design** from **Operational Tour Daily Schedules (`Parkur / Program`)** and **Financial Bookings (`TourServices`)** so sales, operations, and guides can move fast with **zero accidental supplier commitments or P&L mutations**:

```mermaid
flowchart LR
    subgraph Sources ["1. Input Channels (Zero Booking Risk)"]
        S1["🏨 EU Soft-Booking Wizard\n• [✓] Master Data Hotels Only\n• [ ] Live DataForSEO Google Hotels"]
        S2["📥 Route-Guide Importer\n• Multi-Sheet Excel / CSV\n• Poster (.jpg/.png) via Ollama Vision\n• PDF / Word (.docx)"]
        S3["✨ Manual / Preset Builder\n& Uno Smart Agent (📎 RFP)"]
    end

    subgraph ProjectLayer ["2. Project Itineraries ([dbo].[ProjectItineraries])"]
        PI["Reusable Project Itinerary Catalog\n• Day-by-Day DaysJson & Driving Hours\n• 3★ / 4★ Cost & Sell / Pax\n• -V2 Versioning & Primary Flag"]
    end

    subgraph TourLayer ["3. AI Daily Plan Manager ([dbo].[RoutePlanTemplates] & [dbo].[TourDailyPlans])"]
        DP1["Select from Itinerary\n(Same Project or All Projects\nAuto / Forward / Reversed)"]
        DP2["Route-Guide Batch Matcher\n(Exact / Reversed / Adapted ±1–2N\nMojibake & (VIE-BER) Override Guard)"]
        CAL["Tour Calendar & Operating Itinerary\n• Day Grid & Timeline Parkur Cards\n• Inline Pencil Edit (Manual Lock)\n• Export Tour Plan (PDF / PNG)"]
    end

    S1 --> PI
    S2 --> PI
    S3 --> PI
    S2 --> DP2
    PI -->|"Select from Itinerary\n(0 TourServices Mutated)"| DP1
    PI -->|"Instantiate / Save as Tour\n(Spawns Draft Tour + Quoted Hotels)"| TourOps["Operational Tour\nTab 3: Services (Quoted)"]
    DP1 --> CAL
    DP2 --> CAL
```

> [!IMPORTANT]
> **Hard Financial Isolation Guarantee (`tourServicesMutatedCount == 0`):**
> Applying or editing daily operational plans via the **AI Daily Plan Manager** (`Select from Itinerary`, `Route-Guide Daily Plan`, or inline day-card editing) writes **exclusively** to `[dbo].[RoutePlanTemplates]` and `[dbo].[TourDailyPlans]`. It **never** creates, edits, or deletes `[dbo].[TourServices]`, invoices, or `TourFinancialLedger` P&L totals.

---

## 2. All 5 Aligned UI Entry Points at a Glance

| Screen / Location | Exact UI Button / Control | Modal / Engine Opened | Primary Use Case |
| :--- | :--- | :--- | :--- |
| **1. Project Detail → `Itineraries` Tab**<br>`/projects/[id]` | • **`🏨 EU Soft-Booking (DataForSEO / Master Data)`**<br>• **`Import from Route Guide`**<br>• **`+ Add Itinerary`** | • `RateHawkSoftBookingWizard`<br>• `ImportProjectItineraryModal`<br>• Manual / Preset Editor | Price `3 × (3★ & 4★)` EU hotel matrices, import multi-sheet Excel/poster route guides with `-V2` versioning, or build custom brochures. |
| **2. Tour Detail → `Tab 2: Calendar`**<br>`/projects/[id]/tours/[tourId]` | • **`Select from Itinerary`**<br>• **`Route-Guide Daily Plan`**<br>• **Inline `✏️` Day-Card Edit**<br>• **`Export Tour Plan`** | • `TourItineraryDailyPlanModal`<br>• `RouteGuideUploadModal`<br>• Inline `Parkur` Editor<br>• `TourPlanExportModal` | Populate a Tour's dated `Day 1..Day N` `Parkur` & `Program` cards from an existing Itinerary or Route Guide without touching `TourServices`. |
| **3. Global Tour Calendar**<br>`/tour-calendar` | • **`Import Route-Guide`** *(top toolbar)* | `RouteGuideUploadModal` | Batch-match and populate daily plans across 160+ seasonal departures in one preview-and-confirm pass. |
| **4. Master Data Import Hub**<br>`/master-data` | • **Card `5. Project Itineraries` — `Open Wizard` / Drop Zone** | `ImportProjectItineraryModal` | Central drag-and-drop ingestion of `.xlsx`, `.csv`, `.jpeg`, `.png`, `.pdf`, or `.docx` route guides into any Project. |
| **5. Uno Smart Agent (AI Copilot)**<br>`AIChatDrawer` (any screen) | • **`Itinerary` Tab Action Pills:**<br>  `🏨 EU Soft-Booking Matrix` · `📥 Import Project Itineraries` · `🗺️ Route-Guide Daily Plans`<br>• **`📎` Paperclip Upload** | Auto-detects Route-Guide files and renders dual buttons:<br>• **`📥 Import as Project Itineraries`**<br>• **`🗺️ Open Route-Guide Daily Plans`** | Conversational EU route building, RFP ingestion, or instant 1-click routing of uploaded seasonal route workbooks. |

---

## 3. Project-Level Workflows (`/projects/[id]` → `Itineraries` Tab & `/master-data` Card 5)

### 3.1 Workflow A — EU Soft-Booking Matrix (`[✓] Master Data Only` vs. `Live DataForSEO Google Hotels`)
1. Open **`Projects → [Select Project] → Itineraries`** and click **`🏨 EU Soft-Booking (DataForSEO / Master Data)`**.
2. **Stage 1 — EU Route, Room Split & Provider Toggle:**
   - Enter a natural-language brief in any language (e.g., *"Andalusian tour 5 nights min 3 cities for 36 pax"* or *"Classic Italy 6 nights Rome Florence Venice"*).
   - Review/edit the proposed day-by-day EU cities (`20` macro-regions, `350+` cities, automatic `EC 561/2006` 45-min coach rest breaks, `Open-Jaw ⇄ Circular Loop`, `Seasonality Anchor`).
   - Review the statistical **`78% DBL / 16% TPL / 6% SGL`** room mix (`36 Pax → 14 DBL + 2 TPL + 2 SGL = 18 Rooms`) with automatic **Elastic `1 TPL → 1 DBL + 1 SGL` substitution** when 4★ city hotels have `0` triple rooms.
   - Choose your zero-risk pricing source:
     - **`[✓] Use Existing Master Data Hotels Only (Metadata)`:** Queries `[dbo].[Hotels]` exclusively (`0` external HTTP calls, `< 15 ms`, `€0.00` API cost).
     - **`[ ] Unchecked` (Live Market Mode):** Queries **`DataForSEO` Live Google Hotels API** (`POST /v3/business_data/google/hotel_searches/live`), cached for `24h` in `[dbo].[Uno_DistributedCache]` with automatic fallback to Master Data if offline.
3. **Stage 2 — `3 × (3★ & 4★)` Dual-Pricing Matrix & Snapshot Save:**
   - Compare **3 alternatives** (`Value 3★`, `Balanced 3★/4★`, ` Comfort 4★`) displaying both **`€/Room/Night`** and **`€/Pax/Night`** plus source provenance pills (`MasterData` / `DataForSEO Live` / `24h Cache`).
   - Click **`Save Soft-Booking Itinerary Snapshot`** to persist into `[dbo].[ProjectItineraries]`.

### 3.2 Workflow B — Importing Project Itineraries from Route Guides (`ImportProjectItineraryModal`)
1. Click **`Import from Route Guide`** on a Project's `Itineraries` tab, drop a file onto **Card `5. Project Itineraries`** in `/master-data`, or attach a workbook via **`📎`** in **Uno Smart Agent** and click **`📥 Import as Project Itineraries`**.
2. **Supported Formats:**
   - Multi-sheet Excel/CSV route workbooks (e.g., `UserManuals/ImportFiles/20261212/TourRoutes_2027.xlsx`, `UNO_Erasmus_Prag_Daily_Plan.xlsx`).
   - Multi-card seasonal route posters (`.jpg`, `.jpeg`, `.png`, `.webp`) parsed offline via local **Ollama Vision (`qwen2.5vl:7b`)** adaptive card-grid cropping + 2× upscaling.
   - Structured `.pdf`, `.docx`, `.txt`, and `.json` route documents.
3. **Smart Project Recommendation & `-V2` Versioning:**
   - UNO ERP scores every extracted route against the target Project's tours, pre-selecting **`Recommended for Project`** matches and showing matched `TourCodes` + duration anomaly alerts (e.g., `17 Gece / 8 Gün` flagged with suggested `7 Gece / 8 Gün`).
   - Keep **`Create new -V2 version when itinerary code already exists`** checked to preserve prior drafts as `-V2`, `-V3`, or uncheck to update matching itinerary codes in place.
4. Click **`Import Selected Itineraries`** to commit clean day-by-day `ProjectItineraries`.

### 3.3 Workflow C — Manual / Preset Builder & Promoting an Itinerary to a Tour
- Click **`+ Add Itinerary`** to build a custom `1..30` day schedule or start from built-in Central Europe presets, `Duplicate` an existing card to fork seasonal pricing, or click **`Instantiate / Save as Tour`** (`POST /api/projectitineraries/{id}/instantiate-tour`) to create a `Draft` Tour with `Quoted` hotel service placeholders and Google Drive `Import/` & `Invoice/` folders.

---

## 4. Tour-Level Workflows — AI Daily Plan Manager (`Tab 2: Tour Calendar & Operating Itinerary`)

Open any Tour (`/projects/[id]/tours/[tourId]`) and switch to **Tab 2: `Calendar` (`Tour Calendar & Operating Itinerary`)**.

### 4.1 Method 1 — `Select from Itinerary` (`TourItineraryDailyPlanModal`)
Use this when the daily schedule already exists in **`ProjectItineraries`**:
1. Click the green **`Select from Itinerary`** button in the Tour Calendar header.
2. Browse ranked candidate itineraries from the **same Project** (or toggle **`Include itineraries from all projects`** to reuse a master template across contracts). Each candidate displays its `Confidence Score`, `Match Mode`, `Duration`, and day-by-day `Parkur` preview.
3. Select **Direction Mode**:
   - **`Auto`** *(recommended — auto-reverses `BUD→PRG` templates for `PRG→BUD` `PVB` tours)*, **`Forward`**, or **`Reversed`**.
4. Leave **`Force overwrite manual edits`** unchecked to protect any days previously customized by an operator (`IsManuallyEdited = true`), or check it to reset all days from the template.
5. Click **`Apply Itinerary to Daily Plan`**. Dated `Day 1..Day N` (`PlanDate = ArrivalDate + DayNumber - 1`) `Parkur` cards appear immediately on the Tour Calendar with **`0` `TourServices` touched**.

### 4.2 Method 2 — `Route-Guide Daily Plan` Batch Matcher (`RouteGuideUploadModal`)
Use this on an individual Tour (`Tab 2: Calendar` → **`Route-Guide Daily Plan`**), across all seasonal departures (`Global Tour Calendar` `/tour-calendar` → **`Import Route-Guide`**), or from **Uno Smart Agent** (`🗺️ Route-Guide Daily Plans`):
1. Upload a Route-Guide workbook/poster/PDF/DOCX (or click **Analyze** to match against persisted `RoutePlanTemplates`).
2. **Priority-Ranked Deterministic + Adaptive Matching (`TourRouteMatcherService`):**
   - **UTF-8 Mojibake & Turkish Diacritic Repair:** Automatically normalizes corrupted imported text before matching.
   - **Parenthesized `Destination` IATA Override:** Honors explicit overrides inside Tour `Destination` titles over legacy prefixes (e.g., `BVP07032027` with `(VIE-BER)` matches **`VIE → BER`** instead of `BUD → PRG`).
   - **Airport & Alias Normalization:** Maps non-IATA tokens (`MUN` → `MUC`, `MUNZRH` → `MUC → ZRH`, `BVP` → `BUD → PRG`, `PVB` → `PRG → BUD`) and `EuCityGazetteer` city chains (`Stuttgart-Munich-Stuttgart` → `STR → STR`).
   - **Color-Coded Match Modes:**
     - 🟢 **`Exact`:** Exact origin/destination corridor and night count match.
     - 🟡 **`Reversed`:** Opposite-direction departure automatically reversed day-by-day (`Day 1..N` inverted cleanly).
     - 🟡 **`Adapted`:** `±1–2` night duration difference automatically expanded/compressed with an explicit adaptation summary.
     - ⚪ **`Unmatched`:** `0`-night or single-city tours without a matching corridor template left safely unchecked with reason.
3. **Human-in-the-Loop Override & Apply:**
   - Adjust any tour's assigned template via the per-row dropdown if desired (you can also save extracted routes directly to `ProjectItineraries` from the same modal).
   - Click **`Confirm & Generate Daily Plans`**. By default, tours that already have daily plans are skipped (`skippedAlreadyPlannedCount`) and `IsManuallyEdited = true` days are protected.

### 4.3 Inline Day-Card Editing & Printable Tour Plan Export (`TourPlanExportModal`)
- On **Tab 2: Calendar** (`Day Grid View` & `Timeline Itinerary`), every populated day renders an indigo **`🗺️ RouteSegment (Parkur)`** & **`ProgramContent`** card replacing the generic `"Leisure Day in ..."` placeholder, alongside a badge showing `Exact`, `Reversed`, `Adapted`, or `Manual`.
- Click the **`✏️` Pencil** icon on any day card to edit `From City`, `To City`, `Overnight City`, `Route Segment (Parkur)`, `Activity Type`, and `Program Content` inline. Saving sets **`IsManuallyEdited = true`** (`Manual` amber badge) so future batch runs never overwrite your custom notes.
- Click **`Export Tour Plan`** to generate a client- or guide-ready **PDF / PNG Operating Itinerary** merging real booked `TourServices` (Hotels, Flights, Transfers, Guides, Excursions) with each day's `TourDailyPlans` `Parkur` & `Program` narrative.

---

## 5. Complete Technical API Contract Reference

| Capability | HTTP Endpoint (`Uno_API`) | Notes & Financial Safety Invariant |
| :--- | :--- | :--- |
| **Stage-1 EU Route & `78/16/6` Split** | `POST /api/itinerary-pricing/soft-booking/plan-route` | `< 15 ms` `fp16` `[dbo].[AiVectorIndex]` + `EuTourCorridorSolver` (`0` external calls). |
| **Stage-2 `3 × (3★/4★)` Hotel Matrix** | `POST /api/itinerary-pricing/soft-booking/matrix` | `useExistingMasterDataHotelsOnly: true` (`[dbo].[Hotels]`, `0` HTTP) or `false` (`DataForSEO` `/v3/business_data/google/hotel_searches/live`, `24h` cached). |
| **Save Soft-Booking Snapshot** | `POST /api/itinerary-pricing/soft-booking/save-snapshot` | Persists `ProjectItinerary` (`€0.00` booking liability). |
| **Admin Hotel Provider Vault & Test** | `GET / PUT /api/settings/integrations/itinerary-hotel-provider`<br>`POST .../test-connection` | AES/DataProtection encrypted `[dbo].[IntegrationProviderSettings]` + free DataForSEO `GET /v3/appendix/user_data` balance probe. |
| **Preview Route-Guide → Project Itineraries** | `POST /api/projectitineraries/import-route-guide/preview` | Multipart upload; scores extracted routes against target Project tours. |
| **Commit Route-Guide → Project Itineraries** | `POST /api/projectitineraries/import-route-guide/commit` | Supports `createNewVersionIfExists: true` (`-V2` suffixing). |
| **Promote Project Itinerary → Tour** | `POST /api/projectitineraries/{id}/instantiate-tour` | Creates `Draft` `Tour` + `Quoted` hotel `TourServices` + Google Drive folders. |
| **List Saved Route-Plan Templates** | `GET /api/routeplans/templates?routeCode=...` | Lists persisted `[dbo].[RoutePlanTemplates]`. |
| **Analyze Route-Guide & Match Tours** | `POST /api/routeplans/analyze` *(multipart)*<br>`POST /api/routeplans/analyze-json` | Offline Ollama Vision (`qwen2.5vl:7b`) / Excel / PDF / DOCX extractor + `TourRouteMatcherService` dry-run matrix. |
| **Apply Matched Daily Plans to Tours** | `POST /api/routeplans/apply` | Transactional upsert into `[dbo].[TourDailyPlans]`; returns `zeroFinanceMutationVerified: true`. |
| **List Candidate Itineraries for a Tour** | `GET /api/tours/{tourId}/itinerary-candidates?includeAllProjects=...` | Ranks Project Itineraries for `TourItineraryDailyPlanModal`. |
| **Apply Project Itinerary to Tour Calendar** | `POST /api/tours/{tourId}/apply-itinerary/{itineraryId}` | Supports `Auto / Forward / Reversed` & manual-edit protection (`tourServicesMutatedCount: 0`). |
| **Read / Inline-Edit Single Tour Day Plan** | `GET / PUT /api/tours/{tourId}/daily-plan` | Inline day upsert automatically stamps `IsManuallyEdited = true`. |
| **List Dynamic Uploaded & EU Corridors** | `GET /api/itinerary-pricing/soft-booking/corridors` | Merges `[dbo].[RoutePlanTemplates]`, `[dbo].[ProjectItineraries]`, and `wwwroot/KB/EuTourCorridorOntology.json` for AI Copilot pills. |

---

## 6. How to Extend Itinerary Routes & Corridors (3 Zero-Code Methods)

Uno Smart Agent (`AIChatDrawer`) and the EU Soft-Booking engine are **not** restricted to `Budapest-Vienna-Prague`. You can extend available routes at any time using any of these 3 methods without touching C# or React code:

1. **Method 1 — Upload Any Route-Guide File (`[dbo].[RoutePlanTemplates]` & `[dbo].[ProjectItineraries]`):**
   - Upload a multi-sheet Excel/CSV workbook (e.g. `TourRoutes_2027.xlsx`), PDF, Word `.docx`, or route poster image (`.jpeg`/`.png`) via **`📥 Import Project Itineraries`**, **`🗺️ Route-Guide Daily Plans`**, or **`/master-data` Card 5**.
   - Every persisted `RouteCode`, `ItineraryCode`, `Title`, and `OvernightCity` chain is **immediately discoverable** in `GET /api/itinerary-pricing/soft-booking/corridors`, rendered as quick-selector cards in `AIChatDrawer`, and matched automatically when prompted in chat (e.g., *"Design a new 6-day BASQ-ATL-27 tour for 36 pax"*).
2. **Method 2 — Add Custom Macro-Regions / Aliases in `EuTourCorridorOntology.json` (Hot-Reloaded):**
   - Open `Uno_API/Uno_API/wwwroot/KB/EuTourCorridorOntology.json` and append a region entry (`key`, `displayName`, `aliases[]`, `cities[{ city, countryCode, latitude, longitude }]`).
   - `EuTourCorridorSolver.GetAllRegions()` checks `File.GetLastWriteTimeUtc` and hot-reloads changes automatically with **zero server restart or rebuild**.
3. **Method 3 — Prompt Any Combination of 350+ EU Cities or Multi-Region Combos Directly:**
   - Name any explicit city chain (e.g., *"Milan - Turin - Genoa - Florence - Venice"*) OR combine multiple macro-regions/countries in one sentence (e.g., *"Design a new 7-day North Europe Cultural tour for 36 pax with 20% margin (Nordic and UK cities only)"* → composes `London → York/Edinburgh → Copenhagen → Stockholm`).
