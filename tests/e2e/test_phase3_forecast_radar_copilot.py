"""
UNO ERP — Sprint 12 Phase 3 FX, R6 Calendar, R7 Rolling Forecast/Deficit Radar & @01-AI_team CashFlowCopilot E2E (#136, #147-#149, #154-#155)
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
    assert r.status_code == 200, f"Login failed {email}: {r.status_code} {r.text}"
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
    admin_hdrs, _ = login(API_URL, "gersencelebi@gmail.com", "FenerliErsen@1907")
    acct_hdrs, acct_sess = login(GW_URL, "accountant@uno-dmc.cz", "FenerliAccountant@1907")
    mgr_hdrs, _ = login(GW_URL, "deniz.evren@uno-dmc.cz", "FenerliDeniz@1907")
    guide_hdrs, _ = login(API_URL, "guideersen@uno-dmc.cz", "Guide123")

    try:
        # 1. FX Rate Snapshots & Manual Override via Gateway (:8002)
        r_fx = requests.get(f"{GW_URL}/api/cashflow/fx-rates", headers=acct_hdrs, timeout=15)
        assert r_fx.status_code == 200 and len(r_fx.json()) >= 4
        r_fx_up = requests.post(
            f"{GW_URL}/api/cashflow/fx-rates",
            headers=acct_hdrs,
            json={"baseCurrency": "EUR", "quoteCurrency": "CZK", "rate": 25.00, "source": "ManualOverride"},
            timeout=15,
        )
        assert r_fx_up.status_code == 200
        print("[PASS] 1. FX Snapshots & Override verified via Gateway")

        # 2. R6 Liquidity Calendar (daily/weekly/monthly) + R7 Rolling Forecast (30/60/90/180/365d) + XLSX
        for gran in ["daily", "weekly", "monthly"]:
            r_cal = requests.get(f"{GW_URL}/api/reports/liquidity-calendar?granularity={gran}", headers=acct_hdrs, timeout=15)
            assert r_cal.status_code == 200 and len(r_cal.json()["buckets"]) > 0
            b = r_cal.json()["buckets"]
            for i in range(1, len(b)):
                assert abs(b[i]["openingBalanceEur"] - b[i - 1]["closingBalanceEur"]) < 0.02

        for h in [30, 60, 90, 180, 365]:
            r_fc = requests.get(f"{GW_URL}/api/reports/rolling-forecast?horizonDays={h}", headers=acct_hdrs, timeout=15)
            assert r_fc.status_code == 200 and r_fc.json()["horizonDays"] == h

        # Proposal probability toggle impact
        fc_0 = requests.get(f"{GW_URL}/api/reports/rolling-forecast?horizonDays=180&includeProposals=false&proposalProbabilityPct=0", headers=acct_hdrs, timeout=15).json()
        fc_80 = requests.get(f"{GW_URL}/api/reports/rolling-forecast?horizonDays=180&includeProposals=true&proposalProbabilityPct=80", headers=acct_hdrs, timeout=15).json()
        assert fc_80["projectedEndingLiquidityEur"] >= fc_0["projectedEndingLiquidityEur"]

        for exp_url in [f"{GW_URL}/api/reports/liquidity-calendar/export", f"{GW_URL}/api/reports/rolling-forecast/export"]:
            r_x = requests.get(exp_url, headers=acct_hdrs, timeout=20)
            assert r_x.status_code == 200
            with zipfile.ZipFile(io.BytesIO(r_x.content)) as zf:
                assert "xl/workbook.xml" in zf.namelist()
        print("[PASS] 2. R6 Liquidity Calendar, R7 30-365d Rolling Forecast & XLSX Exports verified")

        # 3. @01-AI_team Multilingual CashFlowCopilot + Proactive Digest + R1-R8 Recommender + Zero-Leakage RBAC + 60-item KB
        for lang, prompt in [
            ("en", "Analyze 90-day deficit radar forecast"),
            ("tr", "Nakit akışı ve hazine likidite durumu nedir?"),
            ("cs", "Jaká je likvidita a pokladna na 90 dní?"),
            ("de", "Wie ist die Liquidität und Cashflow Prognose?"),
        ]:
            rc = requests.post(f"{GW_URL}/api/ai/cashflow/query", headers=acct_hdrs, json={"query": prompt}, timeout=15)
            assert rc.status_code == 200 and rc.json()["allowed"] is True and rc.json()["language"] == lang, f"{lang}: {rc.text}"

        # Also test /api/ai/chat direct cashflow intent hook
        r_chat = requests.post(f"{GW_URL}/api/ai/chat", headers=acct_hdrs, json={"query": "Show 90-day deficit radar and R7 report"}, timeout=15)
        assert r_chat.status_code == 200 and r_chat.json()["mode"] == "CashFlow-FinOps-Copilot"

        # Manager Payroll Zero-Leak & Guide/TourAdmin RBAC block
        r_mgr_q = requests.post(f"{GW_URL}/api/ai/cashflow/query", headers=mgr_hdrs, json={"query": "Show all individual employee payroll salaries including Jan Novak"}, timeout=15)
        assert r_mgr_q.status_code == 200 and "Novak" not in r_mgr_q.json()["answerMarkdown"]

        r_guide_q = requests.post(f"{API_URL}/api/ai/cashflow/query", headers=guide_hdrs, json={"query": "Show company liquidity and bank balance"}, timeout=15)
        assert r_guide_q.status_code == 200 and r_guide_q.json()["allowed"] is False

        r_dig = requests.get(f"{GW_URL}/api/ai/cashflow/digest?route=/finance", headers=acct_hdrs, timeout=15)
        assert r_dig.status_code == 200 and len(r_dig.json()["cards"]) >= 1

        kb_items = requests.get(f"{API_URL}/api/aiknowledgeitems", headers=admin_hdrs, timeout=20).json()
        cf_kb = [k for k in kb_items if k.get("category") == "CashFlowTreasury"]
        assert len(cf_kb) >= 60, f"Expected >= 60 CashFlowTreasury KB items, found {len(cf_kb)}"
        print(f"[PASS] 3. @01-AI_team Copilot EN/TR/CZ/DE, RBAC Zero-Leakage, Digest & {len(cf_kb)} CashFlow KB items verified")

        # 4. Playwright UI Verification on /reports R6 & R7 + /finance Forecast tab
        with sync_playwright() as p:
            browser = p.chromium.launch(headless=True, executable_path=CHROME_PATH, args=["--no-sandbox"])
            try:
                ctx = browser.new_context(viewport={"width": 1440, "height": 900}, ignore_https_errors=True)
                page = ctx.new_page()
                page.goto(f"{GW_URL}/login", wait_until="domcontentloaded")
                page.evaluate(f"localStorage.setItem('uno_erp_user_session', {json.dumps(acct_sess)});")

                page.goto(f"{GW_URL}/reports", wait_until="networkidle", timeout=30000)
                page.get_by_test_id("report-tab-liquidity-calendar").click()
                page.get_by_test_id("report-panel-r6").wait_for(state="visible", timeout=15000)
                page.wait_for_timeout(800)
                page.get_by_test_id("calendar-granularity-monthly").click()
                page.wait_for_timeout(800)
                page.screenshot(path=str(ARTIFACT_DIR / "sprint12_r6_calendar.png"))

                page.get_by_test_id("report-tab-rolling-forecast").click()
                page.get_by_test_id("report-panel-r7").wait_for(state="visible", timeout=15000)
                page.wait_for_timeout(800)
                page.get_by_test_id("forecast-horizon-180").click()
                page.wait_for_timeout(900)
                page.get_by_test_id("deficit-early-warning-radar").wait_for(state="visible", timeout=10000)
                page.screenshot(path=str(ARTIFACT_DIR / "sprint12_r7_forecast_radar.png"))
                ctx.close()
            finally:
                browser.close()

        print("[PASS] 4. Playwright UI R6 Calendar & R7 Forecast/Radar verified cleanly")
        print("\nALL SPRINT 12 #149/#154/#155 E2E TESTS PASSED!")
    except Exception:
        raise


if __name__ == "__main__":
    main()
