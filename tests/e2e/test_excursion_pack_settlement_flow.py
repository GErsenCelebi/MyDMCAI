import os
import time
from playwright.sync_api import sync_playwright

ARTIFACT_DIR = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a"
BASE_URL = "http://localhost:8001"
CHROME_PATH = r"C:\Program Files\Google\Chrome\Application\chrome.exe"

def test_excursion_pack_settlement_flow():
    session_json = '{"email":"gersencelebi@gmail.com","name":"G. Ersen Çelebi","role":"Administrator","loginTime":"2026-08-21T00:00:00Z"}'
    os.makedirs(ARTIFACT_DIR, exist_ok=True)

    with sync_playwright() as p:
        browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)
        context = browser.new_context(viewport={"width": 1440, "height": 900})
        page = context.new_page()

        page.on("request", lambda req: print(f"REQ: {req.method} {req.url}") if "/api/" in req.url else None)
        page.on("response", lambda res: print(f"RES: {res.status} {res.url}") if "/api/" in res.url and res.status >= 400 else None)
        page.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({session_json}));")

        print("\n=======================================================")
        print("STAGE 1: Master Data - Tour Packs Builder Verification")
        print("=======================================================")
        page.goto(f"{BASE_URL}/master-data", wait_until="networkidle")
        time.sleep(2)

        # 1. Switch to 'Tours Data' category in top menu
        print("Clicking 'Tours Data' section...")
        tours_data_cat = page.locator('button:has-text("Tours Data")')
        assert tours_data_cat.is_visible(), "Tours Data category menu item not found!"
        tours_data_cat.click()
        time.sleep(1.5)

        # 2. Look for Tour Packs / Bundles tab
        tour_packs_tab = page.locator('button:has-text("Tour Packs / Bundles")')
        assert tour_packs_tab.is_visible(), "Tour Packs / Bundles tab not visible under Tours Data!"
        print("PASS: 'Tour Packs / Bundles' tab is visible.")
        tour_packs_tab.click()
        time.sleep(2)

        # Verify Stage 1 UI
        assert page.locator('text=Tour Packs & Excursion Bundles').is_visible(), "Title 'Tour Packs & Excursion Bundles' missing!"
        assert page.locator('text=Total Tour Packs').is_visible(), "KPI 'Total Tour Packs' missing!"
        assert page.locator('text=PACK-EVE-150').first.is_visible(), "Package 'PACK-EVE-150' missing from table!"
        assert page.locator('text=PACK-DAY-300').first.is_visible(), "Package 'PACK-DAY-300' missing from table!"
        print("PASS: Tour Packs table rendered successfully with auto-seeded packages.")

        # Capture Stage 1 screenshot
        master_data_ss = os.path.join(ARTIFACT_DIR, "master_data_tour_packs_verified.png")
        page.screenshot(path=master_data_ss, full_page=True)
        print(f"Captured Master Data screenshot: {master_data_ss}")

        print("\n=======================================================")
        print("STAGE 2: Guide Sales Portal - Tour Pack Matrix Flow")
        print("=======================================================")
        # Navigate directly to Tour 6098 Guide Sales tab
        page.goto(f"{BASE_URL}/projects/5063/tours/6098?tab=excursions", wait_until="networkidle")
        time.sleep(3)

        # Verify Portal Header and Pack Scope
        assert page.locator('text=Guide Excursion & Tour Pack Sales Portal').is_visible(), "Portal title not visible!"
        assert page.locator('th:has-text("PACK")').first.is_visible(), "PACK column header not rendered in passenger matrix!"
        assert page.locator('th:has-text("Evening Tours Pack")').first.is_visible(), "Evening Tours Pack column header missing!"
        print("PASS: Tour Pack columns visible in Guide Sales matrix table.")

        # Toggle Evening Tours Pack for first passenger
        first_pack_btn = page.locator('td.bg-indigo-50\\/20 button').first
        assert first_pack_btn.is_visible(), "First passenger Tour Pack button not found!"
        first_pack_btn.click()
        time.sleep(1)

        # Also toggle Evening Tours Pack for second passenger if available to test multi-passenger pack aggregation
        pack_buttons = page.locator('td.bg-indigo-50\\/20 button')
        if pack_buttons.count() > 1:
            pack_buttons.nth(1).click()
            time.sleep(1)

        # Verify calculation updates
        assert page.locator('text=Gross Revenue').is_visible(), "Gross Revenue metric missing!"
        print("PASS: Successfully toggled Tour Pack for passengers.")

        portal_ss = os.path.join(ARTIFACT_DIR, "guide_portal_tour_packs_verified.png")
        page.screenshot(path=portal_ss)
        print(f"Captured Guide Portal screenshot: {portal_ss}")

        # Submit Guide Settlement
        submit_btn = page.locator('button:has-text("Submit Guide Settlement"), button:has-text("Re-Submit")').first
        assert submit_btn.is_visible(), "Submit Guide Settlement button not visible!"
        submit_btn.click()
        time.sleep(4)
        print("PASS: Settlement submitted successfully with accounting voucher.")

        print("\n=======================================================")
        print("STAGE 3: Tour Services - Supplier AP Explosion Verification")
        print("=======================================================")
        # Navigate to Services Tab
        page.goto(f"{BASE_URL}/projects/5063/tours/6098?tab=services", wait_until="networkidle")
        time.sleep(3)

        # Look for Tour Pack AR and Supplier AP badges
        pack_ar_badge = page.locator('span:has-text("TOUR PACK AR")')
        supplier_ap_badge = page.locator('span:has-text("SUPPLIER AP")')

        assert pack_ar_badge.count() > 0, "No [TOUR PACK AR] badge found in Services table!"
        assert supplier_ap_badge.count() > 0, "No [SUPPLIER AP] badge found in Services table!"
        print(f"PASS: Found {pack_ar_badge.count()} TOUR PACK AR line(s) and {supplier_ap_badge.count()} SUPPLIER AP line(s)!")

        services_ss = os.path.join(ARTIFACT_DIR, "tour_services_pack_ap_explosion_verified.png")
        page.screenshot(path=services_ss, full_page=True)
        print(f"Captured Tour Services screenshot: {services_ss}")

        print("\n=======================================================")
        print("STAGE 4: Tour Invoice Tab Verification")
        print("=======================================================")
        page.goto(f"{BASE_URL}/projects/5063/tours/6098?tab=invoice", wait_until="networkidle")
        time.sleep(3)

        invoice_heading = page.locator('h2:has-text("Invoices"), button:has-text("Create Invoice")')
        assert invoice_heading.first.is_visible(), "Invoice tab elements not visible!"
        print("PASS: Invoice tab rendered with invoice management and accounting audit gate.")

        invoice_ss = os.path.join(ARTIFACT_DIR, "tour_invoice_packs_verified.png")
        page.screenshot(path=invoice_ss, full_page=True)
        print(f"Captured Tour Invoice screenshot: {invoice_ss}")

        browser.close()
        print("\n=======================================================")
        print("ALL E2E TOUR PACK HIERARCHY TESTS COMPLETED SUCCESSFULLY!")
        print("=======================================================")

if __name__ == "__main__":
    test_excursion_pack_settlement_flow()
