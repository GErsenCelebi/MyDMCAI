"""
Playwright + API E2E Verification Suite: Calendar Days, Staff Stay Isolation, Dedup, Timezone UTC+3 & DST (#78, #79, #80)

Covers GitHub Master Test Plan #81:
- QA-CAL-01 (SS3 & SS4 — Staff Stay Isolation & No Guest Room Multiplication, UTC+3 Europe/Istanbul):
  On temporary 7-night tour (2026-11-14..2026-11-21, 8 days) with 3 guest hotels (Olympik 14-17, Allegro 17-19,
  Canada 19-21) + 4 passengers: click + Add Driver Stay -> select Hotel Olympik -> verify dates auto-default to
  2026-11-14..2026-11-17 (3 nights, NOT 7!) -> Save -> assert API guest hotel count == N_guest (+1 Driver Room ONLY!),
  totalNights==3, startDate==serviceDate=="2026-11-14", endDate==serviceEndDate=="2026-11-17".
- QA-CAL-01b (Backend HTTP 409 Duplicate Guard & Calendar Days 5-8 Clean & Tour Info Hotel Pills):
  POST identical duplicate Hotel Olympik Driver Room (Nov 14-17) -> assert HTTP 409 Conflict;
  Calendar tab -> Hotel Olympik does NOT appear on Days 5-8 (Nov 18-21);
  Tour Info "Hotel Reservations & Stays" renders 3 clean hotels with zero duplicate room pills.
- QA-CAL-02 (Edit Staff Room Preserves Dates):
  Edit Hotel Olympik Driver Room -> change unit price without touching dates -> Save ->
  reload -> assert totalNights==3 and endDate[:10]=="2026-11-17" (NEVER reset to 7 nights!).
- QA-CAL-03 (Excursion Add/Edit/Delete + UTC+3 + DST Boundary + Global Calendar + Feature Flag Toggle):
  Add Excursion (2026-11-16, qty 10) -> Calendar shows strictly 8 unique day cards (Day 1..Day 8) and Excursion on
  Day 3 (Nov 16, NOT shifted to Nov 15 in UTC+3!); Edit Excursion price -> qty stays 10 (NOT 7!);
  Delete Excursion -> 0 orphan cards remain on Calendar and still strictly 8 unique days!
  DST-crossing tour (2026-10-23..2026-10-30 in Europe/Prague & Europe/Istanbul) -> strictly 8 unique days
  (Oct 23..Oct 30, zero duplicated Oct 25!).
  Global Calendar (/tour-calendar) & TourCalendar API verified clean.
  Feature Flag Fix78_HotelStaffDatesAndCalendarDedup toggled OFF -> ON verified.

Stored in C:\\Ersen\\Projects_2025\\Uno_ERP\\tests\\e2e\\ per Project Rule 5.
"""

import json
import os
import re
import sys
import time
import urllib.error
import urllib.request
from playwright.sync_api import sync_playwright

API_BASE = os.environ.get("UNO_API_URL", "http://localhost:8001/api")
CRM_BASE = os.environ.get("UNO_CRM_URL", "http://localhost:8000")
LOGIN_EMAIL = os.environ.get("UNO_TEST_EMAIL", "evren@uno-dmc.cz")
LOGIN_PASS = os.environ.get("UNO_TEST_PASS", "FenerliDerya@1907")
PROJECT_ID = 5063

ALL_FLAG_KEYS = [
    "Fix72_CanonicalBaseFeeSync",
    "Fix73_BaseFeeCardReconciliation",
    "Fix74_InvoicedFeeModalPaxFix",
    "Fix75_StructuredServicePaxAndGuards",
    "Fix76_DisableRoomingAutoHotels",
    "Fix77_RoomingUploadAndHotelUiGuards",
    "Fix78_HotelStaffDatesAndCalendarDedup",
    "Fix79_StaffStayModalAndHotelPillsDedup",
    "Fix80_CalendarTimezoneAndExcursionCrud",
]

ASSERTION_COUNT = 0


def check(cond: bool, msg: str):
    global ASSERTION_COUNT
    ASSERTION_COUNT += 1
    if not cond:
        raise AssertionError(f"[Assertion #{ASSERTION_COUNT} FAILED] {msg}")


