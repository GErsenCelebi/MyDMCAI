# 🧠 AI Agent Training Manual: Dynamic Multi-Project & Multi-Tour Excel Ingestion Engine

**Target Audience:** Autonomous AI Agents (Uno Smart Agent, `@01-AI_team`, Copilot Ingestion Agents, and System Operators)  
**System Scope:** UNO ERP (`Uno_API` & `Uno_CRM`), Local Database (`UnoErpDb`), Local Storage  
**Document Locations:**
- Primary Knowledge Base: `C:\Ersen\Projects_2025\Uno_ERP\UserManuals\KB\05_AI_Training_Dynamic_Multi_Project_Tour_Import.md`
- Agent Instructions Mirror: `C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Agents\AI_AGENT_TRAINING_DYNAMIC_MULTI_TOUR_IMPORT.md`  
**Classification:** SOP / AI Operational Training Standard  
**Version:** 1.0 (November 2026)

---

## 1. Objective & Purpose

This manual trains AI agents on how to autonomously recognize, validate, ingest, and verify **Dynamic Multi-Project and Multi-Tour Excel Workbooks** (`UNO_Dynamic_Import_Template.xlsx`) into UNO ERP.

Unlike legacy single-tour templates, this architecture allows a single Excel workbook to provision:
1. Multiple **Projects** (and auto-provision associated **Clients**).
2. Multiple **Tours** routed to their respective Projects.
3. Multiple **Passengers & Rooming Lists** routed to individual tours via `Tour Code`.
4. Multiple **Hotel Allocations & Nightly Rates** routed via `Tour Code`.
5. Multiple **Tour Guides & Daily Rates** routed via `Tour Code`.
6. Multiple **Excursions (Revenue & Expense lines)** routed via `Tour Code`.

---

## 2. Deterministic AI Detection Rules

When an operator uploads or references an Excel spreadsheet, the AI MUST execute the following deterministic checks to classify the workbook before choosing the ingestion route:

```mermaid
flowchart TD
    File["Incoming Excel File (.xlsx)"] --> ReadSheets["Inspect Sheet Names"]
    
    ReadSheets --> HasSheets{"Contains 'Projects' AND 'Tours'?"}
    
    HasSheets -- "No" --> LegacyCheck{"Has 'Rooming' or 'Hotels'?"}
    LegacyCheck -- "Yes" --> RouteCard2["Route to Card 2: Single Tour/Rooming Import\n(TourImportController /import)"]
    LegacyCheck -- "No" --> RouteCard1["Route to Card 1: Master Data Import\n(MasterDataImport)"]
    
    HasSheets -- "Yes" --> InspectToursRows{"Tours Sheet Rows > 2 OR\nChild Sheets have 'Tour Code' col?"}
    
    InspectToursRows -- "Yes" --> RouteDynamic["🎯 CLASSIFIED: Dynamic Multi-Tour Package\nRoute to: /api/tourimport/dynamic-import"]
    InspectToursRows -- "No" --> RouteCard2
```

### Detection Checklist for the AI:
1. **Sheet Existence Check:** Workbook must contain both a `Projects` worksheet and a `Tours` worksheet.
2. **Multi-Tour Cardinality Check:** `Tours` sheet has more than 1 data row (i.e. rows $\ge$ 2 including header).
3. **Child Sheet Foreign Key Check:** Any child sheet (`Rooming`, `Hotels`, `Guides`, `Excursions`) has a column named `Tour Code` or `TourCode` (typically in Column 1).

If all 3 match, the file is **guaranteed** to be a Dynamic Multi-Tour file.

---

## 3. Relational Schema & Column Definitions

The AI MUST validate that the sheets conform to the following schema:

### Sheet 1: `Projects`
*Defines high-level project containers. If the client does not exist, the ingestion engine auto-provisions the client.*

| Column | Header | Type | Required | Description / Example |
| :--- | :--- | :--- | :--- | :--- |
| **A** | `Project Code` | String | **Yes (Key)** | Unique code, e.g. `PRJ-BVP2026`, `PRJ-ITA2026` |
| **B** | `Client Name` | String | No | Client company, e.g. `Apex Travel`, `Uno DMC` |
| **C** | `Description` | String | No | Full project name / scope |
| **D** | `Start Date` | Date | No | Project start date (`dd.MM.yyyy` or ISO) |
| **E** | `End Date` | Date | No | Project end date (`dd.MM.yyyy` or ISO) |
| **F** | `Currency` | String | No | ISO currency code (Default: `EUR`) |

