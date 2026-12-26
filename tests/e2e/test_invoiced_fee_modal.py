"""
Playwright + API E2E Verification Suite: Invoiced Fee Modal Hydration, Zero-Wipe Regression & Structured Pax Guards (#74, #75)

Covers GitHub Master Test Plan #81:
- QA-IF-01 (Edit Modal Hydration): Pax (Adults)=="33" (NOT "40"), Children=="7", Infants=="0",
  Unit Price=="130", Calculated Total=="4745.00" (NOT "0.00"), mismatch warning HIDDEN
- QA-IF-02 (Non-Destructive Save Regression): Edit ONLY Description -> Save Changes -> page.reload() ->
  assert quantity==36.5, totalAmount==4745.0, adultCount==33, childCount==7 (NEVER 0!)
- QA-IF-03 (Mismatch Warning Math): Change Adults 33 -> 30 -> warning VISIBLE with "37" and "40"
  (NEVER "0" or "47") and Calculated Total=="4355.00"
- QA-IF-04 (Add Mode + Backend HTTP 400 Zero-Qty Guard): + Invoiced Fee defaults Adults=="33",
  Children=="7", Infants=="0", warning HIDDEN; direct API PUT with quantity=0, adultCount=0, childCount=0
  returns HTTP 400 Bad Request
- Feature Flag Toggle Verification (Fix74_InvoicedFeeModalPaxFix & Fix75_StructuredServicePaxAndGuards)

Stored in C:\\Ersen\\Projects_2025\\Uno_ERP\\tests\\e2e\\ per Project Rule 5.
"""

import json
import os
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
        with urllib.request.urlopen(req, timeout=20) as resp:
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


def modal_input_by_label(form, label_text: str):
    return form.locator(f'xpath=.//label[normalize-space()="{label_text}"]/following-sibling::input[1]')


