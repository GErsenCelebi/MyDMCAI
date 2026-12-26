# UNO ERP Comprehensive Baseline Test Suite — `Full tests_20261129`

Baseline verification suite capturing **100% functional, API, UI, mobile, SecOps/RBAC, and backend xUnit coverage** of the UNO ERP `29112026` release (commit `7eb5828`) running locally at `http://localhost:8001` — strictly **before** modernization work begins.

> **NON-PRODUCTION SAFETY FENCE**  
> All scripts enforce `assert_non_production_target()` inside `common.py`. Execution against `uno-dmc.cz` or any non-localhost host is **hard-blocked** at runtime. Target is exclusively `http://localhost:8001`.

---

## Execution

```powershell
python "C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\Full tests_20261129\run_full_tests_20261129.py" --base-url http://localhost:8001
```

Individual partitions can also be executed standalone:

```powershell
python "C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\Full tests_20261129\test_01_api_and_security_matrix.py" --base-url http://localhost:8001
python "C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\Full tests_20261129\test_02_ui_full_screens_and_workflows.py" --base-url http://localhost:8001
python "C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\Full tests_20261129\test_03_mobile_guide_and_responsive.py" --base-url http://localhost:8001
python "C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\Full tests_20261129\test_04_backend_xunit_suite.py" --base-url http://localhost:8001
```

Outputs are generated under `evidence/`:
- `evidence/summary.json` — Master metrics, per-partition pass/fail counts, SHA-256 screenshot audit, and LocalDB hygiene confirmation
- `evidence/FULL_TESTS_20261129_REPORT.md` — Consolidated Markdown verification report
- `evidence/partition_01_api_security.json` .. `partition_04_backend_xunit.json` — Per-partition structured results
- `evidence/screenshots/*.png` — Timestamped Playwright screenshots verified for unique SHA-256 hashes

---

## Complete Traceability Matrix (`29112026` Baseline — Commit `7eb5828`)

### Partition 1 — Backend API Contract, Mathematical Invariants & SecOps/RBAC (`test_01_api_and_security_matrix.py`)

