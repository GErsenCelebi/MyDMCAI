import os
import sys
from playwright.sync_api import sync_playwright

if hasattr(sys.stdout, 'reconfigure'):
    sys.stdout.reconfigure(encoding='utf-8')

chrome_path = "C:/Program Files/Google/Chrome/Application/chrome.exe"
session_json = '{"email":"evren@uno-dmc.cz","name":"Evren","role":"Administrator","loginTime":"2026-08-21T00:00:00Z"}'
file_to_upload = r"C:\Ersen\Projects_2025\Uno_ERP\Uno_CRM\public\templates\UNO_Dynamic_Import_Template.xlsx"
artifact_img = "C:/Users/ecele/.gemini/antigravity/brain/9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a/dynamic_multi_tour_upload_success_verified.png"

with sync_playwright() as p:
    browser = p.chromium.launch(
        executable_path=chrome_path if os.path.exists(chrome_path) else None,
        headless=True
    )
    context = browser.new_context(viewport={"width": 1600, "height": 1000})
    page = context.new_page()
    page.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({session_json}));")
    page.goto("http://localhost:8001/master-data", wait_until="networkidle")
    page.wait_for_timeout(1000)

    # Click Excel Import tab
    excel_tab = page.locator('button:has-text("Excel Import")')
    if excel_tab.count() > 0:
        excel_tab.first.click()
        page.wait_for_timeout(1000)

    # In Card 4, trigger upload by setting the file input
    # The file input is the 4th input[type=file] on the page or inside card 4
    inputs = page.locator('input[type="file"]')
    print(f"Total file inputs found: {inputs.count()}")
    if inputs.count() >= 4:
        # 4th is the dynamic import input
        inputs.nth(3).set_input_files(file_to_upload)
        print("Set input file on Card 4")

        # Wait for processing and logs
        page.wait_for_selector("text=Multi-Tour", timeout=20000)
        page.wait_for_timeout(2000)

    page.screenshot(path=artifact_img, full_page=True)
    print(f"[+] Screenshot captured successfully: {artifact_img}")
    browser.close()
