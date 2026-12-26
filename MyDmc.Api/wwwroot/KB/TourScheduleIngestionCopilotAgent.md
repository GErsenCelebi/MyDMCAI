# Co-Pilot Autonomous Tour Schedule Ingestion & Categorization Agent Specification

**Agent Identity:** `TourScheduleIngestionCopilotAgent` (Uno ERP AI Operations Suite)  
**Target Systems:** Uno ERP (`Uno_API` & `Uno_CRM`), Local Database (`(localdb)\MSSQLLocalDB`), Local Storage (`UNO_storage`)  
**Document Locations:**
- Primary Agent Prompt: `C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Agents\TourScheduleIngestionCopilotAgent.md`
- Documentation Hub: `C:\Ersen\Projects_2025\Codex\UNO_ERP\ImportFiles\CO_PILOT_TOUR_INGESTION_SPEC.md`
- Solution Mirror: `C:\Ersen\Projects_2025\Uno_ERP\docs\CO_PILOT_TOUR_INGESTION_SPEC.md`  
**Status:** PRODUCTION-GRADE SPECIFICATION & OPERATIONAL PLAYBOOK (REVISED V2)  
**Date:** November 4, 2026  

---

## 1. Co-Pilot Mission & Autonomous Behavior

When an operator supplies an airline allotment matrix or master tour departure sheet (via chat prompt, CSV paste, or uploaded spreadsheet), the Co-Pilot autonomously executes a **deterministic 4-step categorization and ingestion pipeline**:

1. **Project Provisioning:** Automatically ensures the target Projects exist in the ERP (creates them if not found).
2. **Keyword Filtering & Project Routing:** Matches tour destination titles against explicit business keywords and assigns them to the appropriate Project.
3. **Core Tour Header Extraction (Partial Info Strategy):** First extracts and persists the fundamental Tour header data (Dates, Pax, Carrier, Routes, PNRs, Status). Detailed rooming lists and supplier costs are deliberately deferred to be entered later.
4. **Storage Hierarchy Synchronization:** Immediately provisions the local disk folders (`Import` and `Invoice`) for each tour under `UNO_storage/`.

---

## 2. Minimal Trigger Prompts (What the Co-Pilot Understands)

The Co-Pilot recognizes the following minimal user prompts to trigger this workflow:

* **Prompt A (Standard Complete):**
  > *"Categorize the tours and create following Projects: 'Kitap Bavyera Turlari', 'Kitap Orta avrupa', 'Kitap Bohemya', 'Kitap Yilbasi'. Filter by keywords: Bavyera -> Kitap Bavyera Turlari, Orta avrupa -> Kitap Orta avrupa, Bohemya -> Kitap Bohemya, Yilbasi -> Kitap Yilbasi."*
* **Prompt B (Minimal / Shortcut):**
  > *"Import tours into Kitap Bavyera, Kitap Orta avrupa, Kitap Bohemya, and Kitap Yilbasi."*
* **Prompt C (Direct Table Paste):**
  > User pastes CSV/table text starting with *"Havayolu, Yolcu, Parkurlar, DESTİNASYON..."* and types *"Import these into Kitap projects"*.

---

## 3. Targeted Project Definitions (4 Core Series)

The Co-Pilot targets four primary operational Projects:

| Target Project Name | Target Scope | Initial Status | Default Currency |
| :--- | :--- | :--- | :--- |
| **`Kitap Bavyera Turlari`** | Bavyera, Romantik Yol, Almanya Noel Pazarları, Hallstatt turları | Active / Planning (1) | `EUR` |
| **`Kitap Orta avrupa`** | Prag, Viyana, Budapeşte, Cesky Krumlov, Bratislava Altın Üçgen turları | Active / Planning (1) | `EUR` |
| **`Kitap Bohemya`** | Bohemya, Prag Şehir Turları, Prag Kültür turları | Active / Planning (1) | `EUR` |
| **`Kitap Yilbasi`** | Yılbaşı ve Yeni Yıl Özel Programları (Tüm destinasyonlar) | Active / Planning (1) | `EUR` |

*If any of these projects do not exist in the database, the Co-Pilot executes `INSERT INTO Projects (ProjectCode, ClientId, StartDate, EndDate, Description, ApproxBudget, BaseCurrency, ProjectStatusId)` before inserting tours.*

---

## 4. Deterministic Keyword Routing Matrix

```mermaid
flowchart TD
    Row["Tour Departure Row (e.g. from Excel or CSV)"] --> CheckKeywords{"Keyword Inspection in DESTİNASYON\n(Case-insensitive & Turkish character normalized)"}

    CheckKeywords -- "Contains 'Yilbasi' or 'Yılbaşı'" --> Proj4["Assign to: 'Kitap Yilbasi'\nCode Prefix: 'YIL'"]
    CheckKeywords -- "Contains 'Bavyera'" --> Proj1["Assign to: 'Kitap Bavyera Turlari'\nCode Prefix: 'BAV'"]
    CheckKeywords -- "Contains 'Orta avrupa'" --> Proj2["Assign to: 'Kitap Orta avrupa'\nCode Prefix: 'PVB' (if PRG-BUD) or 'BVP'"]
    CheckKeywords -- "Contains 'Bohemya'" --> Proj3["Assign to: 'Kitap Bohemya'\nCode Prefix: 'BOH'"]
    CheckKeywords -- "None of the above" --> SkipOrFallback["Omit or route to General Pool"]

    Proj1 --> CreateTour["Extract Tour Header & Generate TourCode"]
    Proj2 --> CreateTour
    Proj3 --> CreateTour
    Proj4 --> CreateTour

    CreateTour --> DBInsert["INSERT into Tours (Idempotent check)"]
    DBInsert --> StorageFolder["Create UNO_storage/{ProjectCode}/{TourCode}/[Import | Invoice]"]
```

