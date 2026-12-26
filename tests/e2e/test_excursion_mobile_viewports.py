import os
import time
from typing import Dict, Any, Optional
from playwright.sync_api import sync_playwright, Page, Locator

ARTIFACT_DIR: str = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a"
BASE_URL: str = "http://localhost:8001"
CHROME_PATH: str = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
SESSION_JSON: str = '{"email":"gersencelebi@gmail.com","name":"G. Ersen Çelebi","role":"Administrator","loginTime":"2026-08-21T00:00:00Z"}'


def assert_bbox(locator: Locator, label: str) -> Dict[str, float]:
    box = locator.bounding_box()
    assert box is not None, f"Bounding box is None for {label}!"
    return box


def verify_2d_freeze_panes(page: Page, device_label: str) -> None:
    scroll_box: Locator = page.get_by_test_id("excursion-matrix-scroll-container")
    assert scroll_box.is_visible(), f"[{device_label}] Matrix scroll container not visible!"

    scroll_metrics: Dict[str, int] = scroll_box.evaluate(
        "el => ({ sw: el.scrollWidth, cw: el.clientWidth, sh: el.scrollHeight, ch: el.clientHeight })"
    )
    print(f"[{device_label}] Matrix scroll metrics: {scroll_metrics}")
    assert scroll_metrics["sw"] > scroll_metrics["cw"], (
        f"[{device_label}] Expected horizontal scroll overflow (sw={scroll_metrics['sw']} <= cw={scroll_metrics['cw']})"
    )

    anchor: Locator = page.get_by_test_id("matrix-freeze-anchor")
    assert anchor.is_visible(), f"[{device_label}] Top-left freeze anchor not visible!"
    anchor_before = assert_bbox(anchor, f"{device_label} anchor before scroll")

    first_pax: Locator = page.locator('[data-testid^="matrix-pax-cell-"]').first
    assert first_pax.is_visible(), f"[{device_label}] First passenger frozen cell not visible!"
    pax_before = assert_bbox(first_pax, f"{device_label} first pax cell before scroll")

    footer_anchor: Locator = page.get_by_test_id("matrix-footer-anchor")
    footer_before: Optional[Dict[str, float]] = footer_anchor.bounding_box() if footer_anchor.count() > 0 else None

    # Scroll horizontally (right) and vertically (down) inside the matrix container
    target_x: int = min(400, max(120, scroll_metrics["sw"] - scroll_metrics["cw"]))
    target_y: int = min(260, max(0, scroll_metrics["sh"] - scroll_metrics["ch"]))
    actual_scroll: Dict[str, float] = scroll_box.evaluate(
        f"el => {{ el.scrollLeft = {target_x}; el.scrollTop = {target_y}; return {{ sl: el.scrollLeft, st: el.scrollTop }}; }}"
    )
    time.sleep(0.4)
    print(f"[{device_label}] Applied 2D scroll: {actual_scroll}")
    assert actual_scroll["sl"] > 50, f"[{device_label}] Matrix did not scroll horizontally (scrollLeft={actual_scroll['sl']})"

    # Assert Top-Left Intersection Anchor (0,0) stayed frozen in BOTH X and Y!
    anchor_after = assert_bbox(anchor, f"{device_label} anchor after 2D scroll")
    dx_anchor = abs(anchor_after["x"] - anchor_before["x"])
    dy_anchor = abs(anchor_after["y"] - anchor_before["y"])
    print(f"[{device_label}] Anchor delta after 2D scroll: dx={dx_anchor:.2f}px, dy={dy_anchor:.2f}px")
    assert dx_anchor <= 2.5, f"[{device_label}] Top-left anchor drifted horizontally by {dx_anchor}px!"
    assert dy_anchor <= 2.5, f"[{device_label}] Top-left anchor drifted vertically by {dy_anchor}px!"

    # Assert Left Passenger Column stayed frozen on X-axis while sliding horizontally!
    pax_after = assert_bbox(first_pax, f"{device_label} first pax cell after 2D scroll")
    dx_pax = abs(pax_after["x"] - pax_before["x"])
    print(f"[{device_label}] Left Pax column X-delta after horizontal scroll: dx={dx_pax:.2f}px")
    assert dx_pax <= 2.5, f"[{device_label}] Frozen left passenger column drifted horizontally by {dx_pax}px!"

    # Assert Bottom-Left Footer Anchor stayed frozen on X-axis!
    if footer_before is not None:
        footer_after = assert_bbox(footer_anchor, f"{device_label} footer anchor after 2D scroll")
        dx_footer = abs(footer_after["x"] - footer_before["x"])
        print(f"[{device_label}] Footer corner X-delta: dx={dx_footer:.2f}px")
        assert dx_footer <= 2.5, f"[{device_label}] Frozen bottom-left footer anchor drifted by {dx_footer}px!"

    # Reset scroll to top-left
    scroll_box.evaluate("el => { el.scrollLeft = 0; el.scrollTop = 0; }")
    time.sleep(0.3)


