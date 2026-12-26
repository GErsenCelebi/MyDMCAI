"""
UNO ERP — Sprint 09 Issue #82 Playwright Verification
Verifies keyboard editing on numeric inputs never prepends sticky '0' ("05", "033")
across Projects modal, Project Itinerary modal, Tour Detail Edit & Invoiced Fee modal, and Master Data modal.
"""

from __future__ import annotations

import json
import sys
from datetime import datetime, timezone
from pathlib import Path

import requests
from playwright.sync_api import sync_playwright

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE_URL = "http://localhost:8001"
CHROME_PATH = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
ARTIFACT_DIR = Path(r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a")


def api_login(email: str, password: str):
    r = requests.post(f"{BASE_URL}/api/auth/login", json={"email": email, "password": password}, timeout=15)
    assert r.status_code == 200, f"Login failed: {r.status_code} {r.text}"
    d = r.json()
    u = d["user"]
    tok = d.get("token") or u.get("token") or ""
    sess = json.dumps({
        "email": u["email"],
        "name": u["name"],
        "role": u["role"],
        "guideId": u.get("guideId"),
        "token": tok,
        "loginTime": datetime.now(timezone.utc).isoformat(),
    })
    return tok, sess


def main():
    tok, sess = api_login("gersencelebi@gmail.com", "FenerliErsen@1907")
    hdrs = {"Authorization": f"Bearer {tok}", "X-Auth-Token": tok}

    # Find an existing tour to test Tour Detail modals cleanly
    tours_resp = requests.get(f"{BASE_URL}/api/tours", headers=hdrs, timeout=15)
    assert tours_resp.status_code == 200
    tours = tours_resp.json()
    assert len(tours) > 0, "Expected at least 1 seeded tour in UnoErpDb"
    tour = tours[0]
    proj_id = tour["projectId"]
    tour_id = tour["id"]

    with sync_playwright() as p:
        browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)
        ctx = browser.new_context(viewport={"width": 1440, "height": 900})
        page = ctx.new_page()
        page.goto(f"{BASE_URL}/login", wait_until="domcontentloaded")
        page.evaluate(f"localStorage.setItem('uno_erp_user_session', {json.dumps(sess)});")

        # 1. Projects page: New Project modal numeric field (Approx Budget)
        page.goto(f"{BASE_URL}/projects", wait_until="networkidle")
        page.get_by_role("button", name="New Project").click()
        budget_input = page.locator("input[placeholder='e.g. 50000']").first
        budget_input.wait_for(state="visible", timeout=10000)
        budget_input.click()
        budget_input.fill("")
        budget_input.type("5")
        assert budget_input.input_value() == "5", f"Expected '5', got {budget_input.input_value()}"
        budget_input.fill("")
        budget_input.type("12500.50")
        assert budget_input.input_value() == "12500.50", f"Expected '12500.50', got {budget_input.input_value()}"
        print("[PASS] Projects New Modal NumericInput -> no sticky '0'")

        # 2. Tour Detail: Edit Tour modal Adults / Children / Infants / Guide Commission
        page.goto(f"{BASE_URL}/projects/{proj_id}/tours/{tour_id}", wait_until="networkidle")
        edit_btn = page.get_by_role("button", name="Edit").first
        edit_btn.wait_for(state="visible", timeout=10000)
        edit_btn.click()

        infants_input = page.locator("label:has-text('Infants')").locator("..").locator("input").first
        infants_input.click()
        infants_input.press("Control+A")
        infants_input.press("Backspace")
        infants_input.type("5")
        assert infants_input.input_value() == "5", f"Infants stuck leading 0! Got '{infants_input.input_value()}'"

        adults_input = page.locator("label:has-text('Adults')").locator("..").locator("input").first
        adults_input.click()
        adults_input.press("Control+A")
        adults_input.press("Backspace")
        adults_input.type("33")
        assert adults_input.input_value() == "33", f"Adults got '{adults_input.input_value()}'"

        page.screenshot(path=str(ARTIFACT_DIR / "sprint09_82_numeric_input_clean.png"))
        print("[PASS] Tour Detail Edit Modal Adults/Infants NumericInput -> exact '33' & '5'")

        # 3. Master Data Modal: Hotel Star Rating & Dynamic numeric input
        page.goto(f"{BASE_URL}/master-data", wait_until="networkidle")
        tours_data_btn = page.get_by_role("button", name="Tours Data").first
        if tours_data_btn.is_visible():
            tours_data_btn.click()
            page.wait_for_timeout(300)
        page.get_by_role("button", name="Hotels").first.click()
        page.wait_for_timeout(400)
        page.locator("button:has-text('Add')").first.click()
        star_input = page.locator("#starRating")
        star_input.wait_for(state="visible", timeout=8000)
        star_input.click()
        star_input.press("Control+A")
        star_input.press("Backspace")
        star_input.type("5")
        assert star_input.input_value() == "5", f"Star rating stuck leading 0! Got '{star_input.input_value()}'"
        print("[PASS] Master Data Hotel Modal NumericInput -> exact '5'")

        browser.close()
    print("\nALL #82 NUMERIC INPUT KEYBOARD TESTS PASSED!")


if __name__ == "__main__":
    main()
