---
id: tours-ai-daily-plan-manager-operating-itinerary
title: AI Daily Plan Manager, Route-Guide Matcher & Tour Operating Itinerary Calendar
category: Tours
subTopic: AI Daily Plan Manager & Calendar
targetUrl: /tour-calendar
actionLabel: Open Global Tour Calendar
applicableRoles: [Administrator, TourAdmin, Manager, Guide]
tags: [ai daily plan manager, tour daily plans, route guide, parkur, select from itinerary, ollama vision, reversed route, adapted duration, export tour plan]
triggerQueries:
  - "How do I use the AI Daily Plan Manager to populate a tour's daily schedule?"
  - "How do I link an existing Project Itinerary to a Tour's Calendar?"
  - "How does Route-Guide Daily Plan batch matching work for 2027 tours?"
  - "Does generating daily plans add or change TourServices or tour financials?"
  - "How do I edit a single day's Parkur or Program inline and export the Tour Plan PDF?"
---

# 🗓️ Tours — AI Daily Plan Manager & Operating Itinerary Guide

## 💡 Executive Summary & Zero-Finance-Mutation Guarantee
The **AI Daily Plan Manager** populates dated, day-by-day operational schedules (**`Parkur` / `RouteSegment`** and **`Program / Operasyonel İçerik`**) across single or hundreds of seasonal Tours without manual data entry.

> [!IMPORTANT]
> **Strict Financial Isolation (`tourServicesMutatedCount == 0`):**
> Generating, linking, or editing daily plans writes **only** to `[dbo].[RoutePlanTemplates]` and `[dbo].[TourDailyPlans]`. It **never** inserts, modifies, or deletes `[dbo].[TourServices]`, hotel bookings, invoices, or `TourFinancialLedger` P&L figures.

---

## 🛠️ 3 Operational Workflows in the AI Daily Plan Manager

### 🔹 Workflow 1: Link an Existing Project Itinerary (`Select from Itinerary`)
1. Open **`Projects` → `[Project]` → `[Tour]` → `Tab 2: Calendar` (`Tour Calendar & Operating Itinerary`)**.
2. Click the green **`Select from Itinerary`** button (`TourItineraryDailyPlanModal`).
3. Inspect ranked candidate itineraries from the current Project — or check **`Include itineraries from all projects`** to pick any master template across UNO ERP.
4. Choose **Direction Mode**:
   - **`Auto`** *(auto-detects whether the Tour runs `Forward` e.g. `BUD→PRG` or `Reversed` e.g. `PRG→BUD`)*
   - **`Forward`** or **`Reversed`**
5. Leave **`Force overwrite manual edits`** unchecked to protect customized days (`IsManuallyEdited = true`).
6. Click **`Apply Itinerary to Daily Plan`**. Dated `Day 1..Day N` (`ArrivalDate + DayNumber - 1`) `Parkur` cards render immediately on the Tour Calendar.

### 🔹 Workflow 2: Batch Route-Guide Ingestion & Smart Tour Matching (`Route-Guide Daily Plan`)
Launch from **`Tour Detail → Tab 2: Calendar → Route-Guide Daily Plan`**, **`Global Tour Calendar` (`/tour-calendar`) → `Import Route-Guide`**, or **Uno Smart Agent** (`🗺️ Route-Guide Daily Plans` pill / `📎` file upload):
1. Upload a multi-sheet Excel route guide (`TourRoutes_2027.xlsx`, `UNO_Erasmus_Prag_Daily_Plan.xlsx`), PDF, Word `.docx`, or multi-card route poster image (`.jpg`/`.jpeg`/`.png` parsed offline via local **Ollama Vision `qwen2.5vl:7b`**).
2. **Automatic Data Hygiene & Priority Matching (`TourRouteMatcherService`):**
   - Repairs UTF-8 mojibake and folds Turkish diacritics.
   - Honors explicit **parenthesized IATA overrides** in `Destination` over legacy `TourCode` prefixes (e.g., `BVP07032027` containing `(VIE-BER)` resolves to **`VIE → BER`**).
   - Normalizes non-IATA airport/corridor aliases (`MUN` → `MUC`, `MUNZRH` → `MUC → ZRH`, `BVP` → `BUD → PRG`, `PVB` → `PRG → BUD`) and city chains (`Stuttgart-Munich-Stuttgart` → `STR → STR`).
   - Flags duration anomalies on source cards (e.g., `17 Gece / 8 Gün` with 8 daily rows → suggested `7 Gece / 8 Gün`).
3. **Review Color-Coded Match Preview Matrix:**
   - 🟢 **`Exact`** — Exact corridor & night duration match.
   - 🟡 **`Reversed`** — Opposite-direction tour (`PRG→BUD`, `BER→HAM`) with auto-inverted day sequence.
   - 🟡 **`Adapted`** — `±1–2` night duration difference automatically adapted with summary notes.
   - ⚪ **`Unmatched`** — `0`-night or single-city tours without a corridor template left unchecked.
4. Override any template dropdown if needed and click **`Confirm & Generate Daily Plans`**. Already-planned tours are skipped by default (`skippedAlreadyPlannedCount`), and manually edited days remain protected.

### 🔹 Workflow 3: Inline Day-Card Editing (`Manual` Lock) & `Export Tour Plan`
1. On **Tab 2: Calendar** (`Day Grid View` or `Timeline Itinerary`), each day displays an indigo **`🗺️ Parkur`** card replacing the generic `"Leisure Day in ..."` box.
2. Click the **`✏️` Pencil** button on any day card to customize `From City`, `To City`, `Overnight City`, `Route Segment (Parkur)`, `Activity Type`, and `Program Content`.
3. Clicking **Save** calls `PUT /api/tours/{tourId}/daily-plan` and stamps **`IsManuallyEdited = true`** (`Manual` amber badge), shielding that day from future batch overwrites.
4. Click **`Export Tour Plan`** (`TourPlanExportModal`) to export a polished **PDF or PNG Operating Itinerary** combining booked `TourServices` (Hotels, Flights, Guides, Transfers, Excursions) with daily `Parkur` & `Program` descriptions.
