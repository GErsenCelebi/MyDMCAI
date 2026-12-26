# [FEATURE] AI Route-Guide Ingestion, Tour Matching & Automated Daily Tour Plan Generation

```yaml
---
name: Feature (Epic)
about: Ingest visual and structured route-guide documents, match existing ERP tours, and generate dated daily operational tour plans via offline Ollama Vision
title: "[FEATURE] AI Route-Guide Ingestion, Tour Matching & Automated Daily Tour Plan Generation"
labels: ["epic", "enhancement", "ai-copilot", "sprint-16"]
milestone: "Sprint 16"
team: "@NebukadnezzarTeam & @Enterprise-DAI"
---
```

## 1. Executive Summary
Tour operators and DMC operations teams receive seasonal route-guide posters, PDFs, Word documents, and spreadsheets (such as the 21-route `UNO DMC 2027 Tur Rotaları` guide) defining day-by-day `Parkur` segments and `Program / Operasyonel İçerik` across European corridors. Currently, matching those templates to hundreds of tours in `UnoErpDb` (164 tours in 2027 alone) and populating day-by-day operational schedules is manual and error-prone due to legacy `TourCode` prefixes (`BVP`/`PVB`), non-IATA aliases (`MUN` vs `MUC`), reverse-direction tours, duration differences, and UTF-8 mojibake in imported `Destination` names.

This Epic delivers an offline-first **Route-Guide Ingestion, Tour Matching & Daily Tour Plan Generation** pipeline powered by local Ollama Vision (`qwen2.5vl:7b`), a deterministic + adaptive route matcher with human-in-the-loop Preview → Confirm, and clean operational persistence (`RoutePlanTemplates` + `TourDailyPlans`) integrated into the Tour Calendar and Export Modal.

## 2. Business Value & Outcome
- **Target Audience / Beneficiary**: DMC Operations Managers, Tour Coordinators, Guides, and the `@Enterprise-DAI` AI Smart Assistant.
- **Measurable Business Impact**:
  - Eliminates manual per-tour day-by-day schedule entry across 160+ seasonal tours while keeping financial `TourServices` completely untouched.
  - Operates 100% offline using local Ollama Vision (`qwen2.5vl:7b`) with zero external cloud vision API dependencies.
  - Handles real-world ERP data anomalies automatically (parenthesized `Destination` IATA overrides, `MUN`→`MUC` alias resolution, UTF-8 mojibake repair, auto-reversal, and ±1–2 night duration adaptation).
  - Persists reusable `RoutePlanTemplates` so future tour imports can reuse validated seasonal templates without re-uploading source posters.

## 3. Scope Boundaries

### In Scope
- Dedicated relational persistence: `RoutePlanTemplates` and `TourDailyPlans` tables in `UnoErpDb` (EF Core models + idempotent startup SQL DDL in `Program.cs`).
- Local offline **Ollama Vision (`qwen2.5vl:7b`)** integration with adaptive card-grid cropping and 2× upscaling for dense multi-card route posters (`.jpg`, `.png`, scanned `.pdf`), plus lossless text/table extraction for digital `.pdf`, `.docx`, and `.xlsx`.
- Built-in structural sanity validator (e.g., verifies `days == dailySteps.Count`, `nights == days - 1`, valid IATA codes, flagging anomalies such as `17 Gece / 8 Gün` on a 8-day card for one-click confirmation).
- Priority-ranked deterministic + adaptive `TourRouteMatcherService` covering:
  - UTF-8 mojibake repair and Turkish diacritic folding.
  - Explicit parenthesized IATA overrides in `Destination` (e.g., `BVP07032027` containing `(VIE-BER)` → `VIE→BER`, `PVB03012027-1` containing `(BUD-PRG)` → `BUD→PRG`).
  - `ArrivalAirport` / `DepartureAirport` signals, normalized `TourCode` tokens + aliases (`MUNZRH` → `MUC→ZRH`, `BVP` → `BUD→PRG`, `PVB` → `PRG→BUD`), and `EuCityGazetteer` city-chain fallback (`Stuttgart-Munich-Stuttgart` → `STR→STR`).
  - Auto-reversal for opposite-direction routes (`PRG→BUD`, `BER→HAM`) and ±1–2 night duration adaptation (`Adapted` badge), while explicitly reporting `0`-night or unmatched single-city tours (`BOH-PRG`) as `Unmatched`.
