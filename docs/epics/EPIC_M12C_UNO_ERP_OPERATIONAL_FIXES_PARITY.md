# `[EPIC-M12C]` — `UNO_ERP` Operational Fixes Parity Pack (Sprint M12 · `26 SP` Open)

**Team:** `@NebukadnezzarTeam` (`ProductOwner`, `TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager`, `E2ETestManager`)  
**Target Repository:** `GErsenCelebi/MyDMCAI` (`C:\Ersen\AIProjects_2026\MyDMCAI`, `origin/main` @ `4889de0`)  
**Target Milestone:** **Sprint M12** (`Milestone #12`, due `2027-06-18`)  
**Target Board:** **MyDMC.ai Project V2 Board `#12`**  
**Upstream Reference:** `GErsenCelebi/UNO_ERP` (`feature/modernization`, deployed & verified live on Pre-prod `https://unodmc.runasp.net`)  
**Companion Adoption Plan:** `docs/UNO_ERP_FIXES_TO_MYDMCAI_SPRINT_M12_ADOPTION_PLAN.md`

---

## Governance Tracking — Already Implemented Fixes (Excluded from Open `26 SP`)

### `M12C-BASE-01` — Verified Baseline Fixes `#1`–`#9` (**`Closed` / `Done`** on Project Board `#12`)
All 9 items are already implemented, verified, and pushed on `origin/main` (`4889de0`). Tracked strictly as a closed `Done` baseline record on Project Board `#12`:
- `#1` Universal Invoice Attachment Inline Preview (`AttachmentPreviewModal.tsx`, `test_invoice_attachment_preview.py`)
- `#2` Test Client Lifecycle Auto-Cleanup (`TestClientLifecycleHelper.cs`, `test_client_lifecycle_and_cleanliness.py`)
- `#3` Tour Import `Adults = Pax` Fallback (`TourImportController.cs`, `test_multi_tour_pax_adults_import.py`)
- `#4` Route Guide Multi-Corridor Matcher (`TourRouteMatcherService.cs`, `test_route_guide_matcher_all_corridors.py`)
- `#5` Sync Fetch Auth Interceptor & Global 401 Auto-Logout (`AuthContext.tsx`, `test_auth_fetch_race_and_401_recovery.py`)
- `#6` Mobile Login & iOS Safari `16px` / `100dvh` Hardening (`globals.css`, `login/page.tsx`)
- `#7` Operational Remarks Author Username Prefix (`page.client.tsx`, `test_operational_remarks_author.py`)
- `#8` Guide Excursion Sales Persistence (`ExcursionSalesSyncService.cs`)
- `#9` Mobile Android/iOS Tour Detail & Project Detail Scrollable Tabs & Header KPI Fix (`page.client.tsx`, `test_mobile_tour_detail_tabs.py`)

### `M12C-WIP-01` — Local WIP Fixes `#10`–`#11` (**`In Review`** → Flip to `Done` Upon Commit & Push)
Implemented locally with multi-tenant Playwright E2E specs; **not** scheduled as open engineering work below. Per Project Rule #2, flip to `Closed` / `Done` via `publish_sprint_m12c_to_github.ps1 -MarkWipAsDone` once committed and pushed to `origin/main`:
- `#10` Projects Kanban Board Lane Movement: `MyDmc.Api/Controllers/ProjectsController.cs` (`PATCH /api/projects/{id}/status` with tenant-status validation + `Guide` `403`), `MyDmc.Web/src/app/projects/page.tsx`, `projects/[id]/page.client.tsx`, `tests/e2e/projects-board-lane-movement.spec.ts` (`TC-PRJ-LANE-01..03`).
- `#11` Tour Plan Export Modal: `MyDmc.Web/src/app/projects/[id]/tours/[tourId]/TourPlanExportModal.tsx` (`dailyPlan` wrapped Canvas + `#mydmc-tour-plan-print-iframe` A4 vector PDF), `tests/e2e/tour-plan-export.spec.ts` (`TC-EXP-01`).

---

## Open Sprint M12C Implementation Stories (`4` Missing Fixes · `26 SP`)

