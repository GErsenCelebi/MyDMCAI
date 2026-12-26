import io
import json
import os
import time
import urllib.error
import urllib.request
import zipfile
from datetime import datetime, timezone
from typing import Any, Dict, List, Optional, Tuple
from playwright.sync_api import sync_playwright

ARTIFACT_DIR: str = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a"
BASE_URL: str = "http://localhost:8001"
API_URL: str = f"{BASE_URL}/api"
CHROME_PATH: str = r"C:\Program Files\Google\Chrome\Application\chrome.exe"


def login_user(email: str, password: str) -> Tuple[Dict[str, str], str]:
    req = urllib.request.Request(
        f"{API_URL}/auth/login",
        data=json.dumps({"email": email, "password": password}).encode("utf-8"),
        headers={"Content-Type": "application/json"},
    )
    with urllib.request.urlopen(req, timeout=15) as resp:
        data = json.loads(resp.read().decode("utf-8"))
        user = data["user"]
        token: str = data.get("token") or user.get("token") or ""
        assert token, f"Failed to get token for {email}"
        headers = {
            "Content-Type": "application/json",
            "Authorization": f"Bearer {token}",
            "X-Auth-Token": token,
            "X-User-Email": user["email"],
            "X-User-Role": user["role"],
            "X-User-Name": user["name"].encode("ascii", errors="ignore").decode("ascii"),
        }
        session_json = json.dumps({
            "email": user["email"],
            "name": user["name"],
            "role": user["role"],
            "guideId": user.get("guideId"),
            "token": token,
            "loginTime": datetime.now(timezone.utc).isoformat(),
        })
        return headers, session_json


def api_request(url: str, headers: Dict[str, str], method: str = "GET", payload: Any = None) -> Tuple[int, bytes]:
    data = json.dumps(payload).encode("utf-8") if payload is not None else None
    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=15) as resp:
            return resp.status, resp.read()
    except urllib.error.HTTPError as e:
        return e.code, e.read()


def create_ephemeral_user(
    admin_hdrs: Dict[str, str], email: str, name: str, role: str, password: str
) -> int:
    st, body = api_request(
        f"{API_URL}/Auth/users",
        admin_hdrs,
        method="POST",
        payload={
            "email": email,
            "name": name,
            "role": role,
            "password": password,
            "isActive": True,
        },
    )
    assert st in (200, 201), f"Failed creating ephemeral {role} user: HTTP {st} -> {body!r}"
    created = json.loads(body.decode("utf-8"))
    return int(created["id"])