- Human-in-the-loop Preview → Confirm APIs (`/api/routeplans/analyze`, `/api/routeplans/apply`) targeting upcoming/selected-year tours without existing plans by default (e.g., 2027 tours), protecting `IsManuallyEdited == true` plans.
- **Sole UI Target — Tour Calendar & Operating Itinerary Only**: Displays and edits generated daily plans exclusively inside the Tour Detail **Tour Calendar & Operating Itinerary** (`Day Grid View`, `Timeline Itinerary`, and `Export Tour Plan` modal in `Uno_CRM/src/app/projects/[id]/tours/[tourId]/page.client.tsx`), replacing the default `"Leisure Day in <Tour Destination>"` gray placeholder and repeated tour-title city label on each day card (`Day 1..Day N`) with the matched `RouteSegment` (`Parkur`) / city and `ProgramContent` (`Program / Operasyonel İçerik`) from `TourDailyPlans`.
- Frontend AI Assistant (`AIChatDrawer.tsx`) upload + interactive Match Preview Matrix.
- End-to-end automated verification suite in `tests/e2e/test_route_guide_daily_plans.py`.

### Out of Scope
- **Zero Service Additions of Any Kind**: MUST NOT create, edit, or delete any `TourServices` records (no hotels, flights, transfers, guides, drivers, excursions, or finance/ledger entries) when generating daily tour plans.
- External Cloud Vision APIs (must run locally on Ollama Vision).
- Silent overwriting of manually edited `TourDailyPlans` (`IsManuallyEdited == true`) without an explicit force flag.

## 4. Architecture & Technical Strategy
- **Database & Models (`Uno_API/Uno_API/Models/`, `Data/UnoDbContext.cs`, `Program.cs`)**:
  - `RoutePlanTemplate.cs` (`RouteCode`, `OriginIata`, `DestinationIata`, `Title`, `SeasonYear`, `Nights`, `Days`, `MainCorridor`, `VariantKey`, `SourceDocumentName`, `DaysJson`).
  - `TourDailyPlan.cs` (`TourId` FK with unique `(TourId, DayNumber)` index, `PlanDate`, `RouteSegment`, `FromCity`, `ToCity`, `OvernightCity`, `ProgramContent`, `ActivityType`, `SourceTemplateId` nullable FK, `MatchMode`, `IsManuallyEdited`).
- **Backend Services & Controllers (`Uno_API/Uno_API/`)**:
  - Extend `Services/OllamaLlmService.cs` with `GenerateVisionJsonAsync` calling Ollama `/api/chat` with `images` and `format: "json"` configured via `Ollama:VisionModel` (`qwen2.5vl:7b`).
  - New `Services/RoutePlanning/RouteGuideExtractorService.cs` and `Services/RoutePlanning/TourRouteMatcherService.cs` (reusing `EuCityGazetteer.cs`).
  - New `Controllers/RoutePlansController.cs` (`/analyze`, `/apply`, `/templates`) + tour daily-plan read/update endpoints + routing hooks in `Controllers/AIChatController.cs`.
- **Frontend SPA (`Uno_CRM/src/`) — 5 Aligned Entry Points**:
  - `components/route-plans/RouteGuideUploadModal.tsx`: Interactive **Route Plan Match Preview Matrix** accessible from `AIChatDrawer.tsx` (`🗺️ Route-Guide Daily Plans` pill & `📎` auto-inspection), `Tour Calendar` (`Route-Guide Daily Plan`), and `Global Tour Calendar` (`/tour-calendar` → `Import Route-Guide`).
  - `components/route-plans/TourItineraryDailyPlanModal.tsx`: **`Select from Itinerary`** modal on `Tour Calendar` (`GET /api/tours/{tourId}/itinerary-candidates` & `POST /api/tours/{tourId}/apply-itinerary/{itineraryId}`) linking same-project or cross-project `ProjectItineraries` with `Auto / Forward / Reversed` direction and `0` `TourServices` mutations.
  - `components/projects/ImportProjectItineraryModal.tsx`: **`Import from Route Guide`** modal on `ProjectItinerariesTab.tsx`, `/master-data` **Card `5. Project Itineraries`**, and `AIChatDrawer.tsx` (`📥 Import Project Itineraries`), supporting project recommendation scoring and `-V2` versioning (`POST /api/projectitineraries/import-route-guide/preview` & `/commit`).
  - `app/projects/[id]/tours/[tourId]/page.client.tsx` & `TourPlanExportModal.tsx`: Merge `GET /api/tours/{tourId}/daily-plan` into `daysWithData` alongside booked `TourServices`, plus inline `✏️` day-plan edit (`IsManuallyEdited = true`).
- **Operator & Technical Manual**: [USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md](../USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md)
- **Brownfield Considerations**:
  - Must gracefully coexist with `TourPlanExportModal`'s existing `daysWithData` structure so tours with booked hotels/excursions display both booked services and daily `Parkur`/`Program` content cleanly.

## 5. User Story Breakdown (Sprint 16)

