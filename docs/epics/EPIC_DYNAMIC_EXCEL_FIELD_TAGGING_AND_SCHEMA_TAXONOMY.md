# [FEATURE] Dynamic Excel Field Tagging, Multi-Lingual Synonym Taxonomy & Self-Learning AI Mapping

```yaml
---
name: Feature (Epic)
about: Configurable, multi-lingual Excel column & cell value taxonomy and self-learning alias matching engine for Uno ERP
title: "[FEATURE] Dynamic Excel Field & Value Tagging, Multi-Lingual Synonym Taxonomy & Self-Learning AI Mapping"
labels: ["epic", "enhancement", "master-data", "ai-copilot"]
milestone: "Sprint 3.2 Backlog"
team: "ScrumTeamSimulator & @01-AI_team"
---
```

## 1. Executive Summary
Inbound tour manifests and commercial spreadsheets vary significantly across European operators in both **column header conventions** and **categorical cell values** (e.g., `"C"`, `"Child"`, `"CHD"`, `"Çocuk"` $\rightarrow$ `Children`; `"DBL+CHLD"`, `"2+1"`, `"İlave Yatak"` $\rightarrow$ `DBL+EB`; `"F"`, `"Bayan"` $\rightarrow$ `Female`).
This Epic formalizes an extensible, database-backed header and value taxonomy engine, dynamic admin management UI, and conversational self-learning feedback loop. Whether files are uploaded via **Master Data** or through the **Uno Smart Agent (AI Copilot)**, a single canonical engine parses and maps headers and cell values with 100% accuracy and zero hardcoded dictionary maintenance.

## 2. Business Value & Outcome
- **Target Beneficiary**: DMC Operations Managers, Tour Admins, Agency Partners, and the AI Smart Agent.
- **Measurable Business Impact**:
  - Eliminates manual Excel header and cell value cleanup across 100% of partner manifests.
  - Zero code deployments required to support new column or cell value naming variants across TR, EN, DE, and CZ.
  - Guarantees complete parity between Master Data and AI Assistant import pipelines.

## 3. Scope Boundaries

### In Scope
- Database schema (`ExcelFieldDefinitions`, `ExcelFieldTags`, `ExcelFieldAllowedValues`, `ExcelFieldValueTags`) with foreign key constraints, indexes, and collision guards.
- Multi-tier header & cell value matching pipeline (`IExcelSchemaResolverService`) supporting exact (including 1-letter short codes with `ExactOnly` isolation), word-token, and guarded Levenshtein distance matching.
- Value Tagging across all 3 operational groups:
  - **Group A (Passenger / Rooming)**: `PaxType` (standardized on `Adult`, `Children`, `Infant`), `RoomType` (`Single`, `Double`, `Twin`, `Triple`, `DBL+EB`), `Gender` (`Male`, `Female`, `Other`), `PassportType` (`Regular`, `Special`, `Service`, `Diplomatic`), `StaffRole` (`Guide`, `Driver`).
  - **Group B (Hotel / Tour / Project)**: `PricingBasis` (`Pax`, `Room`), `TourStatus`, `ProjectStatus`, `Currency`.
  - **Group C (Sales / Booking)**: `BooleanFlag` (`True`, `False`), `PaymentMethod` (`Cash EUR`, `Credit Card`, `Agency Office`), `BookingStatus`.
- Backend CRUD, Testing, and Self-Learning APIs (`/api/excelmapping/*`).
- Master Data Management UI view under `Master Data` $\rightarrow$ `Excel Import Settings`.
- Interactive conversational learning chips in `Uno Smart Agent` chat drawer for unmapped headers and unrecognized cell values.
- End-to-end automated test suites in `tests/e2e/`.

### Out of Scope / Deferred for Later Evaluation
- **Deferred Evaluation Item #4**:
  1. Aligning Invoice UI currency code `TRL` vs ISO `TRY` (currently `TRY`/`TL`/`₺`/`TRL` safely resolve to `TRL` for UI compatibility).
  2. Policy for completely unrecognized cell values (blocking/warning in AI Review with one-click value tag learning vs silent fallback).
- Full OCR extraction from scanned paper/PDF booking manifests (handled separately under Itinerary Co-pilot).

---

## 4. User Story Breakdown & Backlog State

### ✅ Story 1A: [Backend] Unified Column Header Tagging Schema & Resolver Service
- **Status**: **DONE** (Implemented & Verified by [test_excel_tagging_engine.py](file:///C:/Ersen/Projects_2025/Uno_ERP/tests/e2e/test_excel_tagging_engine.py))

### ✅ Story 1B: [Backend] Multi-Group Cell Value Tagging (`ExcelFieldAllowedValues` & `ExcelFieldValueTags`), `DBL+EB` Support & Canonical `Children` Standardization
- **Status**: **DONE** (Implemented & Verified by [test_excel_value_tagging_engine.py](file:///C:/Ersen/Projects_2025/Uno_ERP/tests/e2e/test_excel_value_tagging_engine.py))
- **Artifacts**:
  - Models: [ExcelFieldAllowedValue.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Models/ExcelFieldAllowedValue.cs), [ExcelFieldValueTag.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Models/ExcelFieldValueTag.cs)
  - Engine: [IExcelSchemaResolverService.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Services/IExcelSchemaResolverService.cs), [ExcelSchemaResolverService.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Services/ExcelSchemaResolverService.cs)
  - APIs: [ExcelMappingController.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Controllers/ExcelMappingController.cs) (`/values`, `/value-tags`, `/test-values`, `/learn-value-tag`)
  - Unified Importers & UI Option: [TourImportController.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Controllers/TourImportController.cs), [AIChatController.cs](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_API/Uno_API/Controllers/AIChatController.cs), [page.client.tsx](file:///C:/Ersen/Projects_2025/Uno_ERP/Uno_CRM/src/app/projects/%5Bid%5D/tours/%5BtourId%5D/page.client.tsx)

---

### ⏳ Story 2: [Frontend] Master Data Header & Value Tagging Management UI & Testing Sandbox
- **Status**: **READY FOR SPRINT BACKLOG** *(Prioritized to implement later)*
- **Layer**: Frontend SPA (`Uno_CRM/src/app/master-data/`)
- **Story Points**: 5 | **Priority**: P1 (High)
- **Summary**: Interactive admin panel to view/add/remove both column header tags and canonical allowed value tags across Groups A, B, and C, with a live header & value test sandbox.

---

### ⏳ Story 3: [Frontend & AI] Assistant Conversational Learning Loop & Unrecognized Value Policy (Item #4)
- **Status**: **READY FOR SPRINT BACKLOG** *(Prioritized to implement later — includes Item #4 evaluation)*
- **Layer**: AI Assistant (`Uno_CRM/src/components/AIChatDrawer.tsx`) & `@01-AI_team`
- **Story Points**: 5 | **Priority**: P1 (High)
- **Summary**: One-click `[Confirm & Save Tag]` chips in AI Review for ambiguous/unrecognized headers and cell values, plus final decision on `TRL` vs `TRY` display alignment.

---

## 5. Definition of Done
- All child user stories (Stories 1A, 1B, 2, and 3) fully implemented.
- E2E Playwright and Python automated suites pass with 100% success rate in `tests/e2e/`.
- Orchestrator and Product Owner sign-off before closing this Epic.
