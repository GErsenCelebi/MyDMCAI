import glob
import os
import requests
from playwright.sync_api import sync_playwright

os.environ["NO_PROXY"] = "localhost,127.0.0.1"
os.environ["no_proxy"] = "localhost,127.0.0.1"

API_URL = os.environ.get("UNO_BASE_URL", "http://localhost:8001")
GATEWAY_URL = os.environ.get("UNO_GATEWAY_URL", "http://localhost:8002")
ADMIN_EMAIL = "gersencelebi@gmail.com"
ADMIN_PASS = "FenerliErsen@1907"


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
    print("[1/3] Checking unauthenticated health endpoints (:8001 API + :8002 Gateway)...")
    h_api = requests.get(f"{API_URL}/api/health", timeout=15)
    assert h_api.status_code == 200 and h_api.json().get("status") == "Healthy", f"API /api/health failed: {h_api.status_code} {h_api.text}"

    h_gw = requests.get(f"{GATEWAY_URL}/gateway/health", timeout=15)
    assert h_gw.status_code == 200, f"Gateway /gateway/health failed: {h_gw.status_code} {h_gw.text}"

    h_gw_api = requests.get(f"{GATEWAY_URL}/api/health", timeout=15)
    assert h_gw_api.status_code == 200 and h_gw_api.json().get("database") == "Connected", f"Gateway -> API /api/health failed: {h_gw_api.text}"

    print("[2/3] Checking authenticated core BE endpoints via Gateway & direct API...")
    s = requests.Session()
    auth = s.post(f"{GATEWAY_URL}/api/auth/login", json={"email": ADMIN_EMAIL, "password": ADMIN_PASS}, timeout=20)
    auth.raise_for_status()
    login_data = auth.json()
    s.headers.update({"Authorization": f"Bearer {login_data['token']}"})

    core_endpoints = [
        "/api/projects",
        "/api/tours",
        "/api/hotels",
        "/api/guides",
        "/api/featureflags",
        "/api/settings/integrations/itinerary-hotel-provider",
        "/api/itinerary-softbooking/provider-status",
        "/api/routeplans/templates",
    ]
    for ep in core_endpoints:
        resp = s.get(f"{GATEWAY_URL}{ep}", timeout=15)
        assert resp.status_code == 200, f"Endpoint {ep} failed via Gateway: {resp.status_code} {resp.text[:200]}"

    print("[3/3] Checking Playwright reachability across all CRM routes via Gateway (:8002)...")
    routes = [
        "/dashboard",
        "/dashboard/executive",
        "/projects",
        "/tours",
        "/tour-calendar",
        "/bookings",
        "/master-data",
        "/finance",
        "/reports",
        "/settings",
        "/audit-logs",
    ]

    with sync_playwright() as p:
        exe = find_browser_exe()
        browser = p.chromium.launch(executable_path=exe, headless=True) if exe else p.chromium.launch(headless=True)
        context = browser.new_context(viewport={"width": 1366, "height": 850})
        page = context.new_page()

        page_errors = []
        server_5xx = []
        page.on("pageerror", lambda err: page_errors.append(str(err)))
        page.on("response", lambda res: server_5xx.append(f"{res.status} {res.url}") if res.status >= 500 else None)

        page.goto(f"{GATEWAY_URL}/login", wait_until="domcontentloaded", timeout=30000)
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

        for route in routes:
            resp = page.goto(f"{GATEWAY_URL}{route}", wait_until="domcontentloaded", timeout=30000)
            assert resp is not None and resp.status < 400, f"Route {route} returned {resp.status if resp else None}"
            page.wait_for_timeout(350)
            body_len = page.evaluate("() => (document.body.innerText || '').trim().length")
            assert body_len > 20, f"Route {route} rendered blank body"
            print(f"  OK {route} (HTTP {resp.status}, textLen={body_len})")

        assert len(page_errors) == 0, f"Uncaught frontend pageerror(s): {page_errors}"
        assert len(server_5xx) == 0, f"HTTP 5xx response(s) seen: {server_5xx}"
        browser.close()

    print("PASS: test_sprint16_production_health_and_reachability.py")


if __name__ == "__main__":
    run()