> Strictly separated into `[Backend]`, `[Frontend]`, and `[QA / E2E]` tickets per project governance rules.

### ⏳ Story 1: [Backend] RoutePlanTemplates & TourDailyPlans Schema, Migration DDL & CRUD APIs
- **Status**: **READY FOR SPRINT 16** | **Lead Team**: `@NebukadnezzarTeam` | **Story Points**: 5 | **Priority**: P1 (High)
- **As a** DMC System Architect,
- **I want** dedicated `RoutePlanTemplates` and `TourDailyPlans` database tables and CRUD endpoints,
- **So that** seasonal route guides and dated tour daily plans persist cleanly without polluting financial `TourServices`.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** the application starts against `UnoErpDb`, **When** EF Core and startup SQL patches execute, **Then** `RoutePlanTemplates` and `TourDailyPlans` exist with unique `(TourId, DayNumber)` indexing and proper cascade/delete behavior.
  - `[AC-02]` **Given** a `TourId`, **When** `GET /api/tours/{tourId}/daily-plan` or `PUT /api/tours/{tourId}/daily-plan` is called, **Then** ordered day rows are returned/updated and manual edits automatically set `IsManuallyEdited = true`.

### ⏳ Story 2: [Backend / AI] Offline Ollama Vision Card-Grid Extractor & Multi-Format Route-Guide Parser
- **Status**: **READY FOR SPRINT 16** | **Lead Team**: `@Enterprise-DAI` | **Story Points**: 8 | **Priority**: P1 (High)
- **As a** Tour Operations Coordinator,
- **I want** the backend to extract structured route cards from poster images (`.jpg`/`.png`), PDFs, `.docx`, and `.xlsx` using local Ollama Vision (`qwen2.5vl:7b`),
- **So that** dense 21-card route infographics can be parsed offline with high accuracy and anomaly detection.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** a multi-card route poster image (e.g., `UNO DMC 2027 Tur Rotaları`), **When** `RouteGuideExtractorService` processes it, **Then** adaptive card-grid cropping + 2× upscaling + `OllamaLlmService.GenerateVisionJsonAsync` extracts each card's `originIata`, `destIata`, `nights`, `days`, `mainCorridor`, `variantKeywords`, and `dailySteps[]`.
  - `[AC-02]` **Given** a card with mismatched metadata (such as `17 Gece / 8 Gün` with 8 daily rows), **When** structural validation runs, **Then** the anomaly is flagged with a suggested correction (`7 Gece / 8 Gün`) in the preview payload rather than failing silently.

### ⏳ Story 3: [Backend / AI] Priority-Ranked Tour Matcher (Mojibake, Overrides, Reversal & ±1–2N Adaptation) + Analyze/Apply APIs
- **Status**: **READY FOR SPRINT 16** | **Lead Team**: `@Enterprise-DAI` | **Story Points**: 8 | **Priority**: P1 (High)
- **As a** Tour Planner,
- **I want** a deterministic and adaptive matching engine with transactional `/analyze` and `/apply` endpoints,
- **So that** every eligible tour is accurately matched (or flagged as Adapted/Unmatched) before writing dated daily plans.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** tours in `UnoErpDb` with legacy prefixes (`BVP07032027` with `(VIE-BER)` in `Destination`), aliases (`MUNZRH07032027`), or UTF-8 mojibake in `Destination`, **When** `POST /api/routeplans/analyze` runs, **Then** parenthesized IATA codes override legacy prefixes, aliases normalize (`MUN`→`MUC`), and mojibake is repaired before matching.
  - `[AC-02]` **Given** a reverse-direction tour (e.g. `PRG→BUD`) or ±1–2 night duration delta (e.g. 5N `BUD→PRG`, 7N `MUNZRH`), **When** matching executes, **Then** the matcher generates a reversed/adapted day schedule tagged `MatchMode = Reversed` or `Adapted` with an explicit adaptation summary, while `0`-night or single-city unmatched tours (`BOH-PRG`) are reported as `Unmatched` with reason.
  - `[AC-03]` **Given** user-approved matches in `POST /api/routeplans/apply`, **When** the transaction commits, **Then** `RoutePlanTemplates` and `TourDailyPlans` are written (`PlanDate = ArrivalDate + DayNumber - 1`), `IsManuallyEdited == true` rows are preserved unless forced, and an `AuditLog` entry is recorded.
  - `[AC-04]` **Given** any tour processed by `POST /api/routeplans/apply`, **When** daily plans are generated, **Then** `COUNT(TourServices WHERE TourId = @tourId)` and all existing `TourServices` records remain 100% unchanged (zero service additions).

