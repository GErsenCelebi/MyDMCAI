# UNO ERP — EU-Wide AI Itinerary Builder, DataForSEO / Master-Data Soft-Booking & Tour Hard-Booking User Manual

- **Platform:** UNO ERP (`v2.5` · Updated `20261212` for **DataForSEO + Master Data Soft-Booking**)
- **Co-Engineered & Audited By:** `@NebukadnezzarTeam`, `@Enterprise-DAI` (`@01-AI_team`), and `@QuantumAI`
- **GitHub Governance:** [Sprint 14 Epic `#58`](https://github.com/GErsenCelebi/UNO_ERP/issues/58) · [Sprint 16 Provider Epic `#161`](https://github.com/GErsenCelebi/UNO_ERP/issues/161) (`#162, #163, #164`) · [Sprint 15 Hard-Booking Epic `#158`](https://github.com/GErsenCelebi/UNO_ERP/issues/158)
- **Live GitHub Wiki Mirror:** [UserGuide_EU_Itinerary_SoftBooking_DataForSEO_and_HardBooking](https://github.com/GErsenCelebi/UNO_ERP/wiki/UserGuide_EU_Itinerary_SoftBooking_DataForSEO_and_HardBooking) · [03. API Catalog & `DataForSEO` Payloads](https://github.com/GErsenCelebi/UNO_ERP/wiki/03_API_Feature_Catalog)
- **Runtime Feature Flags (`Master Data / Settings → Feature Flags`):**
  1. **`RateHawk_SoftBookingItinerary`** *(Default: **`true`** — EU Soft-Booking Matrix Flag)* — Enables zero-risk Stage-1 EU-Wide Route Confirmation & Stage-2 `3 × (3★ & 4★)` Dual-Pricing Budget Matrix powered by **`[✓] Existing Master Data Hotels Only (Metadata)`** OR **`DataForSEO` Live Google Hotels API** *(zero RateHawk API key dependency!)*.
  2. **`RateHawkLiveHardBooking`** *(Default: **`false` / Safety Lock ON**)* — Controls optional Tour-lifecycle live B2B hotel execution (`OFF` by default so zero binding reservations can ever fire).

---

## 1. Soft-Booking (`DataForSEO` / `Master Data`) vs. Tour Execution Overview

| Lifecycle Stage | Where It Runs | Hotel Pricing & Availability Source | Financial & Cancellation Commitment |
| :--- | :--- | :--- | :--- |
| **Stage A1: Soft-Booking — Metadata-Only Mode** | **Uno Smart Agent (`AIChatDrawer`)** or **`Projects → [Project] → Itineraries Tab`** with **`[✓] Use Existing Master Data Hotels Only`** checked | **UNO ERP `Master Data → Hotels` (`[dbo].[Hotels]`)** — Contracted `SingleRoomRate`, `DoubleRoomRate`, `TripleRoomRate` (`0` external API calls, `< 15 ms`). | **`€0.00` Commitment & `€0.00` API Cost:** Zero external HTTP calls, zero passenger names required, zero cancellation risk, zero Cash-Flow AP invoices. |
| **Stage A2: Soft-Booking — Live Market Mode** | Same Soft-Booking Wizard / Co-Pilot with **`[ ] Use Existing Master Data Hotels Only`** unchecked | **`DataForSEO` Live Google Hotels API** (`POST https://api.dataforseo.com/v3/business_data/google/hotel_searches/live`, `24h` cached in SQL `Uno_DistributedCache`, auto-fallback to Master Data if offline). | **`€0.00` Booking Commitment:** DataForSEO is a pure read-only market availability & pricing feed — zero hotel bookings, zero holds, zero wallet debits, zero penalties. |
| **Stage B: Operational Tour Execution & Hard-Booking Gate** | **`Projects → [Project] → [Tour] → Tab 3: Services`** | Converted from approved `ProjectItinerary` (`Quoted` hotel service rows); optional B2B Hard-Booking Console remains **Safety-Locked (`OFF`)** by default. | **Locked by Default (`HTTP 403`):** Only executes binding supplier vouchers & Cash-Flow AP accruals when an Administrator explicitly unlocks Hard-Booking on a confirmed Tour. |

---

## 2. Configuring `DataForSEO` Live Google Hotels in UNO ERP (`/settings`)

Administrators configure the Itinerary Hotel Service Provider once under **`User Accounts & Settings` (`/settings`) → `External Integrations`** (also linked from `Master Data`):

1. **Default Provider Mode:** Choose **`DataForSEO (Google Hotels Live API)`** *(or `Master Data Hotels Only` for global offline operation)*.
2. **Encrypted Credentials Vault (`[dbo].[IntegrationProviderSettings]`):**
   - **Base URL:** `https://api.dataforseo.com`
   - **API Login:** Enter your DataForSEO API login *(HTTP Basic Auth username)*.
   - **API Password:** Enter your DataForSEO API password *(encrypted at rest via ASP.NET Core `IDataProtectionProvider` / AES-256-GCM and displayed strictly as `••••••••last4`)*.
   - **IP Whitelist Tip:** Keep DataForSEO's IP whitelist **empty** (or include Local IP + `uno-dmc.cz` `148.251.141.67` / `148.251.141.0/24`).
   - **SQL Cache TTL:** `24 Hours` (repeats on the same city + check-in window consume **`0` DataForSEO credits**).
3. **1-Click Connection & Balance Check:** Click **`Save & Test DataForSEO Connection`**. UNO ERP runs a zero-cost `GET /v3/appendix/user_data` check displaying latency (`ms`), active USD balance, and account verification readiness.

---

## 3. Supported 20 European Macro-Regions (`350+` Pre-Verified EU Cities)

Uno Smart Agent's `EuTourCorridorSolver` understands tour prompts in **7 languages (`EN / TR / DE / CS / ES / IT / FR`)** across all **20 European DMC corridors** (with European ISO `country_code` homonym protection so *Granada, ES* or *Athens, GR* never collide with non-European cities):

1. **Andalusia (`ES-AND` / *Endülüs*):** Seville · Córdoba · Granada · Málaga · Ronda
2. **Classic Iberia (`ES-PT-IBE`):** Madrid · Salamanca · Porto · Coimbra/Fátima · Lisbon
3. **Catalonia & Basque (`ES-CAT-BAS`):** Barcelona · Zaragoza · San Sebastián · Bilbao
4. **Classic Italy (`IT-CLS`):** Rome · Florence · Venice/Mestre · Verona · Milan
5. **Tuscany & Umbria (`IT-TUS`):** Florence · Siena · Lucca · Perugia/Assisi · Rome
6. **Amalfi & Puglia (`IT-AMF`):** Naples · Sorrento/Salerno · Matera · Bari/Lecce
7. **Sicily Circuit (`IT-SIC`):** Palermo · Agrigento · Siracusa · Taormina/Catania
8. **French Riviera & Provence (`FR-PRV`):** Nice · Aix/Marseille · Avignon · Lyon
9. **Normandy & Loire (`FR-NRM`):** Paris · Rouen/Caen · Mont-Saint-Michel/Saint-Malo · Tours
10. **Benelux & Rhine (`BX-RHN`):** Amsterdam · Bruges/Ghent · Brussels · Luxembourg · Cologne
11. **Bavaria & Romantic Road (`DE-BAV`):** Frankfurt · Würzburg/Rothenburg · Nuremberg · Munich
12. **Alpine Austria & Switzerland (`AT-CH-ALP`):** Salzburg · Innsbruck · Lucerne/Interlaken · Zurich
13. **Central Europe Imperial (`CE-IMP` / `BVP` / `PVB`):** Budapest · Vienna · Salzburg · Prague
14. **Bohemia & Saxony (`CZ-DE-BOH`):** Prague · Karlovy Vary · Dresden · Berlin
15. **Poland Heritage (`PL-HER`):** Warsaw · Wrocław · Kraków · Gdańsk
16. **Baltic Capitals (`BALT-3C`):** Vilnius · Riga · Tallinn *(+ Helsinki)*
17. **Nordic Capitals & Fjords (`NORD-FJD`):** Copenhagen · Gothenburg · Oslo · Flåm/Bergen
18. **Great Britain & Scotland (`UK-SCT`):** London · York · Edinburgh · Inverness/Glasgow
19. **Adriatic & Balkans (`ADR-BLK`):** Ljubljana/Bled · Zagreb · Split/Zadar · Dubrovnik · Mostar/Sarajevo
20. **Classical Mainland Greece (`GR-CLS`):** Athens · Nafplio/Olympia · Delphi · Meteora · Thessaloniki

---

## 4. Step-by-Step Guide: Creating a Soft-Booking Itinerary & `3 × (3★ & 4★)` Budget Matrix

Launch the **EU Soft-Booking Wizard** either from **`Projects → [Project] → Itineraries Tab → 🏨 EU Soft-Booking Matrix`** or inside **Uno Smart Agent (`AIChatDrawer` → `Itinerary` → `🏨 EU Soft-Booking Matrix` pill)**:

### Step 1 — Enter Your Tour Prompt (or Route Parameters)
Example prompt:
> *"Generate an Andalusian tour for 5 nights min 3 cities for 36 pax, and provide 3 hotel alternatives with 3★ and 4★."*
*(Turkish example: `"36 pax için 5 gece min 3 şehir Endülüs turu oluştur, 3 ve 4 yıldızlı 3'er otel alternatifi çıkar."`)*

### Step 2 — Review & Edit Stage 1 (Cities, Coach Legs, Room Mix & Hotel Source Toggle)
Before fetching hotel prices, UNO ERP pauses at **Stage 1** so you can confirm every parameter:
1. **Day-by-Day Cities & Nights:** Review proposed stops (e.g., *Seville 2N → Córdoba 1N → Granada 2N = 5 Nights*), add/remove stops, or swap any city via EU city typeahead.
2. **`EC 561/2006` Coach Driving Compliance:** Each leg shows distance (`km`), driving hours, and automatic `45-min` statutory rest-break badges (legs `> 420 km / 5.0h` auto-bridge an intermediate hub).
3. **Route Topology (`Open-Jaw ⇄ Circular Loop`) & Seasonality Anchor (`Shoulder May/Oct` | `Peak Summer` | `Exact Date`).**
4. **Hotel Sourcing Toggle (`[✓] Use Existing Master Data Hotels Only`):**
   - **Check `☑`** to price strictly from UNO ERP's own `Master Data → Hotels` catalog (`0` external calls).
   - **Leave `☐` Unchecked** to fetch live available `3★` & `4★` market hotels and effective prices via **`DataForSEO` Google Hotels Live API** (`24h` SQL cached).
5. **Statistical `DBL / TPL / SGL` Room-Mix Split (`78% / 16% / 6%`):**
   - For `36 Pax`, UNO ERP pre-calculates **`14 Double (28 pax) + 2 Triple (6 pax) + 2 Single (2 pax) = 18 Rooms`** ($2R_{\text{DBL}} + 3R_{\text{TPL}} + 1R_{\text{SGL}} = 36\text{ Pax}$), editable via `<NumericInput />`.

### Step 3 — Compare Stage-2 `3 × (3★ & 4★)` Dual-Pricing Matrix & Save Snapshot
Click **`Confirm Cities & Fetch 3×(3★ & 4★) Hotels`**. UNO ERP evaluates `3★` and `4★` available hotels across all cities in parallel and displays **6 ranked package cards**:
- **`3★` Tier:** `Alt 1: Optimum Best-Value` · `Alt 2: Balanced Central` · `Alt 3: Superior Comfort`
- **`4★` Tier:** `Alt 1: Optimum Best-Value` · `Alt 2: Balanced Central` · `Alt 3: Superior Comfort`

Each card displays:
- **Blended `€ / Room / Night`** AND **Blended `€ / Pax / Night`** + **Total Multi-City Hotel Cost (`€`)**
- **Source Provenance Badge:** `🗂️ UNO ERP Master Data Hotels (Metadata Only)` OR `🟢 Live Google Hotels via DataForSEO (24h Cached • Zero Liability)`
- **Elastic `TPL → DBL + SGL` Substitution Badge:** Whenever a property lacks Triple-room pricing/inventory, UNO ERP automatically substitutes **`1 TPL (3 pax) → 1 DBL (2 pax) + 1 SGL (1 pax)`** (`16 DBL + 0 TPL + 4 SGL = 20 Rooms`, preserving exact `36 Pax`) and displays **`🔄 TPL→DBL+SGL Auto-Substituted`**.

Select your target Project and click **`Save Soft-Booking Snapshot to Project Itinerary`** — persisted immediately with **zero financial obligation**.

---

## 5. Promoting an Approved Itinerary to an Operational Tour & Linking AI Daily Plans (`Parkur / Program`)

Once the client approves the itinerary quote (or when seasonal departures already exist in `Tours`):
1. **Option A — Spawn a New Operational Tour (`Instantiate Tour`):**
   - Trigger **`Instantiate Tour`** on the saved `ProjectItinerary` (or via Uno Smart Agent **`🚀 Publish Itinerary`**).
   - UNO ERP creates the operational **`Tour`** record, provisions Google Drive `Import/` and `Invoice/` folders, and spawns `Quoted` hotel service rows in **`Tab 3: Services`** — **still with `€0.00` external booking commitment**.
2. **Option B — Populate Daily `Parkur / Program` on Existing Tours (`AI Daily Plan Manager`):**
   - Open **`Tour Detail → Tab 2: Calendar`** and click **`Select from Itinerary`** (`TourItineraryDailyPlanModal` — supports `Auto / Forward / Reversed` direction & cross-project templates) OR click **`Route-Guide Daily Plan`** (`RouteGuideUploadModal` — batch-matches `.xlsx`, `.jpeg` posters via offline Ollama Vision `qwen2.5vl:7b`, `.pdf`, or `.docx` with `Exact / Reversed / Adapted` badges).
   - Daily `Parkur` & `Program` cards populate `[dbo].[TourDailyPlans]` and `Export Tour Plan` (PDF/PNG) with **`0` `TourServices` mutations** (full walkthrough in [USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md](file:///C:/Ersen/Projects_2025/Uno_ERP/docs/USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md)).
3. **Supplier Confirmation & Safety-Locked Hard-Booking:** During tour execution, hotel supplier confirmation can either be managed directly via UNO DMC's supplier contracts/vouchers on `Tab 3: Services` & `Tab 6: Finance & Invoices`, or (if an Administrator explicitly unlocks `RateHawkLiveHardBooking = true`) via the safety-locked B2B Hard-Booking Console.

---

## 6. Technical API Call & Payload Reference (`Uno_CRM → Uno_API → DataForSEO`)

1. **Stage-1 EU Route & `78/16/6` Room-Mix Proposal (`0` External Calls):**
   - `POST /api/itinerary-pricing/soft-booking/plan-route` *(compat alias: `/api/ratehawk/soft-booking/plan-route`)*
2. **Stage-1 EU City Swap Typeahead (`0` External Calls):**
   - `POST /api/itinerary-pricing/soft-booking/multicomplete`
3. **Stage-2 `3 × (3★ & 4★)` Hotel Availability & Pricing Matrix:**
   - `POST /api/itinerary-pricing/soft-booking/matrix` *(compat alias: `/api/ratehawk/soft-booking/serp-matrix`)*
   - **When `useExistingMasterDataHotelsOnly: true` (`[✓] Checked`):** Executes **`0` external HTTP calls** — queries `[dbo].[Hotels]` only (`< 15 ms`).
   - **When `useExistingMasterDataHotelsOnly: false` (`[ ] Unchecked`):** Checks `24h` `[dbo].[Uno_DistributedCache]` (`itn:hotels:dfs:{city}:{countryCode}:{checkIn}:{nights}`) first; on cache miss, sends 1 bounded HTTPS request per uncached city:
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
4. **Save Soft-Booking Snapshot (`0` External Calls):**
   - `POST /api/itinerary-pricing/soft-booking/save-snapshot` → writes `[dbo].[ProjectItineraries]`.
5. **Promote Itinerary → Operational Tour (`0` External Calls):**
   - `POST /api/projectitineraries/{id}/instantiate-tour` → creates `Tour` + `Quoted` `TourServices` + Google Drive folders.
6. **Admin Save & Zero-Cost DataForSEO Balance/Verification Test:**
   - `PUT /api/settings/integrations/itinerary-hotel-provider` (encrypts credentials in `[dbo].[IntegrationProviderSettings]`)
   - `POST /api/settings/integrations/itinerary-hotel-provider/test-connection` → calls free **`GET https://api.dataforseo.com/v3/appendix/user_data`** returning USD balance and verification status.
