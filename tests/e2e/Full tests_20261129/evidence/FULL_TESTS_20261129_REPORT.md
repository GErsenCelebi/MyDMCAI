# UNO ERP — Full Baseline Test Suite Report (`Full tests_20261129`)

- **Overall Status**: **PASS (100%)**
- **Baseline Version / Commit**: `29112026` (`a35cf26`)
- **Target Environment**: `http://localhost:8001` (Localhost ONLY — Production blocked)
- **Executed At (UTC)**: `2026-12-12T22:00:28.568135+00:00` → `2026-12-12T22:03:14.015684+00:00`
- **Total Duration**: `165.45s`
- **Totals**: **179/179 Passed** (100.0%), **0 Failed**
- **Evidence Integrity**: `43` PNG screenshots (`43` unique SHA-256 hashes, 0 duplicates), `4` non-empty partition JSON files, LocalDB QA residual rows = `0`.

## Partition Scorecard

| Partition | Scope | Passed | Failed | Total | Pass Rate | Duration (s) | Status |
|:---:|:---|---:|---:|---:|---:|---:|:---:|
| `P1` | API Contract, Invariants & SecOps/RBAC Matrix | 45 | 0 | 45 | 100.0% | 4.12 | **PASS** |
| `P2` | Full UI Screens & Interactive Workflows (Playwright Chrome) | 35 | 0 | 35 | 100.0% | 143.46 | **PASS** |
| `P3` | Mobile Guide Excursion Sales & Responsive Viewports | 6 | 0 | 6 | 100.0% | 14.06 | **PASS** |
| `P4` | Backend xUnit Suite (Uno_API.Tests) | 93 | 0 | 93 | 100.0% | 3.44 | **PASS** |

## P1: API Contract, Invariants & SecOps/RBAC Matrix

| Test ID | Category | Test Case | Status | Time (ms) | Verification Details |
|:---|:---|:---|:---:|---:|:---|
| `TC-API-01` | API Availability | GET /api/projects | **PASS** | 36.5 | HTTP 200, 25 records, 8066 B |
| `TC-API-02` | API Availability | GET /api/tours | **PASS** | 55.9 | HTTP 200, 256 records, 266778 B |
| `TC-API-03` | API Contract | Tours 30-day Retention Filter & X-Archived-* Headers | **PASS** | 126.7 | all=256, active=240, archived=16 (completed=16, cancelled=0, cutoff=30d, leaked=0) |
| `TC-API-04` | API Availability | GET /api/clients | **PASS** | 8.9 | HTTP 200, 6 records, 2458 B |
| `TC-API-05` | API Availability | GET /api/hotels | **PASS** | 10.4 | HTTP 200, 33 records, 23493 B |
| `TC-API-06` | API Availability | GET /api/guides | **PASS** | 8.4 | HTTP 200, 12 records, 4085 B |
| `TC-API-07` | API Availability | GET /api/drivers | **PASS** | 10.1 | HTTP 200, 1 records, 104 B |
| `TC-API-08` | API Availability | GET /api/transportcompanies | **PASS** | 8.2 | HTTP 200, 7 records, 2630 B |
| `TC-API-09` | API Availability | GET /api/vendors | **PASS** | 30.7 | HTTP 200, 16 records, 5881 B |
| `TC-API-10` | API Availability | GET /api/excursions | **PASS** | 12.2 | HTTP 200, 42 records, 12358 B |
| `TC-API-11` | API Contract | Excursion Packages / Tour Packs Contract | **PASS** | 39.0 | 2 Tour Packs verified across both /excursionpackages & /excursion-packages |
| `TC-API-12` | API Availability | GET /api/servicecategories | **PASS** | 8.6 | HTTP 200, 22 records, 3850 B |
| `TC-API-13` | API Availability | GET /api/projectstatuses | **PASS** | 7.5 | HTTP 200, 6 records, 249 B |
| `TC-API-14` | API Availability | GET /api/tourstatuses | **PASS** | 10.3 | HTTP 200, 6 records, 256 B |
| `TC-API-15` | API Availability | GET /api/tourstatuscheckpoints | **PASS** | 36.2 | HTTP 200, 10 records, 2780 B |
| `TC-API-16` | API Contract | Feature Flags (All 12 Enabled by Default) | **PASS** | 11.9 | 12/12 Feature Flags active & enabled by default |
| `TC-API-17` | API Contract | ExcelMapping Definitions & Header Tagging Engine | **PASS** | 161.1 | 21 field definitions + 5/5 multi-language headers resolved accurately |
| `TC-API-18` | API Contract | ExcelMapping Values & Canonical Value Resolution | **PASS** | 40.5 | 3 value mappings + 4/4 canonical Gender variants matched |
| `TC-API-19` | API Contract | Dashboard Analytics & Overview Contract | **PASS** | 265.3 | analytics & overview verified (25 Gantt projects) |
| `TC-API-20` | API Contract | Executive KPIs & Tour Performance League projectId Contract | **PASS** | 697.0 | executive-kpis & executive-summary verified; 92/92 tourLeague items have valid projectId |
| `TC-API-21` | API Availability | GET /api/tourcalendar | **PASS** | 217.0 | HTTP 200, 256 records, 136658 B |
| `TC-API-22` | API Availability | GET /api/bookings | **PASS** | 55.2 | HTTP 200, 349 records, 56230 B |
| `TC-API-23` | API Availability | GET /api/invoices | **PASS** | 49.6 | HTTP 200, 2 records, 4712 B |
| `TC-API-24` | API Availability | GET /api/passengers | **PASS** | 50.9 | HTTP 200, 955 records, 286911 B |
| `TC-API-25` | API Availability | GET /api/auditlogs | **PASS** | 17.6 | HTTP 200, 100 records, 32653 B |
| `TC-API-26` | API Availability | GET /api/rolepermissions | **PASS** | 12.3 | HTTP 200, 57 records, 7192 B |
| `TC-API-27` | API Contract | AI Knowledge Base Items (>= 495 Items) | **PASS** | 60.6 | HTTP 200, 626 AI Knowledge items (>= 495 baseline threshold), 780778 B |
| `TC-API-28` | API Contract | POST /api/ai/chat Live RAG Query | **PASS** | 166.6 | HTTP 200, grounded response length=1547 chars |
| `TC-API-29` | API Contract | GET /api/projects/storage-audit (Admin) | **PASS** | 30.0 | HTTP 200, storage exists=True, 28 project folders audited |
| `TC-API-30` | API Availability | GET /api/auth/users | **PASS** | 8.5 | HTTP 200, 19 users, 3167 B |
| `TC-API-31` | API Contract | Tour Services & Tour Excursion Sales API Contract | **PASS** | 253.3 | Tour 6153 services=39; Tour 6098 excursion-sales pax=44, excursions=42 |
| `TC-API-32` | API Contract | Activity Heartbeat 1-Min Multi-Tab Dedup & End | **PASS** | 49.9 | Tab A recorded (dedup=False), Tab B deduplicated (dedup=True), session ended HTTP 200 |
| `TC-API-33` | API Contract | Reports User Hours Mathematical SUM Invariants (Admin & Manager) | **PASS** | 58.8 | Admin & Manager HTTP 200; 22 users, GrandSUM=425m exact across User/Daily/Module |
| `TC-API-34` | API Contract | Reports User Hours 3-Sheet Excel Export (.xlsx Zip Check) | **PASS** | 996.8 | Valid 3-sheet .xlsx verified (14095 bytes, PK zip XML valid) |
| `TC-SEC-01` | SecOps & RBAC | Unauthenticated Requests Rejected (HTTP 401) | **PASS** | 43.0 | All 6 protected endpoints rejected anonymous access with HTTP 401 |
| `TC-SEC-02` | SecOps & RBAC | Identity Header Spoofing Without JWT Rejected (HTTP 401) | **PASS** | 12.3 | Header identity spoofing blocked (HTTP 401) on /projects & /reports/user-hours |
| `TC-SEC-03` | SecOps & RBAC | TourAdmin Blocked on /api/reports/user-hours (HTTP 403) | **PASS** | 9.8 | TourAdmin JWT blocked from /api/reports/user-hours (HTTP 403) |
| `TC-SEC-04` | SecOps & RBAC | TourAdmin Blocked on /api/reports/user-hours/export (HTTP 403) | **PASS** | 7.2 | TourAdmin JWT blocked from /api/reports/user-hours/export (HTTP 403) |
| `TC-SEC-05` | SecOps & RBAC | TourAdmin Blocked on /api/projects/storage-audit (HTTP 403) | **PASS** | 7.3 | TourAdmin JWT blocked from /api/projects/storage-audit (HTTP 403) |
| `TC-SEC-06` | SecOps & RBAC | Guide Blocked on /api/reports/user-hours (HTTP 403) | **PASS** | 11.5 | Guide JWT blocked from /api/reports/user-hours (HTTP 403) |
| `TC-SEC-07` | SecOps & RBAC | Guide Blocked on /api/reports/user-hours/export (HTTP 403) | **PASS** | 8.7 | Guide JWT blocked from /api/reports/user-hours/export (HTTP 403) |
| `TC-SEC-08` | SecOps & RBAC | Guide Blocked on /api/dashboard/executive-kpis (HTTP 403) | **PASS** | 8.9 | Guide JWT blocked from /api/dashboard/executive-kpis (HTTP 403) |
| `TC-SEC-09` | SecOps & RBAC | Guide Blocked on /api/projects (HTTP 403) | **PASS** | 9.1 | Guide JWT blocked from /api/projects (HTTP 403) |
| `TC-SEC-10` | SecOps & RBAC | Guide Blocked on /api/dashboard/analytics (HTTP 403) | **PASS** | 9.1 | Guide JWT blocked from /api/dashboard/analytics (HTTP 403) |
| `TC-SEC-11` | SecOps & Hygiene | Ephemeral Users & LocalDB Synthetic Telemetry Cleanup | **PASS** | 129.7 | Cleaned buckets=1, sessions=2; 0 residual qa.% rows in UnoErpDb |

