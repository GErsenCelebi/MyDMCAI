---
id: projects-itineraries-softbooking-routeguide
title: Project Itineraries, EU Soft-Booking (DataForSEO / Master Data) & Route-Guide Import
category: Projects
subTopic: Project Itineraries & Soft-Booking
targetUrl: /projects
actionLabel: Open Projects & Itineraries
applicableRoles: [Administrator, TourAdmin, Manager, Accountant]
tags: [project itineraries, soft booking, dataforseo, master data hotels, route guide import, -V2 versioning, instantiate tour, eu corridor solver]
triggerQueries:
  - "How do I create or import an itinerary under a Project?"
  - "How does EU Soft-Booking work with Master Data Hotels Only vs DataForSEO?"
  - "How do I import TourRoutes_2027.xlsx or a route-guide poster into Project Itineraries?"
  - "How does -V2 itinerary versioning work when importing route guides?"
  - "How do I convert or save a Project Itinerary as an operational Tour?"
---

# 🗺️ Projects — Project Itineraries, EU Soft-Booking (`DataForSEO` / `Master Data`) & Route-Guide Import

## 💡 Executive Summary & Core Purpose
Inside every **Project** (`/projects/[id]` → **`Itineraries`** tab), UNO ERP provides a zero-liability quotation and route-catalog workspace (`[dbo].[ProjectItineraries]`). Sales and operations teams can design, price, and version multi-city European tour schedules **before** committing to any supplier bookings or financial invoices.

---

## 🛠️ 3 Ways to Create or Import Project Itineraries

### 🔹 1. `🏨 EU Soft-Booking (DataForSEO / Master Data)` (`RateHawkSoftBookingWizard`)
1. Open **`Projects` → `[Select Project]` → `Itineraries`** and click **`🏨 EU Soft-Booking (DataForSEO / Master Data)`** *(or click **`🏨 EU Soft-Booking Matrix`** inside **Uno Smart Agent**)*.
2. **Stage 1 — EU Route Confirmation & Room-Mix Split:**
   - Enter any European tour request (e.g., *"Andalusian tour 5 nights min 3 cities for 36 pax"* or *"Classic Italy 6 nights Rome Florence Venice"*).
   - Review/edit Day-by-Day cities across **20 EU Macro-Regions (`350+` cities)** with automatic **`EC 561/2006`** 45-min coach rest-break enforcement, **`Open-Jaw ⇄ Circular Loop`** topology, and **`Seasonality Anchor`** (`Shoulder May/Oct`, `Peak`, or `Exact Date`).
   - Adjust the statistical **`78% DBL / 16% TPL / 6% SGL`** room split (`36 Pax → 14 DBL + 2 TPL + 2 SGL = 18 Rooms`). When 4★ hotels have `0` triple rooms, UNO ERP auto-substitutes **`1 TPL → 1 DBL + 1 SGL`**.
   - **Choose Hotel Pricing Source (`€0.00` Booking Liability in Both Modes):**
     - **`[✓] Use Existing Master Data Hotels Only (Metadata)`:** Queries `[dbo].[Hotels]` exclusively (`0` outbound HTTP calls, `< 15 ms`, `€0.00` API cost).
     - **`[ ] Unchecked` (Live Market Mode):** Queries **`DataForSEO` Live Google Hotels API** (`POST /v3/business_data/google/hotel_searches/live`), cached `24h` in `[dbo].[Uno_DistributedCache]` with automatic Master Data fallback if offline.
3. **Stage 2 — `3 × (3★ & 4★)` Dual-Pricing Matrix:**
   - Compare 3 alternatives per star tier displaying **`€ / Room / Night`**, **`€ / Pax / Night`**, total accommodation cost, and provenance badges, then click **`Save Soft-Booking Snapshot`**.

### 🔹 2. `Import from Route Guide` (`ImportProjectItineraryModal`)
1. Click **`Import from Route Guide`** on the Project's `Itineraries` tab, use **Card `5. Project Itineraries`** on `/master-data`, or upload a file via **`📎`** in **Uno Smart Agent** and click **`📥 Import as Project Itineraries`**.
2. **Supported Input Files:**
   - Multi-sheet Excel/CSV route workbooks (e.g., `UserManuals/ImportFiles/20261212/TourRoutes_2027.xlsx`, `UNO_Erasmus_Prag_Daily_Plan.xlsx`).
   - Multi-card seasonal route posters (`.jpg`, `.jpeg`, `.png`, `.webp`) parsed 100% offline via local **Ollama Vision (`qwen2.5vl:7b`)**.
   - Structured `.pdf`, `.docx`, `.txt`, and `.json` route briefs.
3. **Recommended Route Scoring & `-V2` Versioning:**
   - Routes matching the Project's existing tour corridors are highlighted as **`Recommended for Project`** with matched `TourCodes` and duration anomaly checks (e.g., `17 Gece / 8 Gün` flagged with suggested `7 Gece / 8 Gün`).
   - Keep **`Create new -V2 version when itinerary code already exists`** checked to version updates non-destructively (`ITN-BVP-01-V2`), then click **`Import Selected Itineraries`**.

### 🔹 3. `+ Add Itinerary` (Manual / Preset Schedule Builder)
- Create a custom `1..30` day schedule or pick from built-in Central Europe presets (`8D/7N BVP`, `7D/6N VSP`, `5D/4N Prague–Vienna`), edit `Cost/Pax` & `Sell/Pax`, `Duplicate` cards to fork seasonal variants, or export brochure PDFs.

---

## 🚀 Downstream Actions from a Saved Project Itinerary
1. **Populate Operational Tour Calendars (`Select from Itinerary`):** Any Tour can link a `ProjectItinerary` (`Auto / Forward / Reversed`) onto its **Tab 2: Calendar** (`[dbo].[TourDailyPlans]`) with **`0` `TourServices` touched**.
2. **Spawn a New Operational Tour (`Instantiate Tour`):** Clicking **`Instantiate / Save as Tour`** (`POST /api/projectitineraries/{id}/instantiate-tour`) creates a `Draft` Tour, provisions Google Drive `Import/` & `Invoice/` folders, and seeds `Quoted` hotel rows on `Tab 3: Services`.