## Story 1 — `[Backend] M12-BE-03` (`4 SP` · `P0` · `M`)
**Title:** Multi-Tenant Tour Calendar Daily-Plan Delete/Sync-Days API & Automatic Stale-Day Trimming on `PutTour` (Track 1)

### Target Files (`MyDmc.Api`)
- `MyDmc.Api/Controllers/RoutePlansController.cs`
- `MyDmc.Api/Services/RoutePlanning/TourRouteMatcherService.cs`
- `MyDmc.Api/Controllers/ToursController.cs` (`PutTour`)

### API Contracts
1. **`DELETE /api/tours/{tourId:int}/daily-plan/{dayNumber:int}?removeDayFromTour=false|true`**
   - Scoped strictly to active `TenantId` via EF Core global filter; returns `404` for cross-tenant `tourId`.
   - Rejects `Guide` role (`403`).
   - When `removeDayFromTour=false`: clears/deletes the `TourDailyPlans` row for `dayNumber`.
   - When `removeDayFromTour=true`: deletes `dayNumber`, re-sequences subsequent `DayNumber > dayNumber` downward by `1`, and decrements `Tour.EndDate` by `1` day (preserving minimum 1-day tour).
2. **`POST /api/tours/{tourId:int}/daily-plan/sync-days`**
   - Request body: `{ trimStaleDays?: bool, regenerateMissingDays?: bool, days?: DailyPlanDayDto[] }`
   - Trims `TourDailyPlans` rows where `DayNumber > totalTourDays` when `trimStaleDays == true`.
   - Returns `{ tourId, totalDays, removedCount, updatedCount, dailyPlans }`.
3. **`ToursController.PutTour` Auto Stale-Day Trim:**
   - Whenever `Tour.ArrivalDate` or `Tour.EndDate` is shortened, automatically removes `TourDailyPlans` rows with `DayNumber > newTotalDays` within the same transaction.

### Atomic Sub-Tasks (`<= 120 min` each)
- [ ] Add `DeleteDailyPlanDayAsync` & `SyncTourDailyPlansAsync` in `TourRouteMatcherService.cs` with `TenantId` safety (`90m`)
- [ ] Wire `DELETE .../daily-plan/{dayNumber}` and `POST .../daily-plan/sync-days` in `RoutePlansController.cs` + `Guide` `403` guard (`60m`)
- [ ] Add automatic stale-day trimming inside `ToursController.PutTour` (`45m`)

---

## Story 2 — `[Backend] M12-BE-04` (`8 SP` · `P0` · `M`)
**Title:** Multi-Tenant `TourServices.TimeOfDay` Migration, Atomic `PATCH /api/tourservices/reschedule` (Date + Day/Night), Excursion Date Mirroring/Defaulting & Sync Preservation (Tracks 2–4)

### Target Files (`MyDmc.Api`)
- `MyDmc.Api/Models/TourService.cs`
- `MyDmc.Api/Program.cs` *(idempotent startup migration)*
- `MyDmc.Api/Services/ExcursionSalesSyncService.cs`
- `MyDmc.Api/Controllers/TourServicesController.cs`

### Idempotent SQL Migration (`Program.cs`)
```sql
IF COL_LENGTH('dbo.TourServices', 'TimeOfDay') IS NULL
    ALTER TABLE [dbo].[TourServices] ADD [TimeOfDay] NVARCHAR(16) NULL;
```
> Aligned with Sprint M12 `[EPIC-M12B]` (`#84`–`#87`): `"Day"` | `"Night"` | `NULL` (auto) serves as the single canonical Day/Night field shared with `DayTrip` / `NightProgramme` slot-clash checks.

### API & Sync Contracts
1. **`TourService.cs`:** Add `[MaxLength(16)] public string? TimeOfDay { get; set; }`.
2. **Excursion Date Mirroring & Defaulting (`PostTourService` & `PutTourService`):**
   - For Category `6` or `ExcursionId != null` or `ExcursionPackageId != null`:
     - Resolve `effExcDate = ServiceDate ?? StartDate ?? (changed date vs priorRow) ?? tour.ArrivalDate.Date`.
     - Mirror `effExcDate` across `ServiceDate`, `StartDate`, `EndDate`, and `ServiceEndDate` (preserving time-of-day).
   - Normalize `TimeOfDay` via `NormalizeTimeOfDay(raw)` (`"Day"` | `"Night"` | `null`).
   - On `PutTourService`, when explicit `TimeOfDay != null` and `ExcursionId.HasValue` and `ServiceDate.HasValue`, propagate `TimeOfDay` to sibling Revenue/Expense rows matching `(TenantId, TourId, ExcursionId, ServiceDate.Date)`.
