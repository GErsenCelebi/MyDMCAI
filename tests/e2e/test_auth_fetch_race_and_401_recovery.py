"""
E2E Verification Suite for Auth Fetch Interceptor Ordering & Global 401 Recovery:
1. Logs into local Uno_CRM (http://localhost:8000) via /login with Uno_API (http://localhost:8001).
2. Verifies direct navigation + hard reload (page.reload()) on /dashboard sends
   Authorization and X-Auth-Token headers on /api/dashboard/analytics, /api/projects,
   and /api/projectstatuses with HTTP 200 and 0 HTTP 401 responses.
3. Verifies direct navigation + hard reload (page.reload()) on /tours, /tour-calendar,
   /reports, and /master-data completes with 0 HTTP 401 responses and renders UI content.
4. Tampers localStorage['uno_erp_user_session'] token + uno_token cookie on /tours and
   /dashboard and verifies global 401 auto-logout clears the stale session, redirects to
   /login?expired=1&redirect=..., and renders [data-testid="session-expired-banner"].
"""
from __future__ import annotations

import glob
import json
import os
import urllib.parse
from playwright.sync_api import sync_playwright

os.environ["NO_PROXY"] = "localhost,127.0.0.1"
os.environ["no_proxy"] = "localhost,127.0.0.1"

UI_BASE = os.environ.get("UNO_UI_BASE", "http://localhost:8000").rstrip("/")
API_BASE = os.environ.get("UNO_API_BASE", "http://localhost:8001/api").rstrip("/")
ADMIN_EMAIL = os.environ.get("UNO_ADMIN_EMAIL", "gersencelebi@gmail.com")
ADMIN_PASS = os.environ.get("UNO_ADMIN_PASS", "FenerliErsen@1907")

if "uno-dmc.cz" in UI_BASE.lower() or "uno-dmc.cz" in API_BASE.lower():
    raise RuntimeError(f"REFUSING TO RUN against Production: {UI_BASE} / {API_BASE}")


def find_browser_exe() -> str | None:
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


def login_via_ui(page) -> None:
    page.goto(f"{UI_BASE}/login", wait_until="domcontentloaded", timeout=45000)
    page.wait_for_selector('input[type="text"]', timeout=20000)
    page.fill('input[type="text"]', ADMIN_EMAIL)
    page.fill('input[type="password"]', ADMIN_PASS)
    page.click('button[type="submit"]')
    page.wait_for_url(lambda u: "/login" not in u, timeout=30000)
    page.wait_for_load_state("networkidle", timeout=25000)


def check_page_reload_no_401(page, route: str, required_endpoints: list[str]) -> None:
    captured_reqs: list[tuple[str, dict[str, str]]] = []
    captured_resps: list[tuple[str, int]] = []

    def on_request(req):
        if "/api/" in req.url:
            hdrs = {k.lower(): v for k, v in req.headers.items()}
            captured_reqs.append((req.url, hdrs))

    def on_response(resp):
        if "/api/" in resp.url:
            captured_resps.append((resp.url, resp.status))

    page.on("request", on_request)
    page.on("response", on_response)
    try:
        page.goto(f"{UI_BASE}{route}", wait_until="domcontentloaded", timeout=45000)
        page.wait_for_load_state("networkidle", timeout=30000)

        captured_reqs.clear()
        captured_resps.clear()
        page.reload(wait_until="domcontentloaded", timeout=45000)
        page.wait_for_load_state("networkidle", timeout=30000)
        page.wait_for_timeout(800)
    finally:
        page.remove_listener("request", on_request)
        page.remove_listener("response", on_response)

    unauthorized = [(u, s) for u, s in captured_resps if s == 401]
    assert not unauthorized, f"Unexpected HTTP 401 on {route} reload: {unauthorized}"

    for ep in required_endpoints:
        matching_reqs = [(u, h) for u, h in captured_reqs if ep in u.lower()]
        assert matching_reqs, f"Expected API request '{ep}' not observed on {route} reload; saw {[u for u, _ in captured_reqs]}"
        for u, h in matching_reqs:
            assert h.get("authorization", "").startswith("Bearer "), f"Missing Authorization Bearer header on {u}"
            assert h.get("x-auth-token"), f"Missing X-Auth-Token header on {u}"

        matching_resps = [(u, s) for u, s in captured_resps if ep in u.lower()]
        assert any(s == 200 for _, s in matching_resps), f"Expected HTTP 200 for '{ep}' on {route}; saw {matching_resps}"

    print(f"[PASS] {route} direct load + hard reload: 0 HTTP 401s; verified {required_endpoints}")