## P2: Full UI Screens & Interactive Workflows (Playwright Chrome)

| Test ID | Category | Test Case | Status | Time (ms) | Verification Details |
|:---|:---|:---|:---:|---:|:---|
| `TC-UI-01` | Authentication & Shell | Login Screen, Anonymous Redirect & Live Admin Login | **PASS** | 6044.5 | Anon /projects -> /login verified; live Admin login landed on http://localhost:8001/dashboard |
| `TC-UI-02` | Dashboard | Dashboard Overview (/dashboard) | **PASS** | 3518.0 | Dashboard Overview rendered (103 structural KPI/heading elements) |
| `TC-UI-03` | Dashboard | Executive KPI Cockpit (Links, Breakdown & Live Tour Navigation) | **PASS** | 6323.2 | Chart link + League link + Level-2 Open Tour + live nav -> /projects/5063/tours/6115 |
| `TC-UI-04` | Projects | Projects Kanban Board & Folder/File Icons | **PASS** | 3402.5 | Projects Board loaded (25 cards) + Sidebar/Header Folder & File icons verified |
| `TC-UI-05` | Projects | Project Detail — Overview Tab | **PASS** | 4010.7 | Project 5063 Overview tab + Folder icon verified |
| `TC-UI-06` | Projects | Project Detail — Tours Tab & 30-Day Retention Filter | **PASS** | 3613.2 | Project Tours tab + File icon + 30-day retention expand/collapse verified |
| `TC-UI-07` | Projects | Project Detail — Dashboard Tab | **PASS** | 1601.3 | Project Dashboard tab rendered cleanly |
| `TC-UI-08` | Projects | Project Detail — Finance Tab | **PASS** | 1626.8 | Project Finance tab rendered cleanly |
| `TC-UI-09` | Tours | Tours Kanban Board (Retention Filter, Archive Toggle & Global Search) | **PASS** | 8491.7 | 6 lanes + 30-day archive toggle + global search verified |
| `TC-UI-10` | Tour Details | Tour Detail — Tour Info Tab & 7-Card Header KPI Bar (Base Fee) | **PASS** | 4826.0 | Tour Info + 7 Header KPI cards verified: ['PAX BREAKDOWN', 'HOTEL COST / PAX', 'EXCURSION COST / PAX', 'Σ COST / PAX', 'REVENUE / PAX', 'NET PROFIT / PAX', 'BASE FEE'] |
| `TC-UI-12` | Tour Details | Tour Detail — Services Tab & Invoiced Fee Modal Hydration | **PASS** | 1895.7 | Services tab + Invoiced Fee modal hydrated (Adults=33, Children=7, Infants=0, warnings=0) |
| `TC-UI-11` | Tour Details | Tour Detail — Calendar Tab & Export Tour Plan Modal | **PASS** | 7214.0 | Single-tour Calendar + Export Tour Plan modal (Table/Cards, PNG & PDF actions) verified |
| `TC-UI-13` | Tour Details | Tour Detail — Bookings Tab | **PASS** | 1542.5 | Bookings tab loaded cleanly without errors |
| `TC-UI-14` | Tour Details | Tour Detail — Guide Excursion Sales Tab & Payment Mode Filters | **PASS** | 4682.7 | Default 'All' slim breakdown + Cash EUR / Credit Card / Agency Office filter cycle verified |
| `TC-UI-15` | Tour Details | Tour Detail — Invoice Tab | **PASS** | 2283.5 | Invoice tab loaded cleanly without errors |
| `TC-UI-16` | Tour Calendar | Global Tour Calendar (/tour-calendar, Hover Popup & Tour Navigation) | **PASS** | 7337.8 | Global /tour-calendar Year/Month views + cursor hover popup + live nav -> http://localhost:8001/projects/5063/tours/6102?tab=calendar |
| `TC-UI-17` | Reports & Analytics | Reports & Analytics Hub (/reports — Admin 3-Level Drill-Down) | **PASS** | 6077.3 | Grand SUM KPIs + Grand Total footer + 3-level drill-down + Expand/Collapse All verified |
| `TC-UI-20` | Master Data | Master Data — Project Statuses | **PASS** | 1721.6 | Tab 'Project Statuses' rendered & interactive check passed |
| `TC-UI-21` | Master Data | Master Data — Clients | **PASS** | 1731.7 | Tab 'Clients' rendered & interactive check passed |
| `TC-UI-22` | Master Data | Master Data — Excel Import | **PASS** | 1225.5 | Tab 'Excel Import' rendered & interactive check passed |
| `TC-UI-23` | Master Data | Master Data — Hotels | **PASS** | 1753.6 | Tab 'Hotels' rendered & search verified |
| `TC-UI-24` | Master Data | Master Data — Guides | **PASS** | 1766.2 | Tab 'Guides' rendered & search verified |
| `TC-UI-25` | Master Data | Master Data — Transport | **PASS** | 1725.5 | Tab 'Transport' rendered & search verified |
| `TC-UI-26` | Master Data | Master Data — Drivers | **PASS** | 1734.3 | Tab 'Drivers' rendered & search verified |
| `TC-UI-27` | Master Data | Master Data — Vendors | **PASS** | 1739.8 | Tab 'Vendors' rendered & search verified |
| `TC-UI-28` | Master Data | Master Data — Excursions | **PASS** | 1775.9 | Tab 'Excursions' rendered & search verified |
| `TC-UI-29` | Master Data | Master Data — Tour Packs | **PASS** | 1742.2 | Tab 'Tour Packs' rendered & search verified |
| `TC-UI-30` | Master Data | Master Data — Tour Statuses | **PASS** | 1754.9 | Tab 'Tour Statuses' rendered & search verified |
| `TC-UI-31` | Master Data | Master Data — Service Categories | **PASS** | 1743.0 | Tab 'Service Categories' rendered & search verified |
| `TC-UI-32` | Master Data & AI | AI Knowledge & SOPs, Reports/KPIs & Feature Flags Admin Panel (12/12 ON) | **PASS** | 4915.6 | AI KB BM25 Sandbox + Reports/KPIs + Feature Flags (12/12 switches ON) verified |
| `TC-UI-33` | AI Copilot | Floating Uno Smart Agent (AIChatDrawer Live Query) | **PASS** | 3926.6 | Floating Uno Smart Agent drawer opened, live query answered, closed cleanly |
| `TC-UI-34` | Administration | Audit Logs (/audit-logs) & Settings (/settings Users & Permissions) | **PASS** | 8756.3 | Audit Logs + Settings (User Accounts & Screen Access Rights Matrix) verified |
| `TC-UI-35` | Theme & Shell | Dark / Light Theme Toggle in Sidebar | **PASS** | 4793.6 | Theme flipped dark=False -> True -> False cleanly |
| `TC-UI-18` | Reports & RBAC UI | Reports Hub RBAC — Manager Full Access | **PASS** | 3776.0 | Manager role sees sidebar-reports-link & loads /reports Hub cleanly |
| `TC-UI-19` | Reports & RBAC UI | RBAC UI Guards — TourAdmin & Guide Hidden Sidebar & Blocked Routes | **PASS** | 16325.6 | TourAdmin hidden sidebar + /reports blocked; Guide /reports & /master-data blocked |