| Test Case ID | Module / Capability | Endpoint / Contract Verified |
|:---|:---|:---|
| `TC-API-01` | Projects | `GET /api/projects` (HTTP 200, JSON array, non-empty) |
| `TC-API-02` | Tours | `GET /api/tours` (HTTP 200, JSON array, non-empty) |
| `TC-API-03` | 30-Day Tour Retention Filter | `GET /api/tours?includeArchived=false&maxCompletedAgeDays=30` vs `includeArchived=true`; `X-Archived-Count`, `X-Archived-Completed-Count`, `X-Archived-Cancelled-Count`, `X-Archive-Cutoff-Days=30`, zero leaked `isArchived=true` |
| `TC-API-04` | Clients Master Data | `GET /api/clients` |
| `TC-API-05` | Hotels Master Data | `GET /api/hotels` |
| `TC-API-06` | Guides Master Data | `GET /api/guides` |
| `TC-API-07` | Drivers Master Data | `GET /api/drivers` |
| `TC-API-08` | Transport Companies | `GET /api/transportcompanies` |
| `TC-API-09` | Vendors Master Data | `GET /api/vendors` |
| `TC-API-10` | Excursions Master Data | `GET /api/excursions` |
| `TC-API-11` | Excursion Packages (Tour Packs) | `GET /api/excursionpackages` & `/api/excursion-packages` alias parity & schema |
| `TC-API-12` | Service Categories | `GET /api/servicecategories` |
| `TC-API-13` | Project Statuses | `GET /api/projectstatuses` |
| `TC-API-14` | Tour Statuses | `GET /api/tourstatuses` |
| `TC-API-15` | Tour Status Checkpoints | `GET /api/tourstatuscheckpoints` |
| `TC-API-16` | Runtime Feature Flags | `GET /api/featureflags` — **all 12 flags present and `isEnabled == true`** (commit `7eb5828`) |
| `TC-API-17` | Dynamic Excel Header Tagging | `GET /api/excelmapping/definitions` + `POST /api/excelmapping/test-headers` |
| `TC-API-18` | Dynamic Excel Value Tagging | `GET /api/excelmapping/values` + `POST /api/excelmapping/test-values` |
| `TC-API-19` | Operational Dashboard | `GET /api/dashboard/analytics` & `/api/dashboard/overview` |
| `TC-API-20` | Executive KPI Cockpit API | `GET /api/dashboard/executive-kpis?period=All%202026` & `/executive-summary` — every `tourLeague` item has valid `tourId > 0` and `projectId > 0` |
| `TC-API-21` | Tour Calendar API | `GET /api/tourcalendar` |
| `TC-API-22` | Bookings API | `GET /api/bookings` |
| `TC-API-23` | Invoices API | `GET /api/invoices` |
| `TC-API-24` | Passengers API | `GET /api/passengers` |
| `TC-API-25` | Audit Logs API | `GET /api/auditlogs` |
| `TC-API-26` | Role Permissions API | `GET /api/rolepermissions` |
| `TC-API-27` | AI Knowledge Base | `GET /api/aiknowledgeitems` (`>= 495` items threshold) |
| `TC-API-28` | AI Copilot Chat RAG | `POST /api/ai/chat` live grounded query (`"Tour status checkpoints"`) |
| `TC-API-29` | Storage Audit (Admin) | `GET /api/projects/storage-audit` (`exists == true`) |
| `TC-API-30` | Auth User Directory | `GET /api/auth/users` |
| `TC-API-31` | Tour Services & Guide Excursion Sales | `GET /api/tourservices?tourId=6153` & `GET /api/tours/6098/excursion-sales` |
| `TC-API-32` | User Activity Telemetry | `POST /api/activity/heartbeat` (multi-tab 1-min dedup `deduplicated == true`) + `POST /api/activity/end` |
| `TC-API-33` | Reports User Hours Mathematical Invariants | `GET /api/reports/user-hours` (Admin & Manager 200; Grand SUM == User SUM == Daily SUM == Module SUM) |
| `TC-API-34` | Reports 3-Sheet Excel Export | `GET /api/reports/user-hours/export` (`PK` valid `.xlsx` zip with `User Summary`, `Daily Breakdown`, `Module & Route Detail`) |
| `TC-SEC-01` | Anonymous Rejection | Unauthenticated `GET` across 6 protected APIs returns `HTTP 401` |
| `TC-SEC-02` | Header Spoofing Protection | Raw `X-User-Role: Administrator` without JWT returns `HTTP 401` |
| `TC-SEC-03` | RBAC — TourAdmin Reports | Ephemeral `TourAdmin` JWT `GET /api/reports/user-hours` returns `HTTP 403` |
| `TC-SEC-04` | RBAC — TourAdmin Export | Ephemeral `TourAdmin` JWT `GET /api/reports/user-hours/export` returns `HTTP 403` |
| `TC-SEC-05` | RBAC — TourAdmin Storage Audit | Ephemeral `TourAdmin` JWT `GET /api/projects/storage-audit` returns `HTTP 403` |
| `TC-SEC-06` | RBAC — Guide Reports | Ephemeral `Guide` JWT `GET /api/reports/user-hours` returns `HTTP 403` |
| `TC-SEC-07` | RBAC — Guide Export | Ephemeral `Guide` JWT `GET /api/reports/user-hours/export` returns `HTTP 403` |
| `TC-SEC-08` | RBAC — Guide Executive KPIs | Ephemeral `Guide` JWT `GET /api/dashboard/executive-kpis` returns `HTTP 403` |
| `TC-SEC-09` | RBAC — Guide Projects | Ephemeral `Guide` JWT `GET /api/projects` returns `HTTP 403` |
| `TC-SEC-10` | RBAC — Guide Analytics | Ephemeral `Guide` JWT `GET /api/dashboard/analytics` returns `HTTP 403` |
| `TC-SEC-11` | Test Hygiene & LocalDB Cleanup | Ephemeral users deleted & `qa.%@uno-dmc.cz` telemetry purged from `(localdb)\MSSQLLocalDB` (`UnoErpDb`) |

---

### Partition 2 — Full UI Screens & Interactive Workflows (`test_02_ui_full_screens_and_workflows.py`)

