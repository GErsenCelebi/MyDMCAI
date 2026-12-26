# UNO ERP v2.5 — Master Process Flows: Itinerary Generation, DataForSEO / Master-Data Soft-Booking & Existing Itinerary Co-Pilot Actions

- **Co-Engineered By:** **`@NebukadnezzarTeam`** (`BusinessAnalyst`, `ProductOwner`, `TechLead`, `FrontendLeadDeveloper`, `FSDeveloper`) & **`@Enterprise-DAI`** (`@01-AI_team`: `@AIEngineer`, `RAG_Implementation_agent`, `Data_story_Telling_Agent`)
- **Hotel Pricing Architecture (`Epic #161` — `#162, #163, #164`):** Soft-Booking uses **two zero-liability modes** — **`[✓] Use Existing Master Data Hotels Only (Metadata)`** (`0` external calls) OR **`DataForSEO` Live Google Hotels API** (`POST /v3/business_data/google/hotel_searches/live`, `24h` SQL cached) — **replacing RateHawk API keys for Soft-Booking**.
- **Live GitHub Wiki Mirror:** [ProcessFlows_Itinerary_SoftBooking_DataForSEO_and_Copilot](https://github.com/GErsenCelebi/UNO_ERP/wiki/ProcessFlows_Itinerary_SoftBooking_DataForSEO_and_Copilot) · [03. API Catalog & `DataForSEO` Payloads](https://github.com/GErsenCelebi/UNO_ERP/wiki/03_API_Feature_Catalog)
- **Companion Itinerary & AI Daily Plan Manager Manual:** [USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md)
- **Visual Diagram Files (High-Res PNG, Vector SVG, Printable 2-Page A3 PDF & Interactive HTML):**
  1. **Master 4-Lane Visual Diagram (PNG):** [01_Master_Itinerary_and_RateHawk_Process_Flow.png](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/diagrams/01_Master_Itinerary_and_RateHawk_Process_Flow.png)
  2. **Existing Itinerary `W / X / Y / Z` Transformations & DataForSEO / Master-Data Pricing Engine (PNG):** [02_Existing_Itinerary_Copilot_Transformations_and_RateHawk_Engine.png](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/diagrams/02_Existing_Itinerary_Copilot_Transformations_and_RateHawk_Engine.png)
  3. **Infinite-Zoom Vector Flowchart (SVG):** [01_Master_Itinerary_and_RateHawk_Process_Flow.svg](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/diagrams/01_Master_Itinerary_and_RateHawk_Process_Flow.svg)
  4. **Printable 2-Page Landscape A3 PDF Handbook:** [UNO_ERP_Itinerary_and_RateHawk_Process_Flows.pdf](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/UNO_ERP_Itinerary_and_RateHawk_Process_Flows.pdf)
  5. **Interactive Browser Navigator (HTML):** [UNO_ERP_Itinerary_RateHawk_Interactive_Process_Flow.html](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/UNO_ERP_Itinerary_RateHawk_Interactive_Process_Flow.html)

---

## 1. Quick Decision Matrix — *"Which Button / Option Should I Pick Right Now?"*

| Your Exact Goal | Pick This Lane & Exact Button | Does It Build Daily Route? | Hotel Availability & `3★ / 4★` Pricing Source | Financial / Booking Risk |
| :--- | :--- | :---: | :--- | :---: |
| **1. New European Tour + Available `3★ & 4★` Hotels & Optimum `3 × (3★ & 4★)` Prices (`€/Room/Night` + `€/Pax/Night`)** | **LANE B (Recommended for Soft-Booking):**<br>`Projects → [Project] → Itineraries Tab` → click **`🏨 EU Soft-Booking Matrix`** *(or click `🏨 EU Soft-Booking Matrix` pill inside Uno Smart Agent)* | **Yes** — Stage 1 proposes & lets you edit Day-by-Day EU cities (`20` regions / `350+` cities, `EC 561/2006` rest breaks, `Open-Jaw ⇄ Circular Loop`) | **Your Choice on Stage 1:**<br>• **`☑ Master Data Hotels Only`** (`[dbo].[Hotels]`, `0` API calls)<br>• **`☐ Unchecked` → Live `DataForSEO` Google Hotels** (`24h` cached) | **`€0.00` Risk** *(100% Read-Only — zero holds, zero wallet debit, zero penalties)* |
| **2. Client Sent an Email / RFP File (`.pdf`, `.docx`, `.msg`, `.eml`) OR You Want Full Package Margin Math (Hotels + Coach + Guide + City Tax) in Chat** | **LANE C (AI Co-Pilot New Itinerary):**<br>Open **Uno Smart Agent** (bottom-right) → select **`Itinerary`** tab → click **`📎` Paperclip** (or **`✨ Design New Itinerary`** / **`⚡ Dual-Tier Quote`**) | **Yes** — Recalls learned DMC routes in `< 15 ms` from `[dbo].[AiVectorIndex]` or solves via Tier-3 Flash + `EC 561/2006` | **`DataForSEO` Live Google Hotels** (or `Master Data Hotels` when Metadata-Only is active) + Master Data `Coach dailyRate`, `Guide`, `Excursions` & `City Tax` | **`€0.00` Risk** |
| **3. You Already Know Your Offline Negotiated Cost/Sell Price & Just Want a Static Brochure Fast** | **LANE A (Manual / Preset Builder):**<br>`Projects → [Project] → Itineraries Tab` → click **`+ Add Itinerary`** *(blank schedule or 1 of 3 presets: BVP 8D, VSP 7D, Prague–Vienna 5D)* | **Yes** — Manual Day `1..N` form editor (or instant preset template) | **None** *(You type Cost/Pax & Sell/Pax manually; can price later via Lane D!)* | **`€0.00` Risk** |
| **4. You Already Have an EXISTING Saved Itinerary (from A, B, or C) and Want to Re-Price, Edit Days, Fork Seasons, or Convert to a Tour** | **LANE D (Existing Itinerary → Options `W`, `X`, `Y`, or `Z`):**<br>Use Itinerary Card actions (`Duplicate` / `Edit`) + **Uno Smart Agent `Itinerary` pills** | **Yes** — Updates/extends/compresses existing `DaysJson` & re-checks `EC 561/2006` | Refreshes `3★/4★` quotes via **`DataForSEO` Google Hotels** or **`Master Data Hotels Only`** | **`€0.00` Risk** |
| **5. You Have a Seasonal Route-Guide Workbook / Poster (`TourRoutes_2027.xlsx`, `.jpeg`, `.pdf`, `.docx`) OR Want to Populate a Tour's Daily `Parkur / Program` Calendar Without Touching `TourServices`** | **LANE E (Route-Guide Import & AI Daily Plan Manager):**<br>• **Project / Master Data:** `Import from Route Guide` or `/master-data` **Card 5**<br>• **Tour / Global Calendar:** `Select from Itinerary` or `Route-Guide Daily Plan` *(or Uno Smart Agent `📎` / `🗺️ Route-Guide Daily Plans`)* | **Yes** — Offline Ollama Vision (`qwen2.5vl:7b`) / Excel parser + `Exact / Reversed / Adapted (±1–2N)` tour matcher & inline `✏️` day editor | **Operational Schedule Only** (`ProjectItineraries` & `TourDailyPlans` — **`0` `TourServices` mutated**) | **`€0.00` Risk** |

---

## 2. All 4 Separate Process Flows Explained Step-by-Step

### Flow A — Manual / Preset Itinerary Creation *(No Hotel Price Query)*
1. Go to **`Projects → [Select Project] → Itineraries Tab`** and click **`+ Add Itinerary`**.
2. Select one of the **3 Built-In Preset Templates** (*Classic Central Europe 8D/7N BVP*, *Imperial & Alpine 7D/6N VSP*, *Bohemian–Austrian Express 5D/4N*) or set custom `Duration Days` (`1..30`).
3. Edit Day-by-Day `Title`, `City`, `OvernightCity`, `Meals`, `TransitLeg`, and `DrivingHours`, enter `Target Pax`, `Est. Cost / Pax (€)`, and `Est. Sell / Pax (€)`, and click **`Save Itinerary`**.
4. Stored in `[dbo].[ProjectItineraries]` ready for PDF printing or later Co-Pilot / DataForSEO hotel pricing in **Flow D**.

---

### Flow B — UI EU Soft-Booking Wizard (`[✓] Master Data Only` OR `Live DataForSEO Google Hotels`)
1. Open **`Projects → [Select Project] → Itineraries Tab`** and click **`🏨 EU Soft-Booking Matrix`** *(or click **`🏨 EU Soft-Booking Matrix`** inside Uno Smart Agent's `Itinerary` bar)*.
2. **Stage 1 — Route, Room-Mix & Hotel Source Toggle Confirmation (Zero External Calls Yet):**
   - Enter any European tour request across **20 Macro-Regions / 350+ Cities** in EN/TR/DE/CS/ES/IT/FR (e.g., *"Andalusian tour 5 nights min 3 cities for 36 pax"*).
   - Inspect and edit proposed Day-by-Day stops (*Seville 2N → Córdoba 1N → Granada 2N*), swap/add cities via EU city typeahead, choose **`Open-Jaw`** vs. **`Circular Loop`**, and pick **`Seasonality Anchor`** (`Shoulder May/Oct` | `Peak Summer` | `Exact Date`).
   - **Select Hotel Pricing Mode (`[✓] Use Existing Master Data Hotels Only`):**
     - **`☑ Checked` (`MASTER_DATA_ONLY`):** Prices strictly from UNO ERP `Master Data → Hotels` (`0` external HTTP calls, `€0.00` API cost, `< 15 ms`).
     - **`☐ Unchecked` (`DATAFORSEO_GOOGLE_HOTELS`):** Queries live available `3★` & `4★` hotels and effective EUR nightly prices via **DataForSEO Google Hotels Live API** (`POST /v3/business_data/google/hotel_searches/live`), cached for **`24 hours`** in `[dbo].[Uno_DistributedCache]` (with automatic graceful fallback to Master Data if offline/unverified).
   - Confirm or edit the **Statistical Room-Mix (`78% DBL / 16% TPL / 6% SGL`)**: for `36 Pax`, pre-fills `14 DBL (28p) + 2 TPL (6p) + 2 SGL (2p) = 18 Rooms`.
3. **Stage 2 — `3 × (3★ & 4★)` Dual-Pricing Matrix & Snapshot Save:**
   - Click **`Confirm Cities & Fetch 3×(3★ & 4★) Hotels`**.
   - If any property lacks Triple-room pricing/inventory, `@QuantumAI`'s **Elastic Fallback** converts `1 TPL (3 pax) → 1 DBL (2 pax) + 1 SGL (1 pax)` (`20 Rooms`, exact `36 Pax`) and badges **`TPL→DBL+SGL Auto-Substituted`**.
   - Compare **6 ranked package cards** (`Alt 1: Optimum Best-Value`, `Alt 2: Balanced Central`, `Alt 3: Superior Comfort` across `3★` and `4★`) showing **Blended `€/Room/Night`**, **Blended `€/Pax/Night`**, **Total Hotel Budget (€)**, and exact **Source Provenance** (`Master Data Metadata` vs. `Live DataForSEO Google Hotels`).
   - Click **`Save Soft-Booking Snapshot to Project Itinerary`** — saved with **`€0.00` booking liability**.

---

### Flow C — AI Co-Pilot New Itinerary Generation *(Prompt or Client RFP File)*
1. Open **Uno Smart Agent** (bottom-right) and select the **`Itinerary`** category tab.
2. Provide your client brief via **`📎` Paperclip** (`.pdf`, `.docx`, `.msg`, `.eml`, `.txt`), **`✨ Design New Itinerary`**, or **`⚡ Dual-Tier Quote (3★ vs 4★)`**.
3. Co-Pilot resolves the route (`< 15 ms` from `fp16` `[dbo].[AiVectorIndex]` if previously learned, or via `EuTourCorridorSolver` + `EC 561/2006`), grounds **both** `3★/4★` hotel prices (**via `DataForSEO` Google Hotels or `Master Data Hotels`**) **and** Master Data ground costs (`Transport dailyRate`, `Guide dailyRate`, `Excursions`, `City Taxes`), and renders a comparative `3★ Economy` vs `4★ Quality` proposal in chat.
4. Click **`Save to Project`** to persist directly into `ProjectItineraries`.

---

### Flow D — How Co-Pilot & UI Transform an EXISTING Itinerary (`Options W, X, Y, Z`)

1. **Option `W` — Fork Variant & Re-Quote Hotel Matrix (`Duplicate` + Soft-Booking Wizard):**
   - Click **`Duplicate`** (`-V2` Draft copy) → run **`🏨 EU Soft-Booking Matrix`** switching between `Master Data Only` vs. `Live DataForSEO`, or changing Pax (`36 → 44`) / Season (`Shoulder → Peak July`) to compare `V1` vs `V2` side-by-side.
2. **Option `X` — Co-Pilot Full Live Rate & Margin Refresh (`🔄 Regenerate Current Tour`):**
   - Re-queries `DataForSEO` Google Hotels (or `Master Data Hotels`) + Master Data Coach/Guide/Tax rates for updated Pax, Dates, or Margin %.
3. **Option `Y` — Co-Pilot Day-by-Day Route & Hotel Surgery (`📅 Update Day` / `➖ Remove Day`):**
   - Swap/insert a city or hotel on Day `K` (`update_itinerary_day`) or compress/extend duration (`remove_itinerary_day`) while re-verifying `EC 561/2006` coach driving hours (`<= 4.5h`) and recalculating `€/Room/Night` and `€/Pax/Night`.
4. **Option `Z` — Promote Approved Itinerary to an Operational Tour (`Instantiate Tour`):**
   - Spawns an official **`Tour`** under the Project, provisions Google Drive `Import/` & `Invoice/` folders, and populates `Quoted` hotel rows in `Tab 3: Tour Services` (**`€0.00` external booking charge**; optional B2B Hard-Booking remains safety-locked `OFF` by default).

---

## 3. Complete End-to-End API Call & JSON Payload Reference (`Uno_CRM → Uno_API → DataForSEO`)

| Step / Action | Internal Endpoint (`Uno_CRM → Uno_API`) | External Outbound Call (`Uno_API → DataForSEO`) | Cost / Liability |
| :--- | :--- | :--- | :---: |
| **1. Stage-1 EU Route & `DBL/TPL/SGL` Proposal** | `POST /api/itinerary-pricing/soft-booking/plan-route`<br>*(Compat: `/api/ratehawk/soft-booking/plan-route`)* | **`0` External Calls** *(Local `EuTourCorridorSolver` + `fp16` `[dbo].[AiVectorIndex]` in `< 15 ms`)* | **`$0.00` · `€0.00` Risk** |
| **2. Stage-1 EU City Swap Typeahead** | `POST /api/itinerary-pricing/soft-booking/multicomplete`<br>*(Compat: `/api/ratehawk/soft-booking/multicomplete`)* | **`0` External Calls** *(350+ EU City Gazetteer + 30d `Uno_DistributedCache`)* | **`$0.00` · `€0.00` Risk** |
| **3A. Stage-2 Matrix (`[✓] Master Data Only = true`)** | `POST /api/itinerary-pricing/soft-booking/matrix`<br>(`useExistingMasterDataHotelsOnly: true`) | **`0` External Calls** *(100% SQL `SELECT` on `[dbo].[Hotels]`)* | **`$0.00` · `€0.00` Risk** |
| **3B. Stage-2 Matrix (`[ ] Master Data Only = false`)** | `POST /api/itinerary-pricing/soft-booking/matrix`<br>(`useExistingMasterDataHotelsOnly: false`) | • **24h SQL Cache Hit:** **`0` External Calls**<br>• **Cache Miss (1 call / uncached city):**<br>`POST https://api.dataforseo.com/v3/business_data/google/hotel_searches/live` | **`~$0.002`/city (`$0` cached) · `€0.00` Booking Risk** |
| **3C. Optional Single-Hotel Room Detail** | `POST /api/itinerary-pricing/soft-booking/hotel-details` | `POST https://api.dataforseo.com/v3/business_data/google/hotel_info/live/advanced` | **Optional · `€0.00` Risk** |
| **4. Save Soft-Booking Snapshot to Project** | `POST /api/itinerary-pricing/soft-booking/save-snapshot`<br>*(Compat: `/api/ratehawk/soft-booking/save-snapshot`)* | **`0` External Calls** *(Writes `[dbo].[ProjectItineraries]`)* | **`$0.00` · `€0.00` Risk** |
| **5. AI Co-Pilot Chat / RFP / Regenerate / Update / Remove Day** | `POST /api/ai/chat` (`Category: "Itinerary"`) | Invokes Step 3A or 3B via `ISoftBookingHotelPriceProvider` | **`$0` cached · `€0.00` Risk** |
| **6. Promote Itinerary → Operational Tour (Option Z)** | `POST /api/projectitineraries/{id}/instantiate-tour` | **`0` External Calls** *(Creates `Tour` + `Quoted` `TourServices` + GDrive folders)* | **`$0.00` · `€0.00` Risk** |
| **7. Admin Save Encrypted Provider Vault** | `PUT /api/settings/integrations/itinerary-hotel-provider` | **`0` External Calls** *(Encrypts secret in `[dbo].[IntegrationProviderSettings]`)* | **`$0.00`** |
| **8. Admin 1-Click `"Test DataForSEO Connection & Balance"`** | `POST /api/settings/integrations/itinerary-hotel-provider/test-connection` | **`GET https://api.dataforseo.com/v3/appendix/user_data`** *(Free diagnostic endpoint)* | **`$0.00` Free Endpoint** |
| **9. Import Route-Guide → Project Itineraries (`ImportProjectItineraryModal`)** | `POST /api/projectitineraries/import-route-guide/preview`<br>`POST /api/projectitineraries/import-route-guide/commit` | **`0` External Calls** *(Offline Ollama Vision `qwen2.5vl:7b` / Excel / PDF / DOCX + `-V2` versioning)* | **`$0.00` · `€0.00` Risk** |
| **10. AI Daily Plan Manager — Link Itinerary or Batch Route-Guide (`TourDailyPlans`)** | `GET /api/tours/{tourId}/itinerary-candidates`<br>`POST /api/tours/{tourId}/apply-itinerary/{itineraryId}`<br>`POST /api/routeplans/analyze` & `POST /api/routeplans/apply`<br>`GET / PUT /api/tours/{tourId}/daily-plan` | **`0` External Calls** *(Writes `[dbo].[RoutePlanTemplates]` & `[dbo].[TourDailyPlans]`; **`0` `TourServices` touched**)* | **`$0.00` · `€0.00` Risk** |

### Wire-Level JSON Payloads

#### 1. Internal Stage-2 Matrix Request (`Uno_CRM → Uno_API`)
```http
POST /api/itinerary-pricing/soft-booking/matrix
Authorization: Bearer <UNO_JWT>
Content-Type: application/json
```
```json
{
  "totalPax": 36,
  "explicitDblRooms": 14,
  "explicitTplRooms": 2,
  "explicitSglRooms": 2,
  "seasonAnchorMode": "ShoulderMayOct",
  "exactCheckInDate": "2027-05-11",
  "useExistingMasterDataHotelsOnly": false,
  "stops": [
    { "city": "Seville", "countryCode": "ES", "nights": 2 },
    { "city": "Cordoba", "countryCode": "ES", "nights": 1 },
    { "city": "Granada", "countryCode": "ES", "nights": 2 }
  ]
}
```

#### 2. Outbound Live Google Hotels Call (`Uno_API → DataForSEO` on Cache Miss Only)
- **SQL Cache Key Checked First (`24h` TTL in `[dbo].[Uno_DistributedCache]`):** `itn:hotels:dfs:{city}:{countryCode}:{checkIn}:{nights}`
```http
POST https://api.dataforseo.com/v3/business_data/google/hotel_searches/live
Authorization: Basic <Base64(DATAFORSEO_API_LOGIN:DATAFORSEO_API_PASSWORD)>
Content-Type: application/json
```
```json
[
  {
    "keyword": "Seville, Spain",
    "location_name": "Spain",
    "language_code": "en",
    "currency": "EUR",
    "check_in": "2027-05-11",
    "check_out": "2027-05-13",
    "adults": 2,
    "stars": [3, 4],
    "sort_by": "lowest_price",
    "depth": 30
  }
]
```
- **Extracted DataForSEO Response Fields (`tasks[0].result[0].items[]`):** `hotel_identifier`, `title`, `stars` (`3` | `4`), `prices.price` (`EUR` nightly rate), `prices.currency`, `reviews.value`, `reviews.votes_count`, `location.latitude`, `location.longitude`.

#### 3. Outbound Free Balance & Verification Probe (`Uno_API → DataForSEO`)
```http
GET https://api.dataforseo.com/v3/appendix/user_data
Authorization: Basic <Base64(DATAFORSEO_API_LOGIN:DATAFORSEO_API_PASSWORD)>
```