## P3: Mobile Guide Excursion Sales & Responsive Viewports

| Test ID | Category | Test Case | Status | Time (ms) | Verification Details |
|:---|:---|:---|:---:|---:|:---|
| `TC-MOB-01` | Mobile iPhone | iPhone 14 Pro (390x844) — Standalone Guide Portal Render | **PASS** | 3965.2 | /guide/tours/6098 rendered cleanly on 390x844 mobile viewport |
| `TC-MOB-02` | Mobile iPhone | iPhone 14 Pro (390x844) — 2D Excel Freeze-Pane Geometry (<=2.5px) | **PASS** | 1326.4 | 2D freeze panes locked: dx_anchor=0px, dy_anchor=0.0px, dx_pax=0px, dx_footer=0px (all <= 2.5px) |
| `TC-MOB-03` | Mobile iPhone | iPhone 14 Pro (390x844) — Touch Target Ergonomics (>=44px) | **PASS** | 19.7 | Cell=105.0x74.8px (>=60x44px), Button=32.0x32.0px |
| `TC-MOB-04` | Mobile iPhone | iPhone 14 Pro (390x844) — Docked Financial Bar, Live Tap & Expandable Drawer | **PASS** | 1987.2 | Docked bar pinned (gap=0px), live tap €450.00->€600.00->€450.00, 3-method drawer expand/collapse verified |
| `TC-MOB-05` | Tablet iPad Mini | iPad Mini (768x1024) — 2D Excel Freeze-Pane Geometry (<=2.5px) | **PASS** | 1405.7 | iPad Mini 2D freeze panes locked: dx_anchor=0px, dy_anchor=0.0px, dx_pax=0px (all <= 2.5px) |
| `TC-MOB-06` | Tablet iPad Mini | iPad Mini (768x1024) — Adaptive Tablet Financial Summary Layout | **PASS** | 543.8 | Adaptive 768px layout verified: slim breakdown visible, mobile docked bar hidden |

## P4: Backend xUnit Suite (Uno_API.Tests)