| Test Case ID | Route / Screen | Key Interactive Workflows Verified |
|:---|:---|:---|
| `TC-UI-01` | `/login` | Anonymous redirect from `/projects` -> `/login`, login card render, live Admin login |
| `TC-UI-02` | `/dashboard` | Dashboard Overview screen & KPI cards |
| `TC-UI-03` | `/dashboard/executive` | Executive KPI Cockpit, Top-5 Margin Chart links, Tour Performance League links, Level-2 Breakdown expand + `Open Tour` button, live click nav to `/projects/{id}/tours/{tourId}` |
| `TC-UI-04` | `/projects` | Projects Kanban Board + Sidebar/Header Folder (`lucide-folder`) & Tours File (`lucide-file-text`) icons |
| `TC-UI-05` | `/projects/5063` (Overview) | Project Detail Overview tab + Folder icon |
| `TC-UI-06` | `/projects/5063` (Tours) | Project Detail Tours tab + File icon + 30-day retention expand/collapse toggle (`toggle-project-archived-lane-5`) |
| `TC-UI-07` | `/projects/5063` (Dashboard) | Project Detail Dashboard tab |
| `TC-UI-08` | `/projects/5063` (Finance) | Project Detail Finance tab |
| `TC-UI-09` | `/tours` | Tours Kanban multi-lane board + 30-day retention toggle (`toggle-archived-lane-5`) + `Archived` badge + global search matching collapsed archived tour |
| `TC-UI-10` | `/projects/5063/tours/6153` (Tour Info) | Tour Info tab + 7-card Header KPI Bar (`Pax Breakdown`, `Hotel Cost / Pax`, `Excursion Cost / Pax`, `Σ Cost / Pax`, `Revenue / Pax`, `Net Profit / Pax`, `Base Fee`) |
| `TC-UI-11` | `/projects/5063/tours/6098` (Calendar) | Single-tour Calendar tab + `Export Tour Plan` button & `Extract Client Tour Plan & Itinerary` modal (Cards/Table switcher, PNG & PDF export controls) |
| `TC-UI-12` | `/projects/5063/tours/6153` (Services) | Services tab + `+ Invoiced Fee` modal structured Pax hydration & zero false mismatch warning |
| `TC-UI-13` | `/projects/5063/tours/6098` (Bookings) | Bookings tab renders without errors |
| `TC-UI-14` | `/projects/5063/tours/6098` (Excursions) | Guide Excursion Sales tab: default `'All'` payment mode + slim breakdown (`#summary-section-all`), filter cycling (`Cash EUR`, `Credit Card`, `Agency Office`), `'Show All Methods'` restore |
| `TC-UI-15` | `/projects/5063/tours/6098` (Invoice) | Invoice tab renders without errors |
| `TC-UI-16` | `/tour-calendar` | Global Tour Calendar Year/Month switcher, cursor-following hover popup (`tour-calendar-hover-popup`), click event navigates directly to Tour Detail Calendar tab (with `Export Tour Plan` button) |
| `TC-UI-17` | `/reports` (Admin) | Reports & Analytics Hub: Grand SUM KPIs, Grand Total footer, 3-level drill-down (User -> Level 2A/2B Module & Daily -> Level 3 Sessions & Routes), Expand All / Collapse All |
| `TC-UI-18` | `/reports` (Manager) | Manager (`deniz.evren@uno-dmc.cz`) sees `sidebar-reports-link` and accesses `/reports` |
| `TC-UI-19` | `/reports` & `/master-data` (RBAC UI) | Ephemeral `TourAdmin` & `Guide`: hidden `sidebar-reports-link`, blocked `/reports`, Guide redirected away from `/master-data` |
| `TC-UI-20`..`TC-UI-22` | `/master-data` (Project Data) | All 3 Project Data tabs: `Project Statuses`, `Clients`, `Excel Import` (4 dropzone cards incl. Dynamic Multi-Tour) |
| `TC-UI-23`..`TC-UI-31` | `/master-data` (Tours Data) | All 9 Tours Data tabs: `Hotels`, `Guides`, `Transport`, `Drivers`, `Vendors`, `Excursions`, `Tour Packs / Bundles`, `Tour Statuses`, `Service Categories` |
| `TC-UI-32` | `/master-data` (AI / KPIs / Flags) | `AI Knowledge & SOPs` + live BM25 Retrieval Sandbox, `Reports & KPIs`, `Feature Flags` Admin Panel (12/12 switches `aria-checked="true"`) |
| `TC-UI-33` | Floating `AIChatDrawer` | Floating `Uno Smart Agent` opens, submits live query, renders grounded response, closes cleanly |
| `TC-UI-34` | `/audit-logs` & `/settings` | System Audit & Activity Logs table + Settings (`User Accounts` & `Screen Access Rights Matrix`) |
| `TC-UI-35` | Theme Toggle | Sidebar Dark/Light Theme toggle flips `html.dark` cleanly and restores |

---

### Partition 3 — Mobile Guide Excursion Sales & Responsive Viewports (`test_03_mobile_guide_and_responsive.py`)

| Test Case ID | Viewport / Device | Route & Invariants Verified |
|:---|:---|:---|
| `TC-MOB-01` | iPhone 14 Pro (`390x844`) | Standalone `/guide/tours/6098` single-page mobile render |
| `TC-MOB-02` | iPhone 14 Pro (`390x844`) | 2D Excel freeze-pane geometry after horizontal + vertical scroll (`dx <= 2.5px`, `dy <= 2.5px` on anchor, frozen pax column & footer) |
| `TC-MOB-03` | iPhone 14 Pro (`390x844`) | Touch target ergonomics: matrix cells `>= 60x44px`, toggle button `>= 30x30px` |
| `TC-MOB-04` | iPhone 14 Pro (`390x844`) | Docked bottom financial summary bar anchored within `4px` of viewport bottom, live tap revenue update & restore, expandable 3-method drawer (`Cash EUR`, `Credit Card POS`, `Agency Pre-paid`) |
| `TC-MOB-05` | iPad Mini (`768x1024`) | 2D Excel freeze-pane geometry (`dx <= 2.5px`, `dy <= 2.5px`) |
| `TC-MOB-06` | iPad Mini (`768x1024`) | Adaptive tablet breakpoint: desktop/tablet slim breakdown visible, mobile docked bar hidden |

---

### Partition 4 — Backend xUnit Suite (`test_04_backend_xunit_suite.py`)

| Test Case ID | Target | Execution Mode |
|:---|:---|:---|
| `TC-UNIT-01`..`TC-UNIT-44` | `Uno_API\Uno_API.Tests\Uno_API.Tests.csproj` | `dotnet test --no-build --verbosity normal` (preserves running `localhost:8001` binary lock; verifies all 44 compiled backend unit & integration tests) |
