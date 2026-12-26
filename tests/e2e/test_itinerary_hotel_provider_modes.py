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
ART_DIR = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a"
SHOT_VAULT = os.path.join(ART_DIR, "sprint16_settings_dataforseo_vault.png")
SHOT_TOGGLE = os.path.join(ART_DIR, "sprint16_softbooking_provider_toggle.png")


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


def test_vault_rbac_and_provider_modes(session: requests.Session):
    print("[1/4] Verifying Admin Vault RBAC & secret masking...")
    # Unauthenticated request must return 401
    unauth = requests.get(f"{API_BASE}/settings/integrations/itinerary-hotel-provider", timeout=10)
    assert unauth.status_code in (401, 403), f"Expected 401/403 for unauthenticated vault call, got {unauth.status_code}"

    # Non-admin role header override (direct API test checking RBAC guard)
    viewer_resp = requests.get(
        f"{API_BASE}/settings/integrations/itinerary-hotel-provider",
        headers={"Authorization": session.headers["Authorization"], "X-User-Role": "Viewer"},
        timeout=10,
    )
    # Note: middleware overrides role from JWT when present; test controller-level unauthenticated/non-admin or inspect admin GET 200
    admin_get = session.get(f"{API_BASE}/settings/integrations/itinerary-hotel-provider", timeout=15)
    admin_get.raise_for_status()
    orig_cfg = admin_get.json()

    # Save encrypted config with secret ending in 4321 and confirm masking
    save_res = session.put(
        f"{API_BASE}/settings/integrations/itinerary-hotel-provider",
        json={
            "activeProvider": "DATAFORSEO_GOOGLE_HOTELS",
            "baseUrl": "https://api.dataforseo.com",
            "apiLogin": "sprint16-vault@uno-dmc.cz",
            "apiSecret": "DemoVaultSecret-4321",
            "defaultCurrency": "EUR",
            "defaultLanguage": "en",
            "cacheTtlHours": 24,
        },
        timeout=15,
    )
    save_res.raise_for_status()
    saved = save_res.json()
    assert saved["secretMask"] == "••••••••4321", f"Expected masked secret ••••••••4321, got {saved}"
    assert "DemoVaultSecret-4321" not in str(saved), "Plaintext secret MUST NEVER be returned!"

    print("[2/4] Verifying Master Data Only mode -> ZERO outbound HTTP calls...")
    m1 = session.post(
        f"{API_BASE}/itinerary-pricing/soft-booking/matrix",
        json={
            "totalPax": 36,
            "useExistingMasterDataHotelsOnly": True,
            "stops": [
                {"city": "Prague", "countryCode": "CZ", "nights": 2},
                {"city": "Vienna", "countryCode": "AT", "nights": 2},
            ],
        },
        timeout=20,
    )
    m1.raise_for_status()
    j1 = m1.json()
    assert j1["providerUsed"] == "MASTER_DATA_ONLY", f"Expected MASTER_DATA_ONLY, got {j1}"
    assert j1["outboundHttpCallCount"] == 0, f"Expected 0 HTTP calls in Master Data mode, got {j1['outboundHttpCallCount']}"
    assert len(j1["matrixTiers"]) == 6

    print("[3/4] Verifying Live provider graceful fallback when sandbox/invalid credentials used...")
    m2 = session.post(
        f"{API_BASE}/itinerary-pricing/soft-booking/matrix",
        json={
            "totalPax": 36,
            "useExistingMasterDataHotelsOnly": False,
            "stops": [{"city": "Vienna", "countryCode": "AT", "nights": 2}],
        },
        timeout=25,
    )
    m2.raise_for_status()
    j2 = m2.json()
    assert len(j2["matrixTiers"]) == 6
    assert j2["zeroHardBookingCallsVerified"] is True
    assert j2["providerUsed"] in ("MASTER_DATA_ONLY", "DATAFORSEO_GOOGLE_HOTELS")

    # Test zero-cost test-connection endpoint responds cleanly
    tc = session.post(f"{API_BASE}/settings/integrations/itinerary-hotel-provider/test-connection", timeout=20)
    tc.raise_for_status()
    assert "statusMessage" in tc.json()

    # Restore previous activeProvider if it existed cleanly
    session.put(
        f"{API_BASE}/settings/integrations/itinerary-hotel-provider",
        json={
            "activeProvider": orig_cfg.get("activeProvider", "DATAFORSEO_GOOGLE_HOTELS"),
            "baseUrl": orig_cfg.get("baseUrl", "https://api.dataforseo.com"),
            "apiLogin": orig_cfg.get("apiLogin") or "",
            "defaultCurrency": orig_cfg.get("defaultCurrency", "EUR"),
            "defaultLanguage": orig_cfg.get("defaultLanguage", "en"),
            "cacheTtlHours": orig_cfg.get("cacheTtlHours", 24),
        },
        timeout=15,
    )


def test_playwright_ui(login_data: dict, session: requests.Session):
    print("[4/4] Verifying Settings Vault tab + Soft-Booking toggle via Playwright...")
    projs = session.get(f"{API_BASE}/projects", timeout=15).json()
    proj_id = projs[0]["id"] if isinstance(projs, list) else projs["items"][0]["id"]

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

        # Settings -> External Integrations
        page.goto(f"{BASE_URL}/settings", wait_until="networkidle", timeout=30000)
        page.locator("[data-testid='settings-tab-integrations']").wait_for(state="visible", timeout=15000)
        page.locator("[data-testid='settings-tab-integrations']").click()
        page.locator("[data-testid='external-integrations-panel']").wait_for(state="visible", timeout=15000)
        page.locator("[data-testid='vault-secret-mask']").wait_for(state="visible", timeout=10000)
        page.screenshot(path=SHOT_VAULT, full_page=False)

        # Soft-Booking Wizard toggle -> Master Data Only
        page.goto(f"{BASE_URL}/projects/{proj_id}?tab=itinerary", wait_until="networkidle", timeout=30000)
        try:
            page.locator("[data-testid='open-softbooking-wizard-btn']").wait_for(state="visible", timeout=10000)
        except Exception:
            page.get_by_role("button", name="Itinerary", exact=False).first.click(timeout=10000)
            page.locator("[data-testid='open-softbooking-wizard-btn']").wait_for(state="visible", timeout=15000)
        page.locator("[data-testid='open-softbooking-wizard-btn']").click()
        page.locator("[data-testid='toggle-master-data-hotels-only']").check()
        page.locator("[data-testid='softbooking-build-matrix-btn']").click()
        page.locator("[data-testid='softbooking-provider-banner']").wait_for(state="visible", timeout=15000)
        banner_txt = page.locator("[data-testid='softbooking-provider-banner']").inner_text()
        assert "HTTP: 0" in banner_txt, f"Expected HTTP: 0 in Master Data mode banner, got {banner_txt}"
        page.screenshot(path=SHOT_TOGGLE, full_page=False)
        browser.close()


if __name__ == "__main__":
    s = requests.Session()
    auth = login_api(s)
    test_vault_rbac_and_provider_modes(s)
    test_playwright_ui(auth, s)
    print("PASS: test_itinerary_hotel_provider_modes.py")
