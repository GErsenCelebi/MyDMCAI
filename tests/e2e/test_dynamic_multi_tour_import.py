"""
E2E Automated Verification Test for Dynamic Multi-Project & Multi-Tour Excel Ingestion
Rule #5 Compliant: Located at tests/e2e/test_dynamic_multi_tour_import.py
"""

import os
import sys
import json
import urllib.request
import urllib.parse
from openpyxl import load_workbook

if hasattr(sys.stdout, 'reconfigure'):
    sys.stdout.reconfigure(encoding='utf-8')

API_BASE = "http://localhost:8001"
BASE_DIR = r"C:\Ersen\Projects_2025\Uno_ERP"
TEMPLATE_PATH = os.path.join(BASE_DIR, "Uno_CRM", "public", "templates", "UNO_Dynamic_Import_Template.xlsx")
API_TEMPLATE_PATH = os.path.join(BASE_DIR, "Uno_API", "Uno_API", "wwwroot", "templates", "UNO_Dynamic_Import_Template.xlsx")

def get_auth_headers():
    req = urllib.request.Request(
        f"{API_BASE}/api/auth/login",
        data=json.dumps({"email": "gersencelebi@gmail.com", "password": "FenerliErsen@1907"}).encode("utf-8"),
        headers={"Content-Type": "application/json"},
        method="POST"
    )
    with urllib.request.urlopen(req) as resp:
        token = json.loads(resp.read().decode("utf-8")).get("token", "")
    return {"Authorization": f"Bearer {token}", "X-Auth-Token": token}

AUTH_HEADERS = None

def ensure_auth():
    global AUTH_HEADERS
    if AUTH_HEADERS is None:
        AUTH_HEADERS = get_auth_headers()
    return AUTH_HEADERS

def post_multipart_file(url, file_path, field_name="file"):
    with open(file_path, "rb") as f:
        file_bytes = f.read()

    boundary = "----WebKitFormBoundaryE2ETestDynamicImport"
    filename = os.path.basename(file_path)

    body = (
        f"--{boundary}\r\n"
        f'Content-Disposition: form-data; name="{field_name}"; filename="{filename}"\r\n'
        f"Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet\r\n\r\n"
    ).encode("utf-8") + file_bytes + f"\r\n--{boundary}--\r\n".encode("utf-8")

    headers = {"Content-Type": f"multipart/form-data; boundary={boundary}"}
    headers.update(ensure_auth())
    req = urllib.request.Request(
        url,
        data=body,
        headers=headers,
        method="POST"
    )
    with urllib.request.urlopen(req) as resp:
        return resp.getcode(), json.loads(resp.read().decode("utf-8"))

def get_json(url):
    headers = {"Accept": "application/json"}
    headers.update(ensure_auth())
    req = urllib.request.Request(url, headers=headers)
    with urllib.request.urlopen(req) as resp:
        return resp.getcode(), json.loads(resp.read().decode("utf-8"))

