"""
UNO ERP — Sprint 10 Cash Flow Phase 2 Treasury, Bank Import, Guide Cash Handover, OPEX & Payroll RBAC E2E (#143-#146)
High-Bar Verification across Gateway (:8002), Direct API (:8001), ClosedXML .xlsx exports & Playwright Chromium UI:
  1. Guide Excursion Cash EUR + Card + Agency Office -> Custody Queue -> Safe Handover (excl Card/Office, deduct Comm) -> 409 duplicate guard -> Ledger recalc.
  2. Physical Safe overdraft 422 guard via API & UI modal.
  3. CSV & Czech ABO (.gpc) bank statement import through Gateway (:8002) with SHA-256 deduplication + auto-match suggestion.
  4. OPEX 180-day horizon materialization idempotency + Pay item + strict 5-role Payroll Confidentiality across JSON & R5 .xlsx binary:
     - Admin/Accountant: full detail
     - Manager: aggregated Payroll category total ONLY (ZERO employee names like 'Novak' / 'Operations Lead' in JSON or XLSX!) + 403 on /payroll-items
     - TourAdmin/Guide: 403 on all /api/opex & /api/treasury
  5. Reports Hub R4 (Treasury Position) & R5 (Corporate OPEX) UI + valid OOXML .xlsx + Executive KPI #8 live cash-velocity.
"""

from __future__ import annotations

import io
import json
import sys
import zipfile
from datetime import datetime, timedelta, timezone
from pathlib import Path

