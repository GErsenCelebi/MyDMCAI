import json
import os
import time
import urllib.request
from datetime import datetime, timedelta, timezone
from typing import Any, Dict, List, Optional, Tuple
from playwright.sync_api import sync_playwright

ARTIFACT_DIR: str = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a"
BASE_URL: str = "http://localhost:8001"
API_URL: str = f"{BASE_URL}/api"
CHROME_PATH: str = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
TEST_PROJECT_ID: int = 5063


def api_login() -> Tuple[Dict[str, str], str]:
    req = urllib.request.Request(
        f"{API_URL}/auth/login",
        data=json.dumps({"email": "gersencelebi@gmail.com", "password": "FenerliErsen@1907"}).encode("utf-8"),
        headers={"Content-Type": "application/json"},
    )
    with urllib.request.urlopen(req, timeout=15) as resp:
        data = json.loads(resp.read().decode("utf-8"))
        token: str = data.get("token") or (data.get("user") or {}).get("token") or ""
        assert token, "Failed to obtain bearer token from /api/auth/login!"
        headers = {
            "Content-Type": "application/json",
            "Authorization": f"Bearer {token}",
            "X-Auth-Token": token,
            "X-User-Email": "gersencelebi@gmail.com",
            "X-User-Role": "Administrator",
            "X-User-Name": "G.%20Ersen%20%C3%87elebi",
        }
        session_json = json.dumps({
            "email": "gersencelebi@gmail.com",
            "name": "G. Ersen Çelebi",
            "role": "Administrator",
            "token": token,
            "loginTime": datetime.now(timezone.utc).isoformat(),
        })
        return headers, session_json


def api_get_tours(headers: Dict[str, str], query: str = "") -> Tuple[List[Dict[str, Any]], Dict[str, str]]:
    url = f"{API_URL}/tours{query}"
    req = urllib.request.Request(url, headers=headers)
    with urllib.request.urlopen(req, timeout=15) as resp:
        body = json.loads(resp.read().decode("utf-8"))
        resp_headers = {k.lower(): v for k, v in resp.headers.items()}
        return body, resp_headers


def api_create_tour(headers: Dict[str, str], payload: Dict[str, Any]) -> Dict[str, Any]:
    req = urllib.request.Request(
        f"{API_URL}/tours",
        data=json.dumps(payload).encode("utf-8"),
        headers=headers,
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=15) as resp:
        return json.loads(resp.read().decode("utf-8"))


def api_delete_tour(headers: Dict[str, str], tour_id: int) -> None:
    req = urllib.request.Request(f"{API_URL}/tours/{tour_id}", headers=headers, method="DELETE")
    try:
        with urllib.request.urlopen(req, timeout=15):
            pass
    except Exception as ex:
        print(f"Warning: cleanup delete for tour {tour_id} raised: {ex}")


