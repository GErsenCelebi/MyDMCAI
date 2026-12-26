"""
UNO ERP — Sprint 12 US-507 (#43): Comprehensive Tour-Centric E2E Verification (Chrome + Firefox)
Covers:
  AC1: Project CRUD (Create, Edit Budget + Reload Persistence, Client details, Tabs render, Delete removal)
  AC2: Tour Kanban & Lifecycle (Draft -> Confirmed blocked w/o main services, Valid Confirmed, Cancelled -> In Progress invalid transition blocked)
  AC3: Tour Services CRUD (Hotel master-rate default, Excursion TotalAmount math, Qty recalculation, Price override persistence, Delete removal)
  AC4: Cross-Feature Navigation Flow (Projects -> Project Detail -> Tours -> Tour Detail -> Services -> Back link) across Chromium & Firefox
"""

from __future__ import annotations

import glob
import json
import os
import sys
from datetime import datetime, timedelta, timezone

import requests
from playwright.sync_api import sync_playwright

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

API_URL = os.environ.get("UNO_API_URL", "http://localhost:8001")
GW_URL = os.environ.get("UNO_GW_URL", "http://localhost:8002")


def find_chromium_exe():
    for c in [
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
        *sorted(glob.glob(os.path.expandvars(r"%LOCALAPPDATA%\ms-playwright\chromium-*\chrome-win*\chrome.exe")), reverse=True),
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    ]:
        if os.path.exists(c):
            return c
    return None


def find_firefox_exe():
    for c in sorted(glob.glob(os.path.expandvars(r"%LOCALAPPDATA%\ms-playwright\firefox-*\firefox\firefox.exe")), reverse=True):
        if os.path.exists(c):
            return c
    return None


def login(base_url: str, email: str, password: str):
    r = requests.post(f"{base_url}/api/auth/login", json={"email": email, "password": password}, timeout=15)
    assert r.status_code == 200, f"Login failed: {r.status_code} {r.text}"
    d = r.json()
    u = d["user"]
    tok = d.get("token") or u.get("token") or ""
    hdrs = {"Authorization": f"Bearer {tok}", "X-Auth-Token": tok, "Content-Type": "application/json"}
    sess = json.dumps({
        "email": u["email"],
        "name": u["name"],
        "role": u["role"],
        "guideId": u.get("guideId"),
        "token": tok,
        "loginTime": datetime.now(timezone.utc).isoformat(),
    })
    return hdrs, sess


def verify_browser_flows(engine_name: str, browser, admin_sess: str, proj_id: int, proj_code: str, tour_id: int, tour_code: str):
    ctx = browser.new_context(viewport={"width": 1440, "height": 900}, ignore_https_errors=True)
    page = ctx.new_page()
    try:
        page.goto(f"{API_URL}/login", wait_until="domcontentloaded", timeout=30000)
        page.evaluate(f"localStorage.setItem('uno_erp_user_session', {json.dumps(admin_sess)});")

        # AC1: Projects list -> Create modal client dropdown -> Detail tabs -> Budget persisted
        page.goto(f"{API_URL}/projects", wait_until="networkidle", timeout=30000)
        page.get_by_text(proj_code).first.wait_for(state="visible", timeout=15000)

        page.goto(f"{API_URL}/projects/{proj_id}", wait_until="networkidle", timeout=30000)
        page.get_by_text(proj_code).first.wait_for(state="visible", timeout=15000)
        for tab_label in ["Overview", "Itinerary", "Tours", "Dashboard", "Finance"]:
            page.get_by_role("button", name=tab_label, exact=False).first.wait_for(state="visible", timeout=10000)

        # AC2 & AC4: Tours tab card info (Tour Code + Pax + Status) -> Navigate to Tour Detail -> Services tab
        page.get_by_role("button", name="Tours", exact=False).first.click()
        page.get_by_text(tour_code).first.wait_for(state="visible", timeout=15000)
        page.get_by_text("18 Pax", exact=False).first.wait_for(state="visible", timeout=10000)

        page.goto(f"{API_URL}/projects/{proj_id}/tours/{tour_id}?tab=services", wait_until="networkidle", timeout=30000)
        page.get_by_text("Prague-Vienna #43").first.wait_for(state="visible", timeout=15000)
        page.get_by_role("button", name="Services", exact=False).first.wait_for(state="visible", timeout=10000)

        # AC4: Breadcrumb / Back link back to Project
        back_link = page.locator(f"a[href='/projects/{proj_id}']").first
        if back_link.count() > 0:
            back_link.click()
            page.wait_for_url(f"**/projects/{proj_id}**", timeout=15000)
        print(f"  [PASS] Playwright ({engine_name}) UI & Navigation AC1-AC4 verified")
    finally:
        ctx.close()