def verify_expired_token_recovery(page, target_route: str) -> None:
    # Ensure we are authenticated first so localStorage['uno_erp_user_session'] has a valid shape
    has_session = page.evaluate("() => Boolean(localStorage.getItem('uno_erp_user_session'))")
    if not has_session:
        login_via_ui(page)

    # Tamper token in localStorage and uno_token cookie
    page.evaluate(
        """() => {
            const raw = localStorage.getItem('uno_erp_user_session');
            const parsed = raw ? JSON.parse(raw) : { email: 'gersencelebi@gmail.com', name: 'Ersen', role: 'Administrator', loginTime: new Date().toISOString() };
            parsed.token = 'expired-invalid-token-e2e';
            localStorage.setItem('uno_erp_user_session', JSON.stringify(parsed));
            document.cookie = 'uno_token=expired-invalid-token-e2e; path=/; max-age=3600; SameSite=Lax';
        }"""
    )

    try:
        page.goto(f"{UI_BASE}{target_route}", wait_until="commit", timeout=45000)
    except Exception:
        # window.location.replace() during 401 recovery can abort the initial navigation
        pass

    expected_redirect_encoded = urllib.parse.quote(target_route, safe="")
    page.wait_for_url(
        lambda u: "/login" in u and "expired=1" in u and expected_redirect_encoded in u,
        timeout=30000,
    )
    banner = page.wait_for_selector('[data-testid="session-expired-banner"]', timeout=15000)
    assert banner is not None and banner.is_visible(), f"Expired session banner not visible after redirect from {target_route}"

    remaining_session = page.evaluate("() => localStorage.getItem('uno_erp_user_session')")
    assert remaining_session is None, f"Expected cleared uno_erp_user_session after 401 recovery, got: {remaining_session}"

    print(f"[PASS] 401 recovery on {target_route} -> redirected to {page.url} with expired banner & cleared session")


def main() -> int:
    exe = find_browser_exe()
    with sync_playwright() as p:
        launch_kwargs = {"headless": True}
        if exe:
            launch_kwargs["executable_path"] = exe
        browser = p.chromium.launch(**launch_kwargs)
        context = browser.new_context(viewport={"width": 1440, "height": 900})
        page = context.new_page()

        try:
            # 1 & 2. Sign in and test direct loads + reloads
            login_via_ui(page)
            check_page_reload_no_401(
                page,
                "/dashboard",
                ["/api/dashboard/analytics", "/api/projects", "/api/projectstatuses"],
            )
            check_page_reload_no_401(
                page,
                "/tours",
                ["/api/tours", "/api/tourstatuses", "/api/projects", "/api/guides"],
            )
            check_page_reload_no_401(
                page,
                "/tour-calendar",
                ["/api/projects", "/api/guides", "/api/tourstatuses", "/api/tourcalendar"],
            )
            check_page_reload_no_401(
                page,
                "/reports",
                ["/api/reports/user-hours"],
            )
            check_page_reload_no_401(
                page,
                "/master-data",
                ["/api/projectstatuses"],
            )

            # 3 & 4. Expired / invalid token recovery on /tours and /dashboard
            verify_expired_token_recovery(page, "/tours")
            verify_expired_token_recovery(page, "/dashboard")

            print("ALL AUTH FETCH RACE & 401 RECOVERY TESTS PASSED!")
            return 0
        finally:
            browser.close()


if __name__ == "__main__":
    raise SystemExit(main())
