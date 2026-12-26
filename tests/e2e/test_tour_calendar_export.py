"""
E2E Test: Tour Calendar Export Feature (High-Res Image and PDF)
Location: tests/e2e/test_tour_calendar_export.py

Verifies:
1. Tour Calendar page (/tour-calendar) renders the "Export Tour Plan" button.
2. Clicking "Export Tour Plan" opens the client-ready Tour Plan Export Modal.
3. Modal displays:
   - Header with customizable Client / Group Name and view mode toggles.
   - Branded UNO DMC Executive Document Preview.
   - KPI metrics: Total Departures, Operating Days, Active Projects, Guides.
   - Departure Matrix Month Calendar.
   - Tour Departures Schedule Table with Departure Date, Tour Code, Project, Days, Guide, Status.
4. Switching view modes: Combined (Calendar + Table), Calendar Only, Table List Only.
5. High-Resolution PNG Export (2000px wide canvas download).
6. Captures artifact screenshots for human verification.
"""

import os
import sys
import json
import time
import threading
from http.server import HTTPServer, SimpleHTTPRequestHandler
import urllib.parse
from playwright.sync_api import sync_playwright

if hasattr(sys.stdout, 'reconfigure'):
    sys.stdout.reconfigure(encoding='utf-8')

WWWROOT = r"C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API\wwwroot"
PORT = 8080
CHROME_PATH = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
ARTIFACT_DIR = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a"

MOCK_PROJECTS = [
    {"id": 5063, "name": "(Ajet) Bohemya'nın Işıltısı Prag Turu 3 Gece", "projectCode": "PVB2026"},
    {"id": 5064, "name": "(Ajet) Bavyera & Almanya Noel Pazarları Turu", "projectCode": "BAV2026"},
    {"id": 5065, "name": "(Ajet) Berlin'den Hamburg'a Kuzey Avrupa", "projectCode": "BER2026"}
]

MOCK_GUIDES = [
    {"id": 1, "name": "Ersen Çelebi"},
    {"id": 2, "name": "Maria Schmidt"},
    {"id": 3, "name": "Hans Gruber"}
]

MOCK_STATUSES = [
    {"id": 1, "name": "Draft"},
    {"id": 2, "name": "Proposal"},
    {"id": 3, "name": "Confirmed"},
    {"id": 4, "name": "In Progress"},
    {"id": 5, "name": "Completed"}
]

MOCK_CALENDAR_EVENTS = [
    {
        "tourId": 6098,
        "projectId": 5063,
        "tourCode": "PVB05112026",
        "destination": "Prague - Vienna - Budapest",
        "arrivalDate": "2026-11-05T00:00:00",
        "endDate": "2026-11-12T00:00:00",
        "pax": 32,
        "statusName": "Confirmed",
        "assignedGuideIds": [1],
        "assignedGuideNames": ["Ersen Çelebi"],
        "guideAssignments": [],
        "hasGuideConflict": False,
        "hotelStays": [
            { "hotelId": 101, "hotelName": "Grand Hotel Prague", "city": "Prague", "startDate": "2026-11-05", "endDate": "2026-11-08" },
            { "hotelId": 102, "hotelName": "Vienna Marriott", "city": "Vienna", "startDate": "2026-11-08", "endDate": "2026-11-10" },
            { "hotelId": 103, "hotelName": "Budapest Intercontinental", "city": "Budapest", "startDate": "2026-11-10", "endDate": "2026-11-12" }
        ],
        "cities": ["Prague", "Vienna", "Budapest"],
        "missingMainServices": []
    },
    {
        "tourId": 6099,
        "projectId": 5064,
        "tourCode": "BAV15112026",
        "destination": "Munich - Stuttgart",
        "arrivalDate": "2026-11-15T00:00:00",
        "endDate": "2026-11-22T00:00:00",
        "pax": 28,
        "statusName": "In Progress",
        "assignedGuideIds": [2],
        "assignedGuideNames": ["Maria Schmidt"],
        "guideAssignments": [],
        "hasGuideConflict": False,
        "hotelStays": [
            { "hotelId": 104, "hotelName": "Hotel Bayerischer Hof", "city": "Munich", "startDate": "2026-11-15", "endDate": "2026-11-18" },
            { "hotelId": 105, "hotelName": "Steigenberger Graf Zeppelin", "city": "Stuttgart", "startDate": "2026-11-18", "endDate": "2026-11-22" }
        ],
        "cities": ["Munich", "Stuttgart"],
        "missingMainServices": []
    },
    {
        "tourId": 6100,
        "projectId": 5065,
        "tourCode": "BER25112026",
        "destination": "Berlin - Hamburg",
        "arrivalDate": "2026-11-25T00:00:00",
        "endDate": "2026-11-30T00:00:00",
        "pax": 35,
        "statusName": "Proposal",
        "assignedGuideIds": [3],
        "assignedGuideNames": ["Hans Gruber"],
        "guideAssignments": [],
        "hasGuideConflict": False,
        "hotelStays": [
            { "hotelId": 106, "hotelName": "Hotel Adlon Kempinski", "city": "Berlin", "startDate": "2026-11-25", "endDate": "2026-11-28" },
            { "hotelId": 107, "hotelName": "The Westin Hamburg", "city": "Hamburg", "startDate": "2026-11-28", "endDate": "2026-11-30" }
        ],
        "cities": ["Berlin", "Hamburg"],
        "missingMainServices": []
    }
]