---

### Sheet 2: `Tours`
*Defines individual tour departures mapped to a parent project.*

| Column | Header | Type | Required | Description / Example |
| :--- | :--- | :--- | :--- | :--- |
| **A** | `Tour Code` | String | **Yes (Key)** | Unique departure code, e.g. `BVP05072026` |
| **B** | `Project Code` | String | **Yes (FK)** | Must match a `Project Code` in `Projects` sheet |
| **C** | `Destination` | String | No | Tour itinerary, e.g. `Budapest-Vienna-Prague` |
| **D** | `Arrival Date` | Date | No | Tour start date (`dd.MM.yyyy`) |
| **E** | `End Date` | Date | No | Tour end date (`dd.MM.yyyy`) |
| **F** | `Adults` | Integer| No | Adult count (auto-updated by rooming if provided) |
| **G** | `Children` | Integer| No | Child count (auto-updated by rooming) |
| **H** | `Infants` | Integer| No | Infant count (auto-updated by rooming) |
| **I** | `Pax` | Integer| No | Total passengers |
| **J** | `Status` | String | No | Initial status (Default: `Draft` / `Active`) |

---

### Sheet 3: `Rooming`
*Detailed passenger list with family rooming configurations.*

| Column | Header | Type | Required | Description / Example |
| :--- | :--- | :--- | :--- | :--- |
| **A** | `Tour Code` | String | **Yes (FK)** | Target Tour code, e.g. `BVP05072026` |
| **B** | `BookingRef` | String | No | Family/Booking group ref, e.g. `BKG-01` |
| **C** | `Yolcu Adı` | String | **Yes** | Passenger first name, e.g. `Ali` |
| **D** | `Yolcu Soyadı` | String | **Yes** | Passenger last name, e.g. `Yılmaz` |
| **E** | `Cinsiyet` | String | No | `Bay` / `Bayan` / `M` / `F` |
| **F** | `Oda Tipi` | String | No | `Double`, `Single`, `Twin`, `Triple` |
| **G** | `Pax Type` | String | No | `Adult`, `Child`, `Infant` |
| **H** | `Pasaport No` | String | No | Passport number |
| **I** | `Pasaport Type`| String | No | `Standard`, `Diplomatic`, etc. |
| **J** | `Doğum Tarihi`| Date | No | Date of birth (`dd.MM.yyyy`) |
| **K** | `Vize No` | String | No | Visa reference number |
| **L** | `Telefon` | String | No | Contact phone number |

---

### Sheet 4: `Hotels`
*Accommodation allocations and nightly contract rates.*

| Column | Header | Type | Required | Description / Example |
| :--- | :--- | :--- | :--- | :--- |
| **A** | `Tour Code` | String | **Yes (FK)** | Target Tour code, e.g. `BVP05072026` |
| **B** | `Hotel Name` | String | **Yes** | Name of the property, e.g. `Grand Hotel Wien` |
| **C** | `Location` | String | No | City, e.g. `Vienna` |
| **D** | `Star Rating` | Integer| No | 1 to 5 stars |
| **E** | `Pricing Basis`| String | No | `Room` or `Pax` |
| **F** | `Single Rate (€)` | Number | No | Nightly single room rate |
| **G** | `Double Rate (€)` | Number | No | Nightly double room rate |
| **H** | `Twin Rate (€)` | Number | No | Nightly twin room rate |
| **I** | `Triple Rate (€)`| Number | No | Nightly triple room rate |
| **J** | `Check-in Date`| Date | No | Check-in date (`dd.MM.yyyy`) |
| **K** | `Check-out Date`| Date | No | Check-out date (`dd.MM.yyyy`) |
| **L** | `Room Count` | Integer| No | Total rooms contracted |
| **M-O**| `Contact / Email / Phone` | String | No | Hotel contact info |

---

### Sheet 5: `Guides`
*Assigned tour directors and daily fee agreements.*

