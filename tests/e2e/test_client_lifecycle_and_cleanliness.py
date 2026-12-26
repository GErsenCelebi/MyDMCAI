"""
E2E Playwright + API Verification Suite for Client Lifecycle & DB Cleanliness:
1. Pre-check: verifies 0 '*Client*' test records exist before the run.
2. Creates an isolated test client ('E2E Lifecycle Test Client <ts>') via POST /api/clients.
3. Exercises end-to-end CRUD (Project create/update, Tour create/read) and verifies the test
   client is visible in the live /master-data -> Clients UI via Edge Playwright.
4. Cleanses the temporary Tour -> Project -> Test Client in `finally:` and asserts:
   - GET /api/clients/{id} returns HTTP 404.
   - GET /api/clients has 0 records matching '*Client*'.
   - Reloaded /master-data -> Clients UI no longer renders the temporary test client.

Usage:
  Local:    python tests/e2e/test_client_lifecycle_and_cleanliness.py --api-url http://localhost:8001/api --ui-url http://localhost:8000
  Pre-prod: python tests/e2e/test_client_lifecycle_and_cleanliness.py --api-url http://unodmc.runasp.net/api --ui-url http://unodmc.runasp.net
"""
from __future__ import annotations

import argparse
import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timedelta, timezone
from playwright.sync_api import sync_playwright

ADMIN_EMAIL = "gersencelebi@gmail.com"
ADMIN_PASSWORD = "FenerliErsen@1907"
PRODUCTION_HOSTS = ("uno-dmc.cz",)


def assert_not_production(url: str) -> None:
    lowered = url.lower()
    for blocked in PRODUCTION_HOSTS:
        if blocked in lowered:
            raise RuntimeError(f"Refusing to run E2E test against Production URL: {url}")


def make_opener(api_url: str):
    parsed = urllib.parse.urlparse(api_url)
    host = (parsed.hostname or "").lower()
    if host in ("localhost", "127.0.0.1", "::1"):
        return urllib.request.build_opener(urllib.request.ProxyHandler({}))
    return urllib.request.build_opener()


def get_playwright_launch_kwargs(ui_url: str) -> dict:
    kwargs: dict = {"channel": "msedge", "headless": True}
    host = (urllib.parse.urlparse(ui_url).hostname or "").lower()
    if host not in ("localhost", "127.0.0.1", "::1"):
        proxy_url = os.environ.get("http_proxy") or os.environ.get("HTTP_PROXY")
        if proxy_url:
            kwargs["proxy"] = {"server": proxy_url}
    return kwargs


