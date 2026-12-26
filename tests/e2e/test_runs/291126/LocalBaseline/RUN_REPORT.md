# UNO ERP Test Automation Run Report

- **Run ID / Folder**: `291126\LocalBaseline`
- **Executed At**: 2026-11-29 20:59:44
- **Duration**: 71.4 seconds
- **Target Application**: [http://localhost:8000](http://localhost:8000)
- **Target API**: [http://localhost:8001/api](http://localhost:8001/api)
- **Overall Status**: 🟢 **ALL TESTS PASSED (100%)**

---

## 1. Executive Summary

| Test Fold | Scope | Passed | Failed | Status |
|:---|:---|:---:|:---:|:---:|
| **Fold 1: API Availability** | All Backend APIs | 28 | 0 | ✅ PASS |
| **Fold 2: Application UI** | Dashboard, Executive KPI, Projects, Tours (Tabs: Info, Cal, Svc, Book, Guide Sales, Inv), Master Data, AI KB, KPIs | 29 | 0 | ✅ PASS |

---

## 2. Fold 1 - Backend API Availability Details

| Status | Method | Endpoint Name | Code | Latency (ms) | Records |
|:---:|:---:|:---|:---:|---:|---:|
| ✅ | `GET` | Projects | `200` | 31.8 | 22 |
| ✅ | `GET` | Tours | `200` | 95.4 | 185 |
| ✅ | `GET` | Clients | `200` | 14.3 | 140 |
| ✅ | `GET` | Hotels | `200` | 12.0 | 33 |
| ✅ | `GET` | Guides | `200` | 11.6 | 12 |
| ✅ | `GET` | Drivers | `200` | 9.8 | 1 |
| ✅ | `GET` | Transport Companies | `200` | 8.5 | 7 |
| ✅ | `GET` | Vendors | `200` | 45.3 | 16 |
| ✅ | `GET` | Excursions | `200` | 12.8 | 38 |
| ✅ | `GET` | Service Categories | `200` | 11.0 | 22 |
| ✅ | `GET` | Project Statuses | `200` | 9.2 | 6 |
| ✅ | `GET` | Tour Statuses | `200` | 12.3 | 6 |
| ✅ | `GET` | Tour Status Checkpoints | `200` | 58.9 | 10 |
| ✅ | `GET` | Feature Flags | `200` | 11.7 | 2 |
| ✅ | `GET` | Excursion Packages (Tour Packs) | `200` | 16.4 | 2 |
| ✅ | `GET` | User Hours Analytics | `200` | 19.6 | 7 |
| ✅ | `GET` | Excel Mapping Definitions | `200` | 28.9 | 21 |
| ✅ | `GET` | Excel Mapping Values | `200` | 17.5 | 3 |
| ✅ | `GET` | Executive Summary | `200` | 11.9 | -1 |
| ✅ | `GET` | Dashboard Overview | `200` | 8.5 | -1 |
| ✅ | `GET` | Tour Calendar | `200` | 327.7 | 185 |
| ✅ | `GET` | Bookings | `200` | 88.6 | 299 |
| ✅ | `GET` | Invoices | `200` | 69.5 | 2 |
| ✅ | `GET` | Passengers | `200` | 58.5 | 911 |
| ✅ | `GET` | Audit Logs | `200` | 35.9 | 100 |
| ✅ | `GET` | Role Permissions | `200` | 51.2 | 27 |
| ✅ | `GET` | AI Knowledge Base Items | `200` | 80.8 | 495 |
| ✅ | `POST` | AI Chat Query | `200` | 3262.9 | 10 |

---

## 3. Fold 2 - Visual Evidence Screenshots

| # | Screenshot | Workflow / Screen Verification | Status |
|:---:|:---|:---|:---:|
| 1 | [00a_dashboard_overview.png](./00a_dashboard_overview.png) | Dashboard Overview Screen | ✅ Captured |
| 2 | [00b_executive_kpi_cockpit.png](./00b_executive_kpi_cockpit.png) | Executive KPI Cockpit (Target vs Actual) | ✅ Captured |
| 3 | [01_projects_board.png](./01_projects_board.png) | Projects Kanban Board with Status Columns | ✅ Captured |
| 4 | [01a_project_overview.png](./01a_project_overview.png) | Project Overview Screen | ✅ Captured |
| 5 | [01b_project_tours_tab.png](./01b_project_tours_tab.png) | Project Tours Kanban Tab | ✅ Captured |
| 6 | [01c_project_dashboard_tab.png](./01c_project_dashboard_tab.png) | Project Dashboard Tab | ✅ Captured |
| 7 | [01d_project_finance_tab.png](./01d_project_finance_tab.png) | Project Finance Tab | ✅ Captured |
| 8 | [02_tours_board_lanes.png](./02_tours_board_lanes.png) | Tours Board with Multiple Status Lanes | ✅ Captured |
| 9 | [02a_tour_info_tab.png](./02a_tour_info_tab.png) | Tour Info Tab | ✅ Captured |
| 10 | [02b_tour_calendar_tab.png](./02b_tour_calendar_tab.png) | Tour Itinerary Calendar Tab | ✅ Captured |
| 11 | [02c_tour_services_tab.png](./02c_tour_services_tab.png) | Tour Services Tab | ✅ Captured |
| 12 | [02d_tour_bookings_tab.png](./02d_tour_bookings_tab.png) | Tour Bookings Tab | ✅ Captured |
| 13 | [02e_tour_guide_excursion_sales_tab.png](./02e_tour_guide_excursion_sales_tab.png) | Tour Guide Excursion Sales Tab | ✅ Captured |
| 14 | [02f_tour_invoice_tab.png](./02f_tour_invoice_tab.png) | Tour Invoice Tab | ✅ Captured |
| 15 | [03_tour_calendar.png](./03_tour_calendar.png) | Tour Calendar View | ✅ Captured |
| 16 | [03a_calendar_tour_info.png](./03a_calendar_tour_info.png) | Tour Info Reached From Calendar Event | ✅ Captured |
| 17 | [04a_master_project_statuses.png](./04a_master_project_statuses.png) | Project Statuses Table & Search | ✅ Captured |
| 18 | [04b_master_clients.png](./04b_master_clients.png) | Clients Master Data Table & Search | ✅ Captured |
| 19 | [04c_master_excel_import.png](./04c_master_excel_import.png) | Excel Import Dropzones & SOP | ✅ Captured |
| 20 | [04d_master_hotels.png](./04d_master_hotels.png) | Hotels Master Data Table & Search | ✅ Captured |
| 21 | [04e_master_guides.png](./04e_master_guides.png) | Guides Master Data Table & Search | ✅ Captured |
| 22 | [04f_master_transports.png](./04f_master_transports.png) | Transport Master Data Table & Search | ✅ Captured |
| 23 | [04g_master_drivers.png](./04g_master_drivers.png) | Drivers Master Data Table & Search | ✅ Captured |
| 24 | [04h_master_vendors.png](./04h_master_vendors.png) | Vendors Master Data Table & Search | ✅ Captured |
| 25 | [04i_master_excursions.png](./04i_master_excursions.png) | Excursions Master Data Table & Search | ✅ Captured |
| 26 | [04j_master_tour_statuses.png](./04j_master_tour_statuses.png) | Tour Statuses Master Data Table & Search | ✅ Captured |
| 27 | [04k_master_service_categories.png](./04k_master_service_categories.png) | Service Categories Master Data Table & Search | ✅ Captured |
| 28 | [05_ai_knowledge_sops.png](./05_ai_knowledge_sops.png) | AI Knowledge & SOPs with Live Search | ✅ Captured |
| 29 | [06_reports_kpis.png](./06_reports_kpis.png) | Reports & KPIs Cockpit View | ✅ Captured |

---

## 4. Run Artifacts Inventory

- Root Folder: `C:\Ersen\Projects_2025\Uno_ERP\tests\e2e\test_runs\291126\LocalBaseline`
- API Results JSON: [`api_results.json`](./api_results.json)
- API Report Markdown: [`api_availability_report.md`](./api_availability_report.md)
- UI Results JSON: [`ui_test_results.json`](./ui_test_results.json)
- UI Report Markdown: [`app_ui_test_report.md`](./app_ui_test_report.md)
- Consolidated Report: [`RUN_REPORT.md`](./RUN_REPORT.md)