def run_suite():
    headers = api_login()
    tour_id = None
    unique_suffix = str(int(time.time()))[-5:]

    try:
        # ── Create temporary fixture tour (33 Adults, 7 Children, 0 Infants, Pax=40, BaseFee=130) ──
        tour_code = f"E2E_IF_{unique_suffix}"
        st_t, tour = api_json(
            "POST",
            "/Tours",
            headers,
            payload={
                "projectId": PROJECT_ID,
                "tourCode": tour_code,
                "destination": "Prague-Vienna",
                "arrivalDate": "2026-11-14T00:00:00",
                "endDate": "2026-11-21T00:00:00",
                "adults": 33,
                "children": 7,
                "infants": 0,
                "pax": 40,
                "baseFee": 130,
                "tourStatusId": 1,
            },
        )
        check(st_t in (200, 201), f"Failed creating fixture tour: {st_t} {tour}")
        tour_id = tour["id"]

        st_svcs, svcs = api_json("GET", f"/tourservices?tourId={tour_id}", headers)
        check(st_svcs == 200, f"GET /tourservices failed: {st_svcs}")
        base_svc = next((s for s in svcs if s["serviceCategoryId"] == 8 and s.get("isRevenue") is True), None)
        check(base_svc is not None, f"Base Tour Fee service missing on fixture tour: {svcs}")
        base_svc_id = base_svc["id"]
        check(
            base_svc.get("adultCount") == 33 and base_svc.get("childCount") == 7 and base_svc.get("infantCount") == 0,
            f"Expected structured pax 33/7/0 on fixture Base Tour Fee, got {base_svc}",
        )
        check(abs(float(base_svc["quantity"]) - 36.5) < 0.01 and abs(float(base_svc["totalAmount"]) - 4745.0) < 0.01, f"Unexpected qty/total: {base_svc}")

        with sync_playwright() as p:
            browser = p.chromium.launch(channel="msedge")
            context = browser.new_context(viewport={"width": 1440, "height": 900})
            page = context.new_page()

            ui_login(page)
            page.goto(f"{CRM_BASE}/projects/{PROJECT_ID}/tours/{tour_id}", wait_until="networkidle")
            page.locator(f"text={tour_code}").first.wait_for(state="visible", timeout=15000)

            # Open Services tab
            page.locator('button:has-text("Services")').first.click()
            base_row = page.locator('tr:has-text("Base Tour Fee")').first
            base_row.wait_for(state="visible", timeout=15000)

            # ── QA-IF-01: Edit Modal Hydration ──
            base_row.locator("td").last.locator("button").nth(0).click()
            form = page.locator("form").last
            form.wait_for(state="visible", timeout=10000)
            modal_input_by_label(form, "Pax (Adults)").wait_for(state="visible", timeout=10000)

            adults_val = modal_input_by_label(form, "Pax (Adults)").input_value()
            children_val = modal_input_by_label(form, "Children").input_value()
            infants_val = modal_input_by_label(form, "Infants").input_value()
            unit_price_val = modal_input_by_label(form, "Unit Price (€)").input_value()
            calc_total_val = modal_input_by_label(form, "Calculated Total (€)").input_value()
            warning_banner = form.locator("text=Warning: The entered passengers")

            check(adults_val == "33", f"QA-IF-01 FAILED: Expected Pax (Adults)=='33' (NOT '40'), got {adults_val!r}")
            check(children_val == "7", f"QA-IF-01 FAILED: Expected Children=='7', got {children_val!r}")
            check(infants_val == "0", f"QA-IF-01 FAILED: Expected Infants=='0', got {infants_val!r}")
            check(float(unit_price_val) == 130.0, f"QA-IF-01 FAILED: Expected Unit Price=='130', got {unit_price_val!r}")
            check(calc_total_val == "4745.00", f"QA-IF-01 FAILED: Expected Calculated Total=='4745.00' (NOT '0.00'), got {calc_total_val!r}")
            check(warning_banner.count() == 0, f"QA-IF-01 FAILED: Mismatch warning banner MUST be hidden, found {warning_banner.count()}")
            print("PASS [QA-IF-01] Edit Invoiced Fee modal hydrated exact values (33/7/0, €130, €4745.00, warning hidden)")

            # ── QA-IF-02: Non-Destructive Save Regression for €0 Wipe ──
            verified_desc = "Base Tour Fee (33 Adults, 7 Children) - Verified"
            modal_input_by_label(form, "Description").fill(verified_desc)
            form.locator('button[type="submit"]:has-text("Save Changes")').click()
            form.wait_for(state="hidden", timeout=15000)

            page.reload(wait_until="networkidle")
            page.locator(f"text={tour_code}").first.wait_for(state="visible", timeout=15000)
            page.locator('button:has-text("Services")').first.click()
            updated_row = page.locator(f'tr:has-text("{verified_desc}")').first
            updated_row.wait_for(state="visible", timeout=15000)
            updated_row_text = updated_row.inner_text()
            check("4,745" in updated_row_text or "4745" in updated_row_text, f"QA-IF-02 FAILED: Updated row lost €4,745 total: {updated_row_text!r}")

            st_svcs2, svcs2 = api_json("GET", f"/tourservices?tourId={tour_id}", headers)
            check(st_svcs2 == 200, f"GET /tourservices after save failed: {st_svcs2}")
            saved_svc = next((s for s in svcs2 if s["id"] == base_svc_id), None)
            check(saved_svc is not None, f"Base service ID={base_svc_id} vanished after save!")
            check(saved_svc["description"] == verified_desc, f"Description mismatch: {saved_svc['description']!r}")
            check(abs(float(saved_svc["quantity"]) - 36.5) < 0.01, f"QA-IF-02 FAILED: Quantity wiped! Got {saved_svc['quantity']}")
            check(abs(float(saved_svc["totalAmount"]) - 4745.0) < 0.01, f"QA-IF-02 FAILED: TotalAmount wiped! Got {saved_svc['totalAmount']}")
            check(saved_svc.get("adultCount") == 33, f"QA-IF-02 FAILED: adultCount={saved_svc.get('adultCount')} != 33")
            check(saved_svc.get("childCount") == 7, f"QA-IF-02 FAILED: childCount={saved_svc.get('childCount')} != 7")
            check(saved_svc.get("infantCount") == 0, f"QA-IF-02 FAILED: infantCount={saved_svc.get('infantCount')} != 0")
            print("PASS [QA-IF-02] Description-only Save preserved qty=36.5, total=€4745.00, 33/7/0 after reload (zero €0 wipe)")

            # ── QA-IF-03: Mismatch Warning Math (Adults 33 -> 30) ──
            updated_row.locator("td").last.locator("button").nth(0).click()
            form = page.locator("form").last
            form.wait_for(state="visible", timeout=10000)
            modal_input_by_label(form, "Pax (Adults)").fill("30")

            warning_banner = form.locator("text=Warning: The entered passengers")
            warning_banner.wait_for(state="visible", timeout=5000)
            warn_text = warning_banner.inner_text()
            check("(37)" in warn_text and "(40)" in warn_text, f"QA-IF-03 FAILED: Expected '(37)' and '(40)' in warning, got: {warn_text!r}")
            check("(0)" not in warn_text and "(47)" not in warn_text, f"QA-IF-03 FAILED: Legacy broken math '(0)' or '(47)' in warning: {warn_text!r}")
            calc_30 = modal_input_by_label(form, "Calculated Total (€)").input_value()
            check(calc_30 == "4355.00", f"QA-IF-03 FAILED: Expected Calculated Total=='4355.00', got {calc_30!r}")
            form.locator('button:has-text("Cancel")').click()
            form.wait_for(state="hidden", timeout=10000)
            print(f"PASS [QA-IF-03] Mismatch warning verified ({warn_text.strip()}) & Calculated Total == €4355.00")

            # ── QA-IF-04: Add Mode (+ Invoiced Fee) + Backend HTTP 400 Zero-Qty Guard ──
            page.locator('button:has-text("+ Invoiced Fee")').first.click()
            form = page.locator("form").last
            form.wait_for(state="visible", timeout=10000)
            add_adults = modal_input_by_label(form, "Pax (Adults)").input_value()
            add_children = modal_input_by_label(form, "Children").input_value()
            add_infants = modal_input_by_label(form, "Infants").input_value()
            add_warning = form.locator("text=Warning: The entered passengers")
            check(add_adults == "33", f"QA-IF-04 FAILED: Add mode Adults expected '33', got {add_adults!r}")
            check(add_children == "7", f"QA-IF-04 FAILED: Add mode Children expected '7', got {add_children!r}")
            check(add_infants == "0", f"QA-IF-04 FAILED: Add mode Infants expected '0', got {add_infants!r}")
            check(add_warning.count() == 0, f"QA-IF-04 FAILED: Add mode warning should be hidden, found {add_warning.count()}")
            form.locator('button:has-text("Cancel")').click()
            form.wait_for(state="hidden", timeout=10000)

            # Direct API PUT with quantity=0, adultCount=0, childCount=0 -> MUST return HTTP 400 Bad Request
            zero_payload = dict(saved_svc)
            zero_payload.pop("serviceCategory", None)
            zero_payload["quantity"] = 0
            zero_payload["adultCount"] = 0
            zero_payload["childCount"] = 0
            zero_payload["infantCount"] = 0
            zero_payload["totalAmount"] = 0
            st_400, body_400 = api_json("PUT", f"/tourservices/{base_svc_id}", headers, payload=zero_payload)
            check(st_400 == 400, f"QA-IF-04 FAILED: Expected HTTP 400 rejecting zero-qty Cat-8 PUT, got {st_400}: {body_400}")

            # Verify DB row untouched after rejected 400 PUT
            st_check, svc_after_400 = api_json("GET", f"/tourservices/{base_svc_id}", headers)
            check(st_check == 200 and abs(float(svc_after_400["quantity"]) - 36.5) < 0.01 and abs(float(svc_after_400["totalAmount"]) - 4745.0) < 0.01,
                  f"DB row mutated despite HTTP 400: {svc_after_400}")
            print("PASS [QA-IF-04] Add mode defaults 33/7/0 (warning hidden) & Backend HTTP 400 Zero-Qty Guard blocked €0 wipe")

            # ── Feature Flag Toggle Verification (Fix74 & Fix75) ──
            set_feature_flag(headers, "Fix74_InvoicedFeeModalPaxFix", False)
            page.reload(wait_until="networkidle")
            page.locator(f"text={tour_code}").first.wait_for(state="visible", timeout=15000)
            page.locator('button:has-text("Services")').first.click()
            page.locator('button:has-text("+ Invoiced Fee")').first.click()
            form = page.locator("form").last
            form.wait_for(state="visible", timeout=10000)
            legacy_adults = modal_input_by_label(form, "Pax (Adults)").input_value()
            check(legacy_adults == "40", f"Fix74 Flag OFF check FAILED: Expected legacy Adults=='40' (tour.pax), got {legacy_adults!r}")
            form.locator('button:has-text("Cancel")').click()
            form.wait_for(state="hidden", timeout=10000)

            set_feature_flag(headers, "Fix74_InvoicedFeeModalPaxFix", True)
            page.reload(wait_until="networkidle")
            page.locator(f"text={tour_code}").first.wait_for(state="visible", timeout=15000)
            page.locator('button:has-text("Services")').first.click()
            page.locator('button:has-text("+ Invoiced Fee")').first.click()
            form = page.locator("form").last
            form.wait_for(state="visible", timeout=10000)
            restored_adults = modal_input_by_label(form, "Pax (Adults)").input_value()
            check(restored_adults == "33", f"Fix74 Flag ON restore FAILED: Expected Adults=='33', got {restored_adults!r}")
            form.locator('button:has-text("Cancel")').click()
            print("PASS [Feature Flag Fix74] Toggled OFF (reproduced legacy 40) -> ON (restored 33)")

            # Toggle Fix75 OFF -> verify POST Cat-8 with qty=0 succeeds (legacy), clean up, restore ON -> verify 400
            set_feature_flag(headers, "Fix75_StructuredServicePaxAndGuards", False)
            st_leg_post, leg_svc = api_json(
                "POST",
                "/tourservices",
                headers,
                payload={
                    "tourId": tour_id,
                    "serviceCategoryId": 8,
                    "description": "Legacy Zero Qty Probe",
                    "quantity": 0,
                    "unitPrice": 130,
                    "totalAmount": 0,
                    "isRevenue": True,
                },
            )
            check(st_leg_post in (200, 201), f"Fix75 Flag OFF check FAILED: Expected legacy POST qty=0 to succeed, got {st_leg_post} {leg_svc}")
            if isinstance(leg_svc, dict) and leg_svc.get("id"):
                api_json("DELETE", f"/tourservices/{leg_svc['id']}", headers)

            set_feature_flag(headers, "Fix75_StructuredServicePaxAndGuards", True)
            st_400_post, body_400_post = api_json(
                "POST",
                "/tourservices",
                headers,
                payload={
                    "tourId": tour_id,
                    "serviceCategoryId": 8,
                    "description": "Restored Zero Qty Guard Probe",
                    "quantity": 0,
                    "adultCount": 0,
                    "childCount": 0,
                    "unitPrice": 130,
                    "totalAmount": 0,
                    "isRevenue": True,
                },
            )
            check(st_400_post == 400, f"Fix75 Flag ON restore FAILED: Expected HTTP 400, got {st_400_post} {body_400_post}")
            print("PASS [Feature Flag Fix75] Toggled OFF -> ON and verified HTTP 400 guard re-engaged")

            browser.close()

    finally:
        restore_all_flags(headers)
        if tour_id is not None:
            st_del, del_body = api_json("DELETE", f"/Tours/{tour_id}", headers)
            check(st_del in (200, 204), f"Cleanup DELETE /Tours/{tour_id} failed: {st_del} {del_body}")
            st_verify, _ = api_json("GET", f"/Tours/{tour_id}", headers)
            check(st_verify == 404, f"Expected 404 after deleting fixture tour {tour_id}, got {st_verify}")
            print(f"CLEANUP OK: Deleted fixture tour ID={tour_id} and restored all 9 Feature Flags to True")

    print(f"\nALL TESTS IN test_invoiced_fee_modal.py PASSED! ({ASSERTION_COUNT} assertions verified)")


if __name__ == "__main__":
    run_suite()