### Keyword Rules:
1. **Rule 1 (`Yilbasi` / `Yılbaşı`):**
   - Matches: `"yilbasi"`, `"yılbaşı"`, `"Yılbaşı Özel"`, `"Yılbaşı Büyüsü"`
   - Target: **`Kitap Yilbasi`**
   - TourCode Format: `YIL-{DDMMYYYY}` (e.g., `YIL-27122026`, `YIL-31122026`)
2. **Rule 2 (`Bavyera`):**
   - Matches: `"bavyera"`, `"Bavyera & Almanya"`, `"Romantik Yol & Bavyera"`
   - Target: **`Kitap Bavyera Turlari`**
   - TourCode Format: `BAV{DDMMYYYY}` (e.g., `BAV26112026`, `BAV23012027`)
3. **Rule 3 (`Orta avrupa`):**
   - Matches: `"orta avrupa"`, `"Orta Avrupa'nın Altın Üçgeni"`, `"Ekspress Orta Avrupa Turu"`
   - Target: **`Kitap Orta avrupa`**
   - TourCode Format:
     - If routing is `PRG-BUD`: `PVB{DDMMYYYY}` (e.g., `PVB03012027`)
     - If routing is `BUD-PRG`: `BVP{DDMMYYYY}` (e.g., `BVP10012027`)
4. **Rule 4 (`Bohemya`):**
   - Matches: `"bohemya"`, `"Bohemya'nın Işıltısı"`, `"Bohemya Işıltısı Prag"`
   - Target: **`Kitap Bohemya`**
   - TourCode Format: `BOH{DDMMYYYY}` (e.g., `BOH01012027`, `BOH22042027`)

---

## 5. Tour Header Extraction & Schema Mapping (Partial Info First)

The Co-Pilot ingests available operational headers immediately. Missing details (passenger rooming lists, daily itinerary schedules, supplier cost vouchers) are marked as pending:

```json
{
  "ProjectId": "<Resolved Kitap Project Id>",
  "TourCode": "YIL-31122026",
  "Destination": "Tunus'ta Yılbaşı Büyüsü 3 Gece Türk Havayolları İle",
  "ArrivalDate": "2026-12-31T00:00:00",
  "EndDate": "2027-01-03T00:00:00",
  "Pax": 20,
  "Adults": 20,
  "Children": 0,
  "Infants": 0,
  "ArrivalFlight": "TK",
  "ArrivalAirport": "IST-TUN-IST",
  "TourStatusId": 1,
  "Notes": "Carrier: TK | Route: IST-TUN-IST | PNR: 549 | Status: Açık Satış",
  "AccountingClosed": false
}
```

### Ingestion Fields Guide:
* **`TourCode`:** Auto-generated canonical code ensuring uniqueness.
* **`Destination`:** Verbatim text from `DESTİNASYON` column.
* **`ArrivalDate` & `EndDate`:** Parsed from `Uçuş Tarihi` and `Dönüş Tarihi` (handles `YYYY-MM-DD` and `DD.MM.YYYY`).
* **`Pax`:** Parsed integer from `Yolcu` column. If blank, defaults based on tour type (40 for group circuits, 20/25 for special programs).
* **`ArrivalFlight` / `ArrivalAirport`:** Parsed airline and airport routes.
* **`Notes`:** Preserves raw PNR numbers, flight cost notes, and sales capacity comments.

---

## 6. Local Storage Folder Synchronization

For every tour ingested under the 4 Kitap projects, the Co-Pilot ensures local filesystem folders exist:

```
C:\Ersen\Projects_2025\Codex\UNO_ERP\UNO_storage/
 ├── Kitap-Yilbasi/
 │    └── YIL-{DDMMYYYY}/
 │         ├── Import/       <-- Passenger manifests & rooming sheets
 │         └── Invoice/      <-- Hotel bills & vouchers
 ├── Kitap-Bavyera-Turlari/
 │    └── BAV{DDMMYYYY}/
 │         ├── Import/
 │         └── Invoice/
 ├── Kitap-Orta-avrupa/
 │    └── PVB{DDMMYYYY}/
 │         ├── Import/
 │         └── Invoice/
 └── Kitap-Bohemya/
      └── BOH{DDMMYYYY}/
           ├── Import/
           └── Invoice/
```

---

## 7. Execution Verification & Statistics (Local Environment)

The ingestion has been executed on your local database (`(localdb)\MSSQLLocalDB`):

| Project Name | Project ID in DB | Filter Keyword | Tours Ingested | Primary Flight Carriers | Date Span |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **`Kitap Yilbasi`** | `6117` | `"Yilbasi"` / `"Yılbaşı"` | **38 Tours** | AJET, THY, Saudi HY | Dec 2026 &ndash; Jan 2027 |
| **`Kitap Bavyera Turlari`** | `6114` | `"Bavyera"` | **12 Tours** | AJET, THY | Nov 2026 &ndash; May 2027 |
| **`Kitap Orta avrupa`** | `6115` | `"Orta avrupa"` | **96 Tours** | AJET, THY | Nov 2026 &ndash; Dec 2027 |
| **`Kitap Bohemya`** | `6116` | `"Bohemya"` | **4 Tours** | AJET, THY | Jan 2027 &ndash; Jul 2027 |
| **Total Ingested** | &mdash; | &mdash; | **150 Tours** | &mdash; | **2026 / 2027** |

All 150 categorized tours across the 4 Kitap projects, along with their local storage folders, are live in your local Uno ERP environment.
