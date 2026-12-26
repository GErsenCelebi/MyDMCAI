import glob
import os
import shutil
import tempfile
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
SHOT_MASTERDATA = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a\sprint16_masterdata_itinerary_import.png"
SHOT_AI_ASSISTANT = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a\sprint16_ai_assistant_itinerary_import.png"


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

    tmp_dir = tempfile.mkdtemp(prefix="uno_e2e_aligned_")
    xlsx_path = os.path.join(tmp_dir, "TourRoutes_2027.xlsx")
    if os.path.exists(USER_XLSX):
        shutil.copyfile(USER_XLSX, xlsx_path)
    else:
        build_fallback_xlsx(xlsx_path)

    try:
        # Pre-check AI InspectExcel API with TourRoutes_2027.xlsx directly
        print("[1/4] Verifying /api/ai/inspect-excel classifies route-guide workbook cleanly...")
        with open(xlsx_path, "rb") as f:
            insp = s.post(
                f"{API_BASE}/ai/inspect-excel",
                files={"file": ("TourRoutes_2027.xlsx", f.read(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")},
                timeout=35,
            )
        insp.raise_for_status()
        insp_data = insp.json()
        assert insp_data.get("isRouteGuideItineraryFile") is True, f"Expected isRouteGuideItineraryFile=True: {insp_data}"
        assert insp_data.get("extractedRoutesCount", 0) >= 3, insp_data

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

            print("[2/4] Interface 1: Master Data -> Excel Import -> Card 5 Project Itineraries...")
            page.goto(f"{BASE_URL}/master-data", wait_until="networkidle", timeout=30000)
            page.locator("button:has-text('Excel Import')").first.click()
            page.get_by_test_id("master-data-itinerary-import-card").wait_for(state="visible", timeout=15000)
            page.get_by_test_id("master-data-itinerary-file-input").set_input_files(xlsx_path)

            modal = page.get_by_test_id("import-project-itinerary-modal")
            modal.wait_for(state="visible", timeout=15000)
            modal.locator("text=Found ").wait_for(state="visible", timeout=35000)
            modal.get_by_test_id("project-itinerary-target-project-select").wait_for(state="visible", timeout=10000)
            page.wait_for_timeout(400)
            page.screenshot(path=SHOT_MASTERDATA, full_page=False)
            print(f"    Saved screenshot: {SHOT_MASTERDATA}")
            # Close modal cleanly without mutating prod project
            modal.locator("button").first.click()
            modal.wait_for(state="hidden", timeout=10000)

            print("[3/4] Interface 2: AI Assistant -> Itinerary Category Pills & Paperclip Route-Guide Upload...")
            page.get_by_label("Open Uno Smart Agent").click()
            page.locator("button:has-text('Itinerary')").first.click()
            page.get_by_test_id("ai-pill-import-project-itineraries").wait_for(state="visible", timeout=10000)
            page.get_by_test_id("ai-pill-route-guide-daily-plans").wait_for(state="visible", timeout=10000)

            # Attach TourRoutes_2027.xlsx via paperclip file input
            page.locator("input[type='file'][accept*='.xlsx']").last.set_input_files(xlsx_path)
            page.get_by_test_id("ai-chat-open-project-itinerary-import-btn").wait_for(state="visible", timeout=35000)
            page.get_by_test_id("ai-chat-open-route-guide-modal-btn").wait_for(state="visible", timeout=10000)

            # Open unified Project Itinerary Importer from AI chat card (auto-analyzed!)
            page.get_by_test_id("ai-chat-open-project-itinerary-import-btn").click()
            modal.wait_for(state="visible", timeout=15000)
            modal.locator("text=Found ").wait_for(state="visible", timeout=35000)
            page.wait_for_timeout(400)
            page.screenshot(path=SHOT_AI_ASSISTANT, full_page=False)
            print(f"    Saved screenshot: {SHOT_AI_ASSISTANT}")
            modal.locator("button").first.click()
            modal.wait_for(state="hidden", timeout=10000)

            print("[4/4] Interface 3: Route-Guide Daily Plans opened from AI Assistant with aligned Save-as-Itineraries action...")
            page.get_by_test_id("ai-chat-open-route-guide-modal-btn").click()
            rg_modal = page.get_by_test_id("route-guide-modal")
            rg_modal.wait_for(state="visible", timeout=15000)
            rg_modal.locator("text=Tour Corridor Alignment Preview").wait_for(state="visible", timeout=35000)
            rg_modal.get_by_test_id("route-guide-save-as-itineraries-btn").wait_for(state="visible", timeout=10000)
            assert len(page_errors) == 0, f"Unexpected page_errors: {page_errors}"
            browser.close()

        print("PASS: test_aligned_itinerary_interfaces.py")
    finally:
        shutil.rmtree(tmp_dir, ignore_errors=True)


if __name__ == "__main__":
    run()