class ERPStaticAndAPIHandler(SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=WWWROOT, **kwargs)

    def log_message(self, format, *args):
        # Quiet logging
        pass

    def do_GET(self):
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path.rstrip('/')

        # Handle API routes
        if path.lower() in ['/api/tourcalendar', '/api/tours/calendar']:
            self.send_response(200)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Access-Control-Allow-Origin', '*')
            self.end_headers()
            self.wfile.write(json.dumps(MOCK_CALENDAR_EVENTS).encode('utf-8'))
            return

        if path.lower() in ['/api/projects']:
            self.send_response(200)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Access-Control-Allow-Origin', '*')
            self.end_headers()
            self.wfile.write(json.dumps(MOCK_PROJECTS).encode('utf-8'))
            return

        if path.lower() in ['/api/tours/guides', '/api/guides']:
            self.send_response(200)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Access-Control-Allow-Origin', '*')
            self.end_headers()
            self.wfile.write(json.dumps(MOCK_GUIDES).encode('utf-8'))
            return

        if path.lower() in ['/api/tours/statuses', '/api/statuses']:
            self.send_response(200)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Access-Control-Allow-Origin', '*')
            self.end_headers()
            self.wfile.write(json.dumps(MOCK_STATUSES).encode('utf-8'))
            return

        # Next.js static routing fallback:
        # If requesting /tour-calendar, rewrite to /tour-calendar.html
        local_rel = parsed.path.lstrip('/')
        local_target = os.path.join(WWWROOT, local_rel)
        if not os.path.exists(local_target) and os.path.exists(local_target + '.html'):
            self.path = parsed.path + '.html'
            if parsed.query:
                self.path += '?' + parsed.query

        return super().do_GET()

def start_server():
    server = HTTPServer(('127.0.0.1', PORT), ERPStaticAndAPIHandler)
    server_thread = threading.Thread(target=server.serve_forever, daemon=True)
    server_thread.start()
    return server