3. **`PATCH /api/tourservices/reschedule`:**
   - Request: `{ tourId: int, serviceIds: int[], targetDate?: string ("YYYY-MM-DD"), timeOfDay?: "Day" | "Night" }`.
   - Rejects `Guide` role (`403`). Requires at least one of `targetDate` or `timeOfDay` (`400`).
   - Strictly filters `ts.TourId == request.TourId && targetIds.Contains(ts.Id)` under active `TenantId` global filter (`404` if empty/cross-tenant).
   - Updates date (preserving existing time-of-day on `DateTime`) and/or `TimeOfDay` atomically across all matched rows.
   - Returns `{ updatedCount, tourId, targetDate, timeOfDay, serviceIds }`.
4. **`ExcursionSalesSyncService.SyncSalesToTourServicesAsync`:**
   - Preserve existing explicit `svc.TimeOfDay` values (`preservedExcTimeOfDay`, `preservedPkgTimeOfDay`) across AR/AP re-syncs.
   - Default `startDate` / `endDate` to `tour.ArrivalDate.Date` (`Year > 1900`) when neither explicit nor preserved date exists.

### Atomic Sub-Tasks (`<= 120 min` each)
- [ ] Add `TourService.TimeOfDay` property + idempotent SQL column check in `Program.cs` (`30m`)
- [ ] Update `ExcursionSalesSyncService.cs` to preserve `TimeOfDay` and default missing dates to `tour.ArrivalDate.Date` (`60m`)
- [ ] Update `TourServicesController.cs` (`PostTourService`, `PutTourService` date mirroring + sibling `TimeOfDay` sync) (`90m`)
- [ ] Add/extend `PATCH /api/tourservices/reschedule` supporting `targetDate`, `timeOfDay`, or both + `TenantId` guard (`60m`)

---

## Story 3 — `[Frontend] M12-FE-04` (`4 SP` · `P0` · `M`)
**Title:** Tour Calendar Inline Itinerary/Day Editor Modal (`TourItineraryDaysEditorModal.tsx`) & Auto-Trim Banner (Track 1)

### Target Files (`MyDmc.Web`)
- `MyDmc.Web/src/components/route-plans/TourItineraryDaysEditorModal.tsx` *(new)*
- `MyDmc.Web/src/app/projects/[id]/tours/[tourId]/page.client.tsx`

### Requirements
- Toolbar **`Edit Itinerary / Days`** button and amber **`Trim Extra Days`** banner when `dailyPlans.some(dp => dp.dayNumber > totalDays)`.
- Per-day Edit (pencil) and Delete (trash) actions in both **Grid** and **Timeline** views (hidden for `Guide` role).
- Modal supports adding/editing/deleting individual day plans and calling `DELETE .../daily-plan/{dayNumber}` or `POST .../daily-plan/sync-days`.

### Atomic Sub-Tasks (`<= 120 min` each)
- [ ] Port `TourItineraryDaysEditorModal.tsx` into `MyDmc.Web` with tenant-neutral theming (`90m`)
- [ ] Wire toolbar CTA, `Trim Extra Days` banner, and Grid/Timeline day Edit/Delete actions (`75m`)

---

## Story 4 — `[Frontend] M12-FE-05` (`6 SP` · `P0` · `M`)
**Title:** Calendar Excursion 1-Click `Move to:` + Drag-and-Drop + Out-of-Range Strip, Services Date Coalescing & `[Day | Night]` Selector (Tracks 2–4)

### Target Files (`MyDmc.Web`)
- `MyDmc.Web/src/app/projects/[id]/tours/[tourId]/page.client.tsx`

