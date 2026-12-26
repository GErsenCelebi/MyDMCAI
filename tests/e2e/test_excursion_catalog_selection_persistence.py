"""
E2E Verification: Guide Excursion Sales — Catalog Selection Persistence Across Page Reload
Linked Issues: #128 (BUG), #129 (BE), #130 (FE), #131 (QA)
Target: EXCLUSIVELY local Uno_API (http://localhost:8001) & Uno.Gateway (http://localhost:8002)
NEVER runs against Production or modifies master/release branches.
"""

from __future__ import annotations

import json
import os
import subprocess
import sys
import time
import urllib.request
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

from playwright.sync_api import Page, sync_playwright

sys.path.insert(0, str(Path(__file__).resolve().parent / "Full tests_20261129"))
from common import ADMIN_EMAIL, ADMIN_PASSWORD, CHROME_PATH, login_api  # noqa: E402

BASE_URL = "http://localhost:8001"
GATEWAY_URL = "http://localhost:8002"
ARTIFACT_DIR = Path(r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a")


def api_get(url: str, token: str) -> Dict[str, Any]:
    req = urllib.request.Request(url, method="GET")
    req.add_header("Authorization", f"Bearer {token}")
    req.add_header("Accept", "application/json")
    with urllib.request.urlopen(req, timeout=20) as resp:
        return json.loads(resp.read().decode("utf-8"))


def run_sql_scalar(sql: str) -> str:
    res = subprocess.run(
        ["sqlcmd", "-S", r"(localdb)\MSSQLLocalDB", "-d", "UnoErpDb", "-h", "-1", "-W", "-Q", f"SET NOCOUNT ON; {sql}"],
        capture_output=True,
        text=True,
        check=True,
    )
    return res.stdout.strip()


def snapshot_tour_catalog_columns(tour_id: int) -> Tuple[Optional[str], Optional[str]]:
    raw = run_sql_scalar(
        f"SELECT ISNULL(SelectedExcursionIdsJson, '__NULL__') + '|' + ISNULL(SelectedPackageIdsJson, '__NULL__') "
        f"FROM dbo.Tours WHERE Id = {tour_id};"
    )
    parts = raw.splitlines()[-1].split("|", 1)
    exc_val = None if parts[0] == "__NULL__" else parts[0]
    pkg_val = None if parts[1] == "__NULL__" else parts[1]
    return exc_val, pkg_val


def restore_tour_catalog_columns(tour_id: int, exc_json: Optional[str], pkg_json: Optional[str]) -> None:
    def sql_lit(v: Optional[str]) -> str:
        if v is None:
            return "NULL"
        return "N'" + v.replace("'", "''") + "'"

    run_sql_scalar(
        f"UPDATE dbo.Tours SET SelectedExcursionIdsJson = {sql_lit(exc_json)}, "
        f"SelectedPackageIdsJson = {sql_lit(pkg_json)} WHERE Id = {tour_id};"
    )


def pick_test_tour(token: str) -> Tuple[int, int]:
    # Prefer Tour 6098 if open and has excursions; otherwise pick first open tour with passengers
    for candidate_id in [6098]:
        try:
            data = api_get(f"{BASE_URL}/api/tours/{candidate_id}/excursion-sales", token)
            if not data.get("accountingClosed") and len(data.get("excursions", [])) >= 5:
                t = api_get(f"{BASE_URL}/api/tours/{candidate_id}", token)
                return candidate_id, int(t["projectId"])
        except Exception:
            pass

    tours = api_get(f"{BASE_URL}/api/tours", token)
    for t in tours:
        if not t.get("accountingClosed") and int(t.get("pax", 0)) > 0:
            tid = int(t["id"])
            data = api_get(f"{BASE_URL}/api/tours/{tid}/excursion-sales", token)
            if len(data.get("excursions", [])) >= 5:
                return tid, int(t["projectId"])
    raise RuntimeError("No open tour with >=5 catalog excursions found on local Uno_API.")


def open_guide_excursion_sales_tab(page: Page, project_id: int, tour_id: int) -> None:
    page.goto(f"{BASE_URL}/projects/{project_id}/tours/{tour_id}", wait_until="networkidle", timeout=30000)
    tab_btn = page.locator("button:has-text('Guide Excursion Sales'), button:has-text('Excursion Sales')").first
    tab_btn.wait_for(state="visible", timeout=15000)
    tab_btn.click()
    page.get_by_test_id("browse-catalog-btn").wait_for(state="visible", timeout=15000)
    page.wait_for_timeout(800)


def get_chip_ids(page: Page, prefix: str) -> List[int]:
    loc = page.locator(f'[data-testid^="{prefix}"]')
    cnt = loc.count()
    ids: List[int] = []
    for i in range(cnt):
        tid = loc.nth(i).get_attribute("data-testid") or ""
        ids.append(int(tid.replace(prefix, "")))
    return sorted(ids)


def main() -> int:
    session = login_api(BASE_URL, ADMIN_EMAIL, ADMIN_PASSWORD)
    session_json = session.to_browser_session_json()
    tour_id, project_id = pick_test_tour(session.token)
    orig_exc_json, orig_pkg_json = snapshot_tour_catalog_columns(tour_id)

    print(f"[INFO] Testing Guide Excursion Sales catalog persistence on Tour #{tour_id} (Project #{project_id})")
    print(f"[INFO] Original DB state: SelectedExcursionIdsJson={orig_exc_json!r}, SelectedPackageIdsJson={orig_pkg_json!r}")

    try:
        # Ensure we start cleanly from untouched default state (NULL) for deterministic test assertions
        if orig_exc_json is not None or orig_pkg_json is not None:
            restore_tour_catalog_columns(tour_id, None, None)

        initial_api = api_get(f"{BASE_URL}/api/tours/{tour_id}/excursion-sales", session.token)
        all_exc_ids = [int(e["id"]) for e in initial_api["excursions"]]
        initial_default_exc_ids = sorted([int(id_) for id_ in initial_api["selectedExcursionIds"]])
        initial_pkg_ids = sorted([int(id_) for id_ in initial_api["selectedPackageIds"]])
        non_default_candidates = [eid for eid in all_exc_ids if eid not in initial_default_exc_ids]
        assert len(initial_default_exc_ids) >= 2, f"Expected >=2 default excursions, got {initial_default_exc_ids}"
        assert len(non_default_candidates) >= 1, "Expected at least 1 non-default excursion in catalog"
        new_add_exc_id = non_default_candidates[0]

        with sync_playwright() as p:
            launch_kwargs: Dict[str, Any] = {
                "headless": True,
                "args": ["--no-sandbox", "--disable-gpu", "--disable-dev-shm-usage"],
            }
            if os.path.exists(CHROME_PATH):
                launch_kwargs["executable_path"] = CHROME_PATH
            browser = p.chromium.launch(**launch_kwargs)
            try:
                ctx = browser.new_context(viewport={"width": 1440, "height": 900}, ignore_https_errors=True)
                page = ctx.new_page()
                page.add_init_script(f"localStorage.setItem('uno_erp_user_session', {session_json!r});")

                # 1. Open Guide Excursion Sales tab and verify initial defaults
                open_guide_excursion_sales_tab(page, project_id, tour_id)
                ui_exc_ids = get_chip_ids(page, "catalog-chip-exc-")
                ui_pkg_ids = get_chip_ids(page, "catalog-chip-pkg-")
                assert ui_exc_ids == initial_default_exc_ids, f"Mismatch initial exc: {ui_exc_ids} vs {initial_default_exc_ids}"
                assert ui_pkg_ids == initial_pkg_ids, f"Mismatch initial pkg: {ui_pkg_ids} vs {initial_pkg_ids}"
                page.screenshot(path=str(ARTIFACT_DIR / "excursion_catalog_01_initial_defaults.png"))
                print(f"[PASS] Step 1: Initial defaults loaded -> exc={ui_exc_ids}, pkg={ui_pkg_ids}")

                # 2. Deselect 1 default excursion (and 1 package if any) via chip X buttons
                removed_exc_id = ui_exc_ids[0]
                with page.expect_response(
                    lambda r: f"/api/tours/{tour_id}/excursion-sales/catalog-selection" in r.url and r.request.method == "PUT" and r.status == 200
                ):
                    page.get_by_test_id(f"catalog-remove-exc-{removed_exc_id}").click()

                removed_pkg_id: Optional[int] = None
                if ui_pkg_ids:
                    removed_pkg_id = ui_pkg_ids[0]
                    with page.expect_response(
                        lambda r: f"/api/tours/{tour_id}/excursion-sales/catalog-selection" in r.url and r.request.method == "PUT" and r.status == 200
                    ):
                        page.get_by_test_id(f"catalog-remove-pkg-{removed_pkg_id}").click()

                # Reload page completely and re-open tab
                page.reload(wait_until="networkidle", timeout=30000)
                page.locator("button:has-text('Guide Excursion Sales'), button:has-text('Excursion Sales')").first.click()
                page.get_by_test_id("browse-catalog-btn").wait_for(state="visible", timeout=15000)
                page.wait_for_timeout(600)

                after_reload_exc_ids = get_chip_ids(page, "catalog-chip-exc-")
                after_reload_pkg_ids = get_chip_ids(page, "catalog-chip-pkg-")
                assert removed_exc_id not in after_reload_exc_ids, (
                    f"REGRESSION: Deselected excursion #{removed_exc_id} reappeared after reload! Got {after_reload_exc_ids}"
                )
                assert len(after_reload_exc_ids) == len(initial_default_exc_ids) - 1
                if removed_pkg_id is not None:
                    assert removed_pkg_id not in after_reload_pkg_ids, (
                        f"REGRESSION: Deselected Tour Pack #{removed_pkg_id} reappeared after reload! Got {after_reload_pkg_ids}"
                    )

                # Verify removed items appear unchecked inside Browse Catalog
                page.get_by_test_id("browse-catalog-btn").click()
                page.get_by_test_id(f"catalog-checkbox-exc-{removed_exc_id}").wait_for(state="visible", timeout=10000)
                assert not page.get_by_test_id(f"catalog-checkbox-exc-{removed_exc_id}").is_checked()
                if removed_pkg_id is not None:
                    assert not page.get_by_test_id(f"catalog-checkbox-pkg-{removed_pkg_id}").is_checked()
                page.screenshot(path=str(ARTIFACT_DIR / "excursion_catalog_02_after_deselect_reload.png"))
                print(f"[PASS] Step 2: Deselected exc #{removed_exc_id} & pkg #{removed_pkg_id} stayed removed after full reload")

                # 3. Add a non-default excursion from Browse Catalog & verify persistence across reload
                with page.expect_response(
                    lambda r: f"/api/tours/{tour_id}/excursion-sales/catalog-selection" in r.url and r.request.method == "PUT" and r.status == 200
                ):
                    page.get_by_test_id(f"catalog-checkbox-exc-{new_add_exc_id}").check()

                page.reload(wait_until="networkidle", timeout=30000)
                page.locator("button:has-text('Guide Excursion Sales'), button:has-text('Excursion Sales')").first.click()
                page.get_by_test_id("browse-catalog-btn").wait_for(state="visible", timeout=15000)
                page.wait_for_timeout(600)

                exc_after_add = get_chip_ids(page, "catalog-chip-exc-")
                assert new_add_exc_id in exc_after_add, f"Added excursion #{new_add_exc_id} did not persist after reload"
                assert removed_exc_id not in exc_after_add, f"Previously removed excursion #{removed_exc_id} bounced back"
                page.screenshot(path=str(ARTIFACT_DIR / "excursion_catalog_03_after_add_reload.png"))
                print(f"[PASS] Step 3: Added catalog exc #{new_add_exc_id} persisted and deselected #{removed_exc_id} remained in catalog")

                # 4. Click Clear -> reload -> verify 0 excursions & 0 packages (NO bounce-back to Top 4 or all packages!)
                with page.expect_response(
                    lambda r: f"/api/tours/{tour_id}/excursion-sales/catalog-selection" in r.url and r.request.method == "PUT" and r.status == 200
                ):
                    page.get_by_test_id("catalog-clear-btn").click()

                page.reload(wait_until="networkidle", timeout=30000)
                page.locator("button:has-text('Guide Excursion Sales'), button:has-text('Excursion Sales')").first.click()
                page.get_by_test_id("browse-catalog-btn").wait_for(state="visible", timeout=15000)
                page.wait_for_timeout(600)

                assert get_chip_ids(page, "catalog-chip-exc-") == [], "Clear did not persist empty excursions across reload!"
                assert get_chip_ids(page, "catalog-chip-pkg-") == [], "Clear did not persist empty packages across reload!"
                assert page.get_by_test_id("empty-catalog-selection-banner").is_visible()
                page.screenshot(path=str(ARTIFACT_DIR / "excursion_catalog_04_after_clear_reload.png"))
                print("[PASS] Step 4: Clear persisted 0 excursions & 0 packages across reload (zero bounce-back)")

                # 5. Re-select 1 excursion from Browse Catalog -> verify Gateway :8002 API & reload parity
                page.get_by_test_id("browse-catalog-btn").click()
                with page.expect_response(
                    lambda r: f"/api/tours/{tour_id}/excursion-sales/catalog-selection" in r.url and r.request.method == "PUT" and r.status == 200
                ):
                    page.get_by_test_id(f"catalog-checkbox-exc-{new_add_exc_id}").check()

                page.reload(wait_until="networkidle", timeout=30000)
                page.locator("button:has-text('Guide Excursion Sales'), button:has-text('Excursion Sales')").first.click()
                page.get_by_test_id("browse-catalog-btn").wait_for(state="visible", timeout=15000)
                page.wait_for_timeout(500)
                assert get_chip_ids(page, "catalog-chip-exc-") == [new_add_exc_id]

                gw_data = api_get(f"{GATEWAY_URL}/api/tours/{tour_id}/excursion-sales", session.token)
                assert gw_data["hasCustomCatalogSelection"] is True
                assert gw_data["selectedExcursionIds"] == [new_add_exc_id]
                assert gw_data["selectedPackageIds"] == []
                print(f"[PASS] Step 5: Gateway (:8002) and UI parity verified for re-added excursion #{new_add_exc_id}")
            finally:
                browser.close()
    finally:
        restore_tour_catalog_columns(tour_id, orig_exc_json, orig_pkg_json)
        print(f"[CLEANUP] Restored Tour #{tour_id} DB catalog columns to original state.")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
