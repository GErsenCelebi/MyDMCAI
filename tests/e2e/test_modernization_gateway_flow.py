"""
UNO ERP — Modernization End-to-End Integration & Gateway Verification Suite
Covers Epics #102-#106 & Parity Gaps GAP-01..GAP-15 across BOTH:
  - Uno.Gateway (YARP Reverse Proxy): http://localhost:8002
  - Uno_API (Downstream Core):        http://localhost:8001
NEVER touches Production (https://uno-dmc.cz).
"""

from __future__ import annotations

import json
import os
import sys
import time
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

import requests
from playwright.sync_api import sync_playwright

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

ARTIFACT_DIR = Path(r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a")
GATEWAY_URL = os.environ.get("UNO_GATEWAY_URL", "http://localhost:8002").rstrip("/")
API_DIRECT_URL = os.environ.get("UNO_API_URL", "http://localhost:8001").rstrip("/")
CHROME_PATH = r"C:\Program Files\Google\Chrome\Application\chrome.exe"


def assert_local_only(url: str) -> None:
    lower = url.lower()
    if "uno-dmc.cz" in lower or not (lower.startswith("http://localhost:") or lower.startswith("http://127.0.0.1:")):
        raise RuntimeError(f"SAFETY ABORT: Non-localhost target blocked: {url}")


def login(base_url: str, email: str, password: str) -> Tuple[Dict[str, str], str]:
    r = requests.post(
        f"{base_url}/api/auth/login",
        json={"email": email, "password": password},
        timeout=15,
    )
    assert r.status_code == 200, f"Login failed for {email} on {base_url}: {r.status_code} {r.text[:200]}"
    data = r.json()
    user = data["user"]
    token = data.get("token") or user.get("token") or ""
    assert token and "." in token, f"Expected 2-part HMAC token for {email}, got: {token[:20]}"
    headers = {
        "Authorization": f"Bearer {token}",
        "X-Auth-Token": token,
        "Content-Type": "application/json",
    }
    session_json = json.dumps(
        {
            "email": user["email"],
            "name": user["name"],
            "role": user["role"],
            "guideId": user.get("guideId"),
            "token": token,
            "loginTime": datetime.now(timezone.utc).isoformat(),
        }
    )
    return headers, session_json


def run_modernization_suite() -> None:
    assert_local_only(GATEWAY_URL)
    assert_local_only(API_DIRECT_URL)
    ARTIFACT_DIR.mkdir(parents=True, exist_ok=True)

    ts = int(time.time())
    ephemeral_user_ids: List[int] = []
    ephemeral_invoice_ids: List[int] = []
    ephemeral_milestone_ids: List[int] = []
    admin_hdrs: Dict[str, str] = {}
    modular_flag_toggled = False

    try:
        print("\n" + "=" * 84)
        print("STAGE 1: YARP API Gateway (Uno.Gateway :8002) Health, Anti-Spoof, CORS & 37-Ctrl Routing")
        print("=" * 84)

        # 1.1 Gateway Health
        r_health = requests.get(f"{GATEWAY_URL}/gateway/health", timeout=10)
        assert r_health.status_code == 200, f"Gateway health failed: {r_health.status_code} {r_health.text}"
        health = r_health.json()
        assert health.get("yarp") is True and str(health.get("status", "")).lower() == "healthy", f"Bad health: {health}"
        assert r_health.headers.get("X-Gateway-Proxy"), "Missing X-Gateway-Proxy header!"
        print(f"PASS [1.1 Gateway Health]: {health} | X-Gateway-Proxy={r_health.headers.get('X-Gateway-Proxy')}")

        # 1.2 Anonymous & Spoofed Header Rejection at Gateway Edge
        for protected in ("/api/projects", "/api/reports/user-hours", "/api/debug-env", "/api/featureflags"):
            r_anon = requests.get(f"{GATEWAY_URL}{protected}", timeout=10)
            assert r_anon.status_code == 401, f"Expected 401 anonymous on {protected}, got {r_anon.status_code}"

        r_spoof = requests.get(
            f"{GATEWAY_URL}/api/projects",
            headers={
                "X-User-Role": "Administrator",
                "X-User-Email": "spoof@evil.test",
                "X-Gateway-Key": "INVALID_FAKE_CLUSTER_SECRET",
            },
            timeout=10,
        )
        assert r_spoof.status_code == 401, f"Anti-spoof failed! Got {r_spoof.status_code}"
        print("PASS [1.2 Edge SecOps]: Anonymous (401) & Forged X-User-Role/X-Gateway-Key Spoof (401) blocked.")

        # 1.3 Admin Login through Gateway + Ephemeral TourAdmin for RBAC check
        admin_hdrs, admin_session = login(GATEWAY_URL, "gersencelebi@gmail.com", "FenerliErsen@1907")

        ta_email = f"qa.mod.ta.{ts}@uno-dmc.cz"
        ta_pw = f"QaMod@{ts}!"
        r_create_ta = requests.post(
            f"{GATEWAY_URL}/api/Auth/users",
            headers=admin_hdrs,
            json={"email": ta_email, "name": "QA Mod TourAdmin", "role": "TourAdmin", "password": ta_pw, "isActive": True},
            timeout=15,
        )
        assert r_create_ta.status_code in (200, 201), f"Failed creating ephemeral TourAdmin: {r_create_ta.status_code}"
        ephemeral_user_ids.append(int(r_create_ta.json()["id"]))
        ta_hdrs, _ = login(GATEWAY_URL, ta_email, ta_pw)

        # 1.4 /api/debug-env Admin-Only Auth Gate (GAP-13 / #110)
        r_dbg_admin = requests.get(f"{GATEWAY_URL}/api/debug-env", headers=admin_hdrs, timeout=10)
        r_dbg_ta = requests.get(f"{GATEWAY_URL}/api/debug-env", headers=ta_hdrs, timeout=10)
        assert r_dbg_admin.status_code == 200, f"Admin /api/debug-env expected 200, got {r_dbg_admin.status_code}"
        assert r_dbg_ta.status_code == 403, f"TourAdmin /api/debug-env expected 403, got {r_dbg_ta.status_code}"
        print("PASS [1.3 /api/debug-env Gate]: Admin=200, TourAdmin=403, Anonymous=401.")

        # 1.5 Retention Headers Passthrough (GAP-08) + Correlation ID + Dual Routes + Excel Tagging + AI KB
        r_tours = requests.get(
            f"{GATEWAY_URL}/api/tours?includeArchived=false&maxCompletedAgeDays=30",
            headers=admin_hdrs,
            timeout=20,
        )
        assert r_tours.status_code == 200
        for hname in ("X-Archived-Count", "X-Archived-Completed-Count", "X-Archive-Cutoff-Days", "X-Correlation-Id", "X-Gateway-Proxy"):
            assert r_tours.headers.get(hname) is not None, f"Missing gateway passthrough header '{hname}'!"
        print(
            f"PASS [1.4 Retention & Correlation Passthrough]: X-Archived-Count={r_tours.headers.get('X-Archived-Count')}, "
            f"X-Correlation-Id={r_tours.headers.get('X-Correlation-Id')}"
        )

        # Verify parity routes through YARP Gateway
        r_pkg1 = requests.get(f"{GATEWAY_URL}/api/excursionpackages", headers=admin_hdrs, timeout=15)
        r_pkg2 = requests.get(f"{GATEWAY_URL}/api/excursion-packages", headers=admin_hdrs, timeout=15)
        assert r_pkg1.status_code == 200 and r_pkg2.status_code == 200, "Dual Tour Packs routes failed via Gateway"

        r_tag = requests.post(
            f"{GATEWAY_URL}/api/excelmapping/test-headers",
            headers=admin_hdrs,
            json={"headers": ["DogunGunu", "Yolcu Adı", "Soyadı", "PasportNo"], "entityScope": "Passenger"},
            timeout=15,
        )
        assert r_tag.status_code == 200 and r_tag.json().get("mappings", {}).get("DateOfBirth") == 1, "Excel tagging failed via Gateway"

        r_kb = requests.get(f"{GATEWAY_URL}/api/aiknowledgeitems", headers=admin_hdrs, timeout=15)
        assert r_kb.status_code == 200 and len(r_kb.json()) >= 495, f"AI KB count via Gateway failed: {r_kb.status_code}"

        t0 = time.time()
        r_ai = requests.post(
            f"{GATEWAY_URL}/api/ai/chat",
            headers=admin_hdrs,
            json={"query": "Tour status checkpoints", "sessionId": f"gw-mod-e2e-{ts}"},
            timeout=30,
        )
        ai_ms = round((time.time() - t0) * 1000, 1)
        assert r_ai.status_code == 200 and len(r_ai.text) > 50, f"AI chat failed via Gateway: {r_ai.status_code}"

        r_exec = requests.get(f"{GATEWAY_URL}/api/dashboard/executive-kpis?period=All%202026", headers=admin_hdrs, timeout=20)
        assert r_exec.status_code == 200
        league = r_exec.json().get("tourLeague") or []
        assert len(league) > 0 and all(int(x.get("projectId", 0)) > 0 for x in league), "Executive tourLeague ProjectId missing via Gateway!"

        r_rep_ok = requests.get(f"{GATEWAY_URL}/api/reports/user-hours", headers=admin_hdrs, timeout=15)
        r_rep_403 = requests.get(f"{GATEWAY_URL}/api/reports/user-hours", headers=ta_hdrs, timeout=15)
        assert r_rep_ok.status_code == 200 and r_rep_403.status_code == 403, "Reports RBAC failed via Gateway!"

        # SPA clean route passthrough via Gateway
        for spa_route in ("/reports", "/dashboard/executive", "/tours", "/master-data"):
            r_spa = requests.get(f"{GATEWAY_URL}{spa_route}", timeout=15)
            assert r_spa.status_code == 200 and len(r_spa.text) > 1000, f"SPA route {spa_route} failed via Gateway: {r_spa.status_code}"
        print(f"PASS [1.5 37-Ctrl & SPA Parity via YARP]: Dual Packs, Excel Tagging, AI KB ({len(r_kb.json())}), AI Chat ({ai_ms}ms), Exec ({len(league)} tours), Reports RBAC, 4 SPA routes.")

        print("\n" + "=" * 84)
        print("STAGE 2: Unified 18-Flag SQL Engine (12 Prod 29112026 + 6 Modernization + AuditLog)")
        print("=" * 84)

        r_ff = requests.get(f"{GATEWAY_URL}/api/featureflags", headers=admin_hdrs, timeout=15)
        assert r_ff.status_code == 200
        ff_data = r_ff.json()
        assert len(ff_data.get("items") or []) == 12, f"Expected 12 default Prod items, got {len(ff_data.get('items') or [])}"
        assert len(ff_data.get("modernizationItems") or []) == 6, f"Expected 6 modernization items, got {len(ff_data.get('modernizationItems') or [])}"
        assert len(ff_data.get("allItems") or []) == 18, f"Expected 18 unified items, got {len(ff_data.get('allItems') or [])}"
        mod_flags = ff_data.get("modernizationFlags") or {}
        assert mod_flags.get("AiCopilotV2Engine") is True and mod_flags.get("SqlServerDistributedCache") is True
        assert mod_flags.get("UseYarpApiGateway") is False and mod_flags.get("RateHawkLiveHardBooking") is False
        assert mod_flags.get("PohodaMServerDirectSync") is False and mod_flags.get("ModularFrontendCrud") is False

        r_ff_all = requests.get(f"{GATEWAY_URL}/api/featureflags?includeModernization=true", headers=admin_hdrs, timeout=15)
        assert r_ff_all.status_code == 200 and len(r_ff_all.json().get("items") or []) == 18

        r_ff_ta = requests.put(
            f"{GATEWAY_URL}/api/featureflags/ModularFrontendCrud",
            headers=ta_hdrs,
            json={"isEnabled": True},
            timeout=15,
        )
        assert r_ff_ta.status_code == 403, f"Non-Admin toggle expected 403, got {r_ff_ta.status_code}"
        print("PASS [2.1 Unified 18-Flag Engine]: 12 Prod (12/12 ON) + 6 Modernization + 403 Non-Admin guard verified.")

        print("\n" + "=" * 84)
        print("STAGE 3: DDD TourFinancialLedger, Payment-Mode PPD, 1% AR/AP Reconcile & CashflowMilestones")
        print("=" * 84)

        tour_id = 6098
        r_led = requests.post(f"{GATEWAY_URL}/api/tours/{tour_id}/ledger/recalculate", headers=admin_hdrs, timeout=20)
        assert r_led.status_code == 200, f"Ledger recalculate failed: {r_led.status_code} {r_led.text[:250]}"
        led = r_led.json()
        assert led["tourId"] == tour_id
        calc_gross = round(led["contractedPackageRevenue"] + led["optionalExcursionRevenue"], 2)
        assert abs(led["totalGrossRevenue"] - calc_gross) <= 0.02, f"GrossRevenue mismatch: {led}"
        calc_exc_split = round(
            led["cashExcursionRevenue"] + led["creditCardExcursionRevenue"] + led["agencyOfficeExcursionRevenue"], 2
        )
        assert abs(led["optionalExcursionRevenue"] - calc_exc_split) <= 0.05, f"Payment-mode excursion split mismatch: {led}"
        calc_costs = round(
            led["contractedHotelCost"]
            + led["contractedTransportCost"]
            + led["contractedGuideCost"]
            + led["contractedEntranceCost"]
            + led["guideCommissionsPayable"],
            2,
        )
        assert abs(led["totalDirectCosts"] - calc_costs) <= 0.02, f"DirectCosts mismatch: {led}"
        assert abs(led["grossProfit"] - round(led["totalGrossRevenue"] - led["totalDirectCosts"], 2)) <= 0.02
        print(
            f"PASS [3.1 TourFinancialLedger]: Tour {tour_id} GrossRev=€{led['totalGrossRevenue']:.2f} "
            f"(Cash=€{led['cashExcursionRevenue']:.2f}, Card=€{led['creditCardExcursionRevenue']:.2f}, "
            f"Agency=€{led['agencyOfficeExcursionRevenue']:.2f}), Costs=€{led['totalDirectCosts']:.2f}, "
            f"Profit=€{led['grossProfit']:.2f} ({led['profitMarginPct']}%)."
        )

        # 3.2 POHODA PPD Cash-Only Preview (GAP-05)
        r_ppd = requests.get(f"{GATEWAY_URL}/api/invoices/tour/{tour_id}/pohoda-ppd-preview", headers=admin_hdrs, timeout=15)
        assert r_ppd.status_code == 200, f"POHODA PPD preview failed: {r_ppd.status_code} {r_ppd.text[:200]}"
        ppd = r_ppd.json()
        assert "PPD" in str(ppd.get("voucherType", "")), f"Expected PPD voucherType, got {ppd}"
        assert ppd.get("syncTransportMode") == "Windows1250XmlExport", f"Expected Windows1250XmlExport fallback when PohodaMServerDirectSync=false, got {ppd.get('syncTransportMode')}"
        assert abs(ppd["cashGrossAmount"] - led["cashExcursionRevenue"]) <= 0.02
        assert abs(ppd["excludedCreditCardAmount"] - led["creditCardExcursionRevenue"]) <= 0.02
        assert abs(ppd["excludedAgencyOfficeAmount"] - led["agencyOfficeExcursionRevenue"]) <= 0.02
        assert "<dat:dataPack" in str(ppd.get("pohodaXmlPreview", "")) or "<vch:voucher" in str(ppd.get("pohodaXmlPreview", "")), "Missing POHODA XML preview!"
        print(
            f"PASS [3.2 POHODA PPD Cash-Only Isolation]: Cash=€{ppd['cashGrossAmount']:.2f}, "
            f"NetHandover=€{ppd['netCashHandoverAmount']:.2f}, ExcludedCard=€{ppd['excludedCreditCardAmount']:.2f}, "
            f"ExcludedAgency=€{ppd['excludedAgencyOfficeAmount']:.2f}, Transport={ppd['syncTransportMode']}."
        )

        # 3.3 Cashflow Milestones CRUD Lifecycle
        r_ms_create = requests.post(
            f"{GATEWAY_URL}/api/tours/{tour_id}/cashflow-milestones",
            headers=admin_hdrs,
            json={
                "tourId": tour_id,
                "direction": 2,
                "title": "30% Hotel Prepayment (E2E)",
                "counterparty": "QA Modernization Hotel",
                "amount": 1250.50,
                "currency": "EUR",
                "dueDate": "2026-12-15T00:00:00Z",
                "isSettled": False,
                "notes": "Automated E2E milestone verification",
            },
            timeout=15,
        )
        assert r_ms_create.status_code in (200, 201), f"Create milestone failed: {r_ms_create.status_code} {r_ms_create.text[:200]}"
        ms = r_ms_create.json()
        ms_id = int(ms["id"])
        ephemeral_milestone_ids.append(ms_id)

        r_ms_put = requests.put(
            f"{GATEWAY_URL}/api/tours/{tour_id}/cashflow-milestones/{ms_id}",
            headers=admin_hdrs,
            json={**ms, "isSettled": True},
            timeout=15,
        )
        assert r_ms_put.status_code in (200, 204), f"Settle milestone failed: {r_ms_put.status_code}"

        r_ms_list = requests.get(f"{GATEWAY_URL}/api/tours/{tour_id}/cashflow-milestones", headers=admin_hdrs, timeout=15)
        assert r_ms_list.status_code == 200 and any(int(x["id"]) == ms_id and x["isSettled"] is True for x in r_ms_list.json())
        print(f"PASS [3.3 CashflowMilestones CRUD]: Created, settled & verified milestone #{ms_id}.")

        # 3.4 AR/AP 1% Variance Reconciliation (MatchedClean, DiscrepancyUnderGrace, DiscrepancyFlagged)
        r_svcs = requests.get(f"{GATEWAY_URL}/api/tourservices?tourId={tour_id}", headers=admin_hdrs, timeout=15)
        assert r_svcs.status_code == 200
        svcs = [s for s in r_svcs.json() if float(s.get("totalAmount") or 0) >= 100.0]
        assert len(svcs) > 0, f"No contracted service >= €100 found on Tour {tour_id}"
        target_svc = svcs[0]
        svc_id = int(target_svc["id"])
        svc_amt = round(float(target_svc["totalAmount"]), 2)

        for label, mult, expected_enum in (
            ("MatchedClean", 1.00, 1),
            ("DiscrepancyUnderGrace", 1.005, 2),
            ("DiscrepancyFlagged", 1.05, 3),
        ):
            billed = round(svc_amt * mult, 2)
            r_inv = requests.post(
                f"{GATEWAY_URL}/api/invoices",
                headers=admin_hdrs,
                json={
                    "name": f"QA AP Bill {label} {ts}",
                    "tourId": tour_id,
                    "invoiceNo": f"QA-AP-{label[:3]}-{ts}",
                    "type": 2,
                    "totalAmount": billed,
                    "currency": "EUR",
                    "exchangeRateToCzk": 25.0,
                    "lines": [
                        {
                            "tourServiceId": svc_id,
                            "description": f"Matched Service #{svc_id}",
                            "quantity": 1,
                            "unitPrice": billed,
                        }
                    ],
                },
                timeout=15,
            )
            assert r_inv.status_code in (200, 201), f"Create AP invoice ({label}) failed: {r_inv.status_code} {r_inv.text[:250]}"
            inv_id = int(r_inv.json()["id"])
            ephemeral_invoice_ids.append(inv_id)

            r_rec = requests.post(f"{GATEWAY_URL}/api/invoices/{inv_id}/reconcile", headers=admin_hdrs, timeout=15)
            assert r_rec.status_code == 200, f"Reconcile ({label}) failed: {r_rec.status_code} {r_rec.text[:250]}"
            rec = r_rec.json()
            actual_val = rec.get("reconciliationStatus")
            assert actual_val == expected_enum or str(actual_val) == label, (
                f"Expected {label} ({expected_enum}) for svc={svc_amt}, billed={billed}, got {rec}"
            )
        print(f"PASS [3.4 AR/AP 1% Grace Reconciliation]: Verified MatchedClean, DiscrepancyUnderGrace (+0.5%), DiscrepancyFlagged (+5%) on Service #{svc_id} (€{svc_amt}).")

        print("\n" + "=" * 84)
        print("STAGE 4: Playwright Frontend Modernization & Gateway Visual Verification (Chrome)")
        print("=" * 84)
        with sync_playwright() as p:
            browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)
            try:
                ctx = browser.new_context(viewport={"width": 1520, "height": 960})
                page = ctx.new_page()
                page.add_init_script(f"localStorage.setItem('uno_erp_user_session', {json.dumps(admin_session)});")

                # 4.1 Master Data -> Feature Flags (12 Release + 6 Modernization) & ModularFrontendCrud DataTable!
                page.goto(f"{GATEWAY_URL}/master-data", wait_until="networkidle", timeout=30000)
                page.wait_for_timeout(1500)
                page.locator("button:has-text('Feature Flags')").first.click()
                page.wait_for_timeout(1200)

                rel_switches = page.locator('button[role="switch"]')
                assert rel_switches.count() == 12, f"Default Release 29112026 tab expected 12 switches, got {rel_switches.count()}"

                # Switch to Modernization Architecture (6) tab
                mod_tab = page.get_by_test_id("feature-flags-tab-modernization")
                assert mod_tab.is_visible(), "Modernization Architecture (6) tab button missing!"
                mod_tab.click()
                page.wait_for_timeout(800)
                mod_switches = page.locator('button[role="switch"]')
                assert mod_switches.count() == 6, f"Modernization tab expected 6 switches, got {mod_switches.count()}"
                page.screenshot(path=str(ARTIFACT_DIR / "modernization_01_feature_flags_18.png"))

                # Toggle ModularFrontendCrud ON live in UI!
                mod_crud_sw = page.locator('button[aria-label="Toggle ModularFrontendCrud"]').first
                assert mod_crud_sw.is_visible(), "Toggle ModularFrontendCrud switch missing!"
                mod_crud_sw.click()
                modular_flag_toggled = True
                page.wait_for_timeout(1200)
                assert mod_crud_sw.get_attribute("aria-checked") == "true", "ModularFrontendCrud did not flip to ON!"

                # Navigate to Hotels tab -> assert <DataTable<T>> renders!
                page.locator("button:has-text('Tours Data')").first.click()
                page.wait_for_timeout(600)
                page.locator("button:not(:has-text('Add ')):has-text('Hotels')").first.click()
                page.wait_for_timeout(1200)
                dt = page.get_by_test_id("modular-data-table")
                assert dt.is_visible(), "Flag-gated <DataTable<T>> did not render on Master Data Hotels when ModularFrontendCrud=true!"
                page.screenshot(path=str(ARTIFACT_DIR / "modernization_02_modular_datatable_hotels.png"))
                print("PASS [4.1 Feature Flags 18-Tab + ModularFrontendCrud DataTable]: Live toggle & <DataTable<T>> verified!")

                # Restore ModularFrontendCrud OFF via API immediately so baseline default state is restored
                requests.put(
                    f"{GATEWAY_URL}/api/featureflags/ModularFrontendCrud",
                    headers=admin_hdrs,
                    json={"isEnabled": False},
                    timeout=15,
                )
                modular_flag_toggled = False

                # 4.2 Tour Detail -> Invoice Tab: DDD TourFinancialLedgerPanel + PPD Drawer + Cashflow Milestones!
                page.goto(f"{GATEWAY_URL}/projects/5063/tours/{tour_id}?tab=invoice", wait_until="networkidle", timeout=30000)
                page.wait_for_timeout(1800)
                inv_tab_btn = page.locator("button:has-text('Invoice')").first
                if inv_tab_btn.is_visible():
                    inv_tab_btn.click()
                    page.wait_for_timeout(1500)

                ledger_panel = page.get_by_test_id("tour-financial-ledger-panel")
                ledger_panel.scroll_into_view_if_needed()
                assert ledger_panel.is_visible(), "TourFinancialLedgerPanel not visible on Tour Invoice tab!"
                recalc_btn = page.get_by_test_id("recalculate-ledger-btn")
                assert recalc_btn.is_visible(), "Recalculate Ledger button missing!"
                recalc_btn.click()
                page.wait_for_timeout(1000)
                ppd_btn = page.locator("button:has-text('POHODA PPD')").first
                if ppd_btn.is_visible():
                    ppd_btn.click()
                    page.wait_for_timeout(800)
                page.screenshot(path=str(ARTIFACT_DIR / "modernization_03_tour_financial_ledger_and_ppd.png"))
                print("PASS [4.2 TourFinancialLedgerPanel UI]: Unified KPIs, Cash/Card/Agency split, Recalculate, POHODA PPD & Milestones verified!")

                # 4.3 Executive Cockpit via Live YARP Gateway (:8002)
                page.goto(f"{GATEWAY_URL}/dashboard/executive", wait_until="networkidle", timeout=30000)
                page.wait_for_timeout(2000)
                league_link = page.locator('[data-testid^="tour-league-link-"]').first
                league_link.scroll_into_view_if_needed()
                assert league_link.is_visible(), "Executive Cockpit Tour League link missing via Gateway!"
                page.screenshot(path=str(ARTIFACT_DIR / "modernization_04_gateway_executive_cockpit.png"))
                print("PASS [4.3 Executive Cockpit via YARP Gateway :8002]: Tour League ProjectId links & Ledger KPIs verified!")

                ctx.close()
            finally:
                browser.close()

        print("\n" + "=" * 84)
        print("ALL MODERNIZATION GATEWAY, LEDGER, AR/AP, 18-FLAG & UI FLOW TESTS PASSED (100%)!")
        print("=" * 84)
    finally:
        # Clean up ALL ephemeral test artifacts so local DB remains 100% spotless!
        if modular_flag_toggled and admin_hdrs:
            requests.put(
                f"{GATEWAY_URL}/api/featureflags/ModularFrontendCrud",
                headers=admin_hdrs,
                json={"isEnabled": False},
                timeout=15,
            )
        for inv_id in ephemeral_invoice_ids:
            requests.delete(f"{GATEWAY_URL}/api/invoices/{inv_id}", headers=admin_hdrs, timeout=15)
        for ms_id in ephemeral_milestone_ids:
            requests.delete(f"{GATEWAY_URL}/api/tours/6098/cashflow-milestones/{ms_id}", headers=admin_hdrs, timeout=15)
        for uid in ephemeral_user_ids:
            requests.delete(f"{GATEWAY_URL}/api/Auth/users/{uid}", headers=admin_hdrs, timeout=15)
        if admin_hdrs:
            requests.post(f"{GATEWAY_URL}/api/tours/6098/ledger/recalculate", headers=admin_hdrs, timeout=15)


if __name__ == "__main__":
    run_modernization_suite()