def api_login() -> dict:
    req = urllib.request.Request(
        f"{API_BASE}/auth/login",
        data=json.dumps({"email": LOGIN_EMAIL, "password": LOGIN_PASS}).encode("utf-8"),
        headers={"Content-Type": "application/json"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=15) as resp:
        data = json.loads(resp.read().decode("utf-8"))
        token = data.get("token") or data.get("Token")
        check(bool(token), f"Expected bearer token, got {data}")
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
        with urllib.request.urlopen(req, timeout=25) as resp:
            raw = resp.read().decode("utf-8")
            return resp.status, (json.loads(raw) if raw.strip() else None)
    except urllib.error.HTTPError as e:
        raw = e.read().decode("utf-8", errors="ignore")
        try:
            body = json.loads(raw)
        except Exception:
            body = raw
        return e.code, body


def set_feature_flag(headers: dict, key: str, is_enabled: bool):
    st, body = api_json("PUT", f"/featureflags/{key}", headers, payload={"isEnabled": is_enabled})
    check(st == 200, f"PUT /featureflags/{key}={is_enabled} failed: {st} {body}")
    return body


def restore_all_flags(headers: dict):
    for key in ALL_FLAG_KEYS:
        try:
            api_json("PUT", f"/featureflags/{key}", headers, payload={"isEnabled": True})
        except Exception as exc:
            print(f"[WARN] Failed to restore flag {key}: {exc}", file=sys.stderr)


def ui_login(page):
    page.goto(f"{CRM_BASE}/login", wait_until="networkidle")
    page.fill('input[type="text"]', LOGIN_EMAIL)
    page.fill('input[type="password"]', LOGIN_PASS)
    page.click('button[type="submit"]')
    page.wait_for_url(lambda u: "/login" not in u, timeout=20000)


def extract_calendar_day_cards(page):
    """Returns list of dicts: {day_index, header_date, full_text} for each day card in Day Grid View."""
    page.locator("text=Tour Calendar & Operating Itinerary").first.wait_for(state="visible", timeout=15000)
    grid = page.locator("div.grid.grid-cols-1.md\\:grid-cols-2").filter(has=page.locator("text=Day 1")).first
    grid.wait_for(state="visible", timeout=15000)
    cards = grid.locator(":scope > div")
    count = cards.count()
    results = []
    for i in range(count):
        txt = cards.nth(i).inner_text()
        m_day = re.search(r"\bDay\s+(\d+)\b", txt)
        day_idx = int(m_day.group(1)) if m_day else -1
        # Second line typically has e.g. "Sat, Nov 14" or "Sat, 14 Nov"
        lines = [ln.strip() for ln in txt.splitlines() if ln.strip()]
        header_date = lines[1] if len(lines) > 1 else ""
        results.append({"day_index": day_idx, "header_date": header_date, "full_text": txt})
    return results


def is_staff_hotel_service(svc: dict) -> bool:
    rt = (svc.get("roomType") or "").lower()
    desc = (svc.get("description") or "").lower()
    return ("driver" in rt or "guide" in rt or "staff" in rt or "driver room" in desc or "guide room" in desc)


def run_suite():
    headers = api_login()
    main_tour_id = None
    dst_tour_id = None
    unique_suffix = str(int(time.time()))[-5:]

    try:
        # Resolve Master Data Hotel IDs dynamically
        st_h, hotels = api_json("GET", "/hotels", headers)
        check(st_h == 200 and isinstance(hotels, list), f"GET /hotels failed: {st_h}")
        olympik = next((h for h in hotels if "olympik" in (h.get("name") or "").lower()), None)
        allegro = next((h for h in hotels if "allegro" in (h.get("name") or "").lower()), None)
        canada = next((h for h in hotels if "canada" in (h.get("name") or "").lower()), None)
        check(olympik is not None and allegro is not None and canada is not None,
              f"Expected Hotel Olympik, Hotel Allegro, Hotel Canada in Master Data! Got {[h.get('name') for h in hotels]}")

        # Resolve a valid Excursion (prefer Czech Night or first available)
        st_ex, excursions = api_json("GET", "/excursions", headers)
        check(st_ex == 200 and len(excursions) > 0, f"GET /excursions failed: {st_ex}")
        chosen_exc = next((e for e in excursions if "czech night" in (e.get("name") or "").lower()), excursions[0])
        chosen_exc_id = chosen_exc["id"]
        chosen_exc_name = chosen_exc["name"]

        # ── Create temporary 7-night tour (2026-11-14 to 2026-11-21, 8 days) ──
        main_tour_code = f"E2E_CAL_{unique_suffix}"
        st_t, tour = api_json(
            "POST",
            "/Tours",
            headers,
            payload={
                "projectId": PROJECT_ID,
                "tourCode": main_tour_code,
                "destination": "Prague-Vienna-Budapest",
                "arrivalDate": "2026-11-14T00:00:00",
                "endDate": "2026-11-21T00:00:00",
                "pax": 4,
                "adults": 4,
                "children": 0,
                "infants": 0,
                "baseFee": 0,
                "tourStatusId": 1,
            },
        )
        check(st_t in (200, 201), f"Failed creating main calendar tour: {st_t} {tour}")
        main_tour_id = tour["id"]

        # Add 4 passengers (2 Double rooms)
        for idx, (fn, ln, rm) in enumerate([
            ("E2E_PAX1", "ALPHA", 1),
            ("E2E_PAX2", "ALPHA", 1),
            ("E2E_PAX3", "BETA", 2),
            ("E2E_PAX4", "BETA", 2),
        ]):
            st_p, p_body = api_json(
                "POST",
                "/Passengers",
                headers,
                payload={
                    "tourId": main_tour_id,
                    "firstName": fn,
                    "lastName": ln,
                    "dateOfBirth": "1985-05-10",
                    "paxType": "Adult",
                    "roomType": "Double",
                    "roomNumber": rm,
                },
            )
            check(st_p in (200, 201), f"Failed adding passenger {idx+1}: {st_p} {p_body}")

        # Add 3 guest hotel stays: Olympik Nov 14-17, Allegro Nov 17-19, Canada Nov 19-21
        guest_hotels_spec = [
            (olympik, "2026-11-14T00:00:00", "2026-11-17T00:00:00", 3),
            (allegro, "2026-11-17T00:00:00", "2026-11-19T00:00:00", 2),
            (canada, "2026-11-19T00:00:00", "2026-11-21T00:00:00", 2),
        ]
        for h_obj, s_iso, e_iso, n_nights in guest_hotels_spec:
            st_hs, hs_body = api_json(
                "POST",
                "/tourservices",
                headers,
                payload={
                    "tourId": main_tour_id,
                    "serviceCategoryId": 1,
                    "hotelId": h_obj["id"],
                    "description": f"{h_obj['name']} (Double Room)",
                    "roomType": "Double",
                    "roomCount": 2,
                    "pricingBasis": "Room",
                    "startDate": s_iso,
                    "endDate": e_iso,
                    "serviceDate": s_iso,
                    "serviceEndDate": e_iso,
                    "totalNights": n_nights,
                    "quantity": n_nights,
                    "unitPrice": 90,
                    "totalAmount": 2 * n_nights * 90,
                    "isRevenue": False,
                },
            )
            check(st_hs in (200, 201), f"Failed seeding guest hotel {h_obj['name']}: {st_hs} {hs_body}")

        # Baseline guest hotel service count
        st_base, base_svcs = api_json("GET", f"/tourservices?tourId={main_tour_id}", headers)
        check(st_base == 200, f"GET /tourservices baseline failed: {st_base}")
        n_guest = len([s for s in base_svcs if s.get("serviceCategoryId") == 1 and not is_staff_hotel_service(s)])
        check(n_guest == 3, f"Expected baseline N_guest==3, got {n_guest}")

        with sync_playwright() as p:
            browser = p.chromium.launch(channel="msedge")

            # ── CONTEXT 1: Europe/Istanbul (UTC+3) ──
            context_ist = browser.new_context(
                viewport={"width": 1440, "height": 900},
                timezone_id="Europe/Istanbul",
            )
            page = context_ist.new_page()
            ui_login(page)
            page.goto(f"{CRM_BASE}/projects/{PROJECT_ID}/tours/{main_tour_id}", wait_until="networkidle")
            page.locator(f"text={main_tour_code}").first.wait_for(state="visible", timeout=15000)

            # ── QA-CAL-01 (SS3 & SS4): + Add Driver Stay Isolation & Auto-Aligned Dates ──
            page.locator('button:has-text("Services")').first.click()
            add_driver_btn = page.locator('button:has-text("Add Driver Stay")').first
            add_driver_btn.wait_for(state="visible", timeout=15000)
            add_driver_btn.click()

            form = page.locator("form").last
            form.wait_for(state="visible", timeout=10000)
            check(
                "Staff-Only Accommodation Mode" in form.inner_text(),
                "QA-CAL-01 FAILED: Staff-Only Accommodation Mode banner not visible in Add Driver Stay modal!",
            )

            # Select Hotel Olympik
            hotel_select = form.locator("select").first
            hotel_select.select_option(str(olympik["id"]))
            page.wait_for_timeout(400)

            # Assert Check-in / Check-out and Driver Check-in / Check-out auto-defaulted to 2026-11-14..2026-11-17 (3 nights, NOT 7!)
            date_inputs = form.locator('input[type="date"]')
            check(date_inputs.count() >= 4, f"Expected >= 4 date inputs (top Check-in/out + Driver Check-in/out), got {date_inputs.count()}")
            top_start = date_inputs.nth(0).input_value()
            top_end = date_inputs.nth(1).input_value()
            drv_start = date_inputs.nth(2).input_value()
            drv_end = date_inputs.nth(3).input_value()
            check(top_start == "2026-11-14", f"QA-CAL-01 FAILED: Top Check-in expected '2026-11-14', got {top_start!r}")
            check(top_end == "2026-11-17", f"QA-CAL-01 FAILED: Top Check-out expected '2026-11-17' (3N, NOT 7N!), got {top_end!r}")
            check(drv_start == "2026-11-14", f"QA-CAL-01 FAILED: Driver Check-in expected '2026-11-14', got {drv_start!r}")
            check(drv_end == "2026-11-17", f"QA-CAL-01 FAILED: Driver Check-out expected '2026-11-17' (3N, NOT 7N!), got {drv_end!r}")
            check("(3 Nights)" in form.inner_text(), f"QA-CAL-01 FAILED: Expected '(3 Nights)' label in modal, got: {form.inner_text()[:400]}")

            # Save Driver Stay
            form.locator('button[type="submit"]:has-text("Add Service")').click()
            form.wait_for(state="hidden", timeout=15000)

            # Assert API guest room count STILL == N_guest (+1 Driver Room ONLY!) and exact date fields
            st_after_drv, svcs_after_drv = api_json("GET", f"/tourservices?tourId={main_tour_id}", headers)
            check(st_after_drv == 200, f"GET /tourservices after Add Driver Stay failed: {st_after_drv}")
            guest_after = [s for s in svcs_after_drv if s.get("serviceCategoryId") == 1 and not is_staff_hotel_service(s)]
            driver_after = [s for s in svcs_after_drv if s.get("serviceCategoryId") == 1 and (s.get("roomType") or "").lower() == "driver room"]
            check(
                len(guest_after) == n_guest,
                f"QA-CAL-01 FAILED (SS4): Guest hotel rows multiplied from {n_guest} to {len(guest_after)}! {guest_after}",
            )
            check(len(driver_after) == 1, f"QA-CAL-01 FAILED: Expected strictly 1 Driver Room row, got {len(driver_after)}: {driver_after}")
            driver_svc = driver_after[0]
            driver_svc_id = driver_svc["id"]
            check(driver_svc.get("totalNights") == 3, f"QA-CAL-01 FAILED: Expected driver totalNights==3, got {driver_svc.get('totalNights')}")
            check(
                (driver_svc.get("startDate") or "")[:10] == "2026-11-14"
                and (driver_svc.get("serviceDate") or "")[:10] == "2026-11-14",
                f"QA-CAL-01 FAILED: startDate/serviceDate mismatch: {driver_svc.get('startDate')} / {driver_svc.get('serviceDate')}",
            )
            check(
                (driver_svc.get("endDate") or "")[:10] == "2026-11-17"
                and (driver_svc.get("serviceEndDate") or "")[:10] == "2026-11-17",
                f"QA-CAL-01 FAILED: endDate/serviceEndDate mismatch: {driver_svc.get('endDate')} / {driver_svc.get('serviceEndDate')}",
            )
            print("PASS [QA-CAL-01] + Add Driver Stay isolated from guest rooms (N_guest unchanged=3), auto-aligned 3N (2026-11-14..17)")

            # ── QA-CAL-01b: Backend HTTP 409 Duplicate Staff Room Guard + Calendar Days 5-8 Clean + Tour Info Pills ──
            dup_driver_payload = {
                "tourId": main_tour_id,
                "serviceCategoryId": 1,
                "hotelId": olympik["id"],
                "description": "Driver Room Accommodation",
                "roomType": "Driver Room",
                "roomCount": 1,
                "startDate": "2026-11-14T00:00:00",
                "endDate": "2026-11-17T00:00:00",
                "serviceDate": "2026-11-14T00:00:00",
                "serviceEndDate": "2026-11-17T00:00:00",
                "totalNights": 3,
                "quantity": 3,
                "unitPrice": 50,
                "totalAmount": 150,
                "isRevenue": False,
            }
            st_409, body_409 = api_json("POST", "/tourservices", headers, payload=dup_driver_payload)
            check(st_409 == 409, f"QA-CAL-01b FAILED: Expected HTTP 409 blocking duplicate Driver Room, got {st_409}: {body_409}")

            # Verify TourCalendar API hotelStays deduplicated (3 stays, no Olympik bleed)
            st_tc, tc_events = api_json("GET", "/TourCalendar?startDate=2026-11-01&endDate=2026-11-30", headers)
            check(st_tc == 200, f"GET /TourCalendar failed: {st_tc}")
            tc_ev = next((e for e in tc_events if e.get("tourId") == main_tour_id), None)
            check(tc_ev is not None, f"Main fixture tour ID={main_tour_id} missing from /TourCalendar API!")
            tc_stays = tc_ev.get("hotelStays") or []
            check(len(tc_stays) == 3, f"QA-CAL-01b FAILED: Expected 3 deduplicated hotelStays on /TourCalendar, got {len(tc_stays)}: {tc_stays}")
            olympik_stays = [s for s in tc_stays if "olympik" in (s.get("hotelName") or "").lower()]
            check(len(olympik_stays) == 1 and olympik_stays[0]["endDate"].startswith("2026-11-17"),
                  f"QA-CAL-01b FAILED: Olympik stay corrupted on /TourCalendar: {olympik_stays}")

            # Calendar tab: Days 5-8 (Nov 18-21) must NOT show Hotel Olympik
            page.locator('button:has-text("Calendar")').first.click()
            day_cards = extract_calendar_day_cards(page)
            check(len(day_cards) == 8, f"QA-CAL-01b FAILED: Expected 8 day cards, got {len(day_cards)}")
            for dc in day_cards:
                if dc["day_index"] >= 5:
                    check(
                        "Hotel Olympik" not in dc["full_text"],
                        f"QA-CAL-01b FAILED: Hotel Olympik bled onto Day {dc['day_index']}! Card text: {dc['full_text']!r}",
                    )

            # Tour Info tab: Hotel Reservations & Stays has 3 hotels with NO duplicate room pills
            page.locator('button:has-text("Tour Info")').first.click()
            page.locator("text=Hotel Reservations & Stays").first.wait_for(state="visible", timeout=10000)
            hotel_table = page.locator("div").filter(has=page.locator("h3:has-text('Hotel Reservations & Stays')")).locator("table").first
            hotel_rows = hotel_table.locator("tbody tr")
            check(hotel_rows.count() == 3, f"QA-CAL-01b FAILED: Expected 3 deduplicated hotel rows in Tour Info, got {hotel_rows.count()}")
            for r_idx in range(hotel_rows.count()):
                pills = hotel_rows.nth(r_idx).locator("td").nth(3).locator("span").all_inner_texts()
                pills_clean = [t.strip() for t in pills if t.strip()]
                check(
                    len(pills_clean) == len(set(pills_clean)),
                    f"QA-CAL-01b FAILED: Duplicate room pills detected in Tour Info row {r_idx}: {pills_clean}",
                )
            print("PASS [QA-CAL-01b] HTTP 409 duplicate guard verified, Calendar Days 5-8 clean, Tour Info hotel pills deduplicated")

            # ── QA-CAL-02: Edit Staff Room Preserves Dates (NEVER reset to 7 nights!) ──
            page.locator('button:has-text("Services")').first.click()
            edit_drv_btn = page.locator('button[title="Edit Driver Accommodation"]').first
            edit_drv_btn.wait_for(state="visible", timeout=10000)
            edit_drv_btn.click()

            form = page.locator("form").last
            form.wait_for(state="visible", timeout=10000)
            # Confirm dates hydrated as 2026-11-14..2026-11-17 before editing price
            edit_dates = form.locator('input[type="date"]')
            check(edit_dates.nth(0).input_value() == "2026-11-14", f"QA-CAL-02 FAILED: Edit modal Check-in hydrated wrong: {edit_dates.nth(0).input_value()!r}")
            check(edit_dates.nth(1).input_value() == "2026-11-17", f"QA-CAL-02 FAILED: Edit modal Check-out hydrated wrong: {edit_dates.nth(1).input_value()!r}")

            # Change ONLY Rate per Room / Night (€) to 65 without touching dates
            room_rate_input = form.locator(
                'xpath=.//label[contains(normalize-space(), "Rate per Room / Night")]/ancestor::div[2]//input[@type="number" or @inputmode="decimal"]'
            ).first
            room_rate_input.fill("65")
            form.locator('button[type="submit"]:has-text("Save Changes")').click()
            form.wait_for(state="hidden", timeout=15000)

            page.reload(wait_until="networkidle")
            page.locator(f"text={main_tour_code}").first.wait_for(state="visible", timeout=15000)

            st_drv_upd, drv_upd = api_json("GET", f"/tourservices/{driver_svc_id}", headers)
            check(st_drv_upd == 200, f"GET /tourservices/{driver_svc_id} after edit failed: {st_drv_upd}")
            check(abs(float(drv_upd["unitPrice"]) - 65.0) < 0.01, f"QA-CAL-02 FAILED: unitPrice expected 65, got {drv_upd['unitPrice']}")
            check(drv_upd.get("totalNights") == 3, f"QA-CAL-02 FAILED: Edit reset totalNights to {drv_upd.get('totalNights')} instead of 3!")
            check(
                (drv_upd.get("startDate") or "")[:10] == "2026-11-14"
                and (drv_upd.get("endDate") or "")[:10] == "2026-11-17",
                f"QA-CAL-02 FAILED: Edit mutated staff stay dates to {drv_upd.get('startDate')}..{drv_upd.get('endDate')}!",
            )
            print("PASS [QA-CAL-02] Edit Driver Room price (€65) preserved 3 nights (2026-11-14..2026-11-17) after reload")

            # ── QA-CAL-03: Excursion Add/Edit/Delete + UTC+3 Local Date + Paired AP Cleanup ──
            page.locator('button:has-text("Services")').first.click()
            page.locator('button:has-text("+ Excursion")').first.click()
            form = page.locator("form").last
            form.wait_for(state="visible", timeout=10000)

            # Switch to Single Excursion mode
            form.locator('button:has-text("Single Excursion")').click()
            form.locator("select").first.select_option(str(chosen_exc_id))
            form.locator('xpath=.//label[normalize-space()="Date"]/following-sibling::input[1]').fill("2026-11-16")
            form.locator('xpath=.//label[normalize-space()="Pax / Qty"]/following-sibling::input[1]').fill("10")
            form.locator('xpath=.//label[normalize-space()="Sale Price per Pax (€)"]/following-sibling::input[1]').fill("65")
            form.locator('button[type="submit"]:has-text("Add Service")').click()
            form.wait_for(state="hidden", timeout=15000)

            # Open Calendar tab -> strictly 8 unique day cards & Excursion on Day 3 (Nov 16, NOT Day 2 / Nov 15!)
            page.locator('button:has-text("Calendar")').first.click()
            cal_days_exc = extract_calendar_day_cards(page)
            check(len(cal_days_exc) == 8, f"QA-CAL-03 FAILED: Expected strictly 8 day cards, got {len(cal_days_exc)}")
            day_indices = [d["day_index"] for d in cal_days_exc]
            header_dates = [d["header_date"] for d in cal_days_exc]
            check(day_indices == list(range(1, 9)), f"QA-CAL-03 FAILED: Expected Day 1..Day 8, got {day_indices}")
            check(len(set(header_dates)) == 8, f"QA-CAL-03 FAILED: Duplicate calendar day dates detected in UTC+3: {header_dates}")

            day2_card = next(d for d in cal_days_exc if d["day_index"] == 2)
            day3_card = next(d for d in cal_days_exc if d["day_index"] == 3)
            check(
                chosen_exc_name in day3_card["full_text"],
                f"QA-CAL-03 FAILED: Excursion '{chosen_exc_name}' missing on Day 3 (Nov 16) in UTC+3! Day 3={day3_card['full_text']!r}; Day 2={day2_card['full_text']!r}",
            )
            check(
                chosen_exc_name not in day2_card["full_text"],
                f"QA-CAL-03 FAILED: Excursion '{chosen_exc_name}' shifted -1 day onto Day 2 (Nov 15) in UTC+3!",
            )
            print(f"PASS [QA-CAL-03a] Excursion '{chosen_exc_name}' rendered on Day 3 (Nov 16, zero -1 day UTC+3 shift) across 8 unique days")

            # Edit Excursion unit price (65 -> 70) -> assert quantity stays 10 (NOT 7 nights!)
            page.locator('button:has-text("Services")').first.click()
            exc_rev_row = page.locator(f'tr:has-text("{chosen_exc_name}")').first
            exc_rev_row.wait_for(state="visible", timeout=15000)
            exc_rev_row.locator("td").last.locator("button").nth(0).click()
            form = page.locator("form").last
            form.wait_for(state="visible", timeout=10000)
            qty_in_modal = form.locator('xpath=.//label[normalize-space()="Pax / Qty"]/following-sibling::input[1]').input_value()
            check(qty_in_modal == "10", f"QA-CAL-03 FAILED: Edit Excursion modal mutated qty from 10 to {qty_in_modal!r}!")
            form.locator('xpath=.//label[normalize-space()="Sale Price per Pax (€)"]/following-sibling::input[1]').fill("70")
            form.locator('button[type="submit"]:has-text("Save Changes")').click()
            form.wait_for(state="hidden", timeout=15000)

            page.reload(wait_until="networkidle")
            page.locator(f"text={main_tour_code}").first.wait_for(state="visible", timeout=15000)
            st_e_after, svcs_e_after = api_json("GET", f"/tourservices?tourId={main_tour_id}", headers)
            check(st_e_after == 200, f"GET /tourservices after Excursion edit failed: {st_e_after}")
            exc_rev_svcs = [s for s in svcs_e_after if s.get("serviceCategoryId") == 6 and s.get("isRevenue") is True]
            check(len(exc_rev_svcs) == 1, f"Expected 1 Excursion revenue service, got {exc_rev_svcs}")
            check(abs(float(exc_rev_svcs[0]["quantity"]) - 10.0) < 0.01, f"QA-CAL-03 FAILED: Excursion qty overwritten to {exc_rev_svcs[0]['quantity']} instead of 10!")
            check(abs(float(exc_rev_svcs[0]["unitPrice"]) - 70.0) < 0.01, f"Expected updated Excursion unitPrice==70, got {exc_rev_svcs[0]['unitPrice']}")
            check((exc_rev_svcs[0].get("serviceDate") or "")[:10] == "2026-11-16", f"Excursion date shifted: {exc_rev_svcs[0].get('serviceDate')}")
            print("PASS [QA-CAL-03b] Edit Excursion price (€70) preserved qty=10 (NOT 7!) & date 2026-11-16 after reload")

            # Delete Excursion via UI -> assert 0 orphan Cat-6 services & 0 excursion cards on Calendar + still 8 unique days
            page.locator('button:has-text("Services")').first.click()
            exc_rev_row2 = page.locator(f'tr:has-text("{chosen_exc_name}")').first
            exc_rev_row2.wait_for(state="visible", timeout=15000)
            page.once("dialog", lambda d: d.accept())
            exc_rev_row2.locator("td").last.locator("button").nth(1).click()
            page.wait_for_timeout(1200)

            st_e_del, svcs_e_del = api_json("GET", f"/tourservices?tourId={main_tour_id}", headers)
            check(st_e_del == 200, f"GET /tourservices after Excursion delete failed: {st_e_del}")
            rem_exc = [s for s in svcs_e_del if s.get("serviceCategoryId") == 6]
            check(len(rem_exc) == 0, f"QA-CAL-03 FAILED: Orphan Excursion/AP service(s) left in DB after delete: {rem_exc}")

            page.reload(wait_until="networkidle")
            page.locator(f"text={main_tour_code}").first.wait_for(state="visible", timeout=15000)
            page.locator('button:has-text("Calendar")').first.click()
            cal_after_del = extract_calendar_day_cards(page)
            check(len(cal_after_del) == 8, f"QA-CAL-03 FAILED: Expected strictly 8 unique days after delete, got {len(cal_after_del)}")
            check(
                all(chosen_exc_name not in d["full_text"] for d in cal_after_del),
                f"QA-CAL-03 FAILED: Orphan excursion card '{chosen_exc_name}' still rendered on Calendar after delete!",
            )
            print("PASS [QA-CAL-03c] Delete Excursion removed paired AP rows & left 0 orphan cards across strictly 8 unique days")

            # Global Calendar (/tour-calendar) smoke check in UTC+3
            page.goto(f"{CRM_BASE}/tour-calendar", wait_until="networkidle")
            page.locator("text=Tour Calendar").first.wait_for(state="visible", timeout=15000)
            check("Invalid Date" not in page.locator("body").inner_text(), "Global /tour-calendar rendered 'Invalid Date'!")
            context_ist.close()

            # ── DST-Crossing Tour Check (2026-10-23 to 2026-10-30 across Europe/Prague Oct 25 DST fall-back!) ──
            dst_tour_code = f"E2E_DST_{unique_suffix}"
            st_dst, dst_tour = api_json(
                "POST",
                "/Tours",
                headers,
                payload={
                    "projectId": PROJECT_ID,
                    "tourCode": dst_tour_code,
                    "destination": "Prague-Vienna",
                    "arrivalDate": "2026-10-23T00:00:00",
                    "endDate": "2026-10-30T00:00:00",
                    "pax": 2,
                    "adults": 2,
                    "children": 0,
                    "infants": 0,
                    "baseFee": 0,
                    "tourStatusId": 1,
                },
            )
            check(st_dst in (200, 201), f"Failed creating DST boundary tour: {st_dst} {dst_tour}")
            dst_tour_id = dst_tour["id"]

            for tz_name in ("Europe/Prague", "Europe/Istanbul"):
                ctx_tz = browser.new_context(viewport={"width": 1440, "height": 900}, timezone_id=tz_name)
                pg_tz = ctx_tz.new_page()
                ui_login(pg_tz)
                pg_tz.goto(f"{CRM_BASE}/projects/{PROJECT_ID}/tours/{dst_tour_id}", wait_until="networkidle")
                pg_tz.locator(f"text={dst_tour_code}").first.wait_for(state="visible", timeout=15000)
                pg_tz.locator('button:has-text("Calendar")').first.click()
                dst_days = extract_calendar_day_cards(pg_tz)
                check(
                    len(dst_days) == 8,
                    f"DST FAILED ({tz_name}): Expected strictly 8 days for 2026-10-23..2026-10-30, got {len(dst_days)}: {dst_days}",
                )
                dst_indices = [d["day_index"] for d in dst_days]
                dst_headers = [d["header_date"] for d in dst_days]
                check(dst_indices == list(range(1, 9)), f"DST FAILED ({tz_name}): Expected Day 1..Day 8, got {dst_indices}")
                check(
                    len(set(dst_headers)) == 8,
                    f"DST FAILED ({tz_name}): Duplicated DST fall-back day detected! Headers: {dst_headers}",
                )
                # Ensure Oct 25 appears strictly ONCE across all 8 day headers
                oct25_hits = [h for h in dst_headers if "25" in h]
                check(len(oct25_hits) == 1, f"DST FAILED ({tz_name}): Expected Oct 25 strictly ONCE, got {oct25_hits} in {dst_headers}")
                ctx_tz.close()
            print(f"PASS [QA-CAL-03d DST] DST-crossing tour 2026-10-23..2026-10-30 rendered strictly 8 unique days (zero dup Oct 25) in Europe/Prague & Europe/Istanbul")

            # ── Feature Flag Toggle Verification (Fix78_HotelStaffDatesAndCalendarDedup) ──
            set_feature_flag(headers, "Fix78_HotelStaffDatesAndCalendarDedup", False)
            st_dup_off, dup_off_body = api_json("POST", "/tourservices", headers, payload=dup_driver_payload)
            check(st_dup_off in (200, 201), f"Fix78 OFF check FAILED: Expected legacy duplicate POST to succeed, got {st_dup_off}: {dup_off_body}")
            if isinstance(dup_off_body, dict) and dup_off_body.get("id"):
                api_json("DELETE", f"/tourservices/{dup_off_body['id']}", headers)

            set_feature_flag(headers, "Fix78_HotelStaffDatesAndCalendarDedup", True)
            st_dup_on, dup_on_body = api_json("POST", "/tourservices", headers, payload=dup_driver_payload)
            check(st_dup_on == 409, f"Fix78 ON restore FAILED: Expected HTTP 409 duplicate guard re-engaged, got {st_dup_on}: {dup_on_body}")
            print("PASS [Feature Flag Fix78] Toggled OFF -> ON and verified HTTP 409 duplicate guard re-engaged")

            browser.close()

    finally:
        restore_all_flags(headers)
        for tid in (dst_tour_id, main_tour_id):
            if tid is not None:
                st_del, del_body = api_json("DELETE", f"/Tours/{tid}", headers)
                check(st_del in (200, 204), f"Cleanup DELETE /Tours/{tid} failed: {st_del} {del_body}")
                st_v, _ = api_json("GET", f"/Tours/{tid}", headers)
                check(st_v == 404, f"Expected 404 after deleting fixture tour {tid}, got {st_v}")
        print(f"CLEANUP OK: Deleted temporary tours ({main_tour_id}, {dst_tour_id}) and restored all 9 Feature Flags to True")

    print(f"\nALL TESTS IN test_calendar_days_and_hotel_stays_integrity.py PASSED! ({ASSERTION_COUNT} assertions verified)")


if __name__ == "__main__":
    run_suite()