def api_req(opener, api_url: str, method: str, path: str, token: str | None = None, payload=None):
    headers = {"Accept": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
        headers["X-Auth-Token"] = token
    data = None
    if payload is not None:
        data = json.dumps(payload).encode("utf-8")
        headers["Content-Type"] = "application/json"

    req = urllib.request.Request(f"{api_url.rstrip('/')}{path}", data=data, headers=headers, method=method)
    try:
        with opener.open(req, timeout=25) as resp:
            body = resp.read().decode("utf-8")
            return resp.status, (json.loads(body) if body.strip() else None)
    except urllib.error.HTTPError as e:
        err_body = e.read().decode("utf-8", errors="replace")
        return e.code, err_body


def login_api(opener, api_url: str) -> str:
    st, res = api_req(opener, api_url, "POST", "/auth/login", payload={"email": ADMIN_EMAIL, "password": ADMIN_PASSWORD})
    assert st == 200 and isinstance(res, dict) and res.get("token"), f"API login failed: HTTP {st} {res}"
    return res["token"]


def login_ui(page, ui_url: str) -> None:
    page.goto(f"{ui_url.rstrip('/')}/login", wait_until="networkidle", timeout=30000)
    page.locator('input[type="text"]').first.fill(ADMIN_EMAIL)
    page.locator('input[type="password"]').first.fill(ADMIN_PASSWORD)
    page.locator('button[type="submit"]').click()
    page.wait_for_url(lambda u: "/login" not in u, timeout=25000)


def open_master_data_clients_tab(page, ui_url: str) -> None:
    page.goto(f"{ui_url.rstrip('/')}/master-data", wait_until="networkidle", timeout=30000)
    proj_data_btn = page.locator("header button:has-text('Project Data')").first
    if proj_data_btn.count() > 0:
        proj_data_btn.click()
        page.wait_for_timeout(400)
    clients_tab = page.locator("button:has-text('Clients')").first
    clients_tab.wait_for(state="visible", timeout=15000)
    clients_tab.click()
    page.wait_for_timeout(1000)


def main() -> int:
    parser = argparse.ArgumentParser(description="E2E Client Lifecycle & Cleanliness Verification")
    parser.add_argument("--api-url", default="http://localhost:8001/api", help="Target API base URL")
    parser.add_argument("--ui-url", default="http://localhost:8000", help="Target CRM UI base URL")
    parser.add_argument("--skip-ui", action="store_true", help="Run API-only lifecycle verification without Playwright UI checks")
    args = parser.parse_args()

    api_url = args.api_url.rstrip("/")
    ui_url = args.ui_url.rstrip("/")
    assert_not_production(api_url)
    assert_not_production(ui_url)

    opener = make_opener(api_url)
    token = login_api(opener, api_url)
    print(f"[INFO] Target API={api_url} | UI={ui_url}")

    created_client_id = None
    created_client_name = None
    created_project_id = None
    created_tour_id = None
    passed = 0

    try:
        # 1. Pre-check: 0 '*Client*' rows before test starts
        st, initial_clients = api_req(opener, api_url, "GET", "/clients", token=token)
        assert st == 200 and isinstance(initial_clients, list), f"GET /clients failed: {st} {initial_clients}"
        leaked_before = [c for c in initial_clients if "client" in (c.get("name") or "").lower()]
        assert len(leaked_before) == 0, f"Found pre-existing '*Client*' records: {leaked_before}"
        print(f"[PASS] Pre-check: 0 '*Client*' records exist ({len(initial_clients)} legitimate clients)")
        passed += 1

        # 2. Create isolated test client
        ts = int(time.time())
        created_client_name = f"E2E Lifecycle Test Client {ts}"
        st, created_client = api_req(
            opener,
            api_url,
            "POST",
            "/clients",
            token=token,
            payload={
                "name": created_client_name,
                "location": "Prague",
                "email": f"lifecycle-{ts}@test.local",
            },
        )
        assert st in (200, 201) and isinstance(created_client, dict) and created_client.get("id"), (
            f"POST /clients failed: HTTP {st} {created_client}"
        )
        created_client_id = created_client["id"]

        st, fetched_client = api_req(opener, api_url, "GET", f"/clients/{created_client_id}", token=token)
        assert st == 200 and fetched_client["name"] == created_client_name
        print(f"[PASS] Created isolated Test Client #{created_client_id} ({created_client_name})")
        passed += 2

        # 3. End-to-end Project + Tour usage linked to the test client
        st, created_proj = api_req(
            opener,
            api_url,
            "POST",
            "/projects",
            token=token,
            payload={
                "clientId": created_client_id,
                "projectCode": f"E2E-CLI-{ts}",
                "projectStatusId": 1,
                "approxBudget": 10000,
                "description": "Client Lifecycle E2E Project",
            },
        )
        assert st in (200, 201) and isinstance(created_proj, dict) and created_proj.get("id"), (
            f"POST /projects failed: HTTP {st} {created_proj}"
        )
        created_project_id = created_proj["id"]

        updated_proj_payload = dict(created_proj)
        updated_proj_payload["approxBudget"] = 12500
        st, _ = api_req(opener, api_url, "PUT", f"/projects/{created_project_id}", token=token, payload=updated_proj_payload)
        assert st in (200, 204), f"PUT /projects/{created_project_id} failed: HTTP {st}"

        arr = (datetime.now(timezone.utc).date() + timedelta(days=10)).isoformat()
        dep = (datetime.now(timezone.utc).date() + timedelta(days=14)).isoformat()
        st, created_tour = api_req(
            opener,
            api_url,
            "POST",
            "/tours",
            token=token,
            payload={
                "projectId": created_project_id,
                "tourCode": f"E2E-TR-{ts}",
                "destination": "Prague",
                "arrivalDate": arr,
                "endDate": dep,
                "pax": 10,
                "tourStatusId": 1,
            },
        )
        assert st in (200, 201) and isinstance(created_tour, dict) and created_tour.get("id"), (
            f"POST /tours failed: HTTP {st} {created_tour}"
        )
        created_tour_id = created_tour["id"]

        st, fetched_tour = api_req(opener, api_url, "GET", f"/tours/{created_tour_id}", token=token)
        assert st == 200 and fetched_tour["projectId"] == created_project_id
        print(f"[PASS] Project #{created_project_id} (create/update) & Tour #{created_tour_id} (create/read) verified")
        passed += 3

        # 4. Playwright UI check: test client appears in /master-data -> Clients tab
        if not args.skip_ui:
            with sync_playwright() as p:
                browser = p.chromium.launch(**get_playwright_launch_kwargs(ui_url))
                context = browser.new_context(viewport={"width": 1440, "height": 900})
                page = context.new_page()
                try:
                    login_ui(page, ui_url)
                    open_master_data_clients_tab(page, ui_url)
                    page.locator(f"text={created_client_name}").first.wait_for(state="visible", timeout=15000)
                    print(f"[PASS] Playwright UI: '{created_client_name}' visible in {ui_url}/master-data -> Clients")
                    passed += 1
                finally:
                    browser.close()

    finally:
        # 5. Guaranteed Cleanse: Tour -> Project -> Client
        if created_tour_id:
            st_t, _ = api_req(opener, api_url, "DELETE", f"/tours/{created_tour_id}", token=token)
            assert st_t in (200, 204, 404), f"Failed deleting Tour #{created_tour_id}: HTTP {st_t}"
        if created_project_id:
            st_p, _ = api_req(opener, api_url, "DELETE", f"/projects/{created_project_id}", token=token)
            assert st_p in (200, 204, 404), f"Failed deleting Project #{created_project_id}: HTTP {st_p}"
        if created_client_id:
            st_c, _ = api_req(opener, api_url, "DELETE", f"/clients/{created_client_id}", token=token)
            assert st_c in (200, 204), f"Failed deleting Client #{created_client_id}: HTTP {st_c}"

    # 6. Post-cleanse assertions (API 404, 0 '*Client*' rows, UI absence)
    if created_client_id:
        st, _ = api_req(opener, api_url, "GET", f"/clients/{created_client_id}", token=token)
        assert st == 404, f"Expected HTTP 404 for deleted Client #{created_client_id}, got {st}"
        passed += 1

    st, final_clients = api_req(opener, api_url, "GET", "/clients", token=token)
    assert st == 200 and isinstance(final_clients, list)
    leaked_after = [c for c in final_clients if "client" in (c.get("name") or "").lower()]
    assert len(leaked_after) == 0, f"Found leftover '*Client*' records after cleanup: {leaked_after}"
    passed += 1
    print(f"[PASS] Post-cleanse API: Test Client #{created_client_id} returned 404; 0 '*Client*' rows remain ({len(final_clients)} total)")

    if created_client_name and not args.skip_ui:
        with sync_playwright() as p:
            browser = p.chromium.launch(**get_playwright_launch_kwargs(ui_url))
            context = browser.new_context(viewport={"width": 1440, "height": 900})
            page = context.new_page()
            try:
                login_ui(page, ui_url)
                open_master_data_clients_tab(page, ui_url)
                assert page.locator(f"text={created_client_name}").count() == 0, (
                    f"Deleted test client '{created_client_name}' still visible in UI!"
                )
                print(f"[PASS] Playwright UI post-cleanse: '{created_client_name}' removed from Clients list")
                passed += 1
            finally:
                browser.close()

    print(f"\nALL {passed} CLIENT LIFECYCLE & CLEANLINESS ASSERTIONS PASSED ({api_url})!")
    return 0


if __name__ == "__main__":
    sys.exit(main())
