# 🧠 AI Agent Training Manual: EU Soft-Booking Itineraries (`DataForSEO` / `Master Data`), Route-Guide Ingestion & AI Daily Plan Manager

**Target Audience:** Autonomous AI Agents (Uno Smart Agent, `@Enterprise-DAI` / `@01-AI_team`, `@NebukadnezzarTeam`, and System Operators)  
**System Scope:** UNO ERP (`Uno_API` `.NET 10` & `Uno_CRM` Next.js 16), `UnoErpDb`  
**Document Locations:**
- Primary Knowledge Base: `C:\Ersen\Projects_2025\Uno_ERP\UserManuals\KB\06_AI_Training_Itinerary_SoftBooking_and_Daily_Plan_Manager.md`
- Runtime KB Mirror: `C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API\wwwroot\KB\06_AI_Training_Itinerary_SoftBooking_and_Daily_Plan_Manager.md`
**Classification:** SOP / AI Operational Training Standard (`v2.5` · December 2026)

---

## 1. Deterministic AI Classification Rules for Uploaded & Prompted Itinerary Workloads

When an operator interacts with **Uno Smart Agent (`AIChatDrawer`)** under the **`Itinerary`** category or attaches a file via **`📎`**, the AI must deterministically classify the intent into one of **3 zero-liability pipelines**:

1. **Pipeline A — Route-Guide Workbook / Poster (`isRouteGuideItineraryFile == true`):**
   - **Triggers:** Multi-sheet `.xlsx`/`.csv` containing `Parkur` / `Gün` / `Program` blocks (e.g., `TourRoutes_2027.xlsx`, `UNO_Erasmus_Prag_Daily_Plan.xlsx`), seasonal route posters (`.jpg`, `.jpeg`, `.png` via offline **Ollama Vision `qwen2.5vl:7b`**), or route-guide `.pdf`/`.docx`.
   - **Required Dual Action Card in Chat:** Offer both:
     - **`📥 Import as Project Itineraries`** → opens `ImportProjectItineraryModal` (`POST /api/projectitineraries/import-route-guide/preview` & `/commit`, supports `-V2` versioning).
     - **`🗺️ Open Route-Guide Daily Plans`** → opens `RouteGuideUploadModal` (`POST /api/routeplans/analyze` & `/apply`, matches existing `Tours` via `Exact / Reversed / Adapted / Unmatched` with **`0` `TourServices` mutations**).
2. **Pipeline B — EU Multi-City Soft-Booking & `3 × (3★ & 4★)` Hotel Quotation:**
   - **Triggers:** Natural-language EU route & hotel budget requests (e.g., *"Andalusian tour 5 nights min 3 cities 36 pax"*) or client inquiry `.docx`/`.pdf` briefs (`docs/itienanarysamples/`).
   - **Execution Flow:**
     - **Stage 1 (`POST /api/itinerary-pricing/soft-booking/plan-route`):** Recall learned routes from `fp16` `[dbo].[AiVectorIndex]` (`< 15 ms`) or solve via 20-Region / 350-City `EuTourCorridorSolver` (`EC 561/2006`), compute `78/16/6` `DBL/TPL/SGL` + Elastic `1 TPL → 1 DBL + 1 SGL` split, and pause for operator confirmation.
     - **Stage 2 (`POST /api/itinerary-pricing/soft-booking/matrix`):**
       - When **`useExistingMasterDataHotelsOnly == true`** (`[✓] Checked`): query `[dbo].[Hotels]` only (`0` external HTTP calls).
       - When **`useExistingMasterDataHotelsOnly == false`** (`[ ] Unchecked`): query `24h`-cached **`DataForSEO` Live Google Hotels API** (`POST https://api.dataforseo.com/v3/business_data/google/hotel_searches/live`), gracefully falling back to Master Data on `40104`/`429`.
3. **Pipeline C — Linking an Existing Project Itinerary to a Tour's Daily Calendar:**
   - **Triggers:** Operator asks how to populate a Tour's `Day 1..Day N` `Parkur` schedule from an already-saved `ProjectItinerary`.
   - **Guidance & API:** Direct operator to **`Tour Detail → Tab 2: Calendar → Select from Itinerary`** (`GET /api/tours/{tourId}/itinerary-candidates` → `POST /api/tours/{tourId}/apply-itinerary/{itineraryId}` with `Auto / Forward / Reversed` direction and `IsManuallyEdited` protection).

---

## 2. Hard Invariants the AI Must Always Enforce
1. **Zero Financial Mutation on Daily Plans:** `RoutePlansController` (`/api/routeplans/apply`) and `ApplyItineraryToTour` (`/api/tours/{tourId}/apply-itinerary/{itineraryId}`) **never** touch `[dbo].[TourServices]` or `TourFinancialLedgers`.
2. **Parenthesized IATA Override Priority:** In `TourRouteMatcherService`, an explicit parenthesized corridor inside `Tour.Destination` (e.g. `BVP07032027` with `(VIE-BER)`) always overrides the legacy `BVP` prefix, resolving to `VIE → BER`.
3. **Manual Edit Shield:** Any `TourDailyPlans` row edited inline (`PUT /api/tours/{tourId}/daily-plan`) has `IsManuallyEdited = true` and is preserved unless `forceOverwriteManualEdits = true`.
4. **Zero Booking Liability in Soft-Booking:** Neither `Master Data Hotels Only` nor `DataForSEO` creates holds, PNRs, wallet debits, or cancellation penalties. Live B2B hard-booking remains strictly locked behind `RateHawkLiveHardBooking = false`.
