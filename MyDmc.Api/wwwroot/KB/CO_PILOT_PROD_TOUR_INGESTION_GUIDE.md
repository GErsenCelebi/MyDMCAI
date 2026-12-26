# Co-Pilot Tour & Project Ingestion Guide for Uno_ERP (Production & Local)

**Document Type:** AI Co-Pilot Operational Playbook & Instruction Specification  
**Primary Audience:** AI Co-Pilot / Autonomous Ingestion Agents  
**Target Environments:** Production (`https://api.uno-dmc.cz` or IIS WebDeploy host) and Local (`http://localhost:8001`)  
**Storage Integration:** Cloud / Google Drive (Production) & `UNO_storage` (Local)  

---

## 1. Objective & AI Co-Pilot Role

The purpose of this guide is to instruct the **AI Co-Pilot** on how to ingest, categorize, and provision Projects and Tours from any master tour departure sheet or airline allotment matrix (Excel/CSV) into **Uno_ERP**.

When the operator provides this document together with an Excel schedule or a categorization prompt, the AI Co-Pilot must follow this deterministic 4-step pipeline:

```
[Master Tour Schedule (Excel/CSV)]
                 │
                 ▼
  [Step 1: Keyword Categorization]
  ├─ "Bavyera"      ──► Project: "Kitap Bavyera Turlari" (Prefix: BAV)
  ├─ "Orta avrupa"  ──► Project: "Kitap Orta avrupa"     (Prefix: PVB)
  ├─ "Bohemya"      ──► Project: "Kitap Bohemya"         (Prefix: BOH)
  └─ "Yilbasi"      ──► Project: "Kitap Yilbasi"         (Prefix: YIL)
                 │
                 ▼
  [Step 2: Project Provisioning (POST /api/projects)]
  (Always set ProjectStatusId = 3 [Active])
                 │
                 ▼
  [Step 3: Tour Creation (POST /api/tours)]
  (Unique TourCode + Pax + Dates + TourStatusId = 3 [Confirmed])
                 │
                 ▼
  [Step 4: Storage Provisioning]
  (Prod: Google Drive Mount | Local: UNO_storage/{Project}/{Tour})
```

---

## 2. Categorization Rules & Prefix Matrix

| Keyword in Tour Title / Route | Target Project Name | Tour Code Prefix | Example Tour Codes | Expected Tours (2027 Sheet) |
|---|---|---|---|---|
| `Bavyera` | `Kitap Bavyera Turlari` | `BAV` | `BAV23012027`, `BAV07032027-1` | 12 Tours |
| `Orta avrupa` | `Kitap Orta avrupa` | `PVB` | `PVB03012027`, `PVB10012027` | 96 Tours |
| `Bohemya` | `Kitap Bohemya` | `BOH` | `BOH01012027`, `BOH22042027` | 4 Tours |
| `Yilbasi` / `Yılbaşı` | `Kitap Yilbasi` | `YIL` | `YIL-27122026`, `YIL-28122026` | 38 Tours |

> **Note for Dynamic Requests:** If the user specifies additional categories (e.g. *"Create project 'Kitap Fas' for all tours containing 'Fas'"*), the Co-Pilot dynamically creates the project and uses a 3-letter prefix (e.g. `FAS`).

---

## 3. Step 1 — Project Provisioning (API Specification)

Before creating tours, check if the project already exists via `GET /api/projects`. If not found, create it via `POST /api/projects`.

### Endpoint: `POST /api/projects`
```http
POST /api/projects HTTP/1.1
Host: {{API_HOST}}
Content-Type: application/json
Authorization: Bearer {{AUTH_TOKEN}} (or X-User-Role: Administrator)

{
  "projectCode": "Kitap Bavyera Turlari",
  "clientId": 1,
  "projectStatusId": 3,
  "startDate": "2027-01-01T00:00:00",
  "endDate": "2027-12-31T00:00:00",
  "description": "Bavyera, Romantik Yol ve Almanya Turları 2027",
  "approxBudget": 0.0
}
```

### Critical Rules for Projects:
1. **`projectStatusId = 3` (Active):** **NEVER** use status `1` (Draft). Status `3` guarantees immediate visibility on the **Active** Kanban column on `/projects` and the **Dashboard Gantt Chart**.
2. **`clientId`:** Use the primary partner/agency client ID (e.g., `1` or the specific agency ID if given).

---

## 4. Step 2 — Tour Ingestion (API Specification)

For each row matching the keyword in the master spreadsheet, extract the tour header details and create the tour.

### Tour Code Generation Algorithm:
1. Base code format: `{PREFIX}{ddMMyyyy}` (e.g., `BAV07032027` for departure March 7, 2027).
2. **Duplicate Disambiguation:** If multiple departures occur on the same day for the same project, append `-1`, `-2`, `-3` (e.g., `BAV16052027`, `BAV16052027-1`, `BAV16052027-2`).