### Requirements
1. **Services Tab Date Coalescing (`getServiceDetails`):**
   - For `Guide` / `Hotel`: coalesce `startDate || serviceStartDate || serviceDate` and `endDate || serviceEndDate`.
   - For `Excursion` (`cat === 'Excursion' || svc.excursionId != null || svc.excursionPackageId != null`): coalesce `serviceDate || startDate || serviceStartDate || tour?.arrivalDate`.
   - Parse explicit times via regex `/T(\d{2}):(\d{2})/` (skipping `00:00`) — **never** `new Date(iso).getHours()`.
   - Default `serviceDate` to `tour.arrivalDate` in `openServiceModal`; mirror `serviceDate`, `startDate`, `endDate`, `serviceEndDate` + `timeOfDay` in `handleAddService`.
2. **Calendar Excursion Reschedule & DnD:**
   - Track `serviceIds: number[]` per deduplicated card (combining paired Revenue + Expense rows).
   - Render **`Move to:`** dropdown (`move-excursion-select-${exc.id}` / `timeline-move-excursion-select-${exc.id}`) and drag-and-drop onto `calendar-day-card-${dayIndex}`.
   - Render **Out-of-Range Excursions** rescue strip whenever `esDate < firstDayStr || esDate > lastDayStr`.
3. **Day / Night Selector & Smart Auto-Detection:**
   - Add `timeOfDay?: 'Day' | 'Night' | null` to `TourService` TS interface.
   - Add `inferExcursionTimeOfDay(svc, excObj)`: explicit `svc.timeOfDay` wins; checks `excObj.publicCategory === 'DinnerProgramme'`, `excObj.type`, expanded multilingual keywords (`night|dinner|evening|sunset|cruising|gece|\bgec\.|ortacag|ortaçağ|cigan|çigan|folklor|aksam|akşam|gala|illuminated|dinner cruise`), and explicit `T(18..23):mm` hour.
   - Render compact segmented **`[Day | Night]`** toggle buttons on **Grid** (`excursion-timeofday-day/night-${exc.id}`) and **Timeline** (`timeline-excursion-timeofday-day/night-${exc.id}`) cards (`e.stopPropagation()`; Guide role keeps static badge).
   - Render **`Tour Time of Day (Calendar Label)`** `[Day Tour | Night Tour]` selector inside Add/Edit Excursion modal (`modal-excursion-timeofday-day/night`), auto-suggesting from dropdown selection while staying overridable.

### Atomic Sub-Tasks (`<= 120 min` each)
- [ ] Add `TourService.timeOfDay`, `inferExcursionTimeOfDay`, `getServiceDetails` fix & 4-date mirroring (`60m`)
- [ ] Wire `serviceIds`, `Move to:` dropdowns, DnD handlers & Out-of-Range Excursions strip (`90m`)
- [ ] Wire Calendar Grid/Timeline `[Day | Night]` toggles & Add/Edit Excursion modal selector (`90m`)

---

## Story 5 — `[QA] M12-QA-04` (`4 SP` · `P0` · `S`)
**Title:** Cross-Tenant Isolation xUnit & 4 New Playwright E2E Parity Specs on `8100`/`8101` (Tracks 1–4)

### Target Files
- `MyDmc.Api.Tests/` (xUnit: `RescheduleTourServices` cross-tenant `404`, `Guide` `403`, paired sibling sync, `PutTour` stale-day trim, `ExcursionSalesSyncService` `TimeOfDay` & `ArrivalDate` preservation, `ZeroHardcodedTenantBranchArchTests`)
- `tests/e2e/tour-calendar-itinerary-days-editor.spec.ts` *(new)*
- `tests/e2e/excursion-reschedule-dnd.spec.ts` *(new)*
- `tests/e2e/services-excursion-date-visibility.spec.ts` *(new)*
- `tests/e2e/excursion-day-night-selector.spec.ts` *(new)*

### Definition of Done (All Open Stories)
- `dotnet test MyDmc.Api.Tests` passes `100%` (including `ZeroHardcodedTenantBranchArchTests`).
- `npx tsc --noEmit` in `MyDmc.Web` exits `0`.
- All 4 new Playwright E2E specs pass against `http://localhost:8100` / `http://localhost:8101` with `0` console errors, `0` page errors, `0` HTTP 5xx, and full temporary-row cleanup in `finally`.
- No issue marked **Done** until both Backend and Frontend are verified and pushed (Project Rules #2, #3, #4, #5).
