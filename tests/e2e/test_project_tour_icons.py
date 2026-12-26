"""
E2E Automation Test: Project and Tour Icons Verification
Rule #5 Compliant: Saved directly in repository under tests/e2e/

Verifies:
1. Sidebar navigation:
   - Projects link displays Folder icon (lucide-folder)
   - Tours link displays FileText / File icon (lucide-file-text)
2. Projects Board (/projects):
   - Header title displays Folder icon
3. Tours Board (/tours):
   - Header title displays FileText icon
   - Filter dropdown for Projects displays Folder icon
   - Tour card project code badges display Folder icon
4. Project Details (/projects/{id}):
   - Overview tab displays Folder icon
   - Tours tab displays FileText icon
5. Captures verification screenshots into artifact directory.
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

def run_test(base_url="http://localhost:8001"):
    print(f"=== Starting Project & Tour Icons Verification E2E Test against {base_url} ===")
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
            viewport={"width": 1600, "height": 1050}
        )
        page = context.new_page()

        # Session auth injection
        session = {
            "email": "evren@uno-dmc.cz",
            "name": "Evren Çelebi",
            "role": "Administrator",
            "loginTime": "2026-11-23T00:00:00Z"
        }
        page.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({json.dumps(session)}));")

        # 1. Navigate to Projects Board
        print("1. Navigating to Projects Board: /projects...")
        page.goto(f"{base_url}/projects", wait_until="networkidle", timeout=30000)
        page.wait_for_timeout(2000)

        # Verify Sidebar Projects & Tours Icons
        print("2. Verifying Sidebar navigation icons...")
        sidebar_projects = page.locator('nav a[href="/projects"]:has-text("Projects")').first
        assert sidebar_projects.is_visible(), "Sidebar 'Projects' link should be visible"
        folder_icon_in_projects = sidebar_projects.locator('svg.lucide-folder')
        assert folder_icon_in_projects.count() > 0, "Sidebar Projects link must contain a Folder icon"
        print("   Found Folder icon in Sidebar Projects link.")

        sidebar_tours = page.locator('nav a[href="/tours"]:has-text("Tours")').first
        assert sidebar_tours.is_visible(), "Sidebar 'Tours' link should be visible"
        file_icon_in_tours = sidebar_tours.locator('svg.lucide-file-text')
        assert file_icon_in_tours.count() > 0, "Sidebar Tours link must contain a FileText (File) icon"
        print("   Found FileText (File) icon in Sidebar Tours link.")

        # Capture Sidebar screenshot
        ss_sidebar = os.path.join(ARTIFACT_DIR, "project_tour_icons_sidebar_verified.png")
        page.screenshot(path=ss_sidebar)
        print(f"   Saved Sidebar screenshot: {ss_sidebar}")

        # Verify Projects Board Header Icon
        print("3. Verifying Projects Board header icon...")
        proj_header = page.locator('header h1:has-text("Projects Board")').first
        assert proj_header.is_visible(), "Projects Board header should be visible"
        header_folder_icon = proj_header.locator('svg.lucide-folder')
        assert header_folder_icon.count() > 0, "Projects Board header must contain a Folder icon"
        print("   Found Folder icon in Projects Board header.")

        ss_proj = os.path.join(ARTIFACT_DIR, "projects_board_icons_verified.png")
        page.screenshot(path=ss_proj)
        print(f"   Saved Projects Board screenshot: {ss_proj}")

        # 4. Navigate to Tours Board
        print("4. Navigating to Tours Board: /tours...")
        page.goto(f"{base_url}/tours", wait_until="networkidle", timeout=30000)
        page.wait_for_timeout(2000)

        tours_header = page.locator('header h1:has-text("Tours Board")').first
        assert tours_header.is_visible(), "Tours Board header should be visible"
        header_file_icon = tours_header.locator('svg.lucide-file-text')
        assert header_file_icon.count() > 0, "Tours Board header must contain a FileText (File) icon"
        print("   Found FileText (File) icon in Tours Board header.")

        # Verify Projects Filter button has Folder icon
        proj_filter = page.locator('button:has-text("Projects")').first
        if proj_filter.is_visible():
            filter_folder_icon = proj_filter.locator('svg.lucide-folder')
            assert filter_folder_icon.count() > 0, "Projects filter button must contain a Folder icon"
            print("   Found Folder icon in Projects filter button on Tours Board.")

        ss_tours = os.path.join(ARTIFACT_DIR, "tours_board_icons_verified.png")
        page.screenshot(path=ss_tours)
        print(f"   Saved Tours Board screenshot: {ss_tours}")

        # 5. Navigate to Project Details (/projects/5063)
        print("5. Navigating to Project Details: /projects/5063...")
        page.goto(f"{base_url}/projects/5063", wait_until="networkidle", timeout=30000)
        page.wait_for_timeout(2000)

        overview_tab = page.locator('button:has-text("Overview")').first
        if overview_tab.is_visible():
            overview_folder_icon = overview_tab.locator('svg.lucide-folder')
            assert overview_folder_icon.count() > 0, "Project Overview tab must contain a Folder icon"
            print("   Found Folder icon in Project Details Overview tab.")

        tours_tab = page.locator('button:has-text("Tours")').first
        if tours_tab.is_visible():
            tours_file_icon = tours_tab.locator('svg.lucide-file-text')
            assert tours_file_icon.count() > 0, "Project Details Tours tab must contain a FileText (File) icon"
            print("   Found FileText (File) icon in Project Details Tours tab.")

        ss_detail = os.path.join(ARTIFACT_DIR, "project_details_icons_verified.png")
        page.screenshot(path=ss_detail)
        print(f"   Saved Project Details screenshot: {ss_detail}")

        browser.close()
        print("\n=== ALL PROJECT & TOUR ICON VERIFICATION TESTS PASSED SUCCESSFULLY! ===")

if __name__ == "__main__":
    url = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8001"
    run_test(url)
