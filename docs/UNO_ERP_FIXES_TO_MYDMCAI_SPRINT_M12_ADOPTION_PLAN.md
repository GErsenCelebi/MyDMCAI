# `UNO_ERP` Operational Fixes → `MyDMC.ai` Parity Review & Sprint M12C Adoption Plan

**Prepared by:** `@NebukadnezzarTeam` (`ProductOwner`, `TechLead`, `FSDeveloper`, `FrontendLeadDeveloper`, `QAManager`)  
**Upstream Source:** `GErsenCelebi/UNO_ERP` (`feature/modernization`, deployed & verified live on Pre-prod `https://unodmc.runasp.net`)  
**Target Platform:** `GErsenCelebi/MyDMCAI` (`origin/main` @ `4889de0`) · [Sprint M12 Milestone (`#12`, due `2027-06-18`)](https://github.com/GErsenCelebi/MyDMCAI/milestone/12) · [MyDMC.ai Project V2 Board (`#12`)](https://github.com/users/GErsenCelebi/projects/12/views/1)  
**Open Scope Added to Sprint M12:** **`[EPIC-M12C]`** (`6` open issues: `1` Epic + `2` `[Backend]` + `2` `[Frontend]` + `1` `[QA]` · **`26 SP`**), directly complementing existing Sprint M12 Epics [`#79`–`#83`](https://github.com/GErsenCelebi/MyDMCAI/issues/79) (`[EPIC-M12]`, Financial Close Gate), [`#84`–`#87`](https://github.com/GErsenCelebi/MyDMCAI/issues/84) (`[EPIC-M12B]`, Bi-Directional Excursion Day-Slot Sync), and `#88`–`#90` (AI Invoice Attachment Reviewer).

> [!IMPORTANT]
> **Project Rule #2 Governance Applied:**
> - **9 already-implemented fixes** (pushed on `origin/main` `4889de0`) are grouped under **`M12C-BASE-01`** → **Closed / `Done`** on Project Board `#12` (zero duplicate engineering work).
> - **2 locally implemented & multi-tenant E2E-tested fixes** (`#10` Projects Kanban & `#11` Tour Plan Export PDF/PNG) are separated under **`M12C-WIP-01`** → **`In Review` (Pending Commit/Push)** so they can be flipped straight to **`Done`** the moment they are pushed to `origin/main` (removed from `M12-BE-03`/`M12-FE-04`/`M12-QA-04` so zero duplicate work is scheduled!).
> - **Only the 4 genuinely unimplemented fixes (`#12`–`#15`)** remain **Open / `Ready`** under **`[EPIC-M12C]` (`26 SP`)**.

---

## 1. Existing `GErsenCelebi/MyDMCAI` Issues Audit (`#1`–`#90`)

Full live audit of all **`90`** issues on `GErsenCelebi/MyDMCAI`:

| Issue Range | Milestone | GitHub State | Live Codebase Verification | Project Board `#12` Action |
| :--- | :--- | :---: | :--- | :--- |
| `#1`–`#14`, `#20`–`#78` (`73` issues) | `M1`–`M5`, `M7`–`M11` | **`closed`** | Previously implemented & pushed (`73f1ea..4889de0`) | **Phase 1 sync ensures all `73` cards are set to `Done` on Board `#12`** |
| `#15`–`#19` (`5` issues) | Sprint `M6` (`#4`) | **`open`** | Verified **0% implemented** (`TenantIntegrationSecrets`, `IAccountingExportAdapter`, `/settings/integrations` absent) | **Keep `Open` (`Ready`)** per Project Rule #2 |
| `#79`–`#90` (`12` issues) | Sprint `M12` (`#12`) | **`open`** | Verified **0% implemented** (`FinancialCloseStatus`, `TourExcursionSchedules`, `IInvoiceAttachmentAiProcessor` absent) | **Keep `Open` (`Ready`)** per Project Rule #2 |

---

## 2. Consolidated 15-Item Fixes Review — 3-Tier Status Classification

### Tier 1 — **`Done` (`9` Fixes · Implemented, Tested & Pushed on `origin/main` `4889de0`) → `M12C-BASE-01`**
| # | Fix / Capability | Status | Verified Evidence in `MyDMCAI` |
| :-: | :--- | :---: | :--- |
| **1** | **Universal Invoice Attachment Inline Preview (Excel / Office / PDF)** | **`Done`** | `MyDmc.Web/src/components/AttachmentPreviewModal.tsx`, `FEATURE_FLAGS.InvoiceTab_UniversalAttachmentPreview`, `tests/e2e/test_invoice_attachment_preview.py` |
| **2** | **Test Client Lifecycle Auto-Cleanup (`*Client*`)** | **`Done`** | `MyDmc.E2E.Tests/TestClientLifecycleHelper.cs`, `tests/e2e/test_client_lifecycle_and_cleanliness.py` |
| **3** | **Tour Import `Adults = Pax` Fallback** | **`Done`** | `MyDmc.Api/Controllers/TourImportController.cs`, `tests/e2e/test_multi_tour_pax_adults_import.py` |
| **4** | **Route Guide Multi-Corridor Matcher (`HAMBER`, `STRSTR`, `STRDUS`, `BGY`, `BER`, `WAW`, etc.)** | **`Done`** | `MyDmc.Api/Services/RoutePlanning/TourRouteMatcherService.cs`, `tests/e2e/test_route_guide_matcher_all_corridors.py` |
| **5** | **Sync Fetch Auth Interceptor & Global 401 Auto-Logout** | **`Done`** | `MyDmc.Web/src/context/AuthContext.tsx`, `tests/e2e/test_auth_fetch_race_and_401_recovery.py` |
| **6** | **Mobile Login & iOS Safari `16px` / `100dvh` Hardening** | **`Done`** | `MyDmc.Web/src/app/globals.css`, `MyDmc.Web/src/app/login/page.tsx` |
| **7** | **Operational Remarks Author Username Prefix (`before @`)** | **`Done`** | `MyDmc.Web/src/app/projects/[id]/tours/[tourId]/page.client.tsx`, `tests/e2e/test_operational_remarks_author.py` |
| **8** | **Guide Excursion Sales Persistence (`SourceExcursionSalesSync`)** | **`Done`** | `MyDmc.Api/Services/ExcursionSalesSyncService.cs` |
| **9** | **Mobile Android/iOS Tour Detail & Project Detail Scrollable Tabs & Header KPI Fix** | **`Done`** | `overflow-x-auto no-scrollbar touch-pan-x` in `page.client.tsx`, `tests/e2e/test_mobile_tour_detail_tabs.py` |

### Tier 2 — **Implemented Locally — Pending Commit/Push → `M12C-WIP-01` (`2` Fixes)**
> Per Project Rule #2, these are **not** marked `Done` until committed & pushed to `origin/main`. Both already have multi-tenant Playwright E2E specs written specifically for `MyDMCAI` (`8101`).

| # | Fix / Capability | Status | Verified Files & E2E Specs in `MyDMCAI` |
| :-: | :--- | :---: | :--- |
| **10** | **Projects Kanban Board Lane Movement (`PATCH /api/projects/{id}/status`)** | **`In Review`** (Push → `Done`) | `MyDmc.Api/Controllers/ProjectsController.cs` (with tenant-status validation & `Guide` `403`), `MyDmc.Web/src/app/projects/page.tsx`, `projects/[id]/page.client.tsx`, `tests/e2e/projects-board-lane-movement.spec.ts` (`TC-PRJ-LANE-01..03` incl. cross-tenant `400` guard) |
| **11** | **Tour Plan Export Modal — Clean A4 Print Iframe PDF & 2800px Wrapped PNG** | **`In Review`** (Push → `Done`) | `MyDmc.Web/src/app/projects/[id]/tours/[tourId]/TourPlanExportModal.tsx` (`dailyPlan` Canvas + `#mydmc-tour-plan-print-iframe`), `tests/e2e/tour-plan-export.spec.ts` (`TC-EXP-01`) |

### Tier 3 — **`Open / Ready` in Sprint M12 → `[EPIC-M12C]` (`4` Fixes · `26 SP`)**
| # | Track & Capability | Live `MyDMCAI` Status | Target Story(ies) |
| :-: | :--- | :---: | :--- |
| **12** | **Track 1: Tour Calendar Inline Itinerary & Day Editor + Auto Stale-Day Trimming** | **0% Implemented** | `M12-BE-03` (`4 SP`) + `M12-FE-04` (`4 SP`) + `M12-QA-04` |
| **13** | **Track 2: Calendar Excursion 1-Click `Move to:` Dropdown + Drag-and-Drop + Out-of-Range Strip** | **0% Implemented** | `M12-BE-04` (`8 SP`) + `M12-FE-05` (`6 SP`) + `M12-QA-04` |
| **14** | **Track 3: Services Tab Excursion Date Visibility & Backend Persistence/Defaulting** | **0% Implemented** | `M12-BE-04` (`8 SP`) + `M12-FE-05` (`6 SP`) + `M12-QA-04` |
| **15** | **Track 4: Excursion Day / Night Selector & Smart Auto-Detection (`TourServices.TimeOfDay`)** | **0% Implemented** | `M12-BE-04` (`8 SP`) + `M12-FE-05` (`6 SP`) + `M12-QA-04` |

---

## 3. Multi-Tenant Platform Adaptations (`Uno_ERP` → `MyDMC.ai`)

| Dimension | `UNO_ERP` (Single-Tenant Reference) | `MyDMC.ai` (Multi-Tenant Platform — Sprint M12C) |
| :--- | :--- | :--- |
| **4-Ring `TenantId` Isolation** | Single-DB `TourId` / `ServiceIds` lookups | All new queries/mutations in `RoutePlansController`, `TourRouteMatcherService`, `ToursController.PutTour`, `TourServicesController.RescheduleTourServices`, and `ExcursionSalesSyncService` run strictly through EF Core global `TenantId` query filters + `TenantSaveChangesInterceptor` (cross-tenant `ServiceIds` return `404`). |
| **Anti-Corrosion (`ZeroHardcodedTenantBranchArchTests`)** | Hardcoded Turkish/English regex keywords | Ship universal multilingual default matcher in `inferExcursionTimeOfDay` (`night`, `dinner`, `evening`, `sunset`, `cruising`, `gece`, `gec.`, `ortacag`, `cigan`, `folklor`, `aksam`, `gala`, `dinner cruise` + `publicCategory === 'DinnerProgramme'`), extensible per tenant via Layer-2 `[dbo].[Ai_TenantSkillOverlays]` / `ServiceMapConfig` with **zero** `tenantSlug == "uno-dmc"` branches. |
| **Canonical Field Sharing with `[EPIC-M12B]` (`#84`–`#87`)** | Standalone `TourServices.TimeOfDay` (`"Day"` \| `"Night"` \| `NULL`) | Share **`TourServices.TimeOfDay`** directly with `[EPIC-M12B]`'s `DayTrip` / `NightProgramme` slot-clash guard — single source of truth across Tour Calendar, Services table, Edit modal, and Guide Excursion Sales. |
| **Local Port Isolation** | `8000` (UI) / `8001` (API + SPA) | All Playwright E2E specs target **`8100` (UI) / `8101` (API + SPA)**. |
| **E2E Storage Rule (Project Rule #5)** | `tests/e2e/*.py` | All specs stored directly under `C:\Ersen\AIProjects_2026\MyDMCAI\tests\e2e\`. |

---

## 4. Sprint M12C GitHub Backlog & Status Matrix

| Issue ID | Type | Title | Milestone / Board Status | SP |
| :---: | :---: | :--- | :---: | :---: |
| **`M12C-BASE-01`** | Tracking (Closed) | Verified `UNO_ERP` Operational Fixes Baseline (`#1`–`#9` — Already Implemented & Pushed on `4889de0`) | `M12` · **`Closed` / `Done`** | `0 SP` |
| **`M12C-WIP-01`** | Tracking (In Review) | Projects Kanban Lane Movement & Tour Plan Export PDF/PNG (`#10`–`#11` — Local WIP, E2E Ready) | `M12` · **`In Review`** *(→ `Done` on push)* | `0 SP` |
| **`[EPIC-M12C]`** | **EPIC** | `UNO_ERP` Operational Fixes Parity Pack (Tracks 1–4: Calendar Day Editor, Excursion Move/DnD, Services Date & Day/Night Selector) | `M12` · **`Open` / `Ready`** | **`26 SP`** |
| **`M12-BE-03`** | `[Backend]` | Multi-Tenant Tour Calendar Daily-Plan Delete/Sync-Days API & Automatic Stale-Day Trimming on `PutTour` (Track 1) | `M12` · **`Open` / `Ready`** | **`4 SP`** |
| **`M12-BE-04`** | `[Backend]` | Multi-Tenant `TourServices.TimeOfDay` Migration, Atomic `PATCH /api/tourservices/reschedule` (Date + Day/Night), Date Mirroring/Defaulting & Sync Preservation (Tracks 2–4) | `M12` · **`Open` / `Ready`** | **`8 SP`** |
| **`M12-FE-04`** | `[Frontend]` | Tour Calendar Inline Itinerary/Day Editor Modal (`TourItineraryDaysEditorModal.tsx`) & Auto-Trim Banner (Track 1) | `M12` · **`Open` / `Ready`** | **`4 SP`** |
| **`M12-FE-05`** | `[Frontend]` | Calendar Excursion 1-Click `Move to:` + DnD + Out-of-Range Strip, Services Date Coalescing & `[Day \| Night]` Selector (Tracks 2–4) | `M12` · **`Open` / `Ready`** | **`6 SP`** |
| **`M12-QA-04`** | `[QA]` | Cross-Tenant Isolation xUnit & 4 New Playwright E2E Parity Specs on `8100`/`8101` (Tracks 1–4) | `M12` · **`Open` / `Ready`** | **`4 SP`** |

---

## 5. GitHub Sync Script & Blocker Status

> [!WARNING]
> **GitHub CLI Live Sync Blocker Recorded:**
> `gh.cmd` in this environment fails downloading `gh_2.103.3_windows_amd64.zip` with `curl: (60) schannel: SEC_E_UNTRUSTED_ROOT (0x80090325)`, and no system `gh.exe` is installed. Once `gh` is available on this machine, run:
> ```powershell
> # Preview all Board #12 sync + issue actions without writing:
> pwsh -File "C:\Ersen\AIProjects_2026\MyDMCAI\docs\epics\publish_sprint_m12c_to_github.ps1" -WhatIf
>
> # Sync all 73 closed issues to Done + create M12C-BASE-01 (Done), M12C-WIP-01 (In Review), and 6 open M12C issues (26 SP):
> pwsh -File "C:\Ersen\AIProjects_2026\MyDMCAI\docs\epics\publish_sprint_m12c_to_github.ps1"
>
> # After committing & pushing #10 and #11 to origin/main, also close M12C-WIP-01 & mark it Done on Board #12:
> pwsh -File "C:\Ersen\AIProjects_2026\MyDMCAI\docs\epics\publish_sprint_m12c_to_github.ps1" -MarkWipAsDone
> ```