def verify_touch_ergonomics_and_docked_bar(page: Page, device_label: str, screenshot_prefix: str) -> None:
    # 1. Verify Apple HIG / Material 3 minimum touch target dimensions on mobile matrix cells
    first_cell: Locator = page.locator('[data-testid^="matrix-exc-cell-"], [data-testid^="matrix-pkg-cell-"]').first
    assert first_cell.is_visible(), f"[{device_label}] No matrix interactive cell found!"
    cell_box = assert_bbox(first_cell, f"{device_label} interactive matrix cell")
    btn_box = assert_bbox(first_cell.locator("button").first, f"{device_label} cell toggle button")
    print(f"[{device_label}] Cell bbox: {cell_box['width']:.1f}x{cell_box['height']:.1f}px | Button bbox: {btn_box['width']:.1f}x{btn_box['height']:.1f}px")
    assert cell_box["width"] >= 60, f"[{device_label}] Matrix cell too narrow for touch: {cell_box['width']}px"
    assert cell_box["height"] >= 44, f"[{device_label}] Matrix cell below 44px touch guideline: {cell_box['height']}px"
    assert btn_box["width"] >= 30 and btn_box["height"] >= 30, (
        f"[{device_label}] Mobile toggle button below 32px target: {btn_box['width']}x{btn_box['height']}px"
    )

    # 2. Verify Docked Sticky Bottom Summary Bar is visible & pinned at viewport bottom
    docked_bar: Locator = page.get_by_test_id("mobile-docked-summary-bar")
    assert docked_bar.is_visible(), f"[{device_label}] Mobile docked summary bar not visible!"
    docked_box = assert_bbox(docked_bar, f"{device_label} docked summary bar")
    viewport_h: int = page.evaluate("window.innerHeight")
    assert abs((docked_box["y"] + docked_box["height"]) - viewport_h) <= 4.0, (
        f"[{device_label}] Docked bar is not anchored to viewport bottom (bottom={docked_box['y'] + docked_box['height']}, vh={viewport_h})"
    )

    # 3. Real dynamic tap test: tap cell -> revenue updates in docked summary -> tap again to restore
    rev_el: Locator = page.get_by_test_id("mobile-docked-revenue-value")
    rev_before: str = rev_el.inner_text().strip()
    first_cell.click()
    time.sleep(0.5)
    rev_after_tap: str = rev_el.inner_text().strip()
    print(f"[{device_label}] Real tap revenue update: {rev_before} -> {rev_after_tap}")
    assert rev_after_tap != rev_before, f"[{device_label}] Tapping matrix cell did not dynamically update docked revenue!"

    # Restore exact initial state
    first_cell.click()
    time.sleep(0.5)
    rev_restored: str = rev_el.inner_text().strip()
    assert rev_restored == rev_before, f"[{device_label}] Second tap did not restore revenue ({rev_restored} != {rev_before})"

    # 4. Expand Docked Summary Drawer and assert 3-method breakdown is visible
    expand_btn: Locator = page.get_by_test_id("mobile-summary-expand-btn")
    expand_btn.click()
    time.sleep(0.4)
    drawer: Locator = page.get_by_test_id("mobile-summary-drawer")
    assert drawer.is_visible(), f"[{device_label}] Mobile breakdown drawer failed to expand!"
    drawer_text: str = drawer.inner_text()
    assert "Cash EUR" in drawer_text, f"[{device_label}] Cash EUR missing in mobile drawer!"
    assert "Credit Card POS" in drawer_text, f"[{device_label}] Credit Card POS missing in mobile drawer!"
    assert "Agency Pre-paid" in drawer_text, f"[{device_label}] Agency Pre-paid missing in mobile drawer!"

    drawer_ss = os.path.join(ARTIFACT_DIR, f"{screenshot_prefix}_drawer_expanded.png")
    page.screenshot(path=drawer_ss)
    print(f"[{device_label}] Captured drawer screenshot: {drawer_ss}")

    # Collapse drawer back
    expand_btn.click()
    time.sleep(0.3)
    assert drawer.count() == 0, f"[{device_label}] Mobile breakdown drawer did not collapse!"