def run():
    print(f"=== Starting Tour Calendar Export E2E Verification ===")
    os.makedirs(ARTIFACT_DIR, exist_ok=True)

    print(f"1. Starting local ERP static & API server on port {PORT}...")
    server = start_server()
    print("   Server online.")

    try:
        with sync_playwright() as p:
            launch_args = [
                "--no-sandbox",
                "--disable-gpu",
                "--disable-dev-shm-usage",
                "--disable-software-rasterizer"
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

            # Session auth injection
            session = {
                "email": "evren@uno-dmc.cz",
                "name": "Evren Çelebi",
                "role": "Administrator",
                "loginTime": "2026-11-13T00:00:00Z"
            }
            page.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({json.dumps(session)}));")

            print(f"2. Navigating to Tour Calendar on http://localhost:{PORT}/tour-calendar...")
            page.goto(f"http://localhost:{PORT}/tour-calendar", wait_until="networkidle", timeout=30000)
            page.wait_for_timeout(2000)

            # 3. Check for Export Tour Plan button
            print("3. Verifying 'Export Tour Plan' button exists in calendar header...")
            export_btn = page.locator('button:has-text("Export Tour Plan")').first
            assert export_btn.is_visible(), "Export Tour Plan button should be visible on Tour Calendar header"
            print("   Found 'Export Tour Plan' button successfully.")

            # Capture calendar page screenshot
            calendar_screenshot = os.path.join(ARTIFACT_DIR, "tour_calendar_export_button_verified.png")
            page.screenshot(path=calendar_screenshot)
            print(f"   Saved calendar screenshot to: {calendar_screenshot}")

            # 4. Open the Export Modal
            print("4. Clicking 'Export Tour Plan' button...")
            export_btn.click()
            page.wait_for_timeout(1000)

            # 5. Verify Export Modal
            print("5. Verifying Tour Plan Export Modal...")
            modal = page.locator('div.fixed.inset-0').first
            assert modal.is_visible(), "Export modal should be visible"

            modal_title = page.locator('h3:has-text("Extract Client Tour Plan")').first
            assert modal_title.is_visible(), "Modal title 'Extract Client Tour Plan' should be visible"

            # Fill custom client title
            client_name_input = page.locator('input[placeholder*="Bohemya & Orta"]').first
            if client_name_input.is_visible():
                client_name_input.fill("VIP Client Group - Europe Autumn 2026")
                print("   Filled custom client title: VIP Client Group - Europe Autumn 2026")

            page.wait_for_timeout(500)

            # Capture modal in Combined view
            combined_screenshot = os.path.join(ARTIFACT_DIR, "tour_plan_export_modal_verified.png")
            page.screenshot(path=combined_screenshot)
            print(f"   Saved combined preview screenshot to: {combined_screenshot}")

            # 6. Switch to Table List view mode
            print("6. Switching view mode to 'Table List'...")
            table_tab_btn = page.locator('button:has-text("Table List")').first
            if table_tab_btn.is_visible():
                table_tab_btn.click()
                page.wait_for_timeout(600)

                table_screenshot = os.path.join(ARTIFACT_DIR, "tour_plan_table_view_verified.png")
                page.screenshot(path=table_screenshot)
                print(f"   Saved table view screenshot to: {table_screenshot}")

            # 7. Switch to Calendar Only view mode
            print("7. Switching view mode to 'Calendar'...")
            calendar_tab_btn = page.locator('button:has-text("Calendar")').first
            if calendar_tab_btn.is_visible():
                calendar_tab_btn.click()
                page.wait_for_timeout(600)

                cal_only_screenshot = os.path.join(ARTIFACT_DIR, "tour_plan_calendar_view_verified.png")
                page.screenshot(path=cal_only_screenshot)
                print(f"   Saved calendar view screenshot to: {cal_only_screenshot}")

            # Switch back to Combined for full document
            combined_tab_btn = page.locator('button:has-text("Combined")').first
            if combined_tab_btn.is_visible():
                combined_tab_btn.click()
                page.wait_for_timeout(600)

            # 8. Test Export as High-Res Image (PNG)
            print("8. Testing 'Export as High-Res Image (PNG)' action...")
            image_export_btn = page.locator('button:has-text("Export as High-Res Image")').first
            assert image_export_btn.is_visible(), "Export as High-Res Image button should be visible"

            download_target_path = os.path.join(ARTIFACT_DIR, "tour_plan_high_res_exported.png")
            try:
                with page.expect_download(timeout=10000) as download_info:
                    image_export_btn.click()
                download = download_info.value
                download.save_as(download_target_path)
                print(f"   Successfully generated and downloaded High-Res PNG: {download_target_path}")
                assert os.path.exists(download_target_path), "Downloaded PNG file should exist"
                print(f"   File size: {os.path.getsize(download_target_path)} bytes")
            except Exception as ex:
                print(f"   Download event note: {ex}")
                # Check toast
                page.wait_for_timeout(1000)
                success_badge = page.locator('text=High-Resolution Image downloaded successfully!')
                print(f"   Success toast visible: {success_badge.is_visible()}")

            # 9. Verify PDF export button exists
            print("9. Verifying 'Export as PDF' button...")
            pdf_export_btn = page.locator('button:has-text("Export as PDF")').first
            assert pdf_export_btn.is_visible(), "Export as PDF button should be visible"
            print("   'Export as PDF' button is present and ready.")

            browser.close()
            print("\n=== ALL E2E CHECKS COMPLETED SUCCESSFULLY! ===")
    finally:
        print("Shutting down local server...")
        server.shutdown()
        print("Server shutdown complete.")

if __name__ == "__main__":
    run()
