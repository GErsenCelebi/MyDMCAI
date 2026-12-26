import os
import time
from playwright.sync_api import sync_playwright

CHROME_PATH = r"C:\Program Files\Google\Chrome\Application\chrome.exe"

def run():
    with sync_playwright() as p:
        if os.path.exists(CHROME_PATH):
            browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)
        else:
            browser = p.chromium.launch(channel="msedge", headless=True)

        context = browser.new_context(viewport={'width': 1440, 'height': 900})
        page = context.new_page()

        import json, urllib.request
        auth_token = ""
        try:
            login_req = urllib.request.Request(
                "http://localhost:8001/api/auth/login",
                data=json.dumps({"email": "gersencelebi@gmail.com", "password": "FenerliErsen@1907"}).encode("utf-8"),
                headers={"Content-Type": "application/json"},
                method="POST"
            )
            with urllib.request.urlopen(login_req, timeout=10) as resp:
                login_data = json.loads(resp.read().decode("utf-8"))
                auth_token = login_data.get("token", "")
        except Exception as e:
            print(f"Warning: token fetch failed: {e}")

        session = {
            "id": 2,
            "email": "gersencelebi@gmail.com",
            "name": "G. Ersen Çelebi",
            "role": "Administrator",
            "token": auth_token,
            "loginTime": "2026-11-29T00:00:00Z"
        }
        page.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({json.dumps(session)}));")

        print("1. Navigating to tour 6098...")
        page.goto('http://localhost:8000/projects/5063/tours/6098', wait_until='networkidle')
        page.wait_for_timeout(2000)

        # 2. Check Theme Toggle in Sidebar
        print("2. Testing Theme Toggle in Sidebar...")
        # Ensure dark theme is active
        page.evaluate("() => { document.documentElement.classList.add('dark'); localStorage.setItem('uno_theme', 'dark'); }")
        page.reload(wait_until='networkidle')
        page.wait_for_timeout(1000)

        # Check that sidebar toggle shows 'Dark Theme'
        toggle_button = page.locator('aside button[title*="Theme"]').last
        toggle_text = toggle_button.text_content() or ""
        print(f"Theme toggle text in Dark mode: {toggle_text.strip()}")
        assert "Dark Theme" in toggle_text, f"Expected 'Dark Theme' but got '{toggle_text}'"

        # 3. Switch to Services tab
        print("3. Switching to Services tab...")
        services_tab_btn = page.locator('button:has-text("Services")').first
        services_tab_btn.click()
        page.wait_for_timeout(1500)

        # 4. Click + Excursion
        print("4. Clicking + Excursion button...")
        excursion_btn = page.locator('button:has-text("+ Excursion")').first
        excursion_btn.click()
        page.wait_for_timeout(1000)

        # 5. Verify Excursion modal
        print("5. Verifying Excursion modal...")
        modal = page.locator('div.fixed.inset-0').first
        assert modal.is_visible(), "Modal should be visible"

        modal_title = page.locator('h2:has-text("Excursion Service")').first
        assert modal_title.is_visible(), "Modal title should be visible"

        # Select 'Day Tours Pack'
        pack_select = page.locator('select:has-text("Select a Tour Pack")')
        assert pack_select.is_visible(), "Tour Pack select dropdown should be visible"

        options = pack_select.locator('option').all_text_contents()
        pack_select.select_option(label=next(o for o in options if "Day Tours Pack" in o))
        page.wait_for_timeout(600)

        # 6. Verify Separate Date & Time inputs for each tour in the pack
        print("6. Verifying separate Date & Time inputs for each tour in the pack...")
        schedule_section = page.get_by_text("Schedule Excursion Dates & Times").first
        assert schedule_section.is_visible(), "Schedule Excursion Dates & Times header should be visible"

        # Check date inputs inside the schedule card
        date_inputs = page.locator('input[type="date"]').all()
        time_inputs = page.locator('input[type="time"]').all()

        print(f"Found {len(date_inputs)} date inputs and {len(time_inputs)} time inputs for tours in pack.")
        assert len(date_inputs) >= 3, f"Expected at least 3 date inputs (one per tour), found {len(date_inputs)}"
        assert len(time_inputs) >= 3, f"Expected at least 3 time inputs (one per tour), found {len(time_inputs)}"

        # Verify values of dates and times
        print("Tour 1 date:", date_inputs[0].input_value(), "time:", time_inputs[0].input_value())
        print("Tour 2 date:", date_inputs[1].input_value(), "time:", time_inputs[1].input_value())
        print("Tour 3 date:", date_inputs[2].input_value(), "time:", time_inputs[2].input_value())

        # Modify Tour 1 time to 09:30
        time_inputs[0].fill("09:30")
        # Modify Tour 2 time to 10:00
        time_inputs[1].fill("10:00")
        # Modify Tour 3 time to 19:30
        time_inputs[2].fill("19:30")

        page.wait_for_timeout(500)

        # Take screenshot of the dark mode modal with separate dates & times
        screenshot_path = "C:/Users/ecele/.gemini/antigravity/brain/17545749-9bee-492a-a1ee-66e33111c72c/modal_tour_pack_separate_dates_times.png"
        page.screenshot(path=screenshot_path)
        print(f"Saved {screenshot_path}")

        browser.close()
        print("ALL TESTS FOR SEPARATE TOUR DATES & TIMES PASSED SUCCESSFULLY!")

if __name__ == '__main__':
    run()
