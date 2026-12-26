"""
Playwright + API E2E Verification Suite: Base Fee KPI Card Reconciliation & Feature Flags (#72, #73)

Covers GitHub Master Test Plan #81:
- Feature Flags API (/api/featureflags) returns all 9 flags Fix72_*..Fix80_* == True
- Admin UI Feature Flags panel renders on /master-data with live toggle switches
- QA-BF-01 & QA-BF-02 (Flag ON): Cat-1012 Child City Tax (€75) NEVER overwrites Tour.BaseFee (€130)
  in DB/API or in Playwright UI header Base Fee KPI card
- QA-BF-03: Updating primary Base Tour Fee to €145 syncs API baseFee==145, totalFee==5292.50,
  and persists as €145 in UI after page.reload()
- Feature Flag Toggle Verification (Fix72_CanonicalBaseFeeSync):
  Toggling OFF reproduces legacy €75 overwrite (while Fix73 UI shows €145 + Sync drift badge);
  restoring ON re-engages canonical Base Fee protection.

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
        check(bool(token), f"Expected bearer token from /api/auth/login, got: {data}")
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


def get_base_fee_card_text(page) -> str:
    card = page.locator("div").filter(has=page.locator("p", has_text="Base Fee")).filter(has_text="€").last
    card.wait_for(state="visible", timeout=15000)
    return card.inner_text()


def run_suite():
    headers = api_login()
    tour_id = None
    unique_suffix = str(int(time.time()))[-5:]

    try:
        # ── 1. Verify GET /api/featureflags returns all 9 flags == True ──
        st_ff, ff_data = api_json("GET", "/featureflags", headers)
        check(st_ff == 200, f"GET /api/featureflags failed: {st_ff} {ff_data}")
        flags_map = ff_data.get("flags") or {}
        items = ff_data.get("items") or []
        check(len(items) >= 9, f"Expected >= 9 feature flag items, got {len(items)}")
        for k in ALL_FLAG_KEYS:
            check(flags_map.get(k) is True, f"Expected feature flag {k} == True, got {flags_map.get(k)}")
        print("PASS [Step 1] GET /api/featureflags returns all 9 flags == True")

        # ── 2. Create temporary fixture tour (33 Adults, 7 Children, 0 Infants, Pax=40, BaseFee=130) ──
        tour_code = f"E2E_BF_{unique_suffix}"
        st_t, tour = api_json(
            "POST",
            "/Tours",
            headers,
            payload={
                "projectId": PROJECT_ID,
                "tourCode": tour_code,
                "destination": "Prague-Vienna-Budapest",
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
        check(abs(float(tour["baseFee"]) - 130.0) < 0.01, f"Expected initial baseFee==130, got {tour['baseFee']}")
        check(abs(float(tour["totalFee"]) - 4745.0) < 0.01, f"Expected initial totalFee==4745, got {tour['totalFee']}")

        st_svcs, svcs = api_json("GET", f"/tourservices?tourId={tour_id}", headers)
        check(st_svcs == 200, f"GET /tourservices failed: {st_svcs}")
        base_svc = next((s for s in svcs if s["serviceCategoryId"] == 8 and s.get("isRevenue") is True), None)
        check(base_svc is not None, f"Primary Cat-8 Base Tour Fee row not created on POST /Tours: {svcs}")
        check(abs(float(base_svc["unitPrice"]) - 130.0) < 0.01, f"Expected base_svc unitPrice==130, got {base_svc}")
        check(base_svc.get("adultCount") == 33, f"Expected adultCount==33, got {base_svc}")
        check(base_svc.get("childCount") == 7, f"Expected childCount==7, got {base_svc}")
        check(abs(float(base_svc["quantity"]) - 36.5) < 0.01, f"Expected quantity==36.5, got {base_svc}")
        check(abs(float(base_svc["totalAmount"]) - 4745.0) < 0.01, f"Expected totalAmount==4745, got {base_svc}")
        base_svc_id = base_svc["id"]
        print(f"PASS [Step 2] Fixture tour {tour_code} (ID={tour_id}) & canonical Base Tour Fee (ID={base_svc_id}) verified")

        # ── 3. QA-BF-01 & QA-BF-02 (Flag ON): POST Cat-1012 Child City Tax €75 -> BaseFee stays €130 ──
        st_ct, ct_svc = api_json(
            "POST",
            "/tourservices",
            headers,
            payload={
                "tourId": tour_id,
                "serviceCategoryId": 1012,
                "description": "City Tax (Collected by Guide) - 7 Children",
                "quantity": 7,
                "unitPrice": 75,
                "totalAmount": 525,
                "isRevenue": True,
            },
        )
        check(st_ct in (200, 201), f"Failed creating Cat-1012 City Tax service: {st_ct} {ct_svc}")

        st_get_t, t_after_ct = api_json("GET", f"/tours/{tour_id}", headers)
        check(st_get_t == 200, f"GET /tours/{tour_id} failed: {st_get_t}")
        check(
            abs(float(t_after_ct["baseFee"]) - 130.0) < 0.01,
            f"QA-BF-01 FAILED: Cat-1012 City Tax overwrote Tour.BaseFee! Got {t_after_ct['baseFee']} instead of 130",
        )
        check(
            abs(float(t_after_ct["totalFee"]) - 4745.0) < 0.01,
            f"QA-BF-01 FAILED: Cat-1012 City Tax overwrote Tour.TotalFee! Got {t_after_ct['totalFee']} instead of 4745",
        )
        print("PASS [QA-BF-01] API Tour.BaseFee stayed €130 (NOT €75) after Cat-1012 Child City Tax POST")

        with sync_playwright() as p:
            browser = p.chromium.launch(channel="msedge")
            context = browser.new_context(viewport={"width": 1440, "height": 900})
            page = context.new_page()

            ui_login(page)

            # ── 3b. Verify Admin UI Feature Flags Panel on /master-data ──
            page.goto(f"{CRM_BASE}/master-data", wait_until="networkidle")
            ff_nav_btn = page.locator('button:has-text("Feature Flags")').first
            ff_nav_btn.wait_for(state="visible", timeout=15000)
            ff_nav_btn.click()
            page.locator("text=Runtime Feature Flags").wait_for(state="visible", timeout=15000)
            switches = page.locator('button[role="switch"]')
            check(switches.count() >= 9, f"Expected >= 9 live toggle switches on /master-data Feature Flags panel, got {switches.count()}")
            for k in ALL_FLAG_KEYS:
                sw = page.locator(f'button[role="switch"][aria-label="Toggle {k}"]')
                sw.wait_for(state="visible", timeout=10000)
                check(sw.get_attribute("aria-checked") == "true", f"Expected UI switch {k} aria-checked='true'")

            # Test live UI toggle OFF -> ON on Fix73_BaseFeeCardReconciliation (wait for real PUT response!)
            sw73 = page.locator('button[role="switch"][aria-label="Toggle Fix73_BaseFeeCardReconciliation"]')
            with page.expect_response(
                lambda r: "/api/featureflags/Fix73_BaseFeeCardReconciliation" in r.url and r.request.method == "PUT",
                timeout=15000,
            ) as resp_off_info:
                sw73.click()
            resp_off = resp_off_info.value
            check(resp_off.status == 200, f"UI PUT toggle OFF failed with HTTP {resp_off.status}: {resp_off.text()}")
            page.locator("text=Fix73_BaseFeeCardReconciliation disabled live.").wait_for(state="visible", timeout=10000)
            check(sw73.get_attribute("aria-checked") == "false", "Expected switch aria-checked='false' after PUT 200")
            st_chk, chk_body = api_json("GET", "/featureflags", headers)
            check(st_chk == 200 and chk_body["flags"]["Fix73_BaseFeeCardReconciliation"] is False, "UI toggle OFF did not persist to API!")

            # Toggle back ON via UI
            with page.expect_response(
                lambda r: "/api/featureflags/Fix73_BaseFeeCardReconciliation" in r.url and r.request.method == "PUT",
                timeout=15000,
            ) as resp_on_info:
                sw73.click()
            resp_on = resp_on_info.value
            check(resp_on.status == 200, f"UI PUT toggle ON failed with HTTP {resp_on.status}: {resp_on.text()}")
            page.locator("text=Fix73_BaseFeeCardReconciliation enabled live.").wait_for(state="visible", timeout=10000)
            check(sw73.get_attribute("aria-checked") == "true", "Expected switch aria-checked='true' after PUT 200")
            st_chk2, chk_body2 = api_json("GET", "/featureflags", headers)
            check(st_chk2 == 200 and chk_body2["flags"]["Fix73_BaseFeeCardReconciliation"] is True, "UI toggle ON did not persist to API!")
            print("PASS [Admin UI] /master-data Feature Flags panel renders all 9 live toggle switches and persists live toggles")

            # ── 4. QA-BF-02 (Playwright UI): Header Base Fee KPI Card shows €130 (NOT €75) ──
            page.goto(f"{CRM_BASE}/projects/{PROJECT_ID}/tours/{tour_id}", wait_until="networkidle")
            page.locator(f"text={tour_code}").first.wait_for(state="visible", timeout=15000)
            bf_text = get_base_fee_card_text(page)
            check("€130" in bf_text, f"QA-BF-02 FAILED: Expected '€130' in Base Fee KPI card, got: {bf_text!r}")
            check("€75" not in bf_text, f"QA-BF-02 FAILED: City Tax '€75' leaked into Base Fee KPI card: {bf_text!r}")
            check("Sync" not in bf_text, f"QA-BF-02 FAILED: Unexpected Sync drift badge when DB & Service match: {bf_text!r}")
            print(f"PASS [QA-BF-02] UI Base Fee KPI card renders €130 cleanly: {bf_text.replace(chr(10), ' | ')}")

            # ── 5. QA-BF-03: Update primary Base Tour Fee to €145 -> API + UI persistence after reload ──
            put_payload = dict(base_svc)
            put_payload.pop("serviceCategory", None)
            put_payload["unitPrice"] = 145
            put_payload["adultCount"] = 33
            put_payload["childCount"] = 7
            put_payload["infantCount"] = 0
            put_payload["quantity"] = 36.5
            put_payload["totalAmount"] = 5292.50
            st_put, put_body = api_json("PUT", f"/tourservices/{base_svc_id}", headers, payload=put_payload)
            check(st_put in (200, 204), f"PUT /tourservices/{base_svc_id} failed: {st_put} {put_body}")

            st_t145, t145 = api_json("GET", f"/tours/{tour_id}", headers)
            check(st_t145 == 200, f"GET /tours/{tour_id} failed after update: {st_t145}")
            check(abs(float(t145["baseFee"]) - 145.0) < 0.01, f"QA-BF-03 FAILED: Expected API baseFee==145, got {t145['baseFee']}")
            check(abs(float(t145["totalFee"]) - 5292.50) < 0.01, f"QA-BF-03 FAILED: Expected API totalFee==5292.50, got {t145['totalFee']}")

            page.reload(wait_until="networkidle")
            page.locator(f"text={tour_code}").first.wait_for(state="visible", timeout=15000)
            bf_text_145 = get_base_fee_card_text(page)
            check("€145" in bf_text_145, f"QA-BF-03 FAILED: Expected '€145' after page.reload(), got: {bf_text_145!r}")
            print(f"PASS [QA-BF-03] Updated Base Tour Fee to €145 -> API totalFee=5292.50 & UI persisted €145 after reload")

            # ── 6. Feature Flag Toggle Verification: Fix72_CanonicalBaseFeeSync OFF -> legacy €75 overwrite ──
            set_feature_flag(headers, "Fix72_CanonicalBaseFeeSync", False)
            st_ff_off, ff_off = api_json("GET", "/featureflags", headers)
            check(st_ff_off == 200 and ff_off["flags"]["Fix72_CanonicalBaseFeeSync"] is False, "Flag Fix72 did not reflect False")

            st_ct2, ct_svc2 = api_json(
                "POST",
                "/tourservices",
                headers,
                payload={
                    "tourId": tour_id,
                    "serviceCategoryId": 1012,
                    "description": "City Tax Legacy Overwrite Probe",
                    "quantity": 7,
                    "unitPrice": 75,
                    "totalAmount": 525,
                    "isRevenue": True,
                },
            )
            check(st_ct2 in (200, 201), f"Failed creating legacy probe City Tax: {st_ct2} {ct_svc2}")

            st_t_legacy, t_legacy = api_json("GET", f"/tours/{tour_id}", headers)
            check(st_t_legacy == 200, f"GET /tours/{tour_id} failed: {st_t_legacy}")
            check(
                abs(float(t_legacy["baseFee"]) - 75.0) < 0.01,
                f"Flag OFF check FAILED: Expected legacy baseFee==75 when Fix72==False, got {t_legacy['baseFee']}",
            )

            # With Fix73 UI flag ON and DB drifted to €75, verify UI STILL shows canonical €145 + amber Sync drift badge!
            page.reload(wait_until="networkidle")
            page.locator(f"text={tour_code}").first.wait_for(state="visible", timeout=15000)
            bf_drift_text = get_base_fee_card_text(page)
            check("€145" in bf_drift_text, f"Fix73 drift check FAILED: Expected UI to show canonical €145 despite DB drift, got {bf_drift_text!r}")
            check("Sync" in bf_drift_text and "Tour: €75" in bf_drift_text, f"Fix73 drift badge missing: {bf_drift_text!r}")
            print("PASS [Feature Flag OFF] Fix72=False reproduced legacy DB overwrite (€75) while Fix73 UI displayed €145 + Sync drift badge")

            # Restore Fix72 to True and verify canonical protection is re-engaged!
            set_feature_flag(headers, "Fix72_CanonicalBaseFeeSync", True)
            st_ff_on, ff_on = api_json("GET", "/featureflags", headers)
            check(st_ff_on == 200 and ff_on["flags"]["Fix72_CanonicalBaseFeeSync"] is True, "Flag Fix72 did not restore to True")

            # Re-sync primary Base Tour Fee (€145)
            st_resync, _ = api_json("PUT", f"/tourservices/{base_svc_id}", headers, payload=put_payload)
            check(st_resync in (200, 204), f"Failed re-syncing primary Base Tour Fee: {st_resync}")

            # POST another Cat-1012 €75 City Tax -> MUST NOT overwrite €145!
            st_ct3, ct_svc3 = api_json(
                "POST",
                "/tourservices",
                headers,
                payload={
                    "tourId": tour_id,
                    "serviceCategoryId": 1012,
                    "description": "City Tax Re-engaged Guard Probe",
                    "quantity": 7,
                    "unitPrice": 75,
                    "totalAmount": 525,
                    "isRevenue": True,
                },
            )
            check(st_ct3 in (200, 201), f"Failed posting post-restore City Tax: {st_ct3} {ct_svc3}")
            st_t_restored, t_restored = api_json("GET", f"/tours/{tour_id}", headers)
            check(st_t_restored == 200, f"GET /tours/{tour_id} failed: {st_t_restored}")
            check(
                abs(float(t_restored["baseFee"]) - 145.0) < 0.01,
                f"Flag RESTORED check FAILED: Expected baseFee==145 after Fix72 restored, got {t_restored['baseFee']}",
            )
            print("PASS [Feature Flag ON Restored] Fix72=True re-engaged canonical Base Fee protection (€145 preserved)")

            browser.close()

    finally:
        restore_all_flags(headers)
        if tour_id is not None:
            st_del, del_body = api_json("DELETE", f"/Tours/{tour_id}", headers)
            check(st_del in (200, 204), f"Cleanup DELETE /Tours/{tour_id} failed: {st_del} {del_body}")
            st_verify, _ = api_json("GET", f"/Tours/{tour_id}", headers)
            check(st_verify == 404, f"Expected 404 after deleting fixture tour {tour_id}, got {st_verify}")
            print(f"CLEANUP OK: Deleted fixture tour ID={tour_id} and restored all 9 Feature Flags to True")

    print(f"\nALL TESTS IN test_base_fee_card_reconciliation.py PASSED! ({ASSERTION_COUNT} assertions verified)")


if __name__ == "__main__":
    run_suite()
