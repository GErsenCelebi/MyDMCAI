import glob
import os
import requests
from playwright.sync_api import sync_playwright

BASE_URL = os.environ.get("UNO_BASE_URL", "http://localhost:8001")
API_BASE = f"{BASE_URL}/api"
ADMIN_EMAIL = "gersencelebi@gmail.com"
ADMIN_PASS = "FenerliErsen@1907"

DASHBOARD_PNG = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a\sprint15_dashboard_pnl_charts.png"
HARDBOOK_PNG = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a\sprint15_ratehawk_hardbooking_modal.png"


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


def login_api(session: requests.Session):
    r = session.post(f"{API_BASE}/auth/login", json={"email": ADMIN_EMAIL, "password": ADMIN_PASS}, timeout=20)
    r.raise_for_status()
    data = r.json()
    session.headers.update({"Authorization": f"Bearer {data['token']}"})
    return data


def run_api_tests(session: requests.Session):
    print("[1/4] Verifying /api/ratehawk/hard-booking/status Safety Lock ON (false by default)...")
    st = session.get(f"{API_BASE}/ratehawk/hard-booking/status", timeout=15)
    st.raise_for_status()
    status_json = st.json()
    assert status_json["liveHardBookingEnabled"] is False, f"Expected liveHardBookingEnabled=False, got {status_json}"
    assert status_json["safetyLockActive"] is True

    print("[2/4] Finding a tour with a Hotel service for Prebook Dry-Run Preview & 403 Safety-Lock Guard...")
    tours = session.get(f"{API_BASE}/tours", timeout=20).json()
    hotel_svc_id = None
    target_tour = None
    for t in tours[:40]:
        svcs = session.get(f"{API_BASE}/tourservices?tourId={t['id']}", timeout=15).json()
        for s in svcs:
            if (s.get("hotelId") or s.get("serviceCategoryId") == 1) and not s.get("isRevenue"):
                hotel_svc_id = s["id"]
                target_tour = t
                break
        if hotel_svc_id:
            break

    assert hotel_svc_id and target_tour, "Expected at least one tour with a Hotel cost service"

    prev = session.post(
        f"{API_BASE}/ratehawk/hard-booking/prebook-preview",
        json={"tourServiceId": hotel_svc_id},
        timeout=15,
    )
    prev.raise_for_status()
    prev_json = prev.json()
    assert prev_json["safetyLockActive"] is True
    assert prev_json["status"] == "DryRunPreviewOnly"

    commit_resp = session.post(
        f"{API_BASE}/ratehawk/hard-booking/commit",
        json={"tourServiceId": hotel_svc_id, "partnerOrderId": "E2E-LOCK-TEST"},
        timeout=15,
    )
    assert commit_resp.status_code == 403, f"Expected HTTP 403 Safety Lock on live commit, got {commit_resp.status_code}"
    assert commit_resp.json().get("code") == "RATEHAWK_LIVE_HARD_BOOKING_LOCKED"

    print("[3/4] Verifying /api/dashboard/kpi-pnl-summary Recharts/PnL dataset...")
    pnl = session.get(f"{API_BASE}/dashboard/kpi-pnl-summary", timeout=20)
    pnl.raise_for_status()
    pnl_json = pnl.json()
    assert len(pnl_json["pnlRows"]) > 0
    assert "totalRevenueEur" in pnl_json["kpis"]
    return target_tour, hotel_svc_id


def run_ui_tests(login_data: dict, target_tour: dict, hotel_svc_id: int):
    print(f"[4/4] Capturing Sprint 15 Playwright UI screenshots (Dashboard PnL + HardBooking Modal for Tour #{target_tour['id']})...")
    u = login_data.get("user") or login_data
    session_obj = {
        "email": u.get("email", ADMIN_EMAIL),
        "name": u.get("name", "G. Ersen Çelebi"),
        "role": u.get("role", "Administrator"),
        "token": login_data.get("token"),
        "loginTime": "2026-12-10T00:00:00.000Z",
    }

    with sync_playwright() as p:
        exe = find_browser_exe()
        browser = p.chromium.launch(executable_path=exe, headless=True) if exe else p.chromium.launch(headless=True)
        context = browser.new_context(viewport={"width": 1440, "height": 950})
        page = context.new_page()

        page.goto(f"{BASE_URL}/login", wait_until="domcontentloaded", timeout=30000)
        page.evaluate(
            "(payload) => { localStorage.setItem('uno_erp_user_session', JSON.stringify(payload)); }",
            session_obj,
        )

        # 1. Verify Dashboard P&L Charts & Sortable Table
        page.goto(f"{BASE_URL}/dashboard", wait_until="networkidle", timeout=30000)
        pnl_panel = page.locator("[data-testid='dashboard-pnl-analytics-panel']")
        pnl_panel.wait_for(state="visible", timeout=20000)
        pnl_panel.scroll_into_view_if_needed()
        page.locator("[data-testid='dashboard-pnl-table']").wait_for(state="visible", timeout=15000)
        page.screenshot(path=DASHBOARD_PNG, full_page=False)
        print(f"Saved {DASHBOARD_PNG}")

        # 2. Verify RateHawk Hard-Booking Safety-Lock Modal on Tour Detail
        proj_id = target_tour["projectId"]
        tour_id = target_tour["id"]
        page.goto(f"{BASE_URL}/projects/{proj_id}/tours/{tour_id}?tab=services", wait_until="networkidle", timeout=30000)
        btn = page.locator(f"[data-testid='open-hardbooking-btn-{hotel_svc_id}']")
        try:
            btn.wait_for(state="visible", timeout=10000)
        except Exception:
            page.get_by_role("button", name="Services", exact=False).first.click(timeout=10000)
            btn.wait_for(state="visible", timeout=15000)
        btn.scroll_into_view_if_needed()
        btn.click()

        page.locator("[data-testid='ratehawk-hardbooking-modal']").wait_for(state="visible", timeout=10000)
        page.locator("[data-testid='hardbooking-safety-lock-banner']").wait_for(state="visible", timeout=10000)
        commit_btn = page.locator("[data-testid='hardbooking-commit-btn']")
        assert commit_btn.is_disabled(), "Expected Commit button to remain disabled while Safety Lock is ON"
        page.screenshot(path=HARDBOOK_PNG, full_page=False)
        print(f"Saved {HARDBOOK_PNG}")
        browser.close()


if __name__ == "__main__":
    sess = requests.Session()
    login_data = login_api(sess)
    tour, svc_id = run_api_tests(sess)
    run_ui_tests(login_data, tour, svc_id)
    print("ALL SPRINT 15 HARD-BOOKING & DASHBOARD PNL TESTS PASSED (EXIT 0)")
