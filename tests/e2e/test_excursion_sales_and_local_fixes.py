"""
Automated API + Playwright E2E Verification Suite for:
1. Generic Excursion Sales <-> Services 2-Step Chained Sync, 50% Child Enforcement During Excel Import,
   Horizontal == Vertical == Services 3-Way Match, Standalone AP Cost Preservation, and Empty-Matrix 409 Guard.
2. Bug 1: Tour PVB14112026 Calendar displays Vienna (Nov 17-18) instead of Prague Driver Room.
3. Bug 2: Zero "Tour not found" flash before tour data loads.
4. Bug 3: Hotel entry screen (Add Hotel, Edit Hotel, Master Data Hotels) exposes BOTH Room/Night and Pax/Night auto-synced inputs.

Stored in C:\\Ersen\\Projects_2025\\Uno_ERP\\tests\\e2e\\ per Project Rule 5.
"""

import io
import json
import os
import urllib.request
import urllib.error
import openpyxl
from playwright.sync_api import sync_playwright

API_BASE = os.environ.get("UNO_API_URL", "http://localhost:8001/api")
CRM_BASE = os.environ.get("UNO_CRM_URL", "http://localhost:8000")
LOGIN_EMAIL = os.environ.get("UNO_TEST_EMAIL", "evren@uno-dmc.cz")
LOGIN_PASS = os.environ.get("UNO_TEST_PASS", "FenerliDerya@1907")