| Test ID | Category | Test Case | Status | Time (ms) | Verification Details |
|:---|:---|:---|:---:|---:|:---|
| `TC-UNIT-01` | Backend xUnit | Uno_API.Tests.PassengerAgeClassificationTests.DeterminePaxType_ReturnsCorrectClassification | **PASS** | 8.0 | Passed [8 ms] |
| `TC-UNIT-02` | Backend xUnit | Uno_API.Tests.PassengerAgeClassificationTests.DeterminePaxType_Throws_WhenBothDoBAndPaxTypeBlank | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-03` | Backend xUnit | Uno_API.Tests.PassengerAgeClassificationTests.IsChild_TwelveYearThreshold_ClassifiesCorrectly | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-04` | Backend xUnit | Uno_API.Tests.StorageServiceTests.Test_PBI14_SanitizeFolderName_ProducesValidDirectoryName(input: "Project: 2026/Special*", expected: "Project-2026-Special") | **PASS** | 24.0 | Passed [24 ms] |
| `TC-UNIT-05` | Backend xUnit | Uno_API.Tests.StorageServiceTests.Test_PBI14_SanitizeFolderName_ProducesValidDirectoryName(input: "   Multiple   Spaces   ", expected: "Multiple-Spaces") | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-06` | Backend xUnit | Uno_API.Tests.StorageServiceTests.Test_PBI14_SanitizeFolderName_ProducesValidDirectoryName(input: "Tour? <Test> | #1", expected: "Tour-Test-#1") | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-07` | Backend xUnit | Uno_API.Tests.StorageServiceTests.Test_PBI14_SanitizeFolderName_ProducesValidDirectoryName(input: "", expected: "Unnamed") | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-08` | Backend xUnit | Uno_API.Tests.StorageServiceTests.Test_SaveImportFileAsync_WritesIFormFileCorrectly | **PASS** | 20.0 | Passed [20 ms] |
| `TC-UNIT-09` | Backend xUnit | Uno_API.Tests.StorageServiceTests.Test_PBI14_EnsureTourFolders_CreatesRequiredSubdirectories | **PASS** | 7.0 | Passed [7 ms] |
| `TC-UNIT-10` | Backend xUnit | Uno_API.Tests.StorageServiceTests.Test_PBI14_SaveImportStreamAsync_WritesFileCorrectly | **PASS** | 17.0 | Passed [17 ms] |
| `TC-UNIT-11` | Backend xUnit | Uno_API.Tests.Controllers.ExcelImportControllerTests.Test_PBI13_UploadTours_EmptyFile_ReturnsBadRequest | **PASS** | 220.0 | Passed [220 ms] |
| `TC-UNIT-12` | Backend xUnit | Uno_API.Tests.Controllers.ExcelImportControllerTests.Test_PBI13_UploadTours_NullFile_ReturnsBadRequest | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-13` | Backend xUnit | Uno_API.Tests.Controllers.TourStatusesControllerTests.Test_PBI12_GetTourStatuses_ReturnsOrderedList | **PASS** | 856.0 | Passed [856 ms] |
| `TC-UNIT-14` | Backend xUnit | Uno_API.Tests.ProjectsControllersTests.Test_PBI11_PostProject_ReturnsSuccess | **PASS** | 898.0 | Passed [898 ms] |
| `TC-UNIT-15` | Backend xUnit | Uno_API.Tests.MasterDataControllersTests.Test_PBI10_PostHotel_ReturnsSuccess | **PASS** | 900.0 | Passed [900 ms] |
| `TC-UNIT-16` | Backend xUnit | Uno_API.Tests.Controllers.TourStatusesControllerTests.Test_TourStatuses_WhenEmpty_AutoSeedsDefaultStatuses | **PASS** | 46.0 | Passed [46 ms] |
| `TC-UNIT-17` | Backend xUnit | Uno_API.Tests.ToursControllersTests.Test_PBI12_PostTour_ReturnsSuccess | **PASS** | 918.0 | Passed [918 ms] |
| `TC-UNIT-18` | Backend xUnit | Uno_API.Tests.UserManagementRbacTests.UserManagement_EnforcesAdminOnlyRbac_InactiveBlock_And_LastAdminGuard | **PASS** | 927.0 | Passed [927 ms] |
| `TC-UNIT-19` | Backend xUnit | Uno_API.Tests.MasterDataControllersTests.Test_PBI10_PostGuide_ReturnsSuccess | **PASS** | 60.0 | Passed [60 ms] |
| `TC-UNIT-20` | Backend xUnit | Uno_API.Tests.Controllers.TourStatusesControllerTests.Test_ProjectStatuses_WhenEmpty_AutoSeedsDefaultStatuses | **PASS** | 49.0 | Passed [49 ms] |
| `TC-UNIT-21` | Backend xUnit | Uno_API.Tests.RoutePlanning.RouteGuideAndMatcherTests.PosterCatalog_Extracts21Routes_AndFlags17Gece8GunAnomaly | **PASS** | 972.0 | Passed [972 ms] |
| `TC-UNIT-22` | Backend xUnit | Uno_API.Tests.MasterDataControllersTests.Test_PBI10_GetHotels_ReturnsEmpty | **PASS** | 12.0 | Passed [12 ms] |
| `TC-UNIT-23` | Backend xUnit | Uno_API.Tests.Controllers.TourStatusesControllerTests.Test_PBI12_PostTourStatus_ReturnsCreatedAt | **PASS** | 8.0 | Passed [8 ms] |
| `TC-UNIT-24` | Backend xUnit | Uno_API.Tests.RoutePlanning.RouteGuideAndMatcherTests.Matcher_RepairsMojibake_OverridesWithExplicitIataPair_AndNormalizesMunzrh | **PASS** | 9.0 | Passed [9 ms] |
| `TC-UNIT-25` | Backend xUnit | Uno_API.Tests.MasterDataControllersTests.Test_PBI10_PostDriver_ReturnsSuccess | **PASS** | 36.0 | Passed [36 ms] |
| `TC-UNIT-26` | Backend xUnit | Uno_API.Tests.ProjectsControllersTests.Test_PBI11_GetProjects_ReturnsEmpty | **PASS** | 113.0 | Passed [113 ms] |
| `TC-UNIT-27` | Backend xUnit | Uno_API.Tests.ProjectsControllersTests.Test_PBI11_PostProject_CreatesFolderViaStorageService | **PASS** | 10.0 | Passed [10 ms] |
| `TC-UNIT-28` | Backend xUnit | Uno_API.Tests.ReportsControllerTests.Test_ActivityHeartbeat_DeduplicatesSameMinuteAcrossMultipleTabs | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-29` | Backend xUnit | Uno_API.Tests.PassengerAgeClassificationTests.PassengersController_RejectsCreateAndUpdate_WhenBothDoBAndPaxTypeBlank | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-30` | Backend xUnit | Uno_API.Tests.PassengerAgeClassificationTests.CalculateAge_ExactCalendarBoundaries_CalculatesAccurately | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-31` | Backend xUnit | Uno_API.Tests.ToursControllersTests.Test_PBI12_GetTours_ReturnsEmpty | **PASS** | 125.0 | Passed [125 ms] |
| `TC-UNIT-32` | Backend xUnit | Uno_API.Tests.MasterDataControllersTests.Test_PBI10_PostExcursion_ReturnsSuccess | **PASS** | 61.0 | Passed [61 ms] |
| `TC-UNIT-33` | Backend xUnit | Uno_API.Tests.ProjectsControllersTests.Test_PBI11_GetProjectById_NotFound_Returns404 | **PASS** | 53.0 | Passed [53 ms] |
| `TC-UNIT-34` | Backend xUnit | Uno_API.Tests.RoutePlanning.RouteGuideAndMatcherTests.Matcher_HandlesExactReversedAdaptedAndUnmatchedCorridors | **PASS** | 96.0 | Passed [96 ms] |
| `TC-UNIT-35` | Backend xUnit | Uno_API.Tests.ReportsControllerTests.Test_ReportsUserHours_EnforcesAdminAndManagerRbac | **PASS** | 71.0 | Passed [71 ms] |
| `TC-UNIT-36` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.PluggableItineraryHotelProviderTests.DataForSeoProvider_ParsesValidGoogleHotelsJson_Caches24Hours_AndAvoidsSecondCall | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-37` | Backend xUnit | Uno_API.Tests.ToursControllersTests.Test_PBI12_GetTourById_NotFound_Returns404 | **PASS** | 81.0 | Passed [81 ms] |
| `TC-UNIT-38` | Backend xUnit | Uno_API.Tests.Finance.WhatIfAndAiSecOpsTests.CashFlowCopilot_AdversarialPromptInjection_And_PayrollLeakageBlockedAcrossRoles | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-39` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.PluggableItineraryHotelProviderTests.UseExistingMasterDataHotelsOnly_True_MakesZeroOutboundHttpCalls_AndUsesMasterDataHotels | **PASS** | 25.0 | Passed [25 ms] |
| `TC-UNIT-40` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.PluggableItineraryHotelProviderTests.DataForSeoProvider_On40104ErrorOrTimeout_FallsBackGracefullyToMasterData_WithWarningBanner | **PASS** | 5.0 | Passed [5 ms] |
| `TC-UNIT-41` | Backend xUnit | Uno_API.Tests.MasterDataControllersTests.Test_PBI10_PostTransportCompany_ReturnsSuccess | **PASS** | 72.0 | Passed [72 ms] |
| `TC-UNIT-42` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.PluggableItineraryHotelProviderTests.VaultController_EnforcesAdminOnlyAccessAcrossAll5Roles_AndProtectsSecretsAtRest(role: "Administrator", expectedStatus: 200) | **PASS** | 29.0 | Passed [29 ms] |
| `TC-UNIT-43` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.RateHawkHardBookingSafetyAndApTests.Commit_WhenRateHawkLiveHardBookingDisabled_ShouldStrictlyReturn403_AndMakeZeroMutations | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-44` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.PluggableItineraryHotelProviderTests.VaultController_EnforcesAdminOnlyAccessAcrossAll5Roles_AndProtectsSecretsAtRest(role: "Guide", expectedStatus: 403) | **PASS** | 1.0 | Passed [1 ms] |
| `TC-UNIT-45` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.PluggableItineraryHotelProviderTests.VaultController_EnforcesAdminOnlyAccessAcrossAll5Roles_AndProtectsSecretsAtRest(role: "Viewer", expectedStatus: 403) | **PASS** | 1.0 | Passed [1 ms] |
| `TC-UNIT-46` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.PluggableItineraryHotelProviderTests.VaultController_EnforcesAdminOnlyAccessAcrossAll5Roles_AndProtectsSecretsAtRest(role: "Accountant", expectedStatus: 403) | **PASS** | 1.0 | Passed [1 ms] |
| `TC-UNIT-47` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.PluggableItineraryHotelProviderTests.VaultController_EnforcesAdminOnlyAccessAcrossAll5Roles_AndProtectsSecretsAtRest(role: "Manager", expectedStatus: 403) | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-48` | Backend xUnit | Uno_API.Tests.TourCalendarControllerTests.Test_PBI15_GetCalendarEvents_PartialOverlap_SetsHasGuideConflictTrue | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-49` | Backend xUnit | Uno_API.Tests.TourCalendarControllerTests.Test_PBI15_GetCalendarEvents_NoOverlap_SetsHasGuideConflictFalse | **PASS** | 3.0 | Passed [3 ms] |
| `TC-UNIT-50` | Backend xUnit | Uno_API.Tests.Finance.ForecastAndCashFlowCopilotTests.RollingForecastAndDeficitRadar_MaintainsOpeningClosingContinuityAndDetectsCurrencyDeficits | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-51` | Backend xUnit | Uno_API.Tests.TourCalendarControllerTests.Test_PBI15_GetCalendarEvents_ExactSameDayOverlap_SetsHasGuideConflictTrue | **PASS** | 4.0 | Passed [4 ms] |
| `TC-UNIT-52` | Backend xUnit | Uno_API.Tests.TourExcursionSalesCatalogSelectionTests.SaveCatalogSelection_WhenAccountingClosed_Returns409Conflict | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-53` | Backend xUnit | Uno_API.Tests.ToursControllersTests.Test_Issue91_GetTours_FiltersArchivedCompletedAndCancelledToursByAge | **PASS** | 89.0 | Passed [89 ms] |
| `TC-UNIT-54` | Backend xUnit | Uno_API.Tests.RoutePlanning.RouteGuideAndMatcherTests.ApplyPlans_CreatesDailyPlans_PreservesManualEdits_AndLeavesTourServicesZeroMutations | **PASS** | 133.0 | Passed [133 ms] |
| `TC-UNIT-55` | Backend xUnit | Uno_API.Tests.Finance.ForecastAndCashFlowCopilotTests.Forecast_ExcludesDraftAndCancelledTourMilestones_NetsUmbrellaDeposits_AndDefaultsProposal50Pct | **PASS** | 39.0 | Passed [39 ms] |
| `TC-UNIT-56` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.RateHawkHardBookingSafetyAndApTests.Cancel_WithinFiveDaysOfDeadline_BlocksWithoutAdminOverride_AndAllowsWithAdminOverride | **PASS** | 77.0 | Passed [77 ms] |
| `TC-UNIT-57` | Backend xUnit | Uno_API.Tests.Finance.TreasuryAndOpexTests.BankImport_CsvAndAboGpc_DeduplicatesViaHashAndSuggestsMatches | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-58` | Backend xUnit | Uno_API.Tests.Finance.WhatIfAndAiSecOpsTests.WhatIfSimulator_ZeroMutationInvariant_EvenUnderSevereStressShocks | **PASS** | 156.0 | Passed [156 ms] |
| `TC-UNIT-59` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.RateHawkHardBookingSafetyAndApTests.Commit_WhenEnabled_EnforcesPartnerOrderIdIdempotency_AndCreatesApMilestone | **PASS** | 33.0 | Passed [33 ms] |
| `TC-UNIT-60` | Backend xUnit | Uno_API.Tests.Finance.ForecastAndCashFlowCopilotTests.CashFlowCopilot_MultilingualRouting_ZeroLeakageRbac_And_60ItemKbSeedIdempotency | **PASS** | 72.0 | Passed [72 ms] |
| `TC-UNIT-61` | Backend xUnit | Uno_API.Tests.Finance.WhatIfAndAiSecOpsTests.DashboardController_KpiPnlSummary_AggregatesTourPnlAndBlocksGuide | **PASS** | 44.0 | Passed [44 ms] |
| `TC-UNIT-62` | Backend xUnit | Uno_API.Tests.ItineraryCopilot.EuRouteBenchmarkTests.QuantumAi_160Case_Benchmark_ShouldAchieveOver985PercentF1_AndZeroHardBookingCalls | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-63` | Backend xUnit | Uno_API.Tests.ModernizationTests.TourFinancialLedger_AndAll5MediatREvents_ReconcileCanonicalRevenuePaymentModesCostsAndOutbox | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-64` | Backend xUnit | Uno_API.Tests.ModernizationTests.GatewayAuthMiddleware_StripsSpoofedHeaders_InjectsVerifiedIdentityAndClusterSecret | **PASS** | 27.0 | Passed [27 ms] |
| `TC-UNIT-65` | Backend xUnit | Uno_API.Tests.Finance.PaymentPlanAndAllocationTests.UmbrellaDepositPoolDrawdown_UpdatesPoolAndTourInvoice_AndGuardsAccountingClosed | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-66` | Backend xUnit | Uno_API.Tests.TourExcursionSalesCatalogSelectionTests.GetExcursionSales_UntouchedTour_ReturnsDefaultTop4AndAllPackagesWithCustomFlagFalse | **PASS** | 178.0 | Passed [178 ms] |
| `TC-UNIT-67` | Backend xUnit | Uno_API.Tests.TourExcursionSalesCatalogSelectionTests.SaveCatalogSelection_DeselectDefaultExcursionAndPackage_PersistsAcrossSubsequentGet | **PASS** | 45.0 | Passed [45 ms] |
| `TC-UNIT-68` | Backend xUnit | Uno_API.Tests.TourExcursionSalesCatalogSelectionTests.SaveCatalogSelection_ReAddFromCatalog_PersistsExactSelectedSet | **PASS** | 5.0 | Passed [5 ms] |
| `TC-UNIT-69` | Backend xUnit | Uno_API.Tests.TourExcursionSalesCatalogSelectionTests.SaveCatalogSelection_ClearAllToEmptyArrays_DoesNotFallbackToDefaultsOrAllPackages | **PASS** | 6.0 | Passed [6 ms] |
| `TC-UNIT-70` | Backend xUnit | Uno_API.Tests.ModernizationTests.FeatureFlags_Preserves12ProdFlagsDefaultContract_AndSupports18UnifiedFlagsWithRoleTenantScoping | **PASS** | 90.0 | Passed [90 ms] |
| `TC-UNIT-71` | Backend xUnit | Uno_API.Tests.ModernizationTests.UnoApiAuthMiddleware_AcceptsTrustedGatewayClusterKeyAndBlocksSpoofedClusterKey | **PASS** | 11.0 | Passed [11 ms] |
| `TC-UNIT-72` | Backend xUnit | Uno_API.Tests.ReportsControllerTests.Test_ReportsUserHours_ComputesExactHierarchicalSumsAndExcelExport | **PASS** | 415.0 | Passed [415 ms] |
| `TC-UNIT-73` | Backend xUnit | Uno_API.Tests.ModernizationTests.InvoicesController_BlocksMutationsWhenTourAccountingClosed_AndBackfillsLegacyLinesJson | **PASS** | 52.0 | Passed [52 ms] |
| `TC-UNIT-74` | Backend xUnit | Uno_API.Tests.Finance.CashFlowPhase1ReportsTests.ReportsR1R2R3_ComputeAgingBuckets_CreditLimitFlag_DepartureRisk_And_XlsxTotals | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-75` | Backend xUnit | Uno_API.Tests.Finance.TreasuryAndOpexTests.OpexAndPayrollConfidentiality_EnforcedAcrossApiJsonAndR5XlsxForEveryRole | **PASS** | 242.0 | Passed [242 ms] |
| `TC-UNIT-76` | Backend xUnit | Uno_API.Tests.Finance.CashFlowPhase1ReportsTests.ReportsR1R2R3_EnforcesRbac_AllowsAccountant_BlocksGuideAndTourAdmin | **PASS** | 1.0 | Passed [1 ms] |
| `TC-UNIT-77` | Backend xUnit | Uno_API.Tests.ModernizationTests.GatewayAuthMiddleware_Enforces401Anonymous_403NonAdminDebugEnv_And404WeatherForecast | **PASS** | 4.0 | Passed [4 ms] |
| `TC-UNIT-78` | Backend xUnit | Uno_API.Tests.PassengerAgeClassificationTests.ToursController_DownloadSalesTemplate_AppendsChdOnlyForUnderTwelve | **PASS** | 490.0 | Passed [490 ms] |
| `TC-UNIT-79` | Backend xUnit | Uno_API.Tests.PassengerAgeClassificationTests.PassengersController_RecalculatesTourPax_WithTwelveYearCriteria | **PASS** | 3.0 | Passed [3 ms] |
| `TC-UNIT-80` | Backend xUnit | Uno_API.Tests.Finance.TreasuryAndOpexTests.PhysicalSafeOverdraftGuard_And_InternalFxTransfer_BehaveDeterministically | **PASS** | 26.0 | Passed [26 ms] |
| `TC-UNIT-81` | Backend xUnit | Uno_API.Tests.Controllers.TourImportControllerTests.Test_Import_OrtaAvrupa_ReturnsPax | **PASS** | 1000.0 | Passed [1 s] |
| `TC-UNIT-82` | Backend xUnit | Uno_API.Tests.Controllers.TourImportControllerTests.Test_Import_RejectsRooming_WhenBothDoBAndPaxTypeBlank | **PASS** | 20.0 | Passed [20 ms] |
| `TC-UNIT-83` | Backend xUnit | Uno_API.Tests.Finance.PaymentPlanAndAllocationTests.EndToEnd_TourServiceLedgerToPaymentPlans_UnscheduledDelta_Rebalance_And_Allocations | **PASS** | 225.0 | Passed [225 ms] |
| `TC-UNIT-84` | Backend xUnit | Uno_API.Tests.Finance.PaymentPlanAndAllocationTests.SplitWithExactCentResidual_PreservesExactTotalAcrossOddThirds | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-85` | Backend xUnit | Uno_API.Tests.Finance.TreasuryAndOpexTests.GuideCashHandover_CrossContextExcursionSalesToSafe_EnforcesCashOnlyAndDuplicateGuard | **PASS** | 118.0 | Passed [118 ms] |
| `TC-UNIT-86` | Backend xUnit | Uno_API.Tests.TourExcursionSalesCatalogSelectionTests.BulkSettlement_PersistsSelectedExcursionAndPackageIds | **PASS** | 227.0 | Passed [227 ms] |
| `TC-UNIT-87` | Backend xUnit | Uno_API.Tests.ModernizationTests.ProjectItineraryInstantiation_CashflowMilestoneCrud_AndExecutiveKpiLedgerEnrichment | **PASS** | 178.0 | Passed [178 ms] |
| `TC-UNIT-88` | Backend xUnit | Uno_API.Tests.ModernizationTests.RateHawkHotelService_HonorsRateHawkLiveHardBookingSafetyFlag | **PASS** | 7.0 | Passed [7 ms] |
| `TC-UNIT-89` | Backend xUnit | Uno_API.Tests.ModernizationTests.TokenValidator_GeneratesAndValidatesWireCompatibleHmacTokenWithUtf8Name | **PASS** | 0.5 | Passed [< 1 ms] |
| `TC-UNIT-90` | Backend xUnit | Uno_API.Tests.Controllers.TourImportControllerTests.Test_Import_PVB16082026_Rooming | **PASS** | 156.0 | Passed [156 ms] |
| `TC-UNIT-91` | Backend xUnit | Uno_API.Tests.Controllers.TourImportControllerTests.Test_Import_PersistsUploadedFiles_ToStorageImportFolder | **PASS** | 25.0 | Passed [25 ms] |
| `TC-UNIT-92` | Backend xUnit | Uno_API.Tests.ModernizationTests.InvoiceReconciliation_1PercentVarianceRules_LegacyLinesJsonBackfill_AndPohodaPpdCashOnly | **PASS** | 80.0 | Passed [80 ms] |
| `TC-UNIT-93` | Backend xUnit | Uno_API.Tests.ModernizationTests.ItineraryCopilotAgentService_HonorsAiCopilotV2EngineFeatureFlag | **PASS** | 22.0 | Passed [22 ms] |