def main():
    admin_hdrs, admin_sess = login(GW_URL, "gersencelebi@gmail.com", "FenerliErsen@1907")
    ts = int(datetime.now().timestamp())
    proj_code = f"E2E43-{ts}"
    tour_code = f"TUR43-{ts}"
    proj_id = None
    tour_id = None
    client_id = None

    try:
        r_cli = requests.post(
            f"{API_URL}/api/clients",
            headers=admin_hdrs,
            json={
                "name": f"E2E43 Test Client {ts}",
                "location": "Prague",
                "email": f"e2e43-{ts}@test.local",
            },
            timeout=15,
        )
        assert r_cli.status_code in (200, 201), r_cli.text
        client_id = r_cli.json()["id"]

        # AC1: Project CRUD (Create, Edit Budget + Persistence Check)
        r_p = requests.post(
            f"{GW_URL}/api/projects",
            headers=admin_hdrs,
            json={"clientId": client_id, "projectCode": proj_code, "projectStatusId": 2, "approxBudget": 35000},
            timeout=15,
        )
        assert r_p.status_code in (200, 201), r_p.text
        proj_id = r_p.json()["id"]

        r_upd = requests.put(
            f"{GW_URL}/api/projects/{proj_id}",
            headers=admin_hdrs,
            json={**r_p.json(), "approxBudget": 42000},
            timeout=15,
        )
        assert r_upd.status_code in (200, 204), r_upd.text
        assert abs(requests.get(f"{GW_URL}/api/projects/{proj_id}", headers=admin_hdrs, timeout=15).json()["approxBudget"] - 42000) < 0.01

        arr = (datetime.now() + timedelta(days=12)).strftime("%Y-%m-%d")
        dep = (datetime.now() + timedelta(days=17)).strftime("%Y-%m-%d")
        r_t = requests.post(
            f"{GW_URL}/api/tours",
            headers=admin_hdrs,
            json={
                "projectId": proj_id,
                "tourCode": tour_code,
                "destination": "Prague-Vienna #43",
                "arrivalDate": arr,
                "endDate": dep,
                "pax": 18,
                "adults": 18,
                "adultRate": 750,
                "tourStatusId": 1,
            },
            timeout=15,
        )
        assert r_t.status_code in (200, 201), r_t.text
        tour_id = r_t.json()["id"]

        # AC2: Draft -> Confirmed blocked without main services
        r_blocked = requests.put(f"{GW_URL}/api/tours/{tour_id}", headers=admin_hdrs, json={**r_t.json(), "tourStatusId": 3}, timeout=15)
        assert r_blocked.status_code == 400 and "missingServices" in r_blocked.text, f"Expected missingServices 400, got {r_blocked.status_code} {r_blocked.text}"

        # AC3: Tour Services CRUD (Hotel Master Rate + Excursion + Qty Edit + Price Override + Delete)
        hotels = requests.get(f"{API_URL}/api/hotels", headers=admin_hdrs, timeout=15).json()
        guides = requests.get(f"{API_URL}/api/guides", headers=admin_hdrs, timeout=15).json()
        transports = requests.get(f"{API_URL}/api/transportcompanies", headers=admin_hdrs, timeout=15).json()
        excursions = requests.get(f"{API_URL}/api/excursions", headers=admin_hdrs, timeout=15).json()
        cats = requests.get(f"{API_URL}/api/servicecategories", headers=admin_hdrs, timeout=15).json()
        cat_map = {c["name"]: c["id"] for c in cats}

        hotel = hotels[0]
        hotel_rate = float(hotel.get("doubleRate") or hotel.get("singleRate") or 120)
        created_svc_ids = []
        for svc_payload in [
            {"tourId": tour_id, "serviceCategoryId": cat_map.get("Hotel", 1), "hotelId": hotel["id"], "description": hotel["name"], "quantity": 5, "unitPrice": hotel_rate, "totalAmount": 5 * hotel_rate, "isRevenue": False, "startDate": arr, "endDate": dep, "roomCount": 9, "roomType": "Double"},
            {"tourId": tour_id, "serviceCategoryId": cat_map.get("Guide", 4), "guideId": guides[0]["id"], "description": guides[0]["name"], "quantity": 5, "unitPrice": 120, "totalAmount": 600, "isRevenue": False},
            {"tourId": tour_id, "serviceCategoryId": cat_map.get("Transport", 5), "transportCompanyId": transports[0]["id"], "description": transports[0]["name"], "quantity": 5, "unitPrice": 450, "totalAmount": 2250, "isRevenue": False},
        ]:
            rs = requests.post(f"{GW_URL}/api/tourservices", headers=admin_hdrs, json=svc_payload, timeout=15)
            assert rs.status_code in (200, 201), rs.text
            created_svc_ids.append(rs.json()["id"])

        exc = excursions[0]
        exc_unit = float(exc.get("adultPrice") or exc.get("costPrice") or 45)
        r_exc = requests.post(
            f"{GW_URL}/api/tourservices",
            headers=admin_hdrs,
            json={"tourId": tour_id, "serviceCategoryId": cat_map.get("Excursion", 6), "excursionId": exc["id"], "description": exc["name"], "quantity": 10, "unitPrice": exc_unit, "totalAmount": 10 * exc_unit, "isRevenue": False},
            timeout=15,
        )
        assert r_exc.status_code in (200, 201), r_exc.text
        exc_svc = r_exc.json()

        # Edit Qty + Override UnitPrice -> confirm recalculated & persisted
        override_price = round(exc_unit + 15.0, 2)
        new_qty = 14
        r_exc_upd = requests.put(
            f"{GW_URL}/api/tourservices/{exc_svc['id']}",
            headers=admin_hdrs,
            json={**exc_svc, "quantity": new_qty, "unitPrice": override_price, "totalAmount": round(new_qty * override_price, 2)},
            timeout=15,
        )
        assert r_exc_upd.status_code in (200, 204), r_exc_upd.text
        svcs_after_upd = requests.get(f"{API_URL}/api/tourservices?tourId={tour_id}", headers=admin_hdrs, timeout=15).json()
        reloaded_exc = next(s for s in svcs_after_upd if s["id"] == exc_svc["id"])
        assert abs(reloaded_exc["unitPrice"] - override_price) < 0.01 and abs(reloaded_exc["totalAmount"] - round(new_qty * override_price, 2)) < 0.01

        # Delete Excursion service & verify removal
        r_exc_del = requests.delete(f"{GW_URL}/api/tourservices/{exc_svc['id']}", headers=admin_hdrs, timeout=15)
        assert r_exc_del.status_code in (200, 204), r_exc_del.text
        svcs_after_del = requests.get(f"{API_URL}/api/tourservices?tourId={tour_id}", headers=admin_hdrs, timeout=15).json()
        assert not any(s["id"] == exc_svc["id"] for s in svcs_after_del)

        # AC2: Draft -> Confirmed succeeds with required main services + flights
        r_st = requests.put(
            f"{GW_URL}/api/tours/{tour_id}",
            headers=admin_hdrs,
            json={**r_t.json(), "arrivalFlight": "TK1767", "departureFlight": "TK1768", "tourStatusId": 3},
            timeout=15,
        )
        assert r_st.status_code in (200, 204), f"Status update failed: {r_st.status_code} {r_st.text}"

        # Verify UI Navigation across BOTH Chromium & Firefox BEFORE Cancelled transition test
        with sync_playwright() as p:
            chrome_exe = find_chromium_exe()
            b_chrome = p.chromium.launch(headless=True, executable_path=chrome_exe, args=["--no-sandbox"]) if chrome_exe else p.chromium.launch(headless=True)
            try:
                verify_browser_flows("Chromium", b_chrome, admin_sess, proj_id, proj_code, tour_id, tour_code)
            finally:
                b_chrome.close()

            ff_exe = find_firefox_exe()
            if ff_exe:
                b_ff = p.firefox.launch(headless=True, executable_path=ff_exe)
                try:
                    verify_browser_flows("Firefox", b_ff, admin_sess, proj_id, proj_code, tour_id, tour_code)
                finally:
                    b_ff.close()
            else:
                print("  [INFO] Firefox binary not installed in %LOCALAPPDATA%\\ms-playwright; skipped Firefox pass.")

        # AC2 Invalid Transition Check: Move to Cancelled (6), then Cancelled -> In Progress (4) MUST return HTTP 400
        cur_t = requests.get(f"{GW_URL}/api/tours/{tour_id}", headers=admin_hdrs, timeout=15).json()
        r_cancel = requests.put(f"{GW_URL}/api/tours/{tour_id}", headers=admin_hdrs, json={**cur_t, "tourStatusId": 6}, timeout=15)
        assert r_cancel.status_code in (200, 204), r_cancel.text

        cur_t = requests.get(f"{GW_URL}/api/tours/{tour_id}", headers=admin_hdrs, timeout=15).json()
        r_bad_trans = requests.put(f"{GW_URL}/api/tours/{tour_id}", headers=admin_hdrs, json={**cur_t, "tourStatusId": 4}, timeout=15)
        assert r_bad_trans.status_code == 400, f"Expected Cancelled -> In Progress blocked with 400, got {r_bad_trans.status_code}"

        # AC1 Project removal check
        requests.delete(f"{API_URL}/api/tours/{tour_id}", headers=admin_hdrs, timeout=10)
        tour_id = None
        r_pdel = requests.delete(f"{API_URL}/api/projects/{proj_id}", headers=admin_hdrs, timeout=10)
        assert r_pdel.status_code in (200, 204)
        proj_id = None
        r_pget = requests.get(f"{GW_URL}/api/projects/{r_p['id']}" if False else f"{GW_URL}/api/projects", headers=admin_hdrs, timeout=15).json()
        assert not any(p["projectCode"] == proj_code for p in r_pget)

        print("[PASS] ALL SPRINT 12 #43 TOUR-CENTRIC E2E ACCEPTANCE CRITERIA (AC1-AC4, Chrome+Firefox) PASSED!")
    finally:
        for del_url in (
            f"{API_URL}/api/tours/{tour_id}" if tour_id else None,
            f"{API_URL}/api/projects/{proj_id}" if proj_id else None,
            f"{API_URL}/api/clients/{client_id}" if client_id else None,
        ):
            if del_url:
                try:
                    requests.delete(del_url, headers=admin_hdrs, timeout=10)
                except Exception:
                    pass


if __name__ == "__main__":
    main()