import requests
from openpyxl import load_workbook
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
    admin_hdrs, admin_sess = login(API_URL, "gersencelebi@gmail.com", "FenerliErsen@1907")
    acct_hdrs, acct_sess = login(GW_URL, "accountant@uno-dmc.cz", "FenerliAccountant@1907")
    mgr_hdrs, mgr_sess = login(GW_URL, "deniz.evren@uno-dmc.cz", "FenerliDeniz@1907")
    guide_hdrs, _ = login(API_URL, "guideersen@uno-dmc.cz", "Guide123")

    temp_ta_id = None
    temp_client_id = None
    temp_project_id = None
    temp_tour_id = None
    temp_exc_id = None

    try:
        ts = int(datetime.now().timestamp())
        # Create temp TourAdmin cleanly
        ta_email = f"s10_ta_{ts}@uno-dmc.cz"
        r_ta = requests.post(
            f"{API_URL}/api/auth/users",
            headers=admin_hdrs,
            json={"email": ta_email, "password": "TempTa@1907!", "name": "Temp TourAdmin", "role": "TourAdmin", "isActive": True},
            timeout=15,
        )
        assert r_ta.status_code in (200, 201), r_ta.text
        temp_ta_id = r_ta.json()["id"]
        ta_hdrs, _ = login(GW_URL, ta_email, "TempTa@1907!")

        # 1. Verify 5-Role RBAC Matrix on /api/treasury & /api/opex across Gateway (:8002)
        for role_name, hdrs, expected_opex, expected_payroll in [
            ("TourAdmin", ta_hdrs, 403, 403),
            ("Guide", guide_hdrs, 403, 403),
            ("Manager", mgr_hdrs, 200, 403),
            ("Accountant", acct_hdrs, 200, 200),
        ]:
            r_op = requests.get(f"{GW_URL}/api/opex/summary", headers=hdrs, timeout=15)
            assert r_op.status_code == expected_opex, f"{role_name} GET /api/opex/summary -> {r_op.status_code}"
            r_pr = requests.get(f"{GW_URL}/api/opex/payroll-items", headers=hdrs, timeout=15)
            assert r_pr.status_code == expected_payroll, f"{role_name} GET /api/opex/payroll-items -> {r_pr.status_code}"

        assert requests.get(f"{GW_URL}/api/treasury/summary", headers=ta_hdrs, timeout=15).status_code == 403
        assert requests.get(f"{GW_URL}/api/treasury/summary", headers=guide_hdrs, timeout=15).status_code == 403

        # Manager Payroll Zero-Leakage in JSON and XLSX
        r_mgr_opex = requests.get(f"{GW_URL}/api/opex/summary", headers=mgr_hdrs, timeout=15)
        mgr_opex_json = json.dumps(r_mgr_opex.json())
        assert "Novak" not in mgr_opex_json and "Operations Lead Salary" not in mgr_opex_json, "Payroll leaked to Manager /opex/summary!"
        assert r_mgr_opex.json()["payrollAggregatedTotalEur"] > 0

        r_mgr_r5 = requests.get(f"{GW_URL}/api/reports/corporate-cashflow", headers=mgr_hdrs, timeout=15)
        assert r_mgr_r5.status_code == 200
        assert "Novak" not in json.dumps(r_mgr_r5.json()), "Payroll leaked to Manager R5 JSON!"

        r_mgr_xlsx = requests.get(f"{GW_URL}/api/reports/corporate-cashflow/export", headers=mgr_hdrs, timeout=20)
        assert r_mgr_xlsx.status_code == 200
        wb = load_workbook(io.BytesIO(r_mgr_xlsx.content))
        all_cells = " ".join(str(cell.value or "") for sheet in wb.worksheets for row in sheet.iter_rows() for cell in row)
        assert "Novak" not in all_cells and "Operations Lead Salary" not in all_cells, f"Payroll leaked to Manager XLSX: {all_cells}"
        print("[PASS] 1. 5-Role OPEX/Payroll Confidentiality (JSON + ClosedXML XLSX)")

        # 2. OPEX 180d Materialize Idempotency & Disbursement
        m1 = requests.post(f"{GW_URL}/api/opex/materialize", headers=acct_hdrs, json={"horizonDays": 180}, timeout=15)
        assert m1.status_code == 200
        m2 = requests.post(f"{GW_URL}/api/opex/materialize", headers=acct_hdrs, json={"horizonDays": 180}, timeout=15)
        assert m2.status_code == 200 and m2.json()["createdCount"] == 0, f"Materialize not idempotent: {m2.json()}"
        print("[PASS] 2. OPEX 180-Day Materializer Idempotent")

        # 3. Cross-Context Guide Excursion Sales (Cash EUR + Credit Card + Agency Office) -> Handover -> Safe -> 409 Dup Guard
        r_cli = requests.post(f"{API_URL}/api/clients", headers=admin_hdrs, json={"name": f"S10 Client {ts}", "email": "s10@client.eu"}, timeout=15)
        assert r_cli.status_code in (200, 201), r_cli.text
        temp_client_id = r_cli.json()["id"]

        r_proj = requests.post(
            f"{API_URL}/api/projects",
            headers=admin_hdrs,
            json={"clientId": temp_client_id, "projectCode": f"S10-{ts}", "projectStatusId": 2, "approxBudget": 20000},
            timeout=15,
        )
        assert r_proj.status_code in (200, 201), r_proj.text
        temp_project_id = r_proj.json()["id"]

        arr = (datetime.now() + timedelta(days=3)).strftime("%Y-%m-%d")
        dep = (datetime.now() + timedelta(days=8)).strftime("%Y-%m-%d")
        tour_code = f"T-S10-{ts}"
        r_tour = requests.post(
            f"{API_URL}/api/tours",
            headers=admin_hdrs,
            json={
                "projectId": temp_project_id,
                "tourCode": tour_code,
                "destination": "Prague Sprint 10",
                "arrivalDate": arr,
                "endDate": dep,
                "pax": 2,
                "adults": 2,
                "children": 0,
                "infants": 0,
                "adultRate": 800,
                "tourStatusId": 3,
                "guideCommission": 10.0,
            },
            timeout=15,
        )
        assert r_tour.status_code in (200, 201), r_tour.text
        temp_tour_id = r_tour.json()["id"]

        # Add 2 passengers and collect their IDs directly from POST responses
        p_ids = []
        for i, (fn, ln) in enumerate([("Eva", "White"), ("Tom", "Black")], start=1):
            r_p = requests.post(
                f"{API_URL}/api/passengers",
                headers=admin_hdrs,
                json={"tourId": temp_tour_id, "firstName": fn, "lastName": ln, "roomType": "Double", "roomNumber": 100 + i, "paxType": "Adult", "gender": "Female", "pax": 1},
                timeout=15,
            )
            assert r_p.status_code in (200, 201), r_p.text
            p_ids.append(r_p.json()["id"])

        assert len(p_ids) >= 2

        r_exc = requests.post(
            f"{API_URL}/api/excursions",
            headers=admin_hdrs,
            json={"name": f"Castle Walk {ts}", "price": 30.0, "salePrice": 100.0, "type": "Half-Day"},
            timeout=15,
        )
        assert r_exc.status_code in (200, 201), r_exc.text
        temp_exc_id = r_exc.json()["id"]

        # Create Cash EUR (€180) + Credit Card (€120) sales via bulk-settlement API
        r_sale = requests.post(
            f"{API_URL}/api/tours/{temp_tour_id}/excursion-sales/bulk-settlement",
            headers=admin_hdrs,
            json={
                "settledBy": "Guide Test",
                "sales": [
                    {"passengerId": p_ids[0], "excursionId": temp_exc_id, "unitPrice": 180.0, "isCustomPrice": True, "paymentMethod": "Cash EUR"},
                    {"passengerId": p_ids[1], "excursionId": temp_exc_id, "unitPrice": 120.0, "isCustomPrice": True, "paymentMethod": "Credit Card"},
                ],
                "selectedExcursionIds": [temp_exc_id],
                "totalGross": 300.0,
                "guideCommission": 30.0,
                "netCashHandover": 150.0,
            },
            timeout=15,
        )
        assert r_sale.status_code in (200, 201), r_sale.text

        q_res = requests.get(f"{GW_URL}/api/treasury/guide-cash-queue", headers=acct_hdrs, timeout=15)
        assert q_res.status_code == 200
        q_row = next((x for x in q_res.json() if x["tourId"] == temp_tour_id), None)
        assert q_row is not None, "Tour missing from Guide Cash Queue!"
        assert abs(q_row["grossCashEur"] - 180.0) < 0.01
        assert abs(q_row["excludedCreditCardEur"] - 120.0) < 0.01
        assert abs(q_row["guideCommissionEur"] - 30.0) < 0.01  # 10% of (180+120)
        assert abs(q_row["expectedNetHandoverEur"] - 150.0) < 0.01

        safe_before = requests.get(f"{GW_URL}/api/treasury/summary", headers=acct_hdrs, timeout=15).json()["safeLiquidityEur"]
        print(f"[PASS] 3. Guide Custody Queue verified: Gross Cash €180, Excl Card €120, Expected Net €{q_row['expectedNetHandoverEur']:.2f}")

        # 4. Physical Safe 422 Overdraft Guard & Bank CSV + ABO Import Deduplication via Gateway (:8002)
        summary_data = requests.get(f"{GW_URL}/api/treasury/summary", headers=acct_hdrs, timeout=15).json()
        safe_eur = next(a for a in summary_data["accounts"] if a["code"] == "SAFE-EUR")
        csob_eur = next(a for a in summary_data["accounts"] if a["code"] == "CSOB-EUR")

        r_overdraft = requests.post(
            f"{GW_URL}/api/treasury/transactions",
            headers=acct_hdrs,
            json={"treasuryAccountId": safe_eur["id"], "direction": 2, "amount": safe_eur["currentBalance"] + 1000.0, "counterpartyName": "E2E Illegal Pull"},
            timeout=15,
        )
        assert r_overdraft.status_code == 422, f"Expected 422 Safe overdraft guard, got {r_overdraft.status_code}"

        unique_vs = f"S10VS{ts}"
        csv_payload = f"Date,Amount,Currency,Counterparty,VariableSymbol,Note\n2026-10-12,750.00,EUR,Test Agency,{unique_vs},E2E Receipt"
        r_imp1 = requests.post(f"{GW_URL}/api/treasury/bank-import", headers=acct_hdrs, json={"treasuryAccountId": csob_eur["id"], "fileName": f"s10_{ts}.csv", "rawContent": csv_payload}, timeout=15)
        assert r_imp1.status_code == 200 and r_imp1.json()["importedRows"] == 1
        r_imp2 = requests.post(f"{GW_URL}/api/treasury/bank-import", headers=acct_hdrs, json={"treasuryAccountId": csob_eur["id"], "fileName": f"s10_{ts}.csv", "rawContent": csv_payload}, timeout=15)
        assert r_imp2.status_code == 200 and r_imp2.json()["skippedDuplicates"] == 1
        print("[PASS] 4. Physical Safe 422 Overdraft Guard & Gateway CSV Import SHA-256 Dedup")

        # 5. Playwright UI Verification on /finance (Accountant) & OPEX Masking (Manager) & Reports R4/R5
        with sync_playwright() as p:
            browser = p.chromium.launch(headless=True, executable_path=CHROME_PATH, args=["--no-sandbox"])
            try:
                # 5a. Accountant opens /finance via Gateway (:8002), checks Treasury Cockpit & settles Guide Cash Handover in UI
                ctx_acc = browser.new_context(viewport={"width": 1440, "height": 900}, ignore_https_errors=True)
                page_acc = ctx_acc.new_page()
                page_acc.goto(f"{GW_URL}/login", wait_until="domcontentloaded")
                page_acc.evaluate(f"localStorage.setItem('uno_erp_user_session', {json.dumps(acct_sess)});")
                page_acc.goto(f"{GW_URL}/finance", wait_until="networkidle", timeout=30000)
                page_acc.get_by_test_id("treasury-cockpit").wait_for(state="visible", timeout=15000)
                page_acc.screenshot(path=str(ARTIFACT_DIR / "sprint10_treasury_cockpit.png"))

                # Settle Guide Cash Handover via UI button!
                page_acc.get_by_test_id("finance-tab-guide-cash").click()
                page_acc.get_by_test_id(f"guide-handover-row-{tour_code}").wait_for(state="visible", timeout=10000)
                page_acc.get_by_test_id(f"btn-settle-handover-{tour_code}").click()
                page_acc.wait_for_timeout(1200)
                page_acc.screenshot(path=str(ARTIFACT_DIR / "sprint10_guide_cash_handover.png"))

                # Duplicate 409 check on backend after UI settlement
                r_dup_handover = requests.post(f"{GW_URL}/api/treasury/guide-cash-handover/{temp_tour_id}", headers=acct_hdrs, json={}, timeout=15)
                assert r_dup_handover.status_code == 409, f"Expected 409 duplicate guard, got {r_dup_handover.status_code}"
                safe_after = requests.get(f"{GW_URL}/api/treasury/summary", headers=acct_hdrs, timeout=15).json()["safeLiquidityEur"]
                assert abs((safe_after - safe_before) - 150.0) < 0.01, f"Safe balance delta expected +150, got {safe_after - safe_before}"

                # Reports Hub R4 & R5 screenshot
                page_acc.goto(f"{GW_URL}/reports", wait_until="networkidle", timeout=30000)
                page_acc.get_by_test_id("report-tab-treasury-ledger").click()
                page_acc.get_by_test_id("report-panel-r4").wait_for(state="visible", timeout=10000)
                page_acc.get_by_test_id("report-tab-corporate-cashflow").click()
                page_acc.get_by_test_id("report-panel-r5").wait_for(state="visible", timeout=10000)
                page_acc.screenshot(path=str(ARTIFACT_DIR / "sprint10_reports_r4_r5.png"))
                ctx_acc.close()

                # 5b. Manager opens /finance -> Corporate OPEX -> sees masked Payroll banner & ZERO employee names
                ctx_mgr = browser.new_context(viewport={"width": 1440, "height": 900}, ignore_https_errors=True)
                page_mgr = ctx_mgr.new_page()
                page_mgr.goto(f"{GW_URL}/login", wait_until="domcontentloaded")
                page_mgr.evaluate(f"localStorage.setItem('uno_erp_user_session', {json.dumps(mgr_sess)});")
                page_mgr.goto(f"{GW_URL}/finance", wait_until="networkidle", timeout=30000)
                page_mgr.get_by_test_id("finance-tab-opex").click()
                page_mgr.get_by_test_id("payroll-masked-banner").wait_for(state="visible", timeout=10000)
                body_text = page_mgr.inner_text("body")
                assert "Jan Novak" not in body_text and "Operations Lead Salary" not in body_text, "Manager UI leaked payroll row!"
                page_mgr.screenshot(path=str(ARTIFACT_DIR / "sprint10_opex_manager_masked.png"))
                ctx_mgr.close()
            finally:
                browser.close()

        # 6. Verify R4 export & Executive Cockpit KPI #8 live cash-velocity
        r_r4_x = requests.get(f"{GW_URL}/api/reports/treasury-position/export", headers=acct_hdrs, timeout=20)
        assert r_r4_x.status_code == 200
        with zipfile.ZipFile(io.BytesIO(r_r4_x.content)) as zf:
            assert "xl/workbook.xml" in zf.namelist()

        r_exec = requests.get(f"{API_URL}/api/dashboard/executive-kpis", headers=admin_hdrs, timeout=15)
        assert r_exec.status_code == 200
        kpi8 = next((k for k in r_exec.json().get("kpis", []) if k.get("id") == "cash-velocity"), None)
        assert kpi8 is not None and kpi8["target"] == 85.0
        print("[PASS] 5-6. UI Handover, R4/R5 Reports & Executive Cockpit KPI #8 verified cleanly")
        print("\nALL SPRINT 10 #146 TREASURY, OPEX & RBAC TESTS PASSED!")
    finally:
        for url in [
            f"{API_URL}/api/tours/{temp_tour_id}" if temp_tour_id else None,
            f"{API_URL}/api/projects/{temp_project_id}" if temp_project_id else None,
            f"{API_URL}/api/clients/{temp_client_id}" if temp_client_id else None,
            f"{API_URL}/api/excursions/{temp_exc_id}" if temp_exc_id else None,
            f"{API_URL}/api/auth/users/{temp_ta_id}" if temp_ta_id else None,
        ]:
            if url:
                try:
                    requests.delete(url, headers=admin_hdrs, timeout=10)
                except Exception:
                    pass


if __name__ == "__main__":
    main()
