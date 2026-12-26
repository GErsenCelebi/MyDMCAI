import glob
import os
import tempfile
import shutil
import requests
from openpyxl import Workbook
from playwright.sync_api import sync_playwright

os.environ["NO_PROXY"] = "localhost,127.0.0.1"
os.environ["no_proxy"] = "localhost,127.0.0.1"

BASE_URL = os.environ.get("UNO_BASE_URL", "http://localhost:8001")
API_BASE = f"{BASE_URL}/api"
ADMIN_EMAIL = "gersencelebi@gmail.com"
ADMIN_PASS = "FenerliErsen@1907"

USER_XLSX = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a\.user_uploaded\media_1797132958802_268a6574.xlsx"
SHOT_IMPORT_MODAL = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a\sprint16_project_itinerary_import_modal.png"
SHOT_SELECT_MODAL = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a\sprint16_tour_select_itinerary_modal.png"


def find_browser_exe():
    candidates = sorted(
        glob.glob(os.path.expandvars(r"%LOCALAPPDATA%\ms-playwright\chromium-*\chrome-win*\chrome.exe")),
        reverse=True,
    ) + [
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    ]
    for c in candidates:
        if os.path.exists(c):
            return c
    return None


def build_fallback_xlsx(target_path: str):
    wb = Workbook()
    ws = wb.active
    ws.title = "PVB"

    def add_block(sheet, r, title, arrow, duration, corridor, n_days):
        sheet.cell(r, 2, title); r += 1
        sheet.cell(r, 2, arrow); r += 1
        sheet.cell(r, 2, "Kaynak: UNO DMC, Tur Rotaları 2027, TourRoutes.jpeg"); r += 1
        sheet.cell(r, 2, duration); r += 1
        sheet.cell(r, 2, "Ana Parkur"); sheet.cell(r, 3, corridor); r += 1
        sheet.cell(r, 2, "Gün"); sheet.cell(r, 3, "Parkur"); sheet.cell(r, 4, "Program / Operasyonel İçerik"); r += 1
        for d in range(1, n_days + 1):
            sheet.cell(r, 2, d)
            sheet.cell(r, 3, "İstanbul – Prag" if d == 1 else ("Budapeşte – İstanbul" if d == n_days else f"Gün {d} Transfer"))
            sheet.cell(r, 4, f"Gün {d} Program")
            r += 1
        return r

    r = add_block(ws, 1, "Budapeşte → Prag — 2027", "BUD-->PRG", "6 Gece / 7 Gün", "İstanbul → Prag → Viyana → Budapeşte → İstanbul", 7)
    add_block(ws, r, "Budapeşte → Prag — 2027", "BUD-->PRG", "7 Gece / 8 Gün", "İstanbul → Prag → Viyana → Budapeşte → İstanbul", 8)

    ws_fra = wb.create_sheet("FRAMUC")
    add_block(ws_fra, 1, "Frankfurt → Münih — 2027", "FRA-->MUC", "7 Gece / 8 Gün", "İstanbul → Frankfurt → Münih → İstanbul", 7)

    wb.save(target_path)