### Endpoint: `POST /api/tours`
```http
POST /api/tours HTTP/1.1
Host: {{API_HOST}}
Content-Type: application/json

{
  "tourCode": "BAV07032027",
  "projectId": 6114,
  "destination": "Münih - Romantik Yol - Bavyera",
  "pax": 40,
  "adults": 40,
  "children": 0,
  "infants": 0,
  "startDate": "2027-03-07T00:00:00",
  "endDate": "2027-03-14T00:00:00",
  "arrivalDate": "2027-03-07T00:00:00",
  "tourStatusId": 3,
  "description": "TK1633 SAW-MUC / TK1634 MUC-SAW | PNR: ABC123"
}
```

### Critical Rules for Tours:
1. **`tourStatusId = 3` (Confirmed):** Ensures tours appear under the **Confirmed** column in `/tours` and in the **Project Gantt Timeline**.
2. **Partial Info Strategy:** First import core headers (Dates, Pax, Carrier, Routes). Detailed rooming lists, guide assignments, and hotel voucher lines can be supplemented later.

---

## 5. Step 3 — Storage Folder Creation (Local vs. Production Switch)

Storage is mapped per environment without synchronizing between local and production files:

- **Local Development Environment:**
  - Storage Root: `C:\Ersen\Projects_2025\Codex\UNO_ERP\UNO_storage\`
  - Path: `UNO_storage/<ProjectCode>/<TourCode>/`
- **Production Server Environment:**
  - Storage Root: Configured Google Drive Cloud Storage mount on the server.
  - Path: `<GoogleDriveRoot>/<ProjectCode>/<TourCode>/`

### Automated Storage Sync Trigger:
Once all tours are ingested, call the API endpoint:
```http
POST /api/projects/storage-resync-all
```
This triggers `IStorageService.EnsureTourFolders` on the server, automatically verifying and generating all project and tour directories for any newly created records.

---

## 6. Co-Pilot Execution Script (Python / Automated Ingestion)

The Co-Pilot can run the following automated Python script to perform the end-to-end ingestion against any host (`http://localhost:8001` or `https://api.uno-dmc.cz`):

```python
import json
import urllib.request
import re
from datetime import datetime

API_BASE = "http://localhost:8001/api"  # Change to Prod URL when executing in Prod

def api_get(endpoint):
    req = urllib.request.Request(f"{API_BASE}/{endpoint}")
    with urllib.request.urlopen(req) as resp:
        return json.loads(resp.read().decode('utf-8'))

def api_post(endpoint, data):
    payload = json.dumps(data).encode('utf-8')
    req = urllib.request.Request(f"{API_BASE}/{endpoint}", data=payload, headers={'Content-Type': 'application/json'})
    with urllib.request.urlopen(req) as resp:
        return json.loads(resp.read().decode('utf-8'))

def ensure_project(project_code, description=""):
    projects = api_get("projects")
    for p in projects:
        if p.get("projectCode", "").strip().lower() == project_code.strip().lower():
            return p.get("id")
    # Create if not exists
    new_proj = {
        "projectCode": project_code,
        "clientId": 1,
        "projectStatusId": 3,  # 3 = Active
        "startDate": "2027-01-01T00:00:00",
        "endDate": "2027-12-31T00:00:00",
        "description": description,
        "approxBudget": 0.0
    }
    created = api_post("projects", new_proj)
    return created.get("id")

def ingest_tours(project_id, tours_list):
    """
    tours_list is a list of dicts:
    [{ 'tourCode': 'BAV07032027', 'pax': 40, 'destination': '...', 'startDate': '2027-03-07', 'endDate': '2027-03-14' }]
    """
    for tour in tours_list:
        payload = {
            "tourCode": tour["tourCode"],
            "projectId": project_id,
            "destination": tour.get("destination", "Tour Program"),
            "pax": tour.get("pax", 40),
            "adults": tour.get("pax", 40),
            "startDate": tour["startDate"] + "T00:00:00",
            "endDate": tour["endDate"] + "T00:00:00",
            "arrivalDate": tour["startDate"] + "T00:00:00",
            "tourStatusId": 3  # 3 = Confirmed
        }
        api_post("tours", payload)
    
    # Trigger storage directory provisioning
    api_post("projects/storage-resync-all", {})
    print(f"Successfully ingested {len(tours_list)} tours for Project {project_id}")
```

---

## 7. Verification Checklist for Operator / Co-Pilot

| Check | Expected Result | Where to Verify |
|---|---|---|
| **Active Projects** | 4 Projects visible in **Active** Kanban column | [UI: `/projects`](http://localhost:8000/projects) |
| **Project Tour Counts** | Bavyera: 12, Bohemya: 4, Orta avrupa: 96, Yilbasi: 38 | [UI: `/projects`](http://localhost:8000/projects) & Project Details |
| **Confirmed Tours** | Tours visible under **Confirmed** column | [UI: `/tours`](http://localhost:8000/tours) (Filter by Project) |
| **Storage Folders** | Exact 1:1 match between ERP TourCodes and Folder names | `UNO_storage/<Project>/` (Local) or Google Drive (Prod) |
| **Dashboard Gantt** | Tours visible across 2027 timeline | [UI: `/dashboard`](http://localhost:8000/dashboard) (Period: 2027) |