def test_excursion_mobile_viewports() -> None:
    os.makedirs(ARTIFACT_DIR, exist_ok=True)

    with sync_playwright() as p:
        browser = p.chromium.launch(executable_path=CHROME_PATH, headless=True)
        try:
            # =========================================================================
            # PROFILE 1: iPhone 14 Pro (393x852, iOS Safari Mobile)
            # =========================================================================
            print("\n================================================================================")
            print("PROFILE 1: iPhone 14 Pro (393x852) — Single Unified Page Mobile Verification")
            print("================================================================================")
            iphone_ctx = browser.new_context(
                viewport={"width": 393, "height": 852},
                device_scale_factor=3,
                is_mobile=True,
                has_touch=True,
                user_agent="Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1",
            )
            page = iphone_ctx.new_page()
            page.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({SESSION_JSON}));")

            # 1A. Unified Tour Detail Excursion Sales Tab
            page.goto(f"{BASE_URL}/projects/5063/tours/6098?tab=excursions", wait_until="networkidle")
            time.sleep(2.5)
            assert page.locator("text=Guide Excursion & Tour Pack Sales Portal").is_visible(), "Portal header not visible on iPhone!"

            # Scroll matrix into view for clean visual capture
            page.get_by_test_id("excursion-matrix-scroll-container").scroll_into_view_if_needed()
            time.sleep(0.5)
            page.screenshot(path=os.path.join(ARTIFACT_DIR, "mobile_iphone14_excursion_initial.png"))

            verify_2d_freeze_panes(page, "iPhone 14 Pro")

            # Scroll horizontally to demonstrate frozen panes visually in screenshot
            page.get_by_test_id("excursion-matrix-scroll-container").evaluate("el => { el.scrollLeft = 280; el.scrollTop = 140; }")
            time.sleep(0.4)
            page.screenshot(path=os.path.join(ARTIFACT_DIR, "mobile_iphone14_excursion_scrolled_frozen.png"))
            page.get_by_test_id("excursion-matrix-scroll-container").evaluate("el => { el.scrollLeft = 0; el.scrollTop = 0; }")
            time.sleep(0.3)

            verify_touch_ergonomics_and_docked_bar(page, "iPhone 14 Pro", "mobile_iphone14_excursion")

            # 1B. Standalone Mobile Guide Portal (/guide/tours/6098) — same unified component!
            print("\n--- Verifying Standalone Guide Portal (/guide/tours/6098) on iPhone 14 Pro ---")
            page.goto(f"{BASE_URL}/guide/tours/6098", wait_until="networkidle")
            time.sleep(2.5)
            assert page.locator("text=Guide Excursion & Tour Pack Sales Portal").is_visible(), "Standalone guide portal failed to load!"
            page.get_by_test_id("excursion-matrix-scroll-container").scroll_into_view_if_needed()
            time.sleep(0.4)
            verify_2d_freeze_panes(page, "iPhone 14 Pro (Standalone Guide Portal)")
            page.screenshot(path=os.path.join(ARTIFACT_DIR, "mobile_iphone14_guide_standalone.png"))
            iphone_ctx.close()
            print("PASS [Profile 1]: iPhone 14 Pro 2D freeze panes, 44px touch targets & docked summary verified!")

            # =========================================================================
            # PROFILE 2: Samsung Galaxy S24 (412x915, Android Chrome)
            # =========================================================================
            print("\n================================================================================")
            print("PROFILE 2: Samsung Galaxy S24 (412x915) — Android Chrome Mobile Verification")
            print("================================================================================")
            android_ctx = browser.new_context(
                viewport={"width": 412, "height": 915},
                device_scale_factor=2.625,
                is_mobile=True,
                has_touch=True,
                user_agent="Mozilla/5.0 (Linux; Android 14; SM-S921B) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Mobile Safari/537.36",
            )
            apage = android_ctx.new_page()
            apage.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({SESSION_JSON}));")
            apage.goto(f"{BASE_URL}/projects/5063/tours/6098?tab=excursions", wait_until="networkidle")
            time.sleep(2.5)
            apage.get_by_test_id("excursion-matrix-scroll-container").scroll_into_view_if_needed()
            time.sleep(0.4)

            verify_2d_freeze_panes(apage, "Galaxy S24")
            verify_touch_ergonomics_and_docked_bar(apage, "Galaxy S24", "mobile_galaxy_s24_excursion")
            apage.get_by_test_id("excursion-matrix-scroll-container").evaluate("el => { el.scrollLeft = 240; el.scrollTop = 120; }")
            time.sleep(0.3)
            apage.screenshot(path=os.path.join(ARTIFACT_DIR, "mobile_galaxy_s24_excursion_verified.png"))
            android_ctx.close()
            print("PASS [Profile 2]: Samsung Galaxy S24 2D freeze panes, touch ergonomics & docked bar verified!")

            # =========================================================================
            # PROFILE 3: iPad Mini / Tablet (768x1024) — Adaptive Desktop/Tablet Bar
            # =========================================================================
            print("\n================================================================================")
            print("PROFILE 3: iPad Mini (768x1024) — Tablet Adaptive Layout Verification")
            print("================================================================================")
            ipad_ctx = browser.new_context(
                viewport={"width": 768, "height": 1024},
                device_scale_factor=2,
                is_mobile=False,
                has_touch=True,
            )
            tpage = ipad_ctx.new_page()
            tpage.add_init_script(f"localStorage.setItem('uno_erp_user_session', JSON.stringify({SESSION_JSON}));")
            tpage.goto(f"{BASE_URL}/projects/5063/tours/6098?tab=excursions", wait_until="networkidle")
            time.sleep(2.5)
            tpage.get_by_test_id("excursion-matrix-scroll-container").scroll_into_view_if_needed()
            time.sleep(0.4)

            verify_2d_freeze_panes(tpage, "iPad Mini")
            # At md (768px), desktop slim summary bar is visible and mobile docked bar is hidden
            assert tpage.locator("#summary-section-all").is_visible(), "[iPad Mini] Slim breakdown summary section not visible at 768px!"
            assert not tpage.get_by_test_id("mobile-docked-summary-bar").is_visible(), "[iPad Mini] Mobile docked bar should be hidden at >=768px!"
            tpage.screenshot(path=os.path.join(ARTIFACT_DIR, "tablet_ipad_mini_excursion_verified.png"))
            ipad_ctx.close()
            print("PASS [Profile 3]: iPad Mini adaptive layout & freeze-pane matrix verified!")

            print("\n================================================================================")
            print("ALL MOBILE VIEWPORT E2E TESTS PASSED (iPhone 14 Pro, Galaxy S24, iPad Mini)!")
            print("================================================================================")
        finally:
            browser.close()


if __name__ == "__main__":
    test_excursion_mobile_viewports()