def api_login() -> dict:
    req = urllib.request.Request(
        f"{API_BASE}/auth/login",
        data=json.dumps({"email": LOGIN_EMAIL, "password": LOGIN_PASS}).encode("utf-8"),
        headers={"Content-Type": "application/json"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=10) as resp:
        data = json.loads(resp.read().decode("utf-8"))
        token = data.get("token") or data.get("Token")
        assert token, f"Expected bearer token from /api/auth/login, got: {data}"
        return {
            "Authorization": f"Bearer {token}",
            "X-User-Email": LOGIN_EMAIL,
            "X-User-Role": "Administrator",
            "X-User-Name": "Evren",
        }


def api_json(method: str, path: str, headers: dict, payload=None):
    data = json.dumps(payload).encode("utf-8") if payload is not None else None
    hdrs = dict(headers)
    if data is not None:
        hdrs["Content-Type"] = "application/json"
    req = urllib.request.Request(f"{API_BASE}{path}", data=data, headers=hdrs, method=method)
    try:
        with urllib.request.urlopen(req, timeout=15) as resp:
            raw = resp.read().decode("utf-8")
            return resp.status, (json.loads(raw) if raw.strip() else None)
    except urllib.error.HTTPError as e:
        raw = e.read().decode("utf-8", errors="ignore")
        try:
            body = json.loads(raw)
        except Exception:
            body = raw
        return e.code, body


def build_multipart_sales_upload(filename: str, xlsx_bytes: bytes, target_tour_code: str):
    boundary = "----UnoErpE2EBoundary7MA4YWxkTrZu0gW"
    parts = []
    parts.append(
        f"--{boundary}\r\n"
        f'Content-Disposition: form-data; name="salesFile"; filename="{filename}"\r\n'
        f"Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet\r\n\r\n".encode("utf-8")
        + xlsx_bytes
        + b"\r\n"
    )
    parts.append(
        f"--{boundary}\r\n"
        f'Content-Disposition: form-data; name="targetTourCode"\r\n\r\n'
        f"{target_tour_code}\r\n".encode("utf-8")
    )
    parts.append(f"--{boundary}--\r\n".encode("utf-8"))
    body = b"".join(parts)
    return body, f"multipart/form-data; boundary={boundary}"


def test_01_tour_6153_empty_settlement_blocked_and_reconciliation_diagnostics():
    headers = api_login()

    status, data = api_json("GET", "/tours/6153/excursion-sales", headers)
    assert status == 200, f"GET excursion-sales failed: {status} {data}"

    recon = data.get("reconciliation")
    assert recon is not None, "Missing reconciliation payload on GET excursion-sales"
    assert recon["servicesRevenueTotal"] > 0, f"Expected positive Cat-6 services revenue on #6153, got {recon}"
    assert recon["isMatrixConsistent"] is True, f"Horizontal != Vertical on #6153: {recon}"
    assert len(recon["serviceExcursionIds"]) >= 5, f"Expected TourServices excursions pre-selected, got {recon}"

    orig_rev = recon["servicesRevenueTotal"]
    orig_cost = recon["servicesCostTotal"]

    # Verify ArrivalDate age evaluation: ESLEM CEREN (DOB 2014-10-04, age 12 on 2026-11-14) MUST be Adult, NOT Children!
    eslem = next((p for p in data["passengers"] if "ESLEM" in p["name"].upper()), None)
    assert eslem is not None, "ESLEM CEREN missing from Tour #6153 passengers"
    assert eslem["paxType"] == "Adult" and not eslem["isChild"], f"Expected ESLEM CEREN to be Adult at 2026-11-14 arrival, got {eslem}"

    # Verify empty-matrix settlement is BLOCKED with HTTP 409 and does NOT wipe TourServices!
    status_409, err_body = api_json(
        "POST",
        "/tours/6153/excursion-sales/bulk-settlement",
        headers,
        payload={
            "settledBy": "QA Guardrail Test",
            "sales": [],
            "totalGross": 0,
            "guideCommission": 0,
            "netCashHandover": 0,
            "confirmClearAll": False,
        },
    )
    assert status_409 == 409, f"Expected HTTP 409 blocking empty wipe, got {status_409}: {err_body}"
    assert err_body.get("code") == "EMPTY_SETTLEMENT_WOULD_WIPE_SERVICES"

    # Confirm Tour #6153 Services are 100% untouched
    st_svc, svcs = api_json("GET", "/tourservices?tourId=6153", headers)
    assert st_svc == 200
    exc_rev = sum(s["totalAmount"] for s in svcs if s["serviceCategoryId"] == 6 and s["isRevenue"] is True)
    exc_cost = sum(s["totalAmount"] for s in svcs if s["serviceCategoryId"] == 6 and s["isRevenue"] is False)
    assert abs(exc_rev - orig_rev) < 0.01, f"Services revenue was altered: {exc_rev} vs {orig_rev}"
    assert abs(exc_cost - orig_cost) < 0.01, f"Services supplier AP was altered: {exc_cost} vs {orig_cost}"


def test_02_excel_import_child_50pct_enforcement_and_3way_sync_and_ap_preservation():
    headers = api_login()

    # Create an isolated temporary tour under Project 5063
    temp_code = "E2ESYNC999"
    st_create, tour = api_json(
        "POST",
        "/Tours",
        headers,
        payload={
            "projectId": 5063,
            "tourCode": temp_code,
            "destination": "Prague-Vienna",
            "arrivalDate": "2026-11-14T00:00:00",
            "endDate": "2026-11-18T00:00:00",
            "pax": 4,
            "adults": 2,
            "children": 1,
            "infants": 1,
            "tourStatusId": 1,
        },
    )
    assert st_create in (200, 201), f"Failed creating temp tour: {st_create} {tour}"
    tour_id = tour["id"]

    try:
        # Add 4 passengers (2 Adults incl. Turkish diacritics, 1 Child age 9, 1 Infant age 1)
        pax_defs = [
            {"tourId": tour_id, "firstName": "GOKHAN", "lastName": "CELEBI", "dateOfBirth": "1985-05-10", "paxType": "Adult", "roomType": "Double", "roomNumber": 1},
            {"tourId": tour_id, "firstName": "AYSE", "lastName": "YILMAZ", "dateOfBirth": "1987-03-12", "paxType": "Adult", "roomType": "Double", "roomNumber": 1},
            {"tourId": tour_id, "firstName": "ALI", "lastName": "CELEBI", "dateOfBirth": "2017-06-01", "paxType": "Children", "roomType": "Double", "roomNumber": 1},
            {"tourId": tour_id, "firstName": "BEBEK", "lastName": "CELEBI", "dateOfBirth": "2025-09-01", "paxType": "Infant", "roomType": "Double", "roomNumber": 1},
        ]
        pax_ids = []
        for pdef in pax_defs:
            st_p, p_created = api_json("POST", "/Passengers", headers, payload=pdef)
            assert st_p in (200, 201), f"Failed creating passenger: {st_p} {p_created}"
            pax_ids.append(p_created["id"])

        # Build in-memory Sales Excel workbook with Turkish diacritics, leading tab, and adult price (€65) shown for ALL rows
        wb = openpyxl.Workbook()
        ws = wb.active
        ws.title = "Excusion"
        ws.append(["Dates", "15.11.2026"])
        ws.append(["Prices", 65])
        ws.append(["Code", "PRG-Folklor"])
        ws.append(["Excursion Name", "Czech Night", "Total", "Child"])
        ws.append(["Passenger Name"])
        ws.append(["\tGÖKHAN  ÇELEBİ", True, 65, False])
        ws.append(["AYSE YILMAZ", True, 65, False])
        ws.append(["ALI CELEBI (CHD)", True, 65, True])     # Adult price in Excel -> MUST be fixed to 50% (€32.50)!
        ws.append(["BEBEK CELEBI", True, 65, False])        # Infant by DOB -> MUST be €0.00!
        ws.append([])
        ws.append(["Count", 3])                             # Deliberate summary mismatch (3 vs actual 4) to verify warning!

        buf = io.BytesIO()
        wb.save(buf)
        xlsx_bytes = buf.getvalue()

        body, content_type = build_multipart_sales_upload(f"{temp_code}_Sales.xlsx", xlsx_bytes, temp_code)
        upload_headers = dict(headers)
        upload_headers["Content-Type"] = content_type
        req = urllib.request.Request(f"{API_BASE}/TourImport/import", data=body, headers=upload_headers, method="POST")
        with urllib.request.urlopen(req, timeout=20) as resp:
            assert resp.status == 200
            imp = json.loads(resp.read().decode("utf-8"))

        # Expected total: 2 Adults * €65 (€130) + 1 Child * €32.50 (50%!) + 1 Infant * €0 = €162.50
        assert imp["excursionSalesCount"] == 4, f"Expected 4 sales rows, got {imp}"
        assert abs(imp["horizontalTotal"] - 162.50) < 0.01, f"Expected Horizontal €162.50, got {imp}"
        assert abs(imp["verticalTotal"] - 162.50) < 0.01, f"Expected Vertical €162.50, got {imp}"
        assert imp["isMatrixConsistent"] is True
        assert imp["isThreeWayMatchVerified"] is True
        assert imp["childDiscountAdjustmentsCount"] >= 1, f"Expected child 50% adjustment count >= 1, got {imp}"
        assert any("Excel summary row reported 3" in w for w in imp["reconciliationWarnings"]), f"Missing vertical mismatch warning: {imp['reconciliationWarnings']}"

        # Verify GET excursion-sales shows 0 duplicate passengers and exact synced reconciliation
        st_get, es_data = api_json("GET", f"/tours/{tour_id}/excursion-sales", headers)
        assert st_get == 200
        assert len(es_data["passengers"]) == 4, f"Duplicate passenger created! Count={len(es_data['passengers'])}"
        assert es_data["reconciliation"]["mode"] == "Synced"
        assert es_data["reconciliation"]["isInSync"] is True
        assert abs(es_data["reconciliation"]["salesLedgerTotal"] - 162.50) < 0.01
        assert abs(es_data["reconciliation"]["servicesRevenueTotal"] - 162.50) < 0.01
        assert es_data["reconciliation"]["servicesCostTotal"] > 0, "Supplier AP Expense line missing after Excel import!"

        # Verify per-passenger UnitPrices (Child=32.50, Infant=0.00)
        sales_by_pax = {s["passengerId"]: s["unitPrice"] for s in es_data["sales"]}
        assert sales_by_pax[pax_ids[0]] == 65.0
        assert sales_by_pax[pax_ids[1]] == 65.0
        assert sales_by_pax[pax_ids[2]] == 32.50, f"Child was NOT fixed to 50% (€32.50)! Got {sales_by_pax[pax_ids[2]]}"
        assert sales_by_pax[pax_ids[3]] == 0.0, f"Infant was NOT €0! Got {sales_by_pax[pax_ids[3]]}"

        # Re-submit BulkSettlement and assert Standalone Supplier AP Cost is STILL preserved (not erased!)
        re_payload = {
            "settledBy": "E2E Guide",
            "sales": [
                {"passengerId": s["passengerId"], "excursionId": s["excursionId"], "unitPrice": s["unitPrice"], "paymentMethod": "Cash EUR"}
                for s in es_data["sales"]
            ],
            "totalGross": 162.50,
            "guideCommission": 16.25,
            "netCashHandover": 146.25,
        }
        st_settle, settle_res = api_json("POST", f"/tours/{tour_id}/excursion-sales/bulk-settlement", headers, payload=re_payload)
        assert st_settle == 200, f"BulkSettlement failed: {st_settle} {settle_res}"
        assert abs(settle_res["servicesSyncedRevenue"] - 162.50) < 0.01
        assert settle_res["servicesSyncedCost"] > 0, f"BulkSettlement erased standalone Supplier AP cost! {settle_res}"
        assert settle_res["isThreeWayMatchVerified"] is True
    finally:
        # Also tests FK-safe DeleteTour when TourExcursionSales rows exist!
        st_del, del_body = api_json("DELETE", f"/Tours/{tour_id}", headers)
        assert st_del in (200, 204), f"FK-safe DeleteTour failed: {st_del} {del_body}"


def test_03_tour_6153_calendar_api_shows_vienna_not_prague_driver_room():
    headers = api_login()
    st, events = api_json("GET", "/TourCalendar?start=2026-11-01&end=2026-11-30", headers)
    assert st == 200, f"TourCalendar API failed: {st} {events}"

    ev = next((e for e in events if e.get("tourCode") == "PVB14112026" or e.get("tourId") == 6153), None)
    assert ev is not None, "Tour PVB14112026 not returned by TourCalendar API"

    stays = ev.get("hotelStays") or []
    # Must NOT have a 7-night Prague Driver Room stay spanning 2026-11-14..2026-11-21!
    for s in stays:
        if "olympik" in (s.get("hotelName") or "").lower():
            assert s["endDate"].startswith("2026-11-17"), f"Prague Driver Room leaked into hotelStays: {stays}"

    vienna_stay = next((s for s in stays if "vienna" in (s.get("city") or "").lower()), None)
    assert vienna_stay is not None, f"Vienna stay missing from PVB14112026 hotelStays: {stays}"
    assert vienna_stay["startDate"].startswith("2026-11-17") and vienna_stay["endDate"].startswith("2026-11-19")


def test_04_playwright_ui_checks_no_tour_not_found_flash_calendar_vienna_hotel_room_night_and_excursion_guard():
    with sync_playwright() as p:
        browser = p.chromium.launch(channel="msedge")
        context = browser.new_context(viewport={"width": 1440, "height": 900})
        page = context.new_page()

        # Login cleanly
        page.goto(f"{CRM_BASE}/login", wait_until="networkidle")
        page.fill('input[type="text"]', LOGIN_EMAIL)
        page.fill('input[type="password"]', LOGIN_PASS)
        page.click('button[type="submit"]')
        page.wait_for_url(lambda u: "/login" not in u, timeout=15000)

        # ── BUG 2 CHECK: Navigate to Tour #6153 and ensure "Tour not found" NEVER flashes ──
        not_found_sightings = []
        page.expose_function("recordNotFound", lambda msg: not_found_sightings.append(msg))
        page.add_init_script("""
            window.addEventListener('DOMContentLoaded', () => {
                const obs = new MutationObserver(() => {
                    if ((document.body?.innerText || '').includes('Tour not found')) {
                        window.recordNotFound('Tour not found flashed at ' + Date.now());
                    }
                });
                obs.observe(document.documentElement, { childList: true, subtree: true, characterData: true });
            });
        """)
        page.goto(f"{CRM_BASE}/projects/5063/tours/6153", wait_until="domcontentloaded")
        page.locator("text=PVB14112026").first.wait_for(state="visible", timeout=15000)
        assert len(not_found_sightings) == 0, f"BUG 2 FAILED — 'Tour not found' flashed before load: {not_found_sightings}"

        # ── BUG 1 CHECK: Tour Detail Calendar Tab shows Vienna on Nov 18 (NOT Prague) ──
        page.locator('button:has-text("Calendar")').first.click()
        page.wait_for_timeout(800)
        cal_text = page.locator("body").inner_text()
        assert "Prague → Vienna" in cal_text, "BUG 1 FAILED — Expected 'Prague → Vienna' transition day on PVB14112026 Calendar"
        assert "Hotel Allegro" in cal_text and "Vienna" in cal_text, "BUG 1 FAILED — Vienna / Hotel Allegro missing in Calendar tab"

        # ── BUG 3 CHECK (A): Services -> + Hotel Modal exposes BOTH €/Rm/Nt and €/Pax/Nt ──
        page.locator('button:has-text("Services")').first.click()
        page.wait_for_timeout(600)
        page.locator('button:has-text("+ Hotel")').first.click()
        page.wait_for_timeout(500)
        modal_text = page.locator("form").last.inner_text()
        assert "€/Rm/Nt" in modal_text and "€/Pax/Nt" in modal_text, f"BUG 3 FAILED — Both €/Rm/Nt and €/Pax/Nt must be visible in Add Hotel modal! Text: {modal_text[:400]}"
        assert "Room / Night" in modal_text and "Pax / Night" in modal_text
        # Close + Hotel modal cleanly
        close_btn = page.locator('button:has-text("Cancel")').first
        if close_btn.is_visible():
            close_btn.click()
            page.wait_for_timeout(300)

        # ── BUG 3 CHECK (A2): Edit an existing Hotel service row -> BOTH Rate per Room / Night & Rate per Pax / Night visible ──
        hotel_edit_btn = page.locator('tr:has-text("Hotel Allegro") button[title="Edit"], tr:has-text("Hotel Olympik") button[title="Edit"]').first
        if hotel_edit_btn.is_visible():
            hotel_edit_btn.click()
            page.wait_for_timeout(400)
            edit_text = page.locator("form").last.inner_text()
            assert "Rate per Room / Night (€)" in edit_text and "Rate per Pax / Night (€)" in edit_text, (
                f"BUG 3 FAILED in Edit Hotel modal! Text: {edit_text[:400]}"
            )
            cancel_edit = page.locator('button:has-text("Cancel")').first
            if cancel_edit.is_visible():
                cancel_edit.click()
                page.wait_for_timeout(300)

        # ── EXCURSION SALES GUARDRAIL CHECK: Reconciliation Banner + Vertical Totals + Upload Button ──
        page.locator('button:has-text("Guide Excursion Sales")').first.click()
        page.locator("text=Vertical Totals").first.wait_for(state="visible", timeout=10000)
        exc_text = page.locator("body").inner_text()
        assert (
            "3-Way Synced ✓" in exc_text or "Manual / Historical Services Mode" in exc_text or "Out of Sync" in exc_text
        ), f"Missing Reconciliation Banner in Excursion Sales tab! Text: {exc_text[:500]}"
        assert "Vertical Totals" in exc_text and "Σ Rows === Σ Cols ✓" in exc_text, "Missing Vertical Totals summary row"
        assert "Upload Sales Excel" in exc_text, "Missing Tour-scoped Upload Sales Excel button"

        # ── BUG 3 CHECK (B): Master Data -> Hotels Modal shows BOTH Room/Night (€) & Pax/Night (€) ──
        page.goto(f"{CRM_BASE}/master-data", wait_until="networkidle")
        page.locator('button:has-text("Tours Data")').first.click()
        page.wait_for_timeout(400)
        page.locator('button:has-text("Add Hotels")').first.click()
        page.wait_for_timeout(400)
        md_modal_text = page.locator("#master-data-modal-form").inner_text()
        assert "Room / Night (€)" in md_modal_text and "Pax / Night (€)" in md_modal_text, f"BUG 3 FAILED in Master Data Hotels modal: {md_modal_text[:300]}"

        browser.close()


if __name__ == "__main__":
    tests = [
        test_01_tour_6153_empty_settlement_blocked_and_reconciliation_diagnostics,
        test_02_excel_import_child_50pct_enforcement_and_3way_sync_and_ap_preservation,
        test_03_tour_6153_calendar_api_shows_vienna_not_prague_driver_room,
        test_04_playwright_ui_checks_no_tour_not_found_flash_calendar_vienna_hotel_room_night_and_excursion_guard,
    ]
    for fn in tests:
        print(f"RUN  {fn.__name__} ...")
        fn()
        print(f"PASS {fn.__name__}")
    print("\nALL 4 END-TO-END VERIFICATION TESTS PASSED!")