### ⏳ Story 4: [Frontend] AI Assistant Route-Guide Upload & Interactive Match Preview Matrix
- **Status**: **READY FOR SPRINT 16** | **Lead Team**: `@NebukadnezzarTeam` + `@Enterprise-DAI` | **Story Points**: 5 | **Priority**: P1 (High)
- **As a** DMC Operator using the Uno Smart Agent,
- **I want** to upload a route-guide image/PDF/DOCX/XLSX in `AIChatDrawer` and review a color-coded Match Preview Matrix,
- **So that** I can inspect warnings, override any template assignment, and confirm batch generation in one click.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** a user uploads a route-guide poster in `AIChatDrawer.tsx`, **When** `/api/routeplans/analyze` returns, **Then** the drawer renders extracted templates, validation warnings, filter controls (`2027 Without Plan`, `All Upcoming`, `Current Project`), and match rows with `Exact` (green), `Adapted/Reversed` (amber), and `Unmatched` (gray) badges.
  - `[AC-02]` **Given** the user adjusts any template override dropdown and clicks **Confirm & Generate Daily Plans**, **When** `/api/routeplans/apply` succeeds, **Then** the drawer reports exact created/skipped/protected counts with clickable links to affected tours.

### ⏳ Story 5: [Frontend] Tour Calendar & TourPlanExportModal Daily Plan Integration + Inline Edit
- **Status**: **READY FOR SPRINT 16** | **Lead Team**: `@NebukadnezzarTeam` | **Story Points**: 5 | **Priority**: P1 (High)
- **As a** Tour Coordinator or Guide,
- **I want** generated `TourDailyPlans` to appear seamlessly inside the Tour Calendar tab and `TourPlanExportModal` (with inline editing),
- **So that** unbooked and booked tours alike render complete daily operational schedules for PDF/PNG export.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** a tour (booked or unbooked) has rows in `TourDailyPlans`, **When** opening the **Tour Calendar & Operating Itinerary** tab (`Day Grid View` and `Timeline Itinerary`) in `Uno_CRM/src/app/projects/[id]/tours/[tourId]/page.client.tsx`, **Then** each day card replaces the repeated tour-title city label and `"Leisure Day in ..."` gray placeholder box with the day's `RouteSegment` (`Parkur`) / city and `ProgramContent` from `TourDailyPlans`, without creating or mutating any `TourServices` items (existing `Hotels`/`Flights`/`Excursions` filter tabs remain driven solely by real booked services).
  - `[AC-02]` **Given** the user edits a day's `ProgramContent` or `RouteSegment` inline and saves, **When** `PUT /api/tours/{tourId}/daily-plan` completes, **Then** the change persists, `IsManuallyEdited` is flagged, and `TourPlanExportModal.tsx` includes the operational schedule in PDF/PNG exports.

### ⏳ Story 6: [QA / E2E] Automated E2E Test Suite (`tests/e2e/test_route_guide_daily_plans.py`)
- **Status**: **READY FOR SPRINT 16** | **Lead Team**: `@NebukadnezzarTeam` + `@Enterprise-DAI` | **Story Points**: 3 | **Priority**: P1 (High)
- **As a** QA / E2E Automation Engineer,
- **I want** an automated E2E suite in `tests/e2e/test_route_guide_daily_plans.py`,
- **So that** poster extraction, real DB edge-case matching, manual-edit protection, and UI export rendering are regression-tested.
- **Acceptance Criteria**:
  - `[AC-01]` Verifies Ollama Vision (`qwen2.5vl:7b`) extraction across the 21-card `UNO DMC 2027` poster and flags the `17 Gece / 8 Gün` anomaly.
  - `[AC-02]` Verifies dry-run matching against real `UnoErpDb` edge cases (`BVP07032027`→`VIE→BER`, `MUNZRH07032027`→`MUC→ZRH` +1N Adapted, `PVB*`→Reversed `PRG→BUD`, `STRSTR*`→Exact, mojibake rows, `BVP01012027`→Unmatched), transactional apply, **zero rows inserted into `TourServices`**, manual-edit preservation, and Tour Calendar `Day Grid View` / Export rendering (verifying `"Leisure Day in ..."` placeholders are replaced by actual `Parkur` & `ProgramContent`).

## 6. Definition of Done
- All 6 child stories (`[Backend]`, `[Frontend]`, `[QA / E2E]`) implemented and verified.
- Automated test suite `tests/e2e/test_route_guide_daily_plans.py` passes cleanly in `tests/e2e/`.
- Financial `TourServices` and P&L calculations confirmed completely unaffected.
- `@NebukadnezzarTeam` (`ProductOwner`, `QAManager`, `E2ETestManager`) and `@Enterprise-DAI` sign-off before closing this Epic.
