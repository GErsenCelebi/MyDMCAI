# API Availability Test Report

- **Execution Time**: 2026-11-29 20:58:38
- **Base API URL**: `http://localhost:8001/api`
- **Summary**: **28/28 Passed** (100%)

| Status | Method | Endpoint | HTTP Code | Latency (ms) | Payload Size | Records | Error |
|:---:|:---:|:---|:---:|---:|---:|---:|:---|
| ✅ PASS | `GET` | `/projects` (Projects) | `200` | 31.8 | 7,098 B | 22 | - |
| ✅ PASS | `GET` | `/tours` (Tours) | `200` | 95.4 | 206,317 B | 185 | - |
| ✅ PASS | `GET` | `/clients` (Clients) | `200` | 14.3 | 20,772 B | 140 | - |
| ✅ PASS | `GET` | `/hotels` (Hotels) | `200` | 12.0 | 16,002 B | 33 | - |
| ✅ PASS | `GET` | `/guides` (Guides) | `200` | 11.6 | 1,385 B | 12 | - |
| ✅ PASS | `GET` | `/drivers` (Drivers) | `200` | 9.8 | 104 B | 1 | - |
| ✅ PASS | `GET` | `/transportcompanies` (Transport Companies) | `200` | 8.5 | 1,048 B | 7 | - |
| ✅ PASS | `GET` | `/vendors` (Vendors) | `200` | 45.3 | 2,265 B | 16 | - |
| ✅ PASS | `GET` | `/excursions` (Excursions) | `200` | 12.8 | 7,771 B | 38 | - |
| ✅ PASS | `GET` | `/servicecategories` (Service Categories) | `200` | 11.0 | 3,850 B | 22 | - |
| ✅ PASS | `GET` | `/projectstatuses` (Project Statuses) | `200` | 9.2 | 249 B | 6 | - |
| ✅ PASS | `GET` | `/tourstatuses` (Tour Statuses) | `200` | 12.3 | 256 B | 6 | - |
| ✅ PASS | `GET` | `/tourstatuscheckpoints` (Tour Status Checkpoints) | `200` | 58.9 | 2,780 B | 10 | - |
| ✅ PASS | `GET` | `/featureflags` (Feature Flags) | `200` | 11.7 | 5,097 B | 2 | - |
| ✅ PASS | `GET` | `/excursionpackages` (Excursion Packages (Tour Packs)) | `200` | 16.4 | 2,132 B | 2 | - |
| ✅ PASS | `GET` | `/reports/user-hours` (User Hours Analytics) | `200` | 19.6 | 44,733 B | 7 | - |
| ✅ PASS | `GET` | `/excelmapping/definitions` (Excel Mapping Definitions) | `200` | 28.9 | 131,312 B | 21 | - |
| ✅ PASS | `GET` | `/excelmapping/values` (Excel Mapping Values) | `200` | 17.5 | 10,957 B | 3 | - |
| ✅ PASS | `GET` | `/dashboard/executive-summary` (Executive Summary) | `200` | 11.9 | 7,244 B | -1 | - |
| ✅ PASS | `GET` | `/dashboard/overview` (Dashboard Overview) | `200` | 8.5 | 7,244 B | -1 | - |
| ✅ PASS | `GET` | `/tourcalendar` (Tour Calendar) | `200` | 327.7 | 103,882 B | 185 | - |
| ✅ PASS | `GET` | `/bookings` (Bookings) | `200` | 88.6 | 47,240 B | 299 | - |
| ✅ PASS | `GET` | `/invoices` (Invoices) | `200` | 69.5 | 4,212 B | 2 | - |
| ✅ PASS | `GET` | `/passengers` (Passengers) | `200` | 58.5 | 268,950 B | 911 | - |
| ✅ PASS | `GET` | `/auditlogs` (Audit Logs) | `200` | 35.9 | 37,135 B | 100 | - |
| ✅ PASS | `GET` | `/rolepermissions` (Role Permissions) | `200` | 51.2 | 3,435 B | 27 | - |
| ✅ PASS | `GET` | `/aiknowledgeitems` (AI Knowledge Base Items) | `200` | 80.8 | 618,463 B | 495 | - |
| ✅ PASS | `POST` | `/ai/chat` (AI Chat Query) | `200` | 3262.9 | 2,399 B | 10 | - |
