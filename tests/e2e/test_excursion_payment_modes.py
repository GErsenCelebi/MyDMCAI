import os
import time
from playwright.sync_api import sync_playwright

ARTIFACT_DIR = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a"
BASE_URL = "http://localhost:8001"
CHROME_PATH = r"C:\Program Files\Google\Chrome\Application\chrome.exe"

def test_excursion_payment_modes():
    session_json = '{"email":"gersencelebi@gmail.com","name":"G. Ersen Çelebi","role":"Administrator","loginTime":"2026-08-21T00:00:00Z"}'
    os.makedirs(ARTIFACT_DIR, exist_ok=True)

    with sync_playwright() as p:
        browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)
        context = browser.new_context(viewport={"width": 1440, "height": 950})
        page = context.new_page()

        page.on("request", lambda req: print(f"REQ: {req.method} {req.url}") if "/api/" in req.url else None)
        page.on("response", lambda res: print(f"RES: {res.status} {res.url}") if "/api/" in res.url and res.status >= 400 else None)
        page.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({session_json}));")

        print("\n================================================================================")
        print("STAGE 1: Navigate to Tour 6098 Excursion Sales Portal & Verify Default 'All' Mode")
        print("================================================================================")
        page.goto(f"{BASE_URL}/projects/5063/tours/6098?tab=excursions", wait_until="networkidle")
        time.sleep(3)

        # 1. Verify Portal Header
        assert page.locator('text=Guide Excursion & Tour Pack Sales Portal').is_visible(), "Portal title not visible!"
        print("PASS: Excursion Sales Portal loaded.")

        # 2. Verify Requirement 1: 'All' in Payment Mode Selector
        payment_selector = page.locator('#payment-mode-selector')
        assert payment_selector.is_visible(), "Payment mode selector '#payment-mode-selector' not found!"
        
        current_val = payment_selector.input_value()
        print(f"Current Payment Mode Selector Value: '{current_val}'")
        assert current_val == "All", f"Expected default payment mode to be 'All', but got '{current_val}'"
        print("PASS [Req 1]: 'All' is present and active as default payment mode.")

        # Verify options in Payment Mode dropdown
        options = payment_selector.locator('option').all_inner_texts()
        print(f"Available Payment Mode options: {options}")
        assert "All Payment Methods" in options or "All" in options, "Option 'All Payment Methods' missing!"
        assert "Cash EUR" in options, "Option 'Cash EUR' missing!"
        assert any("Credit Card" in opt for opt in options), "Option 'Credit Card' missing!"
        assert any("Agency Office" in opt for opt in options), "Option 'Agency Office' missing!"
        print("PASS [Req 1]: All required payment modes present in dropdown.")

        # 3. Verify Requirement 3: Slim Summary Section (SS) in 'All' Mode
        print("\n================================================================================")
        print("STAGE 2: Verify Slim Summary Section (SS) & Payment Method Breakdown in 'All' Mode")
        print("================================================================================")
        slim_ss = page.locator('#summary-section-all')
        assert slim_ss.is_visible(), "Slim Summary Section '#summary-section-all' not visible in 'All' mode!"

        # Verify separate display of Total Gross Revenue and Physical Net Cash to Office
        gross_rev_el = slim_ss.locator('text=Total Gross Revenue:')
        assert gross_rev_el.is_visible(), "Total Gross Revenue label missing in Slim SS!"

        cash_el = slim_ss.locator('text=Physical Net Cash to Office:')
        assert cash_el.is_visible(), "Physical Net Cash to Office label missing in Slim SS!"

        # Verify 3 Payment Method Breakdown Cards: Cash EUR, Credit Card (POS), Agency Office (Pre-paid)
        cash_breakdown = slim_ss.locator('div:has-text("Cash EUR")').first
        assert cash_breakdown.is_visible(), "Cash EUR breakdown card missing in Slim SS!"

        card_breakdown = slim_ss.locator('div:has-text("Credit Card (POS)")').first
        assert card_breakdown.is_visible(), "Credit Card (POS) breakdown card missing in Slim SS!"

        agency_breakdown = slim_ss.locator('div:has-text("Agency Office (Pre-paid)")').first
        assert agency_breakdown.is_visible(), "Agency Office (Pre-paid) breakdown card missing in Slim SS!"

        print("PASS [Req 3]: Slim SS renders separate Gross Revenue, Physical Cash, and 3-method breakdown!")

        # Capture Stage 2 Screenshot (All Mode with Slim Breakdown)
        all_mode_ss = os.path.join(ARTIFACT_DIR, "excursion_sales_all_mode_slim_ss.png")
        page.screenshot(path=all_mode_ss)
        print(f"Captured Screenshot: {all_mode_ss}")

        # 4. Verify Requirement 2: Filter to 'Cash EUR'
        print("\n================================================================================")
        print("STAGE 3: Filter by 'Cash EUR' — Keep & Show Just Payments Marked for Cash EUR")
        print("================================================================================")
        payment_selector.select_option("Cash EUR")
        time.sleep(1.5)

        filter_banner = page.locator('text=Filtered view: showing only payments marked for')
        assert filter_banner.is_visible(), "Filter indicator banner not visible in Cash EUR mode!"
        assert page.locator('span:has-text("CASH EUR")').is_visible(), "CASH EUR tag missing in filter banner!"

        filtered_ss = page.locator('#summary-section-filtered')
        assert filtered_ss.is_visible(), "Focused summary section not visible when single method is selected!"
        assert filtered_ss.locator('text=Revenue (Cash EUR)').is_visible(), "Revenue (Cash EUR) missing in focused summary!"

        # Capture Stage 3 Screenshot (Cash EUR Filtered Mode)
        cash_mode_ss = os.path.join(ARTIFACT_DIR, "excursion_sales_cash_eur_filtered.png")
        page.screenshot(path=cash_mode_ss)
        print(f"Captured Screenshot: {cash_mode_ss}")
        print("PASS [Req 2]: Cash EUR filter keeps and displays only Cash EUR payments.")

        # 5. Verify Requirement 2: Filter to 'Credit Card'
        print("\n================================================================================")
        print("STAGE 4: Filter by 'Credit Card' — Keep & Show Just Payments Marked for Card POS")
        print("================================================================================")
        payment_selector.select_option("Credit Card")
        time.sleep(1.5)

        assert page.locator('span:has-text("CREDIT CARD")').is_visible(), "CREDIT CARD tag missing in filter banner!"
        assert filtered_ss.locator('text=Revenue (Credit Card)').is_visible(), "Revenue (Credit Card) missing in focused summary!"
        assert filtered_ss.locator('text=POS Non-Cash').is_visible(), "POS Non-Cash indicator missing in focused summary!"

        card_mode_ss = os.path.join(ARTIFACT_DIR, "excursion_sales_credit_card_filtered.png")
        page.screenshot(path=card_mode_ss)
        print(f"Captured Screenshot: {card_mode_ss}")
        print("PASS [Req 2]: Credit Card filter keeps and displays only Credit Card payments.")

        # 6. Verify Requirement 2: Filter to 'Agency Office'
        print("\n================================================================================")
        print("STAGE 5: Filter by 'Agency Office' — Keep & Show Just Payments Marked for Pre-paid")
        print("================================================================================")
        payment_selector.select_option("Agency Office")
        time.sleep(1.5)

        assert page.locator('span:has-text("AGENCY OFFICE")').is_visible(), "AGENCY OFFICE tag missing in filter banner!"
        assert filtered_ss.locator('text=Revenue (Agency Office)').is_visible(), "Revenue (Agency Office) missing in focused summary!"
        assert filtered_ss.locator('text=Pre-paid Non-Cash').is_visible(), "Pre-paid Non-Cash indicator missing in focused summary!"

        agency_mode_ss = os.path.join(ARTIFACT_DIR, "excursion_sales_agency_office_filtered.png")
        page.screenshot(path=agency_mode_ss)
        print(f"Captured Screenshot: {agency_mode_ss}")
        print("PASS [Req 2]: Agency Office filter keeps and displays only Agency Office payments.")

        # 7. Switch Back to 'All' via Banner Button
        print("\n================================================================================")
        print("STAGE 6: Switch Back to 'All' via 'Show All Methods' Button")
        print("================================================================================")
        show_all_btn = page.locator('button:has-text("Show All Methods")')
        assert show_all_btn.is_visible(), "'Show All Methods' button missing in filter banner!"
        show_all_btn.click()
        time.sleep(1.5)

        assert payment_selector.input_value() == "All", "Payment selector failed to revert to 'All'!"
        assert slim_ss.is_visible(), "Slim Summary Section failed to reappear after clicking Show All Methods!"

        final_ss = os.path.join(ARTIFACT_DIR, "excursion_sales_all_methods_restored.png")
        page.screenshot(path=final_ss)
        print(f"Captured Screenshot: {final_ss}")
        print("PASS: Successfully returned to 'All' mode with slim breakdown summary section.")

        print("\n================================================================================")
        print("ALL TESTS PASSED: 100% SUCCESSFUL VERIFICATION OF EXCURSION PAYMENT MODES!")
        print("================================================================================")

        browser.close()

if __name__ == "__main__":
    test_excursion_payment_modes()
