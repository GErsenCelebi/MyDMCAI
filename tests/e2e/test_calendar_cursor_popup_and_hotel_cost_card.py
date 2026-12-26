"""
E2E Playwright + API test for:
1. Tour Calendar cursor-following hover popup (Feature Flag: TourCalendar_CursorFollowPopup)
2. Tour Detail Header 'Hotel Cost / Pax' KPI card replacing 'Guide Comm.'
   matching Services Cost & Revenue Breakdown Hotel row (Feature Flag: TourHeader_HotelCostPerPaxCard)
"""
import json
import sys
import urllib.request
from playwright.sync_api import sync_playwright

UI_BASE = "http://localhost:8000"
API_BASE = "http://localhost:8001/api"
EMAIL = "evren@uno-dmc.cz"
PASSWORD = "FenerliDerya@1907"


def api_req(method, path, token=None, payload=None):
    headers = {"Accept": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
        headers["X-Auth-Token"] = token
    data = None
    if payload is not None:
        data = json.dumps(payload).encode("utf-8")
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(f"{API_BASE}{path}", data=data, headers=headers, method=method)
    with urllib.request.urlopen(req, timeout=20) as resp:
        body = resp.read().decode("utf-8")
        return resp.status, (json.loads(body) if body.strip() else None)


def login_api():
    _, res = api_req("POST", "/auth/login", payload={"email": EMAIL, "password": PASSWORD})
    return res["token"]


def set_flag(token, key, enabled):
    st, res = api_req("PUT", f"/featureflags/{key}", token=token, payload={"isEnabled": enabled})
    assert st == 200, f"Expected 200 toggling {key}, got {st}"
    assert res["flags"][key] is enabled, f"Flag {key} did not update to {enabled}"


def login_ui(page):
    page.goto(f"{UI_BASE}/login", wait_until="networkidle")
    page.locator('input[type="text"]').first.fill(EMAIL)
    page.locator('input[type="password"]').first.fill(PASSWORD)
    page.locator('button[type="submit"]').click()
    page.wait_for_url(lambda u: "/login" not in u, timeout=20000)


def main():
    token = login_api()
    passed = 0

    try:
        # 1. Verify both new flags exist & default True
        _, ff = api_req("GET", "/featureflags", token=token)
        flags = ff["flags"]
        assert flags.get("TourCalendar_CursorFollowPopup") is True, f"Flag missing/false: {flags}"
        assert flags.get("TourHeader_HotelCostPerPaxCard") is True, f"Flag missing/false: {flags}"
        assert flags.get("TourHeader_ExcursionCostPerPaxCard") is True, f"Flag missing/false: {flags}"
        print(f"[PASS] Feature flags live ({len(flags)} total): TourCalendar_CursorFollowPopup=True, TourHeader_HotelCostPerPaxCard=True, TourHeader_ExcursionCostPerPaxCard=True")
        passed += 3

        with sync_playwright() as p:
            browser = p.chromium.launch(channel="msedge", headless=True)
            context = browser.new_context(viewport={"width": 1440, "height": 900})
            page = context.new_page()
            login_ui(page)

            # 2. Tour Detail Header KPI Card: Hotel Cost / Pax replacing Guide Comm. (Tour 6153)
            page.goto(f"{UI_BASE}/projects/5063/tours/6153", wait_until="networkidle")
            card = page.locator('[data-testid="kpi-hotel-cost-per-pax"]')
            card.wait_for(state="visible", timeout=15000)
            card_text = card.inner_text()
            print(f"[INFO] Header Hotel Cost / Pax card text: {card_text!r}")

            assert "HOTEL COST / PAX" in card_text.upper(), f"Expected Hotel Cost / Pax label, got {card_text}"
            assert "€255.05" in card_text, f"Expected €255.05 matching Tour 6153 Hotel row, got {card_text}"
            assert "10,202" in card_text, f"Expected Total €10,202.00 matching Tour 6153 Hotel row, got {card_text}"
            # Verify Excursion Cost / Pax card value & exact left-to-right card order (1..7)
            exc_card = page.locator('[data-testid="kpi-excursion-cost-per-pax"]')
            exc_card.wait_for(state="visible", timeout=10000)
            exc_text = exc_card.inner_text()
            print(f"[INFO] Header Excursion Cost / Pax card text: {exc_text!r}")
            assert "EXCURSION COST / PAX" in exc_text.upper()
            assert "€16.98" in exc_text, f"Expected €16.98 (€679/40) on Tour 6153, got {exc_text}"
            assert "679.00" in exc_text, f"Expected Total €679.00 on Tour 6153, got {exc_text}"

            header_text = page.locator("header").first.inner_text()
            assert "GUIDE COMM." not in header_text.upper(), f"Guide Comm. still visible in header: {header_text}"
            kpi_bar = page.locator('[data-testid="tour-header-kpi-bar"]')
            kpi_cards = kpi_bar.locator("> div")
            assert kpi_cards.count() == 7, f"Expected 7 header KPI cards, got {kpi_cards.count()}"
            labels = [kpi_cards.nth(i).locator("p").first.inner_text().strip().upper() for i in range(7)]
            expected_labels = [
                "PAX BREAKDOWN",
                "HOTEL COST / PAX",
                "EXCURSION COST / PAX",
                "Σ COST / PAX",
                "REVENUE / PAX",
                "NET PROFIT / PAX",
                "BASE FEE",
            ]
            assert labels == expected_labels, f"Unexpected KPI card order: {labels} != {expected_labels}"
            print(f"[PASS] Tour 6153 Header KPI card order verified left-to-right: {labels}")
            passed += 9

            # Verify Flag OFF restores Guide Comm.
            set_flag(token, "TourHeader_HotelCostPerPaxCard", False)
            page.reload(wait_until="networkidle")
            page.locator("header").first.wait_for(state="visible", timeout=15000)
            header_off = page.locator("header").first.inner_text()
            assert "GUIDE COMM." in header_off.upper(), f"Expected Guide Comm. when flag OFF, got: {header_off}"
            assert page.locator('[data-testid="kpi-hotel-cost-per-pax"]').count() == 0
            print("[PASS] TourHeader_HotelCostPerPaxCard=False restores Guide Comm. card")
            set_flag(token, "TourHeader_HotelCostPerPaxCard", True)
            passed += 2

            # 3. Tour Calendar Cursor-Following Popup (/tour-calendar)
            page.goto(f"{UI_BASE}/tour-calendar", wait_until="networkidle")
            # Navigate to November 2026 if not already showing PVB14112026
            pill = page.locator("div.cursor-pointer", has_text="PVB14112026").first
            if pill.count() == 0:
                # Ensure current month shows Nov 2026
                for _ in range(12):
                    if page.locator("div.cursor-pointer", has_text="PVB14112026").count() > 0:
                        break
                    page.locator("button:has(svg.lucide-chevron-right)").first.click()
                    page.wait_for_timeout(400)
            pills = page.locator("div.cursor-pointer", has_text="PVB14112026")
            count_pills = pills.count()
            assert count_pills >= 2, f"Expected >=2 PVB14112026 day pills on Tour Calendar, found {count_pills}"

            first_box = pills.nth(0).bounding_box()
            last_box = pills.nth(min(count_pills - 1, 4)).bounding_box()
            assert first_box and last_box

            # Move cursor to first pill
            x1, y1 = first_box["x"] + 15, first_box["y"] + 8
            page.mouse.move(x1, y1)
            popup = page.locator('[data-testid="tour-calendar-hover-popup"]')
            popup.wait_for(state="visible", timeout=5000)
            p1 = popup.bounding_box()
            assert p1 is not None
            # Must NOT be stuck at screen center (720, 450) — must stay near (x1, y1) and inside viewport
            assert 0 <= p1["x"] <= 1440 - p1["width"] + 2, f"Popup1 clipped horizontally: {p1}"
            assert 0 <= p1["y"] <= 900 - p1["height"] + 2, f"Popup1 clipped vertically: {p1}"

            # Move cursor to another pill further across the calendar
            x2, y2 = last_box["x"] + 25, last_box["y"] + 8
            page.mouse.move(x2, y2)
            page.wait_for_timeout(150)
            p2 = popup.bounding_box()
            assert p2 is not None
            assert 0 <= p2["x"] <= 1440 - p2["width"] + 2, f"Popup2 clipped horizontally: {p2}"
            assert 0 <= p2["y"] <= 900 - p2["height"] + 2, f"Popup2 clipped vertically: {p2}"

            moved_dist = abs(p2["x"] - p1["x"]) + abs(p2["y"] - p1["y"])
            print(f"[INFO] Cursor1=({x1:.0f},{y1:.0f}) -> Popup1=({p1['x']:.0f},{p1['y']:.0f}) | Cursor2=({x2:.0f},{y2:.0f}) -> Popup2=({p2['x']:.0f},{p2['y']:.0f}) | delta={moved_dist:.0f}px")
            assert moved_dist >= 30, f"Popup did NOT follow mouse cursor! p1={p1}, p2={p2}"

            # Move mouse off pill -> popup disappears
            page.mouse.move(5, 5)
            page.wait_for_timeout(150)
            assert popup.count() == 0, "Expected hover popup to hide on mouse leave"
            print("[PASS] Tour Calendar hover popup follows mouse cursor smoothly, stays within viewport, and hides on leave")
            passed += 5

            # Verify Flag OFF falls back to centered popup (left: 50%, top: 50%)
            set_flag(token, "TourCalendar_CursorFollowPopup", False)
            page.reload(wait_until="networkidle")
            pills_off = page.locator("div.cursor-pointer", has_text="PVB14112026")
            b_off = pills_off.first.bounding_box()
            page.mouse.move(b_off["x"] + 15, b_off["y"] + 8)
            popup_off = page.locator('[data-testid="tour-calendar-hover-popup"]')
            popup_off.wait_for(state="visible", timeout=5000)
            style_attr = popup_off.get_attribute("style") or ""
            assert "50%" in style_attr, f"Expected legacy 50% centered popup when flag OFF, got style={style_attr}"
            print("[PASS] TourCalendar_CursorFollowPopup=False restores legacy centered popup")
            passed += 2

            browser.close()
    finally:
        set_flag(token, "TourCalendar_CursorFollowPopup", True)
        set_flag(token, "TourHeader_HotelCostPerPaxCard", True)
        set_flag(token, "TourHeader_ExcursionCostPerPaxCard", True)

    print(f"\nALL {passed} ASSERTIONS PASSED!")


if __name__ == "__main__":
    main()
