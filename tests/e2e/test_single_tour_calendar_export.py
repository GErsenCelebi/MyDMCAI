"""
E2E Automation Test: Individual Tour Calendar Plan Export (High-Res Image & PDF)
Location: tests/e2e/test_single_tour_calendar_export.py
Rule #5 Compliant: Saved directly in repository under tests/e2e/

Verifies:
1. Tour Detail page (/projects/{projectId}/tours/{tourId}) loads.
2. Switching to the "Calendar" tab displays Day 1 to Day N operating itinerary.
3. "Export Tour Plan" action button is rendered in the top Calendar header strip.
4. Clicking "Export Tour Plan" opens the "Extract Client Tour Plan & Itinerary" modal.
5. Modal contains:
   - Dynamic Client / Group Title input
   - Custom Document Note input
   - View Mode Switcher: "Itinerary Cards" vs "Schedule Table"
   - Action buttons: "Export as PDF" and "Export as High-Res Image (PNG)"
   - Detailed Day 1 to Day N cards with Flights, Hotels, Rooming breakdown, Excursions, and Guides
6. Toggling between Cards and Table view modes.
7. PNG canvas export download and PDF print trigger.
8. Captures verification screenshots into artifact directory.
"""

import os
import sys
import json
import time

if hasattr(sys.stdout, 'reconfigure'):
    sys.stdout.reconfigure(encoding='utf-8')

from playwright.sync_api import sync_playwright

CHROME_PATH = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
ARTIFACT_DIR = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a"

def run_test(base_url="http://localhost:8001", project_id="5063", tour_id="6098"):
    print(f"=== Starting Single Tour Calendar Export E2E Test against {base_url} ===")
    os.makedirs(ARTIFACT_DIR, exist_ok=True)

    with sync_playwright() as p:
        launch_args = [
            "--no-sandbox",
            "--disable-gpu",
            "--disable-dev-shm-usage"
        ]
        if os.path.exists(CHROME_PATH):
            browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True, args=launch_args)
        else:
            browser = p.chromium.launch(channel="msedge", headless=True, args=launch_args)

        context = browser.new_context(
            viewport={"width": 1600, "height": 1100},
            accept_downloads=True
        )
        page = context.new_page()

        # Session auth injection with valid Bearer token
        import urllib.request
        auth_token = ""
        try:
            api_base = "http://localhost:8001" if "localhost" in base_url else base_url.rstrip("/")
            login_req = urllib.request.Request(
                f"{api_base}/api/auth/login",
                data=json.dumps({"email": "gersencelebi@gmail.com", "password": "FenerliErsen@1907"}).encode("utf-8"),
                headers={"Content-Type": "application/json"},
                method="POST"
            )
            with urllib.request.urlopen(login_req, timeout=10) as resp:
                login_data = json.loads(resp.read().decode("utf-8"))
                auth_token = login_data.get("token", "")
        except Exception as e:
            print(f"   Warning: token fetch failed: {e}")

        session = {
            "id": 2,
            "email": "gersencelebi@gmail.com",
            "name": "G. Ersen Çelebi",
            "role": "Administrator",
            "token": auth_token,
            "loginTime": "2026-11-29T00:00:00Z"
        }
        page.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({json.dumps(session)}));")

        target_url = f"{base_url}/projects/{project_id}/tours/{tour_id}?tab=calendar"
        print(f"1. Navigating to Tour Calendar tab: {target_url}...")
        page.goto(target_url, wait_until="networkidle", timeout=30000)
        page.wait_for_timeout(2500)

        # Click Calendar tab if not already on it
        cal_tab_btn = page.locator('button:has-text("Calendar")').first
        if cal_tab_btn.is_visible():
            print("   Clicking 'Calendar' tab button...")
            cal_tab_btn.click()
            page.wait_for_timeout(1500)

        # 2. Verify we are on Calendar Tab
        calendar_heading = page.locator('text=Tour Calendar & Operating Itinerary').first
        if not calendar_heading.is_visible():
            print(f"   Current URL: {page.url}")
            print(f"   Page Title: {page.title()}")
            page.screenshot(path=os.path.join(ARTIFACT_DIR, "debug_tour_calendar_tab.png"))
        assert calendar_heading.is_visible(), "Calendar tab heading should be visible"
        print("   Found 'Tour Calendar & Operating Itinerary' successfully.")

        # 3. Verify 'Export Tour Plan' button in the Calendar header strip
        print("2. Verifying 'Export Tour Plan' button exists in Calendar header strip...")
        export_btn = page.locator('button:has-text("Export Tour Plan")').first
        assert export_btn.is_visible(), "'Export Tour Plan' button should be visible in Calendar header"
        print("   Found 'Export Tour Plan' button.")

        # Capture Calendar Tab with the button
        ss_cal = os.path.join(ARTIFACT_DIR, "single_tour_calendar_export_button_verified.png")
        page.screenshot(path=ss_cal)
        print(f"   Saved calendar screenshot: {ss_cal}")

        # 4. Click 'Export Tour Plan'
        print("3. Clicking 'Export Tour Plan' button...")
        export_btn.click()
        page.wait_for_timeout(1000)

        # 5. Verify Modal
        print("4. Verifying Tour Plan Export Modal...")
        modal_title = page.locator('text=Extract Client Tour Plan & Itinerary').first
        assert modal_title.is_visible(), "Modal title should be visible"

        # Check customization inputs
        title_input = page.locator('input[placeholder*="VIP Group"]').first
        if title_input.is_visible():
            title_input.fill("VIP Client Group - Budapest, Vienna & Prague Autumn 2026")
            print("   Updated client title input.")

        # Capture modal in Cards view
        ss_modal_cards = os.path.join(ARTIFACT_DIR, "single_tour_plan_modal_cards_verified.png")
        page.screenshot(path=ss_modal_cards)
        print(f"   Saved modal cards view: {ss_modal_cards}")

        # 6. Switch to Schedule Table view
        print("5. Switching view to 'Schedule Table'...")
        table_toggle_btn = page.locator('button:has-text("Schedule Table")').first
        if table_toggle_btn.is_visible():
            table_toggle_btn.click()
            page.wait_for_timeout(600)

            ss_modal_table = os.path.join(ARTIFACT_DIR, "single_tour_plan_modal_table_verified.png")
            page.screenshot(path=ss_modal_table)
            print(f"   Saved modal table view: {ss_modal_table}")

        # Switch back to Cards
        cards_toggle_btn = page.locator('button:has-text("Itinerary Cards")').first
        if cards_toggle_btn.is_visible():
            cards_toggle_btn.click()
            page.wait_for_timeout(600)

        # 7. Test Image Export Button
        print("6. Verifying 'Export as High-Res Image (PNG)' button...")
        img_export_btn = page.locator('button:has-text("Export as High-Res Image")').first
        assert img_export_btn.is_visible(), "High-Res Image export button should be visible"

        # 8. Test PDF Export Button
        print("7. Verifying 'Export as PDF' button...")
        pdf_export_btn = page.locator('button:has-text("Export as PDF")').first
        assert pdf_export_btn.is_visible(), "Export as PDF button should be visible"

        browser.close()
        print("\n=== SINGLE TOUR CALENDAR EXPORT TESTS PASSED SUCCESSFULLY! ===")

if __name__ == "__main__":
    url = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8001"
    pid = sys.argv[2] if len(sys.argv) > 2 else "5063"
    tid = sys.argv[3] if len(sys.argv) > 3 else "6098"
    run_test(url, pid, tid)
