import json
import os
import time
import urllib.request
from datetime import datetime, timezone
from playwright.sync_api import sync_playwright

ARTIFACT_DIR: str = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a"
BASE_URL: str = "http://localhost:8001"
API_URL: str = f"{BASE_URL}/api"
CHROME_PATH: str = r"C:\Program Files\Google\Chrome\Application\chrome.exe"


def login_admin():
    req = urllib.request.Request(
        f"{API_URL}/auth/login",
        data=json.dumps({"email": "gersencelebi@gmail.com", "password": "FenerliErsen@1907"}).encode("utf-8"),
        headers={"Content-Type": "application/json"},
    )
    with urllib.request.urlopen(req, timeout=15) as resp:
        data = json.loads(resp.read().decode("utf-8"))
        user = data["user"]
        token = data.get("token") or user.get("token")
        headers = {
            "Authorization": f"Bearer {token}",
            "X-Auth-Token": token,
            "X-User-Email": user["email"],
            "X-User-Role": user["role"],
        }
        session_json = json.dumps({
            "email": user["email"],
            "name": user["name"],
            "role": user["role"],
            "token": token,
            "loginTime": datetime.now(timezone.utc).isoformat(),
        })
        return headers, session_json


def test_executive_tour_league_links() -> None:
    os.makedirs(ARTIFACT_DIR, exist_ok=True)
    headers, session_json = login_admin()

    print("\n================================================================================")
    print("STAGE 1: Verify Executive Cockpit API Returns ProjectId for Every Tour League Row")
    print("================================================================================")
    req = urllib.request.Request(f"{API_URL}/dashboard/executive-kpis?period=All%202026", headers=headers)
    with urllib.request.urlopen(req, timeout=15) as resp:
        kpi_data = json.loads(resp.read().decode("utf-8"))

    league = kpi_data.get("tourLeague") or []
    print(f"Executive Cockpit tourLeague count: {len(league)}")
    assert len(league) > 0, "Expected at least 1 tour in Tour Performance League!"
    for item in league:
        assert item.get("tourId", 0) > 0, f"Invalid tourId in item: {item}"
        assert item.get("projectId", 0) > 0, f"Missing projectId on ExecutiveTourLeagueItemDto: {item}"
    first_tour = league[0]
    expected_href = f"/projects/{first_tour['projectId']}/tours/{first_tour['tourId']}"
    print(f"PASS [Backend #99]: Every Tour League item includes projectId (first: {first_tour['tourCode']} -> {expected_href}).")

    print("\n================================================================================")
    print("STAGE 2: Verify Direct Clickable Links & Level-2 Expand Coexistence on /dashboard/executive")
    print("================================================================================")
    with sync_playwright() as p:
        browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)
        try:
            ctx = browser.new_context(viewport={"width": 1480, "height": 960})
            page = ctx.new_page()
            page.add_init_script(f"localStorage.setItem('uno_erp_user_session', {json.dumps(session_json)});")
            page.goto(f"{BASE_URL}/dashboard/executive", wait_until="networkidle")
            time.sleep(2.5)

            assert page.locator("text=Tour Performance League").is_visible(), "Tour Performance League section not visible!"

            # Find first rendered league tour link
            league_link = page.locator('[data-testid^="tour-league-link-"]').first
            league_link.scroll_into_view_if_needed()
            assert league_link.is_visible(), "Tour Performance League clickable tour link not visible!"

            href = league_link.get_attribute("href")
            test_id = league_link.get_attribute("data-testid") or ""
            tour_id_str = test_id.replace("tour-league-link-", "")
            print(f"Found Tour League Link: {test_id} -> href='{href}'")
            assert href and href.startswith("/projects/") and f"/tours/{tour_id_str}" in href, (
                f"Unexpected tour link href: {href}"
            )

            # Verify Top-5 Margin Chart also has clickable tour links
            chart_link = page.locator('[data-testid^="margin-chart-tour-link-"]').first
            assert chart_link.is_visible(), "Top-5 Margin Chart clickable tour link not visible!"
            chart_href = chart_link.get_attribute("href")
            assert chart_href and chart_href.startswith("/projects/") and "/tours/" in chart_href, (
                f"Unexpected margin chart link href: {chart_href}"
            )
            print(f"PASS [Margin Chart Link]: href='{chart_href}'")

            # Verify clicking Breakdown still expands Level 2 AND renders 'Open Tour' link
            breakdown_btn = page.locator('button:has-text("Breakdown")').first
            breakdown_btn.click()
            time.sleep(0.5)
            open_tour_btn = page.get_by_test_id(f"tour-league-open-btn-{tour_id_str}")
            assert open_tour_btn.is_visible(), "Level 2 'Open Tour' button missing after expanding row!"
            assert open_tour_btn.get_attribute("href") == href, "Level 2 'Open Tour' href mismatch!"
            page.screenshot(path=os.path.join(ARTIFACT_DIR, "executive_cockpit_tour_league_links.png"))
            print("PASS [Level-2 Coexistence]: Expanding breakdown reveals 'Open Tour' direct button cleanly.")

            # Click the Tour Code link directly -> verify browser navigates to /projects/{projectId}/tours/{tourId}!
            league_link.click()
            page.wait_for_url(f"**{href}**", timeout=15000)
            time.sleep(2.0)
            final_url = page.url
            print(f"Navigated directly to: {final_url}")
            assert href in final_url, f"Expected URL to contain {href}, got {final_url}"
            page.screenshot(path=os.path.join(ARTIFACT_DIR, "executive_cockpit_navigated_to_tour.png"))
            print("PASS [Navigation]: Clicking Tour League link navigates directly to Tour Details page!")

            ctx.close()
        finally:
            browser.close()

    print("\n================================================================================")
    print("ALL EXECUTIVE COCKPIT TOUR LEAGUE LINK TESTS PASSED (100%)!")
    print("================================================================================")


if __name__ == "__main__":
    test_executive_tour_league_links()