| Column | Header | Type | Required | Description / Example |
| :--- | :--- | :--- | :--- | :--- |
| **A** | `Tour Code` | String | **Yes (FK)** | Target Tour code, e.g. `BVP05072026` |
| **B** | `Guide Name` | String | **Yes** | Full name, e.g. `Mehmet Demir` |
| **C** | `Language` | String | No | Primary language, e.g. `Turkish & German` |
| **D** | `Daily Rate (€)` | Number | No | Daily fee in EUR, e.g. `150` |
| **E** | `Phone Number` | String | No | Mobile phone |
| **F** | `Email` | String | No | Contact email |
| **G** | `Days Assigned` | Integer| No | Working days, e.g. `7` |

---

### Sheet 6: `Excursions`
*Optional and included tours, pricing, and revenue contracts.*

| Column | Header | Type | Required | Description / Example |
| :--- | :--- | :--- | :--- | :--- |
| **A** | `Tour Code` | String | **Yes (FK)** | Target Tour code, e.g. `BVP05072026` |
| **B** | `Excursion Name`| String | **Yes** | e.g. `Cesky Krumlov Castle Tour` |
| **C** | `City / Region` | String | No | e.g. `Cesky Krumlov` |
| **D** | `Vendor Name` | String | No | Supplier name, e.g. `Bohemia Guides s.r.o.` |
| **E** | `Adult Cost (€)`| Number | No | Net supplier cost per adult, e.g. `40` |
| **F** | `Child Cost (€)`| Number | No | Net supplier cost per child, e.g. `20` |
| **G** | `Adult Sale (€)`| Number | No | Retail sale price per adult, e.g. `65` |
| **H** | `Child Sale (€)`| Number | No | Retail sale price per child, e.g. `35` |
| **I** | `Description` | String | No | Activity description |

---

## 4. Autonomous AI Ingestion Workflow (Step-by-Step)

When tasked with importing a dynamic file, the AI must follow these execution steps:

### Step 1: Pre-Flight Integrity Check
1. Open the file with an openpyxl or Excel parser.
2. Verify all `Tour Code` entries in `Rooming`, `Hotels`, `Guides`, and `Excursions` exist in the `Tours` sheet.
3. Verify all `Project Code` entries in `Tours` exist in the `Projects` sheet.
4. If an orphan `Tour Code` is found, flag an alert:
   > `⚠️ Warning: Rooming row refers to Tour Code 'XYZ', which is not declared in the Tours sheet.`

### Step 2: Ingestion API Call
The AI can invoke the ingestion via the dedicated dynamic endpoint or the standard endpoint.

#### A. Primary Endpoint: `/api/tourimport/dynamic-import`
- **Method:** `POST`
- **URL:** `http://localhost:8001/api/tourimport/dynamic-import`
- **Header:** `Content-Type: multipart/form-data`
- **Form Field Name:** `file`

#### B. Fallback / Universal Endpoint: `/api/tourimport/import`
- **Method:** `POST`
- **URL:** `http://localhost:8001/api/tourimport/import`
- **Header:** `Content-Type: multipart/form-data`
- **Form Field Name:** `roomingFile` or `dynamicFile`
*(Note: The controller automatically inspects sheets and routes to the dynamic handler if multi-tour characteristics are detected).*

---

### Step 3: Expected API Response & Verification

The API responds with HTTP 200 and the following structured JSON:

```json
{
  "message": "Dynamic Multi-Project & Multi-Tour Import Successful! Created/Updated 2 Projects, 3 Tours, 6 Passengers, and 15 Services.",
  "projectsCount": 2,
  "toursCount": 3,
  "passengersCount": 6,
  "servicesCount": 15,
  "tourId": 6559,
  "tourCode": "BVP05072026",
  "pax": 3,
  "tours": [
    {
      "tourId": 6559,
      "tourCode": "BVP05072026",
      "destination": "Budapest-Vienna-Prague",
      "pax": 3,
      "projectCode": "PRJ-BVP2026"
    },
    {
      "tourId": 6560,
      "tourCode": "BVP19072026",
      "destination": "Budapest-Vienna-Prague",
      "pax": 2,
      "projectCode": "PRJ-BVP2026"
    },
    {
      "tourId": 6561,
      "tourCode": "ITA12082026",
      "destination": "Rome-Florence-Venice",
      "pax": 1,
      "projectCode": "PRJ-ITA2026"
    }
  ]
}
```