def test_completed_tours_retention_filter() -> None:
    os.makedirs(ARTIFACT_DIR, exist_ok=True)
    headers, session_json = api_login()

    now_utc = datetime.now(timezone.utc)
    ts_suffix = str(int(time.time()))[-5:]
    recent_code = f"E2E-RECENT-CMP-{ts_suffix}"
    old_code = f"E2E-OLD-CMP-{ts_suffix}"

    recent_tour_id: Optional[int] = None
    old_tour_id: Optional[int] = None

    try:
        print("\n================================================================================")
        print("STAGE 1: Seed Temporary Recent (<30d) & Archived (>30d) Completed Tours")
        print("================================================================================")
        recent_tour = api_create_tour(headers, {
            "projectId": TEST_PROJECT_ID,
            "tourCode": recent_code,
            "destination": "Prague Recent E2E",
            "arrivalDate": (now_utc - timedelta(days=12)).strftime("%Y-%m-%dT00:00:00Z"),
            "endDate": (now_utc - timedelta(days=5)).strftime("%Y-%m-%dT00:00:00Z"),
            "adults": 10,
            "children": 0,
            "infants": 0,
            "pax": 10,
            "baseFee": 100,
            "totalFee": 1000,
            "tourStatusId": 5,  # Completed
        })
        recent_tour_id = int(recent_tour["id"])
        print(f"Created Recent Completed Tour #{recent_tour_id} ({recent_code})")

        old_tour = api_create_tour(headers, {
            "projectId": TEST_PROJECT_ID,
            "tourCode": old_code,
            "destination": "Vienna Archived E2E",
            "arrivalDate": (now_utc - timedelta(days=68)).strftime("%Y-%m-%dT00:00:00Z"),
            "endDate": (now_utc - timedelta(days=60)).strftime("%Y-%m-%dT00:00:00Z"),
            "adults": 12,
            "children": 0,
            "infants": 0,
            "pax": 12,
            "baseFee": 100,
            "totalFee": 1200,
            "tourStatusId": 5,  # Completed
        })
        old_tour_id = int(old_tour["id"])
        print(f"Created Old Archived Completed Tour #{old_tour_id} ({old_code})")

        print("\n================================================================================")
        print("STAGE 2: Backend API Contract & Header Verification (Issue #91)")
        print("================================================================================")
        all_tours, all_headers = api_get_tours(headers, "?includeArchived=true&maxCompletedAgeDays=30")
        active_tours, active_headers = api_get_tours(headers, "?includeArchived=false&maxCompletedAgeDays=30")

        archived_header_count = int(active_headers.get("x-archived-count", "-1"))
        archived_completed_count = int(active_headers.get("x-archived-completed-count", "-1"))
        cutoff_days_header = int(active_headers.get("x-archive-cutoff-days", "-1"))
        print(
            f"API Totals: all={len(all_tours)}, active={len(active_tours)}, "
            f"X-Archived-Count={archived_header_count}, X-Archived-Completed-Count={archived_completed_count}, "
            f"X-Archive-Cutoff-Days={cutoff_days_header}"
        )

        assert cutoff_days_header == 30, f"Expected X-Archive-Cutoff-Days=30, got {cutoff_days_header}"
        assert archived_header_count >= 1, "Expected at least 1 archived completed tour!"
        assert len(all_tours) - len(active_tours) == archived_header_count, (
            f"Count mismatch: all({len(all_tours)}) - active({len(active_tours)}) != X-Archived-Count({archived_header_count})"
        )

        active_ids = {t["id"] for t in active_tours}
        all_ids = {t["id"] for t in all_tours}
        assert recent_tour_id in active_ids, f"Recent completed tour #{recent_tour_id} was wrongly excluded!"
        assert old_tour_id not in active_ids, f"Archived completed tour #{old_tour_id} leaked into includeArchived=false!"
        assert old_tour_id in all_ids, f"Archived completed tour #{old_tour_id} missing from includeArchived=true!"

        # Verify zero leaked archived items in active_tours
        leaked = [t for t in active_tours if t.get("isArchived") is True]
        assert len(leaked) == 0, f"Found {len(leaked)} archived tours leaked into includeArchived=false!"
        print("PASS [Issue #91]: Backend API retention query parameters, filtering & X-Archived-* headers verified!")

        print("\n================================================================================")
        print("STAGE 3: Frontend /tours Board — Retention Filter, Toggle & Global Search (#92/#93)")
        print("================================================================================")
        with sync_playwright() as p:
            browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)
            try:
                context = browser.new_context(viewport={"width": 1480, "height": 940})
                page = context.new_page()
                page.add_init_script(f"localStorage.setItem('uno_erp_user_session', {json.dumps(session_json)});")

                page.goto(f"{BASE_URL}/tours", wait_until="networkidle")
                time.sleep(2.5)

                # AC-02: Recent completed tour (<30 days) MUST be visible on initial load
                recent_card = page.get_by_test_id(f"tour-card-{recent_tour_id}")
                assert recent_card.is_visible(), f"[AC-02] Recent completed tour #{recent_tour_id} is NOT visible in Completed lane!"
                assert recent_card.get_attribute("data-archived") == "false", "[AC-02] Recent tour wrongly marked archived!"
                print(f"PASS [AC-02]: Recent completed tour #{recent_tour_id} ({recent_code}) is rendered on initial load.")

                # AC-03: Older completed tour (>30 days) MUST be hidden on initial load
                old_card = page.get_by_test_id(f"tour-card-{old_tour_id}")
                assert old_card.count() == 0, f"[AC-03] Archived tour #{old_tour_id} should be hidden on initial board load!"
                print(f"PASS [AC-03]: Older completed tour #{old_tour_id} ({old_code}) is hidden by default.")

                # Verify In-Lane Expand Toggle button is visible with (+N archived)
                toggle_btn = page.get_by_test_id("toggle-archived-lane-5")
                assert toggle_btn.is_visible(), "In-lane 'Show older tours (+N archived)' toggle missing in Completed lane!"
                toggle_text = toggle_btn.inner_text().strip()
                print(f"Completed Lane Archive Toggle text: '{toggle_text}'")
                assert "Show older tours" in toggle_text and "archived" in toggle_text, (
                    f"Unexpected toggle label: {toggle_text}"
                )

                # Capture clean default board screenshot
                page.screenshot(path=os.path.join(ARTIFACT_DIR, "tours_board_retention_default_clean.png"))

                # AC-04: Click toggle to expand older tours in-place with 'Archived' badge
                toggle_btn.click()
                time.sleep(2.0)

                assert old_card.is_visible(), f"[AC-04] Archived tour #{old_tour_id} did not appear after clicking toggle!"
                archived_badge = page.get_by_test_id(f"archived-badge-{old_tour_id}")
                assert archived_badge.is_visible(), f"[AC-04] 'Archived' badge missing on expanded tour #{old_tour_id}!"
                assert "Hide older tours" in toggle_btn.inner_text(), "Toggle button did not switch to 'Hide older tours'!"
                old_card.scroll_into_view_if_needed()
                time.sleep(0.3)
                page.screenshot(path=os.path.join(ARTIFACT_DIR, "tours_board_retention_expanded_archived.png"))
                print(f"PASS [AC-04]: Expanded Completed lane displays older tour #{old_tour_id} with 'Archived' badge.")

                # Re-collapse and verify hidden again
                toggle_btn.click()
                time.sleep(0.8)
                assert old_card.count() == 0, "Archived tour did not hide after collapsing lane!"
                print("PASS: Re-collapsing hides older tours cleanly.")

                # Global Search Compatibility (#92 AC-04): search by archived tour code must find it even while collapsed
                search_input = page.locator('input[placeholder="Search tours..."]')
                assert search_input.is_visible(), "Global search input missing on /tours!"
                search_input.fill(old_code)
                time.sleep(1.2)
                assert old_card.is_visible(), f"Global search failed to match archived tour {old_code}!"
                assert page.get_by_test_id(f"archived-badge-{old_tour_id}").is_visible(), "Archived badge missing in search results!"
                page.screenshot(path=os.path.join(ARTIFACT_DIR, "tours_board_retention_global_search.png"))
                search_input.fill("")
                time.sleep(0.5)
                print(f"PASS [#92 AC-04]: Global search finds archived tour '{old_code}' with 'Archived' badge.")

                print("\n================================================================================")
                print("STAGE 4: Project Details (/projects/5063?tab=tours) Retention Verification")
                print("================================================================================")
                page.goto(f"{BASE_URL}/projects/{TEST_PROJECT_ID}?tab=tours", wait_until="networkidle")
                time.sleep(2.5)

                proj_recent_card = page.get_by_test_id(f"tour-card-{recent_tour_id}")
                proj_old_card = page.get_by_test_id(f"tour-card-{old_tour_id}")
                assert proj_recent_card.is_visible(), "Recent completed tour missing in Project Details Tours Kanban!"
                assert proj_old_card.count() == 0, "Archived completed tour should be hidden by default in Project Details!"

                proj_toggle = page.get_by_test_id("toggle-project-archived-lane-5")
                proj_toggle.scroll_into_view_if_needed()
                assert proj_toggle.is_visible(), "Project Details archive toggle missing in Completed column!"
                assert "Show older tours" in proj_toggle.inner_text(), f"Unexpected project toggle text: {proj_toggle.inner_text()}"

                proj_toggle.click()
                time.sleep(0.8)
                assert proj_old_card.is_visible(), "Archived tour did not expand in Project Details Completed column!"
                assert page.get_by_test_id(f"archived-badge-{old_tour_id}").is_visible(), "Archived badge missing in Project Details!"
                page.screenshot(path=os.path.join(ARTIFACT_DIR, "project_details_tours_retention_verified.png"))
                print("PASS [Stage 4]: Project Details Tours Kanban retention & toggle verified!")

            finally:
                browser.close()

        print("\n================================================================================")
        print("ALL COMPLETED TOURS RETENTION FILTER TESTS PASSED (100% API + UI + PROJECT)!")
        print("================================================================================")

    finally:
        # Clean teardown of temporary E2E seeded tours
        if recent_tour_id:
            api_delete_tour(headers, recent_tour_id)
            print(f"Cleaned up temporary tour #{recent_tour_id}")
        if old_tour_id:
            api_delete_tour(headers, old_tour_id)
            print(f"Cleaned up temporary tour #{old_tour_id}")


if __name__ == "__main__":
    test_completed_tours_retention_filter()