def run():
    s = requests.Session()
    login_res = s.post(f"{API_BASE}/auth/login", json={"email": ADMIN_EMAIL, "password": ADMIN_PASS}, timeout=20)
    login_res.raise_for_status()
    login_data = login_res.json()
    s.headers.update({"Authorization": f"Bearer {login_data['token']}"})

    tmp_dir = tempfile.mkdtemp(prefix="uno_e2e_itn_")
    xlsx_path = os.path.join(tmp_dir, "TourRoutes_2027.xlsx")
    if os.path.exists(USER_XLSX):
        shutil.copyfile(USER_XLSX, xlsx_path)
    else:
        build_fallback_xlsx(xlsx_path)

    proj_a_id = None
    proj_b_id = None
    tour1_id = None
    tour2_id = None

    try:
        print("[1/6] Creating isolated test projects and tours...")
        pa = s.post(
            f"{API_BASE}/projects",
            json={
                "projectCode": "E2E-ITN-PRJ-A",
                "description": "Orta Avrupa PVB E2E Series",
                "projectStatusId": 1,
                "baseCurrency": "EUR",
            },
            timeout=15,
        )
        pa.raise_for_status()
        proj_a_id = pa.json()["id"]

        pb = s.post(
            f"{API_BASE}/projects",
            json={
                "projectCode": "E2E-ITN-PRJ-B",
                "description": "Alpine Cross-Project BGYBSL",
                "projectStatusId": 1,
                "baseCurrency": "EUR",
            },
            timeout=15,
        )
        pb.raise_for_status()
        proj_b_id = pb.json()["id"]

        # Create cross-project itinerary on Project B so Extend-to-All test sees it
        itn_b = s.post(
            f"{API_BASE}/projectitineraries",
            json={
                "projectId": proj_b_id,
                "title": "Alpine Cross-Project 7D",
                "itineraryCode": "CROSS-ALP-7D",
                "destination": "İstanbul → Bergamo → Basel → İstanbul",
                "durationDays": 7,
                "durationNights": 6,
                "daysJson": '[{"DayNumber":1,"Title":"İstanbul - Bergamo","City":"Bergamo","OvernightCity":"Bergamo","Description":"Arrival"}]',
            },
            timeout=15,
        )
        itn_b.raise_for_status()

        t1 = s.post(
            f"{API_BASE}/tours",
            json={
                "projectId": proj_a_id,
                "tourCode": "PVB10012027-E2E-1",
                "destination": "Prag Viyana Budapeşte",
                "arrivalDate": "2027-01-10T00:00:00Z",
                "endDate": "2027-01-17T00:00:00Z",
                "pax": 20,
                "adults": 20,
                "tourStatusId": 1,
            },
            timeout=15,
        )
        t1.raise_for_status()
        tour1_id = t1.json()["id"]

        t2 = s.post(
            f"{API_BASE}/tours",
            json={
                "projectId": proj_a_id,
                "tourCode": "PVB20012027-E2E-2",
                "destination": "Prag Viyana Budapeşte",
                "arrivalDate": "2027-01-20T00:00:00Z",
                "endDate": "2027-01-27T00:00:00Z",
                "pax": 22,
                "adults": 22,
                "tourStatusId": 1,
            },
            timeout=15,
        )
        t2.raise_for_status()
        tour2_id = t2.json()["id"]

        print("[2/6] Opening Project Itinerary Tab -> Import from Route Guide UI (TourRoutes_2027.xlsx)...")
        with sync_playwright() as p:
            exe = find_browser_exe()
            browser = p.chromium.launch(executable_path=exe, headless=True) if exe else p.chromium.launch(headless=True)
            context = browser.new_context(viewport={"width": 1440, "height": 950})
            page = context.new_page()

            page_errors = []
            page.on("pageerror", lambda err: page_errors.append(str(err)))

            page.goto(f"{BASE_URL}/login", wait_until="domcontentloaded", timeout=30000)
            u = login_data.get("user") or login_data
            page.evaluate(
                "(payload) => { localStorage.setItem('uno_erp_user_session', JSON.stringify(payload)); }",
                {
                    "email": u.get("email", ADMIN_EMAIL),
                    "name": u.get("name", "Admin"),
                    "role": u.get("role", "Administrator"),
                    "token": login_data.get("token"),
                    "loginTime": "2026-12-13T00:00:00.000Z",
                },
            )

            page.goto(f"{BASE_URL}/projects/{proj_a_id}?tab=itinerary", wait_until="networkidle", timeout=30000)
            page.get_by_test_id("open-import-route-guide-itinerary-btn").click()
            page.get_by_test_id("project-itinerary-file-input").set_input_files(xlsx_path)
            page.get_by_test_id("project-itinerary-analyze-btn").click()
            page.locator("text=recommended for this project").wait_for(state="visible", timeout=35000)
            page.wait_for_timeout(500)
            page.screenshot(path=SHOT_IMPORT_MODAL, full_page=False)
            print(f"    Saved screenshot: {SHOT_IMPORT_MODAL}")

            page.get_by_test_id("project-itinerary-commit-btn").click()
            page.get_by_test_id("import-project-itinerary-modal").wait_for(state="hidden", timeout=20000)
            page.wait_for_timeout(700)

            itn_list = s.get(f"{API_BASE}/projectitineraries?projectId={proj_a_id}", timeout=15).json()
            assert len(itn_list) >= 1, "Expected imported itineraries in Project A"
            pvb7 = next((i for i in itn_list if i["itineraryCode"] == "PVB-7N"), itn_list[0])
            pvb7_id = pvb7["id"]

            print("[3/6] Opening Tour 1 Calendar -> Select from Itinerary modal (Project-scoped & Extend All)...")
            page.goto(f"{BASE_URL}/projects/{proj_a_id}/tours/{tour1_id}?tab=calendar", wait_until="networkidle", timeout=30000)
            page.get_by_test_id("tour-select-itinerary-btn").click()
            page.get_by_test_id("tour-select-itinerary-modal").wait_for(state="visible", timeout=15000)
            page.get_by_test_id(f"itinerary-candidate-{pvb7['itineraryCode']}").wait_for(state="visible", timeout=15000)

            # Verify Extend-to-All toggle pulls Project B's itinerary
            assert page.get_by_test_id("itinerary-candidate-CROSS-ALP-7D").count() == 0, "Should be project-scoped by default"
            page.get_by_test_id("toggle-all-projects-itineraries").check()
            page.get_by_test_id("itinerary-candidate-CROSS-ALP-7D").wait_for(state="visible", timeout=15000)
            page.get_by_test_id("toggle-all-projects-itineraries").uncheck()
            page.wait_for_timeout(400)

            # Select PVB-7N and capture modal screenshot
            page.get_by_test_id(f"itinerary-candidate-{pvb7['itineraryCode']}").click()
            page.screenshot(path=SHOT_SELECT_MODAL, full_page=False)
            print(f"    Saved screenshot: {SHOT_SELECT_MODAL}")

            svcs_before = s.get(f"{API_BASE}/tourservices?tourId={tour1_id}", timeout=15).json()
            page.get_by_test_id("apply-itinerary-to-tour-btn").click()
            page.get_by_test_id("tour-itinerary-apply-success").wait_for(state="visible", timeout=15000)
            svcs_after = s.get(f"{API_BASE}/tourservices?tourId={tour1_id}", timeout=15).json()
            assert len(svcs_before) == len(svcs_after), "TourServices count must not change!"

            # Close modal and verify Daily Plan rendered
            page.locator("[data-testid='tour-select-itinerary-modal'] > div > div").first.locator("button").click()
            page.locator("[data-testid='daily-plan-card-1']").wait_for(state="visible", timeout=15000)

            print("[4/6] Verifying Edit Snapshot Safety & Save as New Itinerary on Project Itineraries Tab...")
            page.goto(f"{BASE_URL}/projects/{proj_a_id}?tab=itinerary", wait_until="networkidle", timeout=30000)
            page.locator("text=Linked to 1 Tour").first.wait_for(state="visible", timeout=15000)

            # Edit PVB-7N and click "Save as New Itinerary"
            edit_btn = page.locator("button[title='Edit itinerary']").first
            if edit_btn.count() == 0:
                edit_btn = page.locator("button:has-text('Edit')").first
            edit_btn.click()
            page.get_by_test_id("itinerary-edit-snapshot-notice").wait_for(state="visible", timeout=10000)
            page.get_by_test_id("itinerary-save-as-new-btn").click()
            page.wait_for_timeout(1200)

            itn_list_after = s.get(f"{API_BASE}/projectitineraries?projectId={proj_a_id}", timeout=15).json()
            assert any(i["itineraryCode"].endswith("-V2") for i in itn_list_after), f"Expected -V2 version: {[i['itineraryCode'] for i in itn_list_after]}"

            print("[5/6] Verifying updating PVB-7N does NOT regress Tour 1, only affects next Tour 2...")
            tour1_dp_before = s.get(f"{API_BASE}/tours/{tour1_id}/daily-plan", timeout=15).json()
            orig_day1 = next(d["programContent"] for d in tour1_dp_before if d["dayNumber"] == 1)

            # Mutate PVB-7N Day 1 via PUT
            import json
            days_arr = json.loads(pvb7["daysJson"])
            days_arr[0]["Description"] = "UPDATED V2 PROGRAM FOR NEXT TOURS ONLY"
            pvb7["daysJson"] = json.dumps(days_arr)
            put_res = s.put(f"{API_BASE}/projectitineraries/{pvb7_id}", json=pvb7, timeout=15)
            put_res.raise_for_status()

            tour1_dp_after = s.get(f"{API_BASE}/tours/{tour1_id}/daily-plan", timeout=15).json()
            assert next(d["programContent"] for d in tour1_dp_after if d["dayNumber"] == 1) == orig_day1, "Regression! Tour 1 daily plan mutated!"

            ap2 = s.post(f"{API_BASE}/tours/{tour2_id}/apply-itinerary/{pvb7_id}", json={}, timeout=15)
            ap2.raise_for_status()
            tour2_dp = s.get(f"{API_BASE}/tours/{tour2_id}/daily-plan", timeout=15).json()
            assert next(d["programContent"] for d in tour2_dp if d["dayNumber"] == 1) == "UPDATED V2 PROGRAM FOR NEXT TOURS ONLY"

            assert len(page_errors) == 0, f"Unexpected page_errors: {page_errors}"
            browser.close()

        print("[6/6] All assertions passed with 0 page errors!")
    finally:
        # Clean up isolated synthetic test data
        for tid in [tour1_id, tour2_id]:
            if tid:
                try:
                    s.delete(f"{API_BASE}/tours/{tid}", timeout=10)
                except Exception:
                    pass
        for pid in [proj_a_id, proj_b_id]:
            if pid:
                try:
                    itns = s.get(f"{API_BASE}/projectitineraries?projectId={pid}", timeout=10).json()
                    for itn in itns:
                        s.delete(f"{API_BASE}/projectitineraries/{itn['id']}", timeout=10)
                    s.delete(f"{API_BASE}/projects/{pid}", timeout=10)
                except Exception:
                    pass
        shutil.rmtree(tmp_dir, ignore_errors=True)

    print("PASS: test_project_itinerary_daily_plans.py")


if __name__ == "__main__":
    run()
