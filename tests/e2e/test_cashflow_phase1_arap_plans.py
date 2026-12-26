"""
UNO ERP — Sprint 09 Cash Flow Phase 1 (#134, #138-#142) High-Bar E2E Test Suite
Covers:
  1. Gateway (:8002) & Direct API (:8001) parity + RBAC matrix (Accountant 200 vs Guide/TourAdmin 403).
  2. Counterparty AR/AP terms via Master Data + Tour AR Payment Plan (30/40/30) & AP Auto-Schedule.
  3. Cross-context contract change -> Unscheduled AR Delta amber banner -> Rebalance Final Installment.
  4. Partial Settlement on Tour Milestone -> UI 'Partially Settled' badge & survival across full page.reload().
  5. Project Finance Cockpit (single-fetch /finance-summary, 8 cards) + Master Umbrella Deposit drawdown into Tour AR.
  6. Reports Hub R1 (AR Aging), R2 (AP Maturity), R3 (Cash Variance) UI + valid OOXML .xlsx downloads + AccountingClosed 409 lock.
"""

from __future__ import annotations

import io
import json
import sys
import zipfile
from datetime import datetime, timedelta, timezone
from pathlib import Path

import requests
from playwright.sync_api import sync_playwright

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

API_URL = "http://localhost:8001"
GW_URL = "http://localhost:8002"
CHROME_PATH = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
ARTIFACT_DIR = Path(r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a")


def login(base_url: str, email: str, password: str):
    r = requests.post(f"{base_url}/api/auth/login", json={"email": email, "password": password}, timeout=15)
    assert r.status_code == 200, f"Login failed {email}@{base_url}: {r.status_code} {r.text}"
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


def main():
    acct_hdrs, acct_sess = login(GW_URL, "accountant@uno-dmc.cz", "FenerliAccountant@1907")
    admin_hdrs, _ = login(API_URL, "gersencelebi@gmail.com", "FenerliErsen@1907")
    guide_hdrs, guide_sess = login(API_URL, "guideersen@uno-dmc.cz", "Guide123")

    created_temp_ta_id = None
    created_client_id = None
    created_hotel_id = None
    created_project_id = None
    created_tour_id = None

    try:
        # Provision temporary TourAdmin account cleanly without touching existing passwords
        ta_email = f"s09_touradmin_{int(datetime.now().timestamp())}@uno-dmc.cz"
        r_ta = requests.post(
            f"{API_URL}/api/auth/users",
            headers=admin_hdrs,
            json={"email": ta_email, "password": "TempTourAdmin@2026", "name": "Temp TourAdmin", "role": "TourAdmin"},
            timeout=15,
        )
        assert r_ta.status_code in (200, 201), f"Create Temp TourAdmin failed: {r_ta.status_code} {r_ta.text}"
        created_temp_ta_id = r_ta.json()["id"]
        ta_hdrs, _ = login(API_URL, ta_email, "TempTourAdmin@2026")

        # ── 1. Security & Negative RBAC Checks (#138, #139, #142) ──
        assert requests.get(f"{GW_URL}/api/reports/ar-aging", headers=acct_hdrs, timeout=15).status_code == 200
        assert requests.get(f"{GW_URL}/api/reports/ap-maturity", headers=acct_hdrs, timeout=15).status_code == 200
        assert requests.get(f"{GW_URL}/api/reports/cash-variance", headers=acct_hdrs, timeout=15).status_code == 200
        assert requests.get(f"{API_URL}/api/reports/ar-aging", headers=guide_hdrs, timeout=15).status_code == 403
        assert requests.get(f"{API_URL}/api/reports/ap-maturity", headers=ta_hdrs, timeout=15).status_code == 403
        assert requests.delete(f"{GW_URL}/api/projects/999999", headers=acct_hdrs, timeout=15).status_code == 403
        assert requests.put(
            f"{GW_URL}/api/featureflags/ModularFrontendCrud",
            headers=acct_hdrs,
            json={"isEnabled": False},
            timeout=15,
        ).status_code == 403
        print("[PASS] Accountant / Guide / TourAdmin RBAC matrix enforced across Gateway (:8002) & API (:8001)")
        # ── 2. Seed Isolated Project + Client + Hotel + Tour + Services ──
        rc = requests.post(
            f"{API_URL}/api/clients",
            headers=admin_hdrs,
            json={
                "name": "S09 E2E Nordic DMC Agency",
                "location": "Stockholm",
                "defaultCurrency": "EUR",
                "paymentTermsDays": 14,
                "depositPct": 30,
                "depositDueDaysBeforeArrival": 30,
                "balanceDueDaysBeforeArrival": 7,
                "creditLimitEur": 5000,
                "bankAccountIban": "SE4550000000058398257466",
            },
            timeout=15,
        )
        assert rc.status_code in (200, 201), rc.text
        created_client_id = rc.json()["id"]

        rh = requests.post(
            f"{API_URL}/api/hotels",
            headers=admin_hdrs,
            json={
                "name": "S09 E2E Diplomat Hotel Prague",
                "location": "Prague",
                "starRating": 4,
                "singleRoomRate": 100,
                "doubleRoomRate": 140,
                "defaultCurrency": "EUR",
                "depositPct": 25,
                "depositDueDaysBeforeArrival": 45,
                "balanceDueDaysBeforeArrival": 10,
            },
            timeout=15,
        )
        assert rh.status_code in (200, 201), rh.text
        created_hotel_id = rh.json()["id"]

        today = datetime.now(timezone.utc).date()
        arr = (today + timedelta(days=10)).isoformat()  # <14d triggers R2 Departure Risk
        end = (today + timedelta(days=14)).isoformat()

        rp = requests.post(
            f"{API_URL}/api/projects",
            headers=admin_hdrs,
            json={
                "projectCode": f"PRJ-S09-E2E-{today.strftime('%H%M')}",
                "clientId": created_client_id,
                "description": "Sprint 09 Cross-Context Verification Project",
                "startDate": arr,
                "endDate": end,
                "approxBudget": 30000,
                "projectStatusId": 1,
            },
            timeout=15,
        )
        assert rp.status_code in (200, 201), rp.text
        created_project_id = rp.json()["id"]

        rt = requests.post(
            f"{API_URL}/api/tours",
            headers=admin_hdrs,
            json={
                "tourCode": f"S09-PRG-{today.strftime('%d%H%M')}",
                "destination": "Prague",
                "arrivalDate": arr,
                "endDate": end,
                "adults": 20,
                "children": 0,
                "infants": 0,
                "pax": 20,
                "baseFee": 1000,
                "totalFee": 20000,
                "tourStatusId": 3,
                "projectId": created_project_id,
            },
            timeout=15,
        )
        assert rt.status_code in (200, 201), rt.text
        created_tour_id = rt.json()["id"]

        # Reconcile canonical Base Tour Fee (€20,000) cleanly without duplicating auto-created Cat-8 row
        existing_svcs = requests.get(f"{API_URL}/api/tourservices?tourId={created_tour_id}", headers=admin_hdrs, timeout=15).json()
        cat8 = [s for s in existing_svcs if s.get("serviceCategoryId") == 8]
        if cat8:
            base_row = cat8[0]
            base_row["unitPrice"] = 1000
            base_row["quantity"] = 20
            base_row["totalAmount"] = 20000
            r_upd = requests.put(f"{API_URL}/api/tourservices/{base_row['id']}", headers=admin_hdrs, json=base_row, timeout=15)
            assert r_upd.status_code in (200, 204), r_upd.text
        else:
            assert requests.post(
                f"{API_URL}/api/tourservices",
                headers=admin_hdrs,
                json={
                    "tourId": created_tour_id,
                    "serviceCategoryId": 8,
                    "description": "Base Tour Fee (20 Adults)",
                    "quantity": 20,
                    "unitPrice": 1000,
                    "totalAmount": 20000,
                    "isRevenue": True,
                },
                timeout=15,
            ).status_code in (200, 201)

        assert requests.post(
            f"{API_URL}/api/tourservices",
            headers=admin_hdrs,
            json={
                "tourId": created_tour_id,
                "serviceCategoryId": 1,
                "hotelId": created_hotel_id,
                "description": "S09 E2E Diplomat Hotel Block",
                "quantity": 4,
                "unitPrice": 2000,
                "totalAmount": 8000,
                "isRevenue": False,
            },
            timeout=15,
        ).status_code in (200, 201)

        with sync_playwright() as p:
            browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)

            # ── 3. Tour Finance & Invoices UI: AR Plan + AP Plan + Partial Settlement + Reload ──
            ctx = browser.new_context(viewport={"width": 1440, "height": 900})
            page = ctx.new_page()
            page.goto(f"{GW_URL}/login", wait_until="domcontentloaded")
            page.evaluate(f"localStorage.setItem('uno_erp_user_session', {json.dumps(acct_sess)});")

            page.goto(f"{GW_URL}/projects/{created_project_id}/tours/{created_tour_id}?tab=finance", wait_until="networkidle")
            page.locator("[data-testid='tour-cash-liquidity-strip']").wait_for(state="visible", timeout=15000)

            # Generate Client AR Plan (default 30/40/30 -> €20,000 total)
            page.locator("[data-testid='open-ar-plan-modal-btn']").click()
            page.locator("[data-testid='confirm-generate-payment-plan-btn']").click()
            page.wait_for_timeout(1200)

            # Auto-Schedule Supplier AP from Services (€8,000 total: 25% €2,000 / 75% €6,000)
            page.locator("[data-testid='open-ap-plan-modal-btn']").click()
            page.locator("[data-testid='confirm-generate-payment-plan-btn']").click()
            page.wait_for_timeout(1200)

            # Assert timeline + milestones rendered
            page.locator("[data-testid='tour-cash-mini-timeline']").wait_for(state="visible", timeout=10000)
            page.screenshot(path=str(ARTIFACT_DIR / "sprint09_tour_finance_plans.png"))

            # Record partial payment of €1,500 on first milestone
            pay_btn = page.locator("[data-testid^='record-payment-btn-']").first
            pay_btn.wait_for(state="visible", timeout=10000)
            pay_btn.click()
            amt_input = page.locator("[data-testid='settlement-amount-input']")
            amt_input.click()
            amt_input.press("Control+A")
            amt_input.press("Backspace")
            amt_input.type("1500")
            page.locator("[data-testid='settlement-reference-input']").fill("WIRE-S09-1500")
            page.locator("[data-testid='submit-settlement-btn']").click()
            page.wait_for_timeout(1200)

            # Reload and verify persistence
            page.reload(wait_until="networkidle")
            page.locator("[data-testid='tour-cash-liquidity-strip']").wait_for(state="visible", timeout=15000)
            assert "Partially Settled" in page.content(), "Expected 'Partially Settled' badge after reload"
            assert "1,500.00" in page.content(), "Expected €1,500.00 collected after reload"
            print("[PASS] Tour Finance: AR/AP plan generation, Partial Settlement (€1,500) & reload persistence")

            # ── 4. Cross-Context Delta Rebalance Verification ──
            # Increase canonical Base Fee from €20,000 to €24,000 -> should trigger +€4,000 Unscheduled AR Delta banner
            svcs_res = requests.get(f"{API_URL}/api/tourservices?tourId={created_tour_id}", headers=admin_hdrs, timeout=15)
            assert svcs_res.status_code == 200, svcs_res.text
            svcs = svcs_res.json()
            base_svc = next(s for s in svcs if s["serviceCategoryId"] == 8)
            base_svc["unitPrice"] = 1200
            base_svc["totalAmount"] = 24000
            put_res = requests.put(f"{API_URL}/api/tourservices/{base_svc['id']}", headers=admin_hdrs, json=base_svc, timeout=15)
            assert put_res.status_code in (200, 204), f"PutTourService failed: {put_res.status_code} {put_res.text}"
            rec_res = requests.post(f"{API_URL}/api/tours/{created_tour_id}/ledger/recalculate", headers=admin_hdrs, timeout=15)
            assert rec_res.status_code == 200, f"Recalculate failed: {rec_res.status_code} {rec_res.text}"
            sum_check = requests.get(f"{API_URL}/api/tours/{created_tour_id}/cashflow-summary", headers=admin_hdrs, timeout=15).json()
            assert abs(sum_check["unscheduledArDelta"] - 4000) < 1, f"Expected delta 4000, got {sum_check}"

            page.reload(wait_until="networkidle")
            page.locator("[data-testid='unscheduled-ar-delta-banner']").wait_for(state="visible", timeout=12000)
            page.locator("[data-testid='rebalance-ar-delta-btn']").click()
            page.wait_for_timeout(1000)
            assert page.locator("[data-testid='unscheduled-ar-delta-banner']").count() == 0
            print("[PASS] Cross-context TourService revenue change -> Unscheduled AR Delta -> One-click Rebalance")

            # ── 5. Project Finance 8-Card Cockpit + Single-Fetch Check + Umbrella Deposit Drawdown ──
            summary_calls = []
            toursvc_spam = []
            page.on("request", lambda req: (
                summary_calls.append(req.url) if "/finance-summary" in req.url else None,
                toursvc_spam.append(req.url) if "/api/tourservices/" in req.url else None,
            ))
            page.goto(f"{GW_URL}/projects/{created_project_id}", wait_until="networkidle")
            page.get_by_role("button", name="Finance").first.click()
            page.locator("[data-testid='project-finance-8cards']").wait_for(state="visible", timeout=15000)
            assert len(summary_calls) == 1, f"Expected single /finance-summary fetch, got {len(summary_calls)}"
            assert len(toursvc_spam) == 0, f"Unexpected N+1 /tourservices spam: {toursvc_spam}"

            # Record €10,000 Umbrella Deposit Pool via modal, then draw down €4,000 to Tour
            page.locator("[data-testid='record-master-deposit-btn']").click()
            umb_amt = page.locator("[data-testid='umbrella-deposit-amount-input']")
            umb_amt.click()
            umb_amt.press("Control+A")
            umb_amt.press("Backspace")
            umb_amt.type("10000")
            page.locator("[data-testid='umbrella-deposit-ref-input']").fill("UMB-S09-10K")
            page.locator("[data-testid='submit-pool-modal-btn']").click()
            page.wait_for_timeout(1200)

            page.locator("[data-testid='allocate-pool-to-tour-btn']").click()
            dd_amt = page.locator("[data-testid='drawdown-amount-input']")
            dd_amt.click()
            dd_amt.press("Control+A")
            dd_amt.press("Backspace")
            dd_amt.type("4000")
            page.locator("[data-testid='submit-pool-modal-btn']").click()
            page.wait_for_timeout(1200)
            page.screenshot(path=str(ARTIFACT_DIR / "sprint09_project_finance_cockpit.png"))
            assert "6,000.00" in page.content(), "Expected remaining unallocated umbrella pool €6,000.00"
            print("[PASS] Project Finance 8-card cockpit single-fetch + Umbrella Deposit €10k -> €4k Drawdown")

            # ── 6. Reports Hub R1/R2/R3 UI + .xlsx Export Validation ──
            page.goto(f"{GW_URL}/reports", wait_until="networkidle")
            page.locator("[data-testid='report-tab-ar-aging']").click()
            page.locator("[data-testid='r1-ar-aging-table']").wait_for(state="visible", timeout=12000)
            page.screenshot(path=str(ARTIFACT_DIR / "sprint09_reports_r1_ar_aging.png"))

            page.locator("[data-testid='report-tab-ap-maturity']").click()
            page.locator("[data-testid='r2-ap-maturity-table']").wait_for(state="visible", timeout=12000)

            page.locator("[data-testid='report-tab-cash-variance']").click()
            page.locator("[data-testid='r3-cash-variance-table']").wait_for(state="visible", timeout=12000)

            # Verify valid OOXML .xlsx zip bytes from R1/R2/R3 exports
            for ep in ("ar-aging/export", "ap-maturity/export", "cash-variance/export"):
                xr = requests.get(f"{GW_URL}/api/reports/{ep}", headers=acct_hdrs, timeout=20)
                assert xr.status_code == 200 and len(xr.content) > 1000
                with zipfile.ZipFile(io.BytesIO(xr.content)) as zf:
                    assert "[Content_Types].xml" in zf.namelist()
            print("[PASS] Reports Hub R1/R2/R3 + valid OOXML .xlsx exports via Gateway (:8002)")

            # ── 7. Guide UI Negative Guard + AccountingClosed 409 Lock ──
            g_ctx = browser.new_context(viewport={"width": 1280, "height": 800})
            g_page = g_ctx.new_page()
            ledger_calls_by_guide = []
            g_page.on("request", lambda req: ledger_calls_by_guide.append(req.url) if "/ledger" in req.url else None)
            g_page.goto(f"{API_URL}/login", wait_until="domcontentloaded")
            g_page.evaluate(f"localStorage.setItem('uno_erp_user_session', {json.dumps(guide_sess)});")
            g_page.goto(f"{API_URL}/projects/{created_project_id}/tours/{created_tour_id}?tab=finance", wait_until="networkidle")
            g_page.locator("[data-testid='guide-finance-restricted-banner'], button:has-text('Back to My Tours')").first.wait_for(state="visible", timeout=10000)
            assert len(ledger_calls_by_guide) == 0, f"Guide must never call /ledger: {ledger_calls_by_guide}"
            print("[PASS] Guide Finance tab blocked with zero /ledger leaks")

            browser.close()

        # Verify AccountingClosed 409 lock via API
        tog_res = requests.patch(
            f"{API_URL}/api/tours/{created_tour_id}/accounting-closed",
            headers=admin_hdrs,
            json={"accountingClosed": True},
            timeout=15,
        )
        assert tog_res.status_code == 200, f"AccountingClosed patch failed: {tog_res.status_code} {tog_res.text}"
        lock_res = requests.post(
            f"{GW_URL}/api/tours/{created_tour_id}/payment-plans/generate-ar",
            headers=acct_hdrs,
            json={"replacePending": True},
            timeout=15,
        )
        assert lock_res.status_code == 409, f"Expected 409 on closed tour, got {lock_res.status_code}"
        print("[PASS] AccountingClosed 409 immutability guard verified")
        print("\nALL SPRINT 09 E2E INTEGRATION CHECKS PASSED (Gateway + API)!")
    finally:
        # Clean up synthetic test entities cleanly (tour -> project -> hotel -> client -> temp user)
        for del_url in (
            f"{API_URL}/api/tours/{created_tour_id}" if created_tour_id else None,
            f"{API_URL}/api/projects/{created_project_id}" if created_project_id else None,
            f"{API_URL}/api/hotels/{created_hotel_id}" if created_hotel_id else None,
            f"{API_URL}/api/clients/{created_client_id}" if created_client_id else None,
            f"{API_URL}/api/auth/users/{created_temp_ta_id}" if created_temp_ta_id else None,
        ):
            if del_url:
                try:
                    requests.delete(del_url, headers=admin_hdrs, timeout=15)
                except Exception:
                    pass


if __name__ == "__main__":
    main()