### Step 4: Post-Ingestion Verification Queries
The AI must execute verification calls to confirm state in the database:

1. **Verify Projects:** `GET http://localhost:8001/api/projects`
   - Confirm project codes exist and match client IDs.
2. **Verify Tours:** `GET http://localhost:8001/api/tours`
   - Confirm each tour code is present and has `pax > 0`.
3. **Verify Services:** `GET http://localhost:8001/api/tours/{tourId}`
   - Confirm `TourServices` contains the imported hotels, guides, and excursion revenue/cost lines.

---

## 5. UI Navigation Instructions for the AI

If guiding a human operator in the chat or executing automated browser actions (e.g. Playwright):

1. **Navigate:** Go to **Master Data** (`/master-data`).
2. **Select Tab:** In the top sub-navigation, click **Excel Import**.
3. **Locate Card 4:** In the 4-card grid, locate the purple card:
   - **Badge:** `4. MULTI-TOUR ERP`
   - **Title:** `Multi-Project & Tour Import`
4. **Download Template:** Click the **Template** button (`/api/tourtemplates/dynamic-import`) to get the pre-formatted `UNO_Dynamic_Import_Template.xlsx`.
5. **Upload:** Drag-and-drop or click **Drop Dynamic Multi-Tour Excel** and select the file.
6. **Review Log:** Watch the terminal log at the bottom of the page for real-time progress indicators:
   - `🚀 Uploading Multi-Project & Multi-Tour file...`
   - `🎉 Dynamic Multi-Project & Multi-Tour Import Successful!`
   - `👉 Tour [BVP05072026]: Budapest-Vienna-Prague — 3 Pax (Project: PRJ-BVP2026)`

---

## 6. Ready-to-Use Code Snippets

### Python Script (Urllib / Standard Library)
```python
import os
import urllib.request
import json

def upload_dynamic_package(api_base, file_path):
    url = f"{api_base}/api/tourimport/dynamic-import"
    boundary = "----WebKitFormBoundaryDynamicImport"
    filename = os.path.basename(file_path)
    
    with open(file_path, "rb") as f:
        file_bytes = f.read()

    body = (
        f"--{boundary}\r\n"
        f'Content-Disposition: form-data; name="file"; filename="{filename}"\r\n'
        f"Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet\r\n\r\n"
    ).encode("utf-8") + file_bytes + f"\r\n--{boundary}--\r\n".encode("utf-8")

    req = urllib.request.Request(
        url,
        data=body,
        headers={"Content-Type": f"multipart/form-data; boundary={boundary}"},
        method="POST"
    )
    with urllib.request.urlopen(req) as resp:
        return resp.getcode(), json.loads(resp.read().decode("utf-8"))

# Usage:
# status, result = upload_dynamic_package("http://localhost:8001", "UNO_Dynamic_Import_Template.xlsx")
# print(f"Uploaded: {result['message']}")
```

### cURL CLI Command
```bash
curl -X POST "http://localhost:8001/api/tourimport/dynamic-import" \
     -H "Accept: application/json" \
     -F "file=@UNO_Dynamic_Import_Template.xlsx"
```

---

## 7. Edge Cases & Guardrails

1. **Strict Template Isolation:**
   - NEVER overwrite or modify `MasterData_Import_Template.xlsx`, `TourImportTemplate.xlsx`, or `SalesImportTemplate.xlsx`.
   - The dynamic template is named `UNO_Dynamic_Import_Template.xlsx` and lives under `public/templates/` and `wwwroot/templates/`.
2. **Missing Clients:**
   - If a client declared in `Projects` does not exist in `Clients`, the engine automatically creates a new client with the supplied name.
3. **Date Formats:**
   - Ingestion parses `dd.MM.yyyy`, `yyyy-MM-dd`, `dd/MM/yyyy`, and native Excel serial timestamps.
4. **Idempotency & Re-imports:**
   - Re-uploading the same file updates existing tours, passengers, and services rather than creating duplicates.
5. **Partial Data Rows:**
   - If an excursion row has empty costs, default to `0.0`.
   - If rooming list does not specify room type, default to `Double`.
   - If pax type is omitted, default to `Adult`.