## Visual Evidence Inventory (Unique SHA-256 Verified)

| Screenshot | Description | Size (Bytes) | SHA-256 (Prefix) | Captured (UTC) |
|:---|:---|---:|:---|:---|
| [`ui_01_login_screen.png`](./screenshots/ui_01_login_screen.png) | Login Screen & Anonymous Redirect Guard | 189,394 | `e7cb57bb7c75514e` | `2026-12-12T22:00:38.050648+00:00` |
| [`ui_02_dashboard_overview.png`](./screenshots/ui_02_dashboard_overview.png) | Dashboard Overview Screen | 321,798 | `1b5386fdfd09872d` | `2026-12-12T22:00:43.388257+00:00` |
| [`ui_03_executive_kpi_cockpit.png`](./screenshots/ui_03_executive_kpi_cockpit.png) | Executive KPI Cockpit with Tour League Links & Level-2 Breakdown | 188,296 | `0f338655663df57a` | `2026-12-12T22:00:48.385280+00:00` |
| [`ui_04_projects_board.png`](./screenshots/ui_04_projects_board.png) | Projects Kanban Board & Folder/File Icons | 183,810 | `261811bf37bdcc3d` | `2026-12-12T22:00:53.113403+00:00` |
| [`ui_05_project_overview_tab.png`](./screenshots/ui_05_project_overview_tab.png) | Project 5063 Overview Tab | 88,297 | `86b4fec038bc815b` | `2026-12-12T22:00:57.124581+00:00` |
| [`ui_06_project_tours_retention.png`](./screenshots/ui_06_project_tours_retention.png) | Project 5063 Tours Tab with Expanded Archived Retention | 134,479 | `1951ee2a1a070342` | `2026-12-12T22:01:00.076520+00:00` |
| [`ui_07_project_dashboard_tab.png`](./screenshots/ui_07_project_dashboard_tab.png) | Project 5063 Dashboard Tab | 91,958 | `2bc21b4cf00a03cc` | `2026-12-12T22:01:02.339370+00:00` |
| [`ui_08_project_finance_tab.png`](./screenshots/ui_08_project_finance_tab.png) | Project 5063 Finance Tab | 122,103 | `5d0dca882ef8948b` | `2026-12-12T22:01:03.965713+00:00` |
| [`ui_09_tours_kanban_retention.png`](./screenshots/ui_09_tours_kanban_retention.png) | Tours Kanban Board with 30-Day Retention Filter | 166,734 | `14584f6e12acb97b` | `2026-12-12T22:01:08.270315+00:00` |
| [`ui_10_tour_info_kpi_bar.png`](./screenshots/ui_10_tour_info_kpi_bar.png) | Tour 6153 Tour Info Tab & 7-Card Header KPI Bar | 206,039 | `ba4d9875152c47e5` | `2026-12-12T22:01:17.284016+00:00` |
| [`ui_12_tour_services_invoiced_fee_modal.png`](./screenshots/ui_12_tour_services_invoiced_fee_modal.png) | Tour 6153 Services Tab & Invoiced Fee Modal | 214,392 | `b3dd93747b018735` | `2026-12-12T22:01:19.090376+00:00` |
| [`ui_11_tour_calendar_export_modal.png`](./screenshots/ui_11_tour_calendar_export_modal.png) | Tour 6098 Calendar Tab & Export Tour Plan Modal | 187,864 | `e367768f43c56d5f` | `2026-12-12T22:01:25.959085+00:00` |
| [`ui_13_tour_bookings_tab.png`](./screenshots/ui_13_tour_bookings_tab.png) | Tour 6098 Bookings Tab | 184,701 | `fb9861b0e5025c75` | `2026-12-12T22:01:27.935976+00:00` |
| [`ui_14_tour_guide_excursion_sales.png`](./screenshots/ui_14_tour_guide_excursion_sales.png) | Tour 6098 Guide Excursion Sales Portal ('All' Slim Breakdown) | 238,730 | `1532b6b8bbada1f5` | `2026-12-12T22:01:30.080200+00:00` |
| [`ui_15_tour_invoice_tab.png`](./screenshots/ui_15_tour_invoice_tab.png) | Tour 6098 Invoice Tab | 201,907 | `d6f9cbe5a44d8a13` | `2026-12-12T22:01:34.902730+00:00` |
| [`ui_16_global_tour_calendar.png`](./screenshots/ui_16_global_tour_calendar.png) | Global Tour Calendar with Cursor-Following Hover Popup | 170,154 | `86eb22038585a665` | `2026-12-12T22:01:40.390024+00:00` |
| [`ui_17_reports_analytics_hub.png`](./screenshots/ui_17_reports_analytics_hub.png) | Reports & Analytics Hub — 3-Level Drill-Down & Grand SUMs | 273,621 | `e3acffdcf326f907` | `2026-12-12T22:01:47.845735+00:00` |
| [`ui_20_md_project_statuses.png`](./screenshots/ui_20_md_project_statuses.png) | Master Data — Project Statuses | 101,934 | `d9be77c2ab782296` | `2026-12-12T22:01:53.845950+00:00` |
| [`ui_21_md_clients.png`](./screenshots/ui_21_md_clients.png) | Master Data — Clients | 118,817 | `7d51a9c0269eefea` | `2026-12-12T22:01:55.577281+00:00` |
| [`ui_22_md_excel_import.png`](./screenshots/ui_22_md_excel_import.png) | Master Data — Excel Import & Dynamic Multi-Tour Hub | 119,962 | `5b6e8aa0c3f331c3` | `2026-12-12T22:01:56.803335+00:00` |
| [`ui_23_md_hotels.png`](./screenshots/ui_23_md_hotels.png) | Master Data — Hotels | 137,499 | `99b5fad4a2ac117a` | `2026-12-12T22:01:59.220374+00:00` |
| [`ui_24_md_guides.png`](./screenshots/ui_24_md_guides.png) | Master Data — Guides | 148,098 | `b9e91c02cadc112e` | `2026-12-12T22:02:00.986597+00:00` |
| [`ui_25_md_transports.png`](./screenshots/ui_25_md_transports.png) | Master Data — Transport Companies | 129,520 | `a428f906b2012bb8` | `2026-12-12T22:02:02.711392+00:00` |
| [`ui_26_md_drivers.png`](./screenshots/ui_26_md_drivers.png) | Master Data — Drivers | 100,403 | `74cf0d511308ae7c` | `2026-12-12T22:02:04.446408+00:00` |
| [`ui_27_md_vendors.png`](./screenshots/ui_27_md_vendors.png) | Master Data — Vendors | 152,685 | `c3b5582efb6529fe` | `2026-12-12T22:02:06.185917+00:00` |
| [`ui_28_md_excursions.png`](./screenshots/ui_28_md_excursions.png) | Master Data — Excursions | 146,963 | `3974c98c36e1841f` | `2026-12-12T22:02:07.961454+00:00` |
| [`ui_29_md_tour_packs.png`](./screenshots/ui_29_md_tour_packs.png) | Master Data — Tour Packs / Bundles | 142,978 | `9d9da1e8c1de33af` | `2026-12-12T22:02:09.704415+00:00` |
| [`ui_30_md_tour_statuses.png`](./screenshots/ui_30_md_tour_statuses.png) | Master Data — Tour Statuses | 107,696 | `6b7997d88cf7b310` | `2026-12-12T22:02:11.459177+00:00` |
| [`ui_31_md_service_categories.png`](./screenshots/ui_31_md_service_categories.png) | Master Data — Service Categories | 135,314 | `1bd04a11ebcb1517` | `2026-12-12T22:02:13.202202+00:00` |
| [`ui_32a_ai_knowledge_sops.png`](./screenshots/ui_32a_ai_knowledge_sops.png) | Master Data — AI Knowledge & SOPs + BM25 Retrieval Sandbox | 217,308 | `50e8d7dd4fde8457` | `2026-12-12T22:02:15.805306+00:00` |
| [`ui_32b_feature_flags_admin.png`](./screenshots/ui_32b_feature_flags_admin.png) | Master Data — Feature Flags Admin Panel (12/12 ON) | 185,909 | `90daaebd01cbf08a` | `2026-12-12T22:02:18.118265+00:00` |
| [`ui_33_uno_smart_agent_drawer.png`](./screenshots/ui_33_uno_smart_agent_drawer.png) | Floating Uno Smart Agent (AIChatDrawer) Live Query | 228,972 | `fdd7bc301fe24587` | `2026-12-12T22:02:21.584821+00:00` |
| [`ui_34a_audit_logs.png`](./screenshots/ui_34a_audit_logs.png) | System Audit & Activity Logs Screen | 201,828 | `1337c9480a57658e` | `2026-12-12T22:02:26.389155+00:00` |
| [`ui_34b_settings_user_accounts.png`](./screenshots/ui_34b_settings_user_accounts.png) | Settings — User Accounts Tab | 143,031 | `bc03b097c61a17ab` | `2026-12-12T22:02:29.697215+00:00` |
| [`ui_34c_settings_role_permissions.png`](./screenshots/ui_34c_settings_role_permissions.png) | Settings — Screen Access Rights Matrix | 109,034 | `337bd122f9a6d948` | `2026-12-12T22:02:30.800756+00:00` |
| [`ui_35_dark_theme_verified.png`](./screenshots/ui_35_dark_theme_verified.png) | Dashboard in Dark Theme after Sidebar Toggle | 320,073 | `aff3b98f543bef7c` | `2026-12-12T22:02:35.026890+00:00` |
| [`ui_18_reports_manager_access.png`](./screenshots/ui_18_reports_manager_access.png) | Reports & Analytics Hub — Manager Role Access | 262,808 | `63fcd6b3a0897d08` | `2026-12-12T22:02:39.373203+00:00` |
| [`ui_19_rbac_touradmin_sidebar_hidden.png`](./screenshots/ui_19_rbac_touradmin_sidebar_hidden.png) | TourAdmin Sidebar — Reports Link Hidden by RBAC | 154,431 | `4b463549970e049a` | `2026-12-12T22:02:42.895782+00:00` |
| [`mob_01_iphone14_guide_initial.png`](./screenshots/mob_01_iphone14_guide_initial.png) | iPhone 14 Pro (390x844) Standalone Guide Excursion Sales | 523,449 | `555b0a7156caea6b` | `2026-12-12T22:03:01.068302+00:00` |
| [`mob_02_iphone14_2d_freeze_scrolled.png`](./screenshots/mob_02_iphone14_2d_freeze_scrolled.png) | iPhone 14 Pro (390x844) 2D Freeze-Pane Scrolled Geometry | 239,127 | `39c5d92bf5dfebaf` | `2026-12-12T22:03:02.087072+00:00` |
| [`mob_04_iphone14_drawer_expanded.png`](./screenshots/mob_04_iphone14_drawer_expanded.png) | iPhone 14 Pro (390x844) Docked Financial Drawer Expanded | 295,809 | `d448c710883cd169` | `2026-12-12T22:03:04.057884+00:00` |
| [`mob_05_ipad_mini_2d_freeze.png`](./screenshots/mob_05_ipad_mini_2d_freeze.png) | iPad Mini (768x1024) 2D Freeze-Pane Scrolled Geometry | 319,947 | `210b7c5520914016` | `2026-12-12T22:03:09.377129+00:00` |
| [`mob_06_ipad_mini_adaptive_layout.png`](./screenshots/mob_06_ipad_mini_adaptive_layout.png) | iPad Mini (768x1024) Adaptive Slim Summary Layout | 410,358 | `ba29d72f1d1589f2` | `2026-12-12T22:03:10.227004+00:00` |
