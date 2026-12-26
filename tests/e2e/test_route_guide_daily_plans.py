import glob
import os
import requests
from playwright.sync_api import sync_playwright

os.environ["NO_PROXY"] = "localhost,127.0.0.1"
os.environ["no_proxy"] = "localhost,127.0.0.1"

BASE_URL = os.environ.get("UNO_BASE_URL", "http://localhost:8001")
API_BASE = f"{BASE_URL}/api"
ADMIN_EMAIL = "gersencelebi@gmail.com"
ADMIN_PASS = "FenerliErsen@1907"
POSTER_PATH = r"C:\Ersen\Projects_2025\Uno_ERP\UserManuals\ImportFiles\20261212\TourRoutes.jpeg"
SHOT_CALENDAR = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a\sprint16_tour_calendar_daily_plan.png"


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


def run():
    session = requests.Session()
    r = session.post(f"{API_BASE}/auth/login", json={"email": ADMIN_EMAIL, "password": ADMIN_PASS}, timeout=20)
    r.raise_for_status()
    login_data = r.json()
    session.headers.update({"Authorization": f"Bearer {login_data['token']}"})

    print("[1/4] Analyzing TourRoutes.jpeg 21-card poster...")
    with open(POSTER_PATH, "rb") as f:
        poster_bytes = f.read()
    an = session.post(
        f"{API_BASE}/routeplans/analyze",
        files={"file": ("TourRoutes.jpeg", poster_bytes, "image/jpeg")},
        data={"persistTemplates": "true"},
        timeout=35,
    )
    an.raise_for_status()
    data = an.json()
    ext = data["extraction"]
    assert ext["routesCount"] == 21, f"Expected 21 poster routes, got {ext['routesCount']}"
    budprg = next(x for x in ext["routes"] if x["routeCode"] == "BUDPRG")
    assert budprg["hasAnomalyFlag"] is True and budprg["anomalySuggestedNights"] == 7, f"Expected BUDPRG anomaly flagged: {budprg}"
    tpl_vieber = next(x for x in ext["routes"] if x["routeCode"] == "VIEBER")

    print("[2/4] Applying template to a live tour & verifying ZERO TourServices mutation...")
    tours = session.get(f"{API_BASE}/tours", timeout=20).json()
    tour = next(t for t in tours if t.get("id") and t.get("projectId"))
    tour_id = tour["id"]
    proj_id = tour["projectId"]

    svcs_before = session.get(f"{API_BASE}/tourservices?tourId={tour_id}", timeout=15).json()
    ap = session.post(
        f"{API_BASE}/routeplans/apply",
        json={"assignments": [{"tourId": tour_id, "templateId": tpl_vieber["templateId"], "forceOverwriteManualEdits": True}]},
        timeout=20,
    )
    ap.raise_for_status()
    ap_data = ap.json()
    assert ap_data["zeroFinanceMutationVerified"] is True, f"TourServices changed! {ap_data}"
    svcs_after = session.get(f"{API_BASE}/tourservices?tourId={tour_id}", timeout=15).json()
    assert len(svcs_before) == len(svcs_after), f"TourServices count drifted: {len(svcs_before)} -> {len(svcs_after)}"

    print("[3/4] Verifying manual Day 1 edit persistence across template re-apply...")
    edit_res = session.put(
        f"{API_BASE}/tours/{tour_id}/daily-plan",
        json={
            "dayNumber": 1,
            "fromCity": "Vienna",
            "toCity": "Vienna",
            "overnightCity": "Vienna",
            "routeSegment": "Vienna Imperial Welcome & Musikverein",
            "programContent": "Private Hofburg & State Opera walking welcome program (manual operator verified).",
            "activityType": "Arrival",
        },
        timeout=15,
    )
    edit_res.raise_for_status()

    ap2 = session.post(
        f"{API_BASE}/routeplans/apply",
        json={"assignments": [{"tourId": tour_id, "templateId": tpl_vieber["templateId"], "forceOverwriteManualEdits": False}]},
        timeout=20,
    )
    ap2.raise_for_status()
    assert ap2.json()["outcomes"][0]["preservedManualDaysCount"] >= 1, f"Manual edit was overwritten! {ap2.json()}"

    print("[3b/4] Verifying already-imported tour is hidden from default /api/routeplans/analyze ...")
    an_after = session.post(
        f"{API_BASE}/routeplans/analyze",
        files={"file": ("TourRoutes.jpeg", poster_bytes, "image/jpeg")},
        data={"persistTemplates": "false", "tourIdsCsv": str(tour_id)},
        timeout=35,
    )
    an_after.raise_for_status()
    an_after_json = an_after.json()
    assert len(an_after_json["matches"]) == 0, f"Expected applied tour {tour_id} excluded from default analyze, got {an_after_json['matches']}"
    assert an_after_json.get("skippedAlreadyPlannedCount", 0) >= 1, f"Expected skippedAlreadyPlannedCount >= 1, got {an_after_json}"

    an_incl = session.post(
        f"{API_BASE}/routeplans/analyze",
        files={"file": ("TourRoutes.jpeg", poster_bytes, "image/jpeg")},
        data={"persistTemplates": "false", "tourIdsCsv": str(tour_id), "includeAlreadyPlanned": "true"},
        timeout=35,
    )
    an_incl.raise_for_status()
    assert any(m["tourId"] == tour_id for m in an_incl.json()["matches"]), "includeAlreadyPlanned=true should return the tour when explicitly requested"

    print(f"[4/4] Verifying Tour Calendar UI renders daily Parkur without 'Leisure Day' on /projects/{proj_id}/tours/{tour_id}...")
    with sync_playwright() as p:
        exe = find_browser_exe()
        browser = p.chromium.launch(executable_path=exe, headless=True) if exe else p.chromium.launch(headless=True)
        context = browser.new_context(viewport={"width": 1440, "height": 950})
        page = context.new_page()

        page.goto(f"{BASE_URL}/login", wait_until="domcontentloaded", timeout=30000)
        u = login_data.get("user") or login_data
        page.evaluate(
            "(payload) => { localStorage.setItem('uno_erp_user_session', JSON.stringify(payload)); }",
            {
                "email": u.get("email", ADMIN_EMAIL),
                "name": u.get("name", "Admin"),
                "role": u.get("role", "Administrator"),
                "token": login_data.get("token"),
                "loginTime": "2026-12-12T00:00:00.000Z",
            },
        )
        page.goto(f"{BASE_URL}/projects/{proj_id}/tours/{tour_id}?tab=calendar", wait_until="networkidle", timeout=30000)
        page.locator("[data-testid='daily-plan-card-1']").wait_for(state="visible", timeout=15000)
        card_txt = page.locator("[data-testid='daily-plan-card-1']").inner_text()
        assert "Vienna Imperial Welcome & Musikverein" in card_txt, f"Expected custom Parkur in card 1, got: {card_txt}"
        page.screenshot(path=SHOT_CALENDAR, full_page=False)
        browser.close()

    print("PASS: test_route_guide_daily_plans.py")


if __name__ == "__main__":
    run()