def test_reports_user_hours() -> None:
    os.makedirs(ARTIFACT_DIR, exist_ok=True)
    ts = int(time.time())
    ephemeral_ids: List[int] = []

    admin_hdrs, admin_session = login_user("gersencelebi@gmail.com", "FenerliErsen@1907")
    mgr_hdrs, mgr_session = login_user("deniz.evren@uno-dmc.cz", "FenerliDeniz@1907")

    ta_email = f"qa.touradmin.{ts}@uno-dmc.cz"
    guide_email = f"qa.guide.{ts}@uno-dmc.cz"
    ephemeral_pw = f"QaTest@{ts}!"

    try:
        ephemeral_ids.append(create_ephemeral_user(admin_hdrs, ta_email, "QA TourAdmin", "TourAdmin", ephemeral_pw))
        ephemeral_ids.append(create_ephemeral_user(admin_hdrs, guide_email, "QA Guide", "Guide", ephemeral_pw))

        touradmin_hdrs, touradmin_session = login_user(ta_email, ephemeral_pw)
        guide_hdrs, guide_session = login_user(guide_email, ephemeral_pw)

        print("\n================================================================================")
        print("STAGE 1: RBAC API Enforcement (Admin & Manager = 200; TourAdmin & Guide = 403)")
        print("================================================================================")
        st_admin, _ = api_request(f"{API_URL}/reports/user-hours", admin_hdrs)
        st_mgr, _ = api_request(f"{API_URL}/reports/user-hours", mgr_hdrs)
        st_ta, _ = api_request(f"{API_URL}/reports/user-hours", touradmin_hdrs)
        st_ta_exp, _ = api_request(f"{API_URL}/reports/user-hours/export", touradmin_hdrs)
        st_guide, _ = api_request(f"{API_URL}/reports/user-hours", guide_hdrs)
        st_guide_exp, _ = api_request(f"{API_URL}/reports/user-hours/export", guide_hdrs)

        assert st_admin == 200, f"Administrator expected HTTP 200, got {st_admin}"
        assert st_mgr == 200, f"Manager expected HTTP 200, got {st_mgr}"
        assert st_ta == 403, f"TourAdmin expected HTTP 403 Forbidden, got {st_ta}"
        assert st_ta_exp == 403, f"TourAdmin export expected HTTP 403 Forbidden, got {st_ta_exp}"
        assert st_guide == 403, f"Guide expected HTTP 403 Forbidden, got {st_guide}"
        assert st_guide_exp == 403, f"Guide export expected HTTP 403 Forbidden, got {st_guide_exp}"
        print(
            f"PASS [RBAC API]: Admin={st_admin}, Manager={st_mgr}, "
            f"TourAdmin={st_ta}/{st_ta_exp}, Guide={st_guide}/{st_guide_exp}."
        )

        print("\n================================================================================")
        print("STAGE 2: Activity Heartbeat Ingestion, Multi-Tab 1-Min Dedup & 3-Sheet Excel")
        print("================================================================================")
        sess_key_a = f"e2e-tab-a-{ts}"
        sess_key_b = f"e2e-tab-b-{ts}"

        st_hb1, body_hb1 = api_request(
            f"{API_URL}/activity/heartbeat",
            admin_hdrs,
            method="POST",
            payload={"sessionKey": sess_key_a, "routePath": "/reports", "deviceType": "Desktop"},
        )
        assert st_hb1 == 200, f"Heartbeat 1 failed with HTTP {st_hb1}"
        hb1 = json.loads(body_hb1.decode("utf-8"))

        # Second tab in exact same clock minute MUST deduplicate!
        st_hb2, body_hb2 = api_request(
            f"{API_URL}/activity/heartbeat",
            admin_hdrs,
            method="POST",
            payload={"sessionKey": sess_key_b, "routePath": "/tours", "deviceType": "Desktop"},
        )
        assert st_hb2 == 200, f"Heartbeat 2 failed with HTTP {st_hb2}"
        hb2 = json.loads(body_hb2.decode("utf-8"))
        print(f"Heartbeat 1: {hb1}")
        print(f"Heartbeat 2 (multi-tab dedup): {hb2}")
        assert hb2.get("deduplicated") is True, "Expected second tab heartbeat in same minute to be deduplicated!"

        # Record 1 heartbeat for Manager so multi-user SUM table has rich live rows
        st_mgr_hb, _ = api_request(
            f"{API_URL}/activity/heartbeat",
            mgr_hdrs,
            method="POST",
            payload={"sessionKey": f"e2e-mgr-{ts}", "routePath": "/dashboard/executive", "deviceType": "Desktop"},
        )
        assert st_mgr_hb == 200, f"Manager heartbeat failed with HTTP {st_mgr_hb}"

        # End test session cleanly
        st_end, _ = api_request(f"{API_URL}/activity/end", admin_hdrs, method="POST", payload={"sessionKey": sess_key_a})
        assert st_end == 200, f"Activity end failed with HTTP {st_end}"

        # Verify mathematical SUM invariants on JSON payload
        st_rep, rep_bytes = api_request(f"{API_URL}/reports/user-hours", admin_hdrs)
        assert st_rep == 200
        rep_json = json.loads(rep_bytes.decode("utf-8"))
        summary = rep_json["summary"]
        users_rows = rep_json["users"]
        assert len(users_rows) >= 2, f"Expected >= 2 tracked users, got {len(users_rows)}"
        sum_user_active_mins = sum(u["activeMinutes"] for u in users_rows)
        assert summary["totalActiveMinutes"] == sum_user_active_mins, (
            f"Grand SUM mismatch: summary={summary['totalActiveMinutes']} vs sum(users)={sum_user_active_mins}"
        )
        for u in users_rows:
            sum_daily_mins = sum(d["activeMinutes"] for d in u["days"])
            sum_mod_mins = sum(m["activeMinutes"] for m in u["modules"])
            assert u["activeMinutes"] == sum_daily_mins, f"Daily SUM mismatch for {u['userEmail']}"
            assert u["activeMinutes"] == sum_mod_mins, f"Module SUM mismatch for {u['userEmail']}"
        print(
            f"PASS [SUM Invariants]: Users={len(users_rows)}, "
            f"GrandTotalActiveMinutes={summary['totalActiveMinutes']} verified exact across User/Daily/Module levels."
        )

        # Verify 3-sheet Excel Export binary signature & worksheet contents
        st_exp, xlsx_bytes = api_request(f"{API_URL}/reports/user-hours/export", admin_hdrs)
        assert st_exp == 200, f"Excel export failed with HTTP {st_exp}"
        assert xlsx_bytes[:2] == b"PK" and len(xlsx_bytes) > 1000, "Excel export did not return a valid .xlsx workbook!"
        with zipfile.ZipFile(io.BytesIO(xlsx_bytes)) as zf:
            wb_xml = zf.read("xl/workbook.xml").decode("utf-8")
            assert "User Summary" in wb_xml and "Daily Breakdown" in wb_xml and "Module &amp; Route Detail" in wb_xml, (
                f"Expected 3 sheets in workbook.xml, got: {wb_xml[:600]}"
            )
        print(f"PASS [Excel Export]: Valid 3-sheet .xlsx verified ({len(xlsx_bytes)} bytes).")

        print("\n================================================================================")
        print("STAGE 3: Frontend /reports Hub — Grand SUMs, 3-Level Drill-Down & RBAC UI")
        print("================================================================================")
        with sync_playwright() as p:
            browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)
            try:
                # 3A. Administrator full 3-level drill-down & SUM verification (capture clean screenshots)
                ctx = browser.new_context(viewport={"width": 1480, "height": 960})
                page = ctx.new_page()
                page.add_init_script(f"localStorage.setItem('uno_erp_user_session', {json.dumps(admin_session)});")
                page.goto(f"{BASE_URL}/reports", wait_until="networkidle")
                time.sleep(2.5)

                assert page.get_by_test_id("sidebar-reports-link").is_visible(), "Admin Reports sidebar link missing!"
                assert page.locator("text=Reports & Analytics Hub").is_visible(), "Reports Hub title missing!"
                assert page.get_by_test_id("summary-total-active-hours").is_visible(), "Grand SUM Active Hours KPI missing!"
                assert page.get_by_test_id("report-grand-total-row").is_visible(), "Grand Total SUM footer row missing!"
                assert page.get_by_test_id("report-user-row-gersencelebi@gmail.com").is_visible(), "Admin user row missing!"

                page.screenshot(path=os.path.join(ARTIFACT_DIR, "reports_user_hours_collapsed_sums.png"))

                # Expand Level 1 -> Level 2 (User Module SUMs + Daily Breakdown)
                page.get_by_test_id("report-user-toggle-gersencelebi@gmail.com").click()
                time.sleep(0.5)
                user_detail = page.get_by_test_id("report-user-detail-gersencelebi@gmail.com")
                assert user_detail.is_visible(), "Level 2 User Detail failed to expand!"
                user_detail_txt = user_detail.inner_text().upper()
                assert "LEVEL 2A" in user_detail_txt and "LEVEL 2B" in user_detail_txt, (
                    f"Level 2A/2B panels missing! Got: {user_detail_txt[:300]}"
                )

                # Expand Level 2 -> Level 3 (Individual Sessions & Exact Screen Routes)
                first_day_toggle = user_detail.locator('[data-testid^="report-day-toggle-"]').first
                assert first_day_toggle.is_visible(), "Day toggle missing in Level 2B!"
                first_day_toggle.click()
                time.sleep(0.5)
                day_detail = user_detail.locator('[data-testid^="report-day-detail-"]').first
                assert day_detail.is_visible(), "Level 3 Day Detail failed to expand!"
                day_detail_txt = day_detail.inner_text().upper()
                assert "LEVEL 3" in day_detail_txt and "SESSIONS ON" in day_detail_txt and "SCREENS / ROUTES VISITED" in day_detail_txt, (
                    f"Level 3 Session/Route panels missing! Got: {day_detail_txt[:300]}"
                )
                print("PASS [3-Level Drill-Down]: Level 1 -> Level 2 (Module & Daily SUMs) -> Level 3 (Sessions & Routes) verified!")

                # Click Expand All -> capture max-granularity screenshot -> click Collapse All
                page.get_by_test_id("reports-expand-all-btn").click()
                time.sleep(0.6)
                page.screenshot(path=os.path.join(ARTIFACT_DIR, "reports_user_hours_max_granularity_expanded.png"), full_page=True)
                page.get_by_test_id("reports-collapse-all-btn").click()
                time.sleep(0.4)
                assert page.locator('[data-testid^="report-user-detail-"]').count() == 0, "Collapse All failed to collapse expanded rows!"
                print("PASS [Expand All / Collapse All]: Max-granularity toggle works cleanly.")
                ctx.close()

                # 3B. Verify Manager DOES see Reports link and loads /reports cleanly
                mgr_ctx = browser.new_context(viewport={"width": 1440, "height": 900})
                mgr_page = mgr_ctx.new_page()
                mgr_page.add_init_script(f"localStorage.setItem('uno_erp_user_session', {json.dumps(mgr_session)});")
                mgr_page.goto(f"{BASE_URL}/reports", wait_until="networkidle")
                time.sleep(2.0)
                assert mgr_page.get_by_test_id("sidebar-reports-link").is_visible(), "Manager must see Reports sidebar link!"
                assert mgr_page.locator("text=Reports & Analytics Hub").is_visible(), "Manager failed to access /reports!"
                mgr_ctx.close()
                print("PASS [RBAC UI]: Manager has full access to /reports Hub.")

                # 3C. Verify TourAdmin does NOT see Reports link, cannot view /reports, AND live ActivityTracker fires heartbeat!
                ta_ctx = browser.new_context(viewport={"width": 1440, "height": 900})
                ta_page = ta_ctx.new_page()
                hb_statuses: List[int] = []
                ta_page.on(
                    "response",
                    lambda r: hb_statuses.append(r.status) if "/api/activity/heartbeat" in r.url else None,
                )
                ta_page.add_init_script(f"localStorage.setItem('uno_erp_user_session', {json.dumps(touradmin_session)});")
                ta_page.goto(f"{BASE_URL}/tours", wait_until="networkidle")
                time.sleep(2.0)
                assert ta_page.get_by_test_id("sidebar-reports-link").count() == 0, "TourAdmin must NOT see Reports sidebar link!"
                assert 200 in hb_statuses, f"Expected live browser ActivityTracker heartbeat HTTP 200 for TourAdmin, got {hb_statuses}"

                # Direct navigation to /reports MUST NOT render Reports Hub for TourAdmin
                ta_page.goto(f"{BASE_URL}/reports", wait_until="networkidle")
                time.sleep(1.5)
                assert ta_page.locator("text=Reports & Analytics Hub").count() == 0, "TourAdmin must be blocked from /reports page!"
                ta_ctx.close()
                print("PASS [RBAC UI + Live Tracker]: TourAdmin hidden from Sidebar, blocked on /reports, tracked via live heartbeat.")

                # 3D. Verify Guide cannot access /reports directly
                guide_ctx = browser.new_context(viewport={"width": 390, "height": 844})
                guide_page = guide_ctx.new_page()
                guide_page.add_init_script(f"localStorage.setItem('uno_erp_user_session', {json.dumps(guide_session)});")
                guide_page.goto(f"{BASE_URL}/reports", wait_until="networkidle")
                time.sleep(1.5)
                assert guide_page.locator("text=Reports & Analytics Hub").count() == 0, "Guide must be blocked from /reports page!"
                guide_ctx.close()
                print("PASS [RBAC UI]: Guide strictly blocked from /reports.")
            finally:
                browser.close()

        print("\n================================================================================")
        print("ALL REPORTS MODULE & USER HOURS E2E TESTS PASSED (100% RBAC + DEDUP + SUMs)!")
        print("================================================================================")
    finally:
        for uid in ephemeral_ids:
            api_request(f"{API_URL}/Auth/users/{uid}", admin_hdrs, method="DELETE")


if __name__ == "__main__":
    test_reports_user_hours()