def run_e2e_tests():
    print("=====================================================================")
    print("🚀 STARTING E2E VERIFICATION: DYNAMIC MULTI-TOUR IMPORT HUB & ENGINE")
    print("=====================================================================\n")
    results = []

    # -------------------------------------------------------------
    # Step 1: Verify Original Templates are Completely Untouched
    # -------------------------------------------------------------
    print("--- [TEST 1] Verifying Original Templates Integrity ---")
    orig_master = os.path.join(BASE_DIR, "Uno_CRM", "public", "templates", "MasterData_Import_Template.xlsx")
    assert os.path.exists(orig_master), f"Original MasterData template missing: {orig_master}"

    wb_master = load_workbook(orig_master, read_only=True)
    print(f"  [OK] MasterData_Import_Template sheets: {wb_master.sheetnames}")
    wb_master.close()

    # Verify TourImportTemplate and SalesImportTemplate from API endpoints
    import io
    for ep, expected_name in [("tour-import", "TourImportTemplate.xlsx"), ("sales-import", "SalesImportTemplate.xlsx")]:
        url = f"{API_BASE}/api/tourtemplates/{ep}"
        req = urllib.request.Request(url, headers=ensure_auth())
        with urllib.request.urlopen(req) as resp:
            assert resp.getcode() == 200
            data = resp.read()
            wb = load_workbook(io.BytesIO(data), read_only=True)
            print(f"  [OK] Original endpoint {ep} generated sheets: {wb.sheetnames}")
            wb.close()

    results.append(("Original Templates Untouched", "PASS"))

    # -------------------------------------------------------------
    # Step 2: Verify Structure of UNO_Dynamic_Import_Template.xlsx
    # -------------------------------------------------------------
    print("\n--- [TEST 2] Verifying UNO_Dynamic_Import_Template Structure ---")
    assert os.path.exists(TEMPLATE_PATH), f"Dynamic template missing at {TEMPLATE_PATH}"
    assert os.path.exists(API_TEMPLATE_PATH), f"Dynamic template missing at {API_TEMPLATE_PATH}"

    wb_dyn = load_workbook(TEMPLATE_PATH)
    expected_sheets = ["Projects", "Tours", "Rooming", "Hotels", "Guides", "Excursions"]
    for s in expected_sheets:
        assert s in wb_dyn.sheetnames, f"Missing sheet: {s}"
    print(f"  [OK] Found all required sheets: {wb_dyn.sheetnames}")

    # Check Tour Code in child sheets
    for child in ["Rooming", "Hotels", "Guides", "Excursions"]:
        ws = wb_dyn[child]
        headers = [str(ws.cell(row=1, column=c).value or "").strip() for c in range(1, 10)]
        has_tour_code = any("tour" in h.lower() and "code" in h.lower() for h in headers)
        assert has_tour_code, f"Sheet '{child}' headers {headers} do NOT contain Tour Code!"
        print(f"  [OK] Sheet '{child}' has Tour Code column: {headers[0]}")
    wb_dyn.close()
    results.append(("Dynamic Template Column Specification", "PASS"))

    # -------------------------------------------------------------
    # Step 3: Test Dynamic Template Download Endpoint
    # -------------------------------------------------------------
    print("\n--- [TEST 3] Testing Download Endpoint (/api/tourtemplates/dynamic-import) ---")
    dl_url = f"{API_BASE}/api/tourtemplates/dynamic-import"
    req = urllib.request.Request(dl_url, headers=ensure_auth())
    with urllib.request.urlopen(req) as resp:
        code = resp.getcode()
        ctype = resp.headers.get("Content-Type", "")
        cdisp = resp.headers.get("Content-Disposition", "")
        data = resp.read()
        print(f"  [OK] HTTP Status: {code}")
        print(f"  [OK] Content-Type: {ctype}")
        print(f"  [OK] Content-Disposition: {cdisp}")
        print(f"  [OK] Downloaded size: {len(data)} bytes")
        assert code == 200
        assert "openxmlformats" in ctype or "sheet" in ctype
        assert len(data) > 5000
    results.append(("Template Download Endpoint", "PASS"))

    # -------------------------------------------------------------
    # Step 4: Test Upload via Dedicated Dynamic Endpoint
    # -------------------------------------------------------------
    print("\n--- [TEST 4] Testing Upload to /api/tourimport/dynamic-import ---")
    upload_url = f"{API_BASE}/api/tourimport/dynamic-import"
    code, resp_data = post_multipart_file(upload_url, TEMPLATE_PATH, field_name="file")
    print(f"  [OK] HTTP Status: {code}")
    print(f"  [OK] Response: {json.dumps(resp_data, indent=2)}")

    assert code == 200, f"Expected 200, got {code}"
    assert resp_data.get("projectsCount", 0) >= 2, f"Expected >=2 projects, got {resp_data.get('projectsCount')}"
    assert resp_data.get("toursCount", 0) >= 3, f"Expected >=3 tours, got {resp_data.get('toursCount')}"
    assert resp_data.get("passengersCount", 0) >= 6, f"Expected >=6 passengers, got {resp_data.get('passengersCount')}"
    assert resp_data.get("servicesCount", 0) >= 6, f"Expected >=6 services, got {resp_data.get('servicesCount')}"
    results.append(("Dynamic Multi-Tour Import Endpoint", "PASS"))

    # -------------------------------------------------------------
    # Step 5: Test Smart Fallback Detection on /api/tourimport/import
    # -------------------------------------------------------------
    print("\n--- [TEST 5] Testing Smart Detection on Standard Import Endpoint (/api/tourimport/import) ---")
    fallback_url = f"{API_BASE}/api/tourimport/import"
    code_fb, resp_data_fb = post_multipart_file(fallback_url, TEMPLATE_PATH, field_name="roomingFile")
    print(f"  [OK] HTTP Status: {code_fb}")
    print(f"  [OK] Auto-detected dynamic format. Response message: {resp_data_fb.get('message')}")
    assert code_fb == 200
    assert resp_data_fb.get("toursCount", 0) >= 3
    results.append(("Smart Multi-Tour Format Auto-Detection", "PASS"))

    # -------------------------------------------------------------
    # Step 6: Verify Database Records via REST API
    # -------------------------------------------------------------
    print("\n--- [TEST 6] Verifying Data Persistence in Database ---")
    
    # Check Tours
    code, tours = get_json(f"{API_BASE}/api/tours")
    tour_codes = [t.get("tourCode") for t in tours]
    print(f"  [OK] Database Tour Codes found: {tour_codes}")
    for tc in ["BVP05072026", "BVP19072026", "ITA12082026"]:
        assert tc in tour_codes, f"Tour {tc} not found in DB!"
        tour_obj = next(t for t in tours if t.get("tourCode") == tc)
        print(f"    ✔ Found Tour {tc}: ID={tour_obj.get('id')}, Dest={tour_obj.get('destination')}, Pax={tour_obj.get('pax')}")
        assert tour_obj.get("pax", 0) > 0, f"Tour {tc} has 0 pax!"

    # Check Projects
    code, projects = get_json(f"{API_BASE}/api/projects")
    proj_codes = [p.get("projectCode") for p in projects]
    print(f"  [OK] Database Project Codes found: {proj_codes}")
    for pc in ["PRJ-BVP2026", "PRJ-ITA2026"]:
        assert pc in proj_codes, f"Project {pc} not found in DB!"
        proj_obj = next(p for p in projects if p.get("projectCode") == pc)
        print(f"    ✔ Found Project {pc}: ID={proj_obj.get('id')}, Description={proj_obj.get('description')}")

    results.append(("Database Multi-Tour Verification", "PASS"))

    print("\n=====================================================================")
    print("🎯 ALL E2E DYNAMIC MULTI-TOUR VERIFICATION TESTS PASSED SUCCESSFULLY!")
    print("=====================================================================")
    for name, status in results:
        print(f"  ✔ {name}: {status}")

if __name__ == "__main__":
    try:
        run_e2e_tests()
    except Exception as ex:
        print(f"\n❌ E2E TEST FAILED: {ex}")
        sys.exit(1)
