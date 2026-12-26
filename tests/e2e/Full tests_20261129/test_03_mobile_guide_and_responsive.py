"""
Partition 3: Mobile Guide Excursion Sales & Responsive Verification
Suite: Full tests_20261129 (UNO ERP 29112026 baseline, commit 7eb5828)
Target: EXCLUSIVELY http://localhost:8001

Verifies standalone single-page Guide Excursion Sales (/guide/tours/6098) on:
  - Profile 1: iPhone 14 Pro (390x844, is_mobile=True, has_touch=True, dpr=3)
      * TC-MOB-01: Single-page /guide/tours/6098 renders cleanly on 390x844
      * TC-MOB-02: 2D Excel freeze-pane geometry (dx <= 2.5px, dy <= 2.5px on anchor, pax col & footer)
      * TC-MOB-03: >= 44px touch target cell ergonomics (width >= 60px, height >= 44px, button >= 30x30px)
      * TC-MOB-04: Docked sticky bottom summary bar + live tap revenue update/restore + expandable 3-method drawer
  - Profile 2: iPad Mini (768x1024, has_touch=True, dpr=2)
      * TC-MOB-05: 2D Excel freeze-pane geometry on tablet viewport (768x1024)
      * TC-MOB-06: Adaptive tablet layout (desktop slim summary bar visible, mobile docked bar hidden at >= 768px)
"""

from __future__ import annotations

import argparse
import os
import sys
import time
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Callable, Dict, List, Optional, Tuple

from playwright.sync_api import Locator, Page, sync_playwright

from common import (
    ADMIN_EMAIL,
    ADMIN_PASSWORD,
    CHROME_PATH,
    DEFAULT_BASE_URL,
    EVIDENCE_DIR,
    SCREENSHOTS_DIR,
    PartitionResult,
    ScreenshotEvidence,
    TestCaseResult,
    assert_non_production_target,
    capture_screenshot,
    format_badge,
    login_api,
    write_json,
)

TOUR_ID: int = 6098


def _assert_bbox(locator: Locator, label: str) -> Dict[str, float]:
    box = locator.bounding_box()
    assert box is not None, f"Bounding box is None for {label}"
    return box


def _verify_2d_freeze_panes(page: Page, device_label: str) -> Dict[str, float]:
    scroll_box = page.get_by_test_id("excursion-matrix-scroll-container")
    assert scroll_box.is_visible(), f"[{device_label}] Matrix scroll container not visible"
    scroll_box.scroll_into_view_if_needed()
    time.sleep(0.4)

    metrics: Dict[str, int] = scroll_box.evaluate(
        "el => ({ sw: el.scrollWidth, cw: el.clientWidth, sh: el.scrollHeight, ch: el.clientHeight })"
    )
    assert metrics["sw"] > metrics["cw"], (
        f"[{device_label}] Expected horizontal overflow (sw={metrics['sw']} <= cw={metrics['cw']})"
    )

    anchor = page.get_by_test_id("matrix-freeze-anchor")
    assert anchor.is_visible(), f"[{device_label}] Top-left freeze anchor not visible"
    anchor_before = _assert_bbox(anchor, f"{device_label} anchor before scroll")

    first_pax = page.locator('[data-testid^="matrix-pax-cell-"]').first
    assert first_pax.is_visible(), f"[{device_label}] First passenger frozen cell not visible"
    pax_before = _assert_bbox(first_pax, f"{device_label} first pax before scroll")

    footer_anchor = page.get_by_test_id("matrix-footer-anchor")
    footer_before: Optional[Dict[str, float]] = footer_anchor.bounding_box() if footer_anchor.count() > 0 else None

    target_x = min(380, max(120, metrics["sw"] - metrics["cw"]))
    target_y = min(240, max(0, metrics["sh"] - metrics["ch"]))
    actual = scroll_box.evaluate(
        f"el => {{ el.scrollLeft = {target_x}; el.scrollTop = {target_y}; return {{ sl: el.scrollLeft, st: el.scrollTop }}; }}"
    )
    time.sleep(0.4)
    assert actual["sl"] > 50, f"[{device_label}] Matrix failed to scroll horizontally (sl={actual['sl']})"

    anchor_after = _assert_bbox(anchor, f"{device_label} anchor after scroll")
    dx_anchor = round(abs(anchor_after["x"] - anchor_before["x"]), 2)
    dy_anchor = round(abs(anchor_after["y"] - anchor_before["y"]), 2)
    assert dx_anchor <= 2.5, f"[{device_label}] Top-left anchor drifted horizontally by {dx_anchor}px (> 2.5px)"
    assert dy_anchor <= 2.5, f"[{device_label}] Top-left anchor drifted vertically by {dy_anchor}px (> 2.5px)"

    pax_after = _assert_bbox(first_pax, f"{device_label} first pax after scroll")
    dx_pax = round(abs(pax_after["x"] - pax_before["x"]), 2)
    assert dx_pax <= 2.5, f"[{device_label}] Frozen passenger column drifted horizontally by {dx_pax}px (> 2.5px)"

    dx_footer = 0.0
    if footer_before is not None:
        footer_after = _assert_bbox(footer_anchor, f"{device_label} footer anchor after scroll")
        dx_footer = round(abs(footer_after["x"] - footer_before["x"]), 2)
        assert dx_footer <= 2.5, f"[{device_label}] Frozen footer anchor drifted horizontally by {dx_footer}px (> 2.5px)"

    return {
        "scrollLeft": float(actual["sl"]),
        "scrollTop": float(actual["st"]),
        "dx_anchor": dx_anchor,
        "dy_anchor": dy_anchor,
        "dx_pax": dx_pax,
        "dx_footer": dx_footer,
    }


def run_partition_03(
    base_url: str = DEFAULT_BASE_URL,
    output_dir: Path = EVIDENCE_DIR,
    screenshots_dir: Path = SCREENSHOTS_DIR,
) -> PartitionResult:
    base_url = assert_non_production_target(base_url)
    started_dt = datetime.now(timezone.utc)
    t_start = time.perf_counter()

    print("=" * 90, flush=True)
    print("PARTITION 3: MOBILE GUIDE EXCURSION SALES & RESPONSIVE VIEWPORTS (390x844 & 768x1024)", flush=True)
    print(f"Target Base URL : {base_url}", flush=True)
    print("=" * 90, flush=True)

    cases: List[TestCaseResult] = []
    screenshots: List[ScreenshotEvidence] = []

    def snap(page: Page, filename: str, desc: str) -> str:
        ev = capture_screenshot(page, screenshots_dir, filename, desc, full_page=False)
        screenshots.append(ev)
        return ev.filename

    def run_case(
        test_id: str,
        name: str,
        category: str,
        fn: Callable[[], Tuple[str, Optional[str], Dict[str, Any]]],
    ) -> None:
        c0 = time.perf_counter()
        try:
            details, ss_name, meta = fn()
            elapsed = round((time.perf_counter() - c0) * 1000, 2)
            cases.append(
                TestCaseResult(
                    test_id=test_id,
                    name=name,
                    category=category,
                    passed=True,
                    duration_ms=elapsed,
                    details=details,
                    screenshot=ss_name,
                    metadata=meta,
                )
            )
            print(f"{format_badge(True)} | {test_id:<9} | {elapsed:>7.1f} ms | {name} -> {details}", flush=True)
        except Exception as exc:
            elapsed = round((time.perf_counter() - c0) * 1000, 2)
            cases.append(
                TestCaseResult(
                    test_id=test_id,
                    name=name,
                    category=category,
                    passed=False,
                    duration_ms=elapsed,
                    error=str(exc),
                )
            )
            print(f"{format_badge(False)} | {test_id:<9} | {elapsed:>7.1f} ms | {name} -> ERROR: {exc}", flush=True)

    admin_session = login_api(base_url, ADMIN_EMAIL, ADMIN_PASSWORD)
    session_json = admin_session.to_browser_session_json()

    with sync_playwright() as p:
        launch_kwargs: Dict[str, Any] = {
            "headless": True,
            "args": ["--no-sandbox", "--disable-gpu", "--disable-dev-shm-usage"],
        }
        if os.path.exists(CHROME_PATH):
            launch_kwargs["executable_path"] = CHROME_PATH
        browser = p.chromium.launch(**launch_kwargs)

        try:
            # ==================================================================
            # PROFILE 1: iPhone 14 Pro (390x844) — Standalone /guide/tours/6098
            # ==================================================================
            iphone_ctx = browser.new_context(
                viewport={"width": 390, "height": 844},
                device_scale_factor=3,
                is_mobile=True,
                has_touch=True,
                ignore_https_errors=True,
                user_agent=(
                    "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) "
                    "AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1"
                ),
            )
            try:
                ipage = iphone_ctx.new_page()
                ipage.add_init_script(f"localStorage.setItem('uno_erp_user_session', {session_json!r});")

                def tc_mob_01() -> Tuple[str, Optional[str], Dict[str, Any]]:
                    ipage.goto(f"{base_url}/guide/tours/{TOUR_ID}", wait_until="networkidle", timeout=30000)
                    ipage.wait_for_timeout(2200)
                    assert ipage.locator("text=Guide Excursion & Tour Pack Sales Portal").is_visible(), (
                        "Standalone Guide Excursion Sales Portal header not visible on iPhone 14 Pro"
                    )
                    assert ipage.get_by_test_id("excursion-matrix-scroll-container").is_visible(), "Matrix missing on iPhone"
                    ss = snap(ipage, "mob_01_iphone14_guide_initial.png", "iPhone 14 Pro (390x844) Standalone Guide Excursion Sales")
                    return f"/guide/tours/{TOUR_ID} rendered cleanly on 390x844 mobile viewport", ss, {"viewport": "390x844"}

                run_case("TC-MOB-01", "iPhone 14 Pro (390x844) — Standalone Guide Portal Render", "Mobile iPhone", tc_mob_01)

                def tc_mob_02() -> Tuple[str, Optional[str], Dict[str, Any]]:
                    geo = _verify_2d_freeze_panes(ipage, "iPhone 14 Pro (390x844)")
                    ss = snap(ipage, "mob_02_iphone14_2d_freeze_scrolled.png", "iPhone 14 Pro (390x844) 2D Freeze-Pane Scrolled Geometry")
                    ipage.get_by_test_id("excursion-matrix-scroll-container").evaluate("el => { el.scrollLeft = 0; el.scrollTop = 0; }")
                    time.sleep(0.3)
                    return (
                        f"2D freeze panes locked: dx_anchor={geo['dx_anchor']}px, dy_anchor={geo['dy_anchor']}px, "
                        f"dx_pax={geo['dx_pax']}px, dx_footer={geo['dx_footer']}px (all <= 2.5px)",
                        ss,
                        geo,
                    )

                run_case("TC-MOB-02", "iPhone 14 Pro (390x844) — 2D Excel Freeze-Pane Geometry (<=2.5px)", "Mobile iPhone", tc_mob_02)

                def tc_mob_03() -> Tuple[str, Optional[str], Dict[str, Any]]:
                    first_cell = ipage.locator('[data-testid^="matrix-exc-cell-"], [data-testid^="matrix-pkg-cell-"]').first
                    assert first_cell.is_visible(), "No interactive matrix cell visible on iPhone"
                    cell_box = _assert_bbox(first_cell, "iPhone matrix cell")
                    btn_box = _assert_bbox(first_cell.locator("button").first, "iPhone cell toggle button")
                    assert cell_box["width"] >= 60.0, f"Cell width {cell_box['width']:.1f}px < 60px"
                    assert cell_box["height"] >= 44.0, f"Cell height {cell_box['height']:.1f}px < 44px touch target minimum"
                    assert btn_box["width"] >= 30.0 and btn_box["height"] >= 30.0, (
                        f"Toggle button {btn_box['width']:.1f}x{btn_box['height']:.1f}px < 30x30px"
                    )
                    return (
                        f"Cell={cell_box['width']:.1f}x{cell_box['height']:.1f}px (>=60x44px), "
                        f"Button={btn_box['width']:.1f}x{btn_box['height']:.1f}px",
                        None,
                        {"cell": cell_box, "button": btn_box},
                    )

                run_case("TC-MOB-03", "iPhone 14 Pro (390x844) — Touch Target Ergonomics (>=44px)", "Mobile iPhone", tc_mob_03)

                def tc_mob_04() -> Tuple[str, Optional[str], Dict[str, Any]]:
                    docked = ipage.get_by_test_id("mobile-docked-summary-bar")
                    assert docked.is_visible(), "Mobile docked summary bar missing on 390x844"
                    dbox = _assert_bbox(docked, "iPhone docked summary bar")
                    vh = int(ipage.evaluate("window.innerHeight"))
                    bottom_gap = round(abs((dbox["y"] + dbox["height"]) - vh), 2)
                    assert bottom_gap <= 4.0, f"Docked summary bar not pinned to viewport bottom (gap={bottom_gap}px)"

                    # Real tap -> revenue dynamically updates -> second tap restores exact initial state
                    rev_el = ipage.get_by_test_id("mobile-docked-revenue-value")
                    rev_before = rev_el.inner_text().strip()
                    first_cell = ipage.locator('[data-testid^="matrix-exc-cell-"], [data-testid^="matrix-pkg-cell-"]').first
                    first_cell.click()
                    time.sleep(0.5)
                    rev_after = rev_el.inner_text().strip()
                    assert rev_after != rev_before, f"Live tap did not update docked revenue ({rev_before} == {rev_after})"

                    first_cell.click()
                    time.sleep(0.5)
                    rev_restored = rev_el.inner_text().strip()
                    assert rev_restored == rev_before, f"Restore tap failed ({rev_restored} != {rev_before})"

                    # Expand drawer -> verify 3-method breakdown -> capture screenshot -> collapse
                    exp_btn = ipage.get_by_test_id("mobile-summary-expand-btn")
                    exp_btn.click()
                    time.sleep(0.4)
                    drawer = ipage.get_by_test_id("mobile-summary-drawer")
                    assert drawer.is_visible(), "Expandable mobile financial drawer failed to open"
                    dtxt = drawer.inner_text()
                    assert "Cash EUR" in dtxt, "Cash EUR missing in mobile drawer"
                    assert "Credit Card POS" in dtxt, "Credit Card POS missing in mobile drawer"
                    assert "Agency Pre-paid" in dtxt, "Agency Pre-paid missing in mobile drawer"
                    ss = snap(ipage, "mob_04_iphone14_drawer_expanded.png", "iPhone 14 Pro (390x844) Docked Financial Drawer Expanded")

                    exp_btn.click()
                    time.sleep(0.3)
                    assert drawer.count() == 0, "Mobile financial drawer failed to collapse"
                    return (
                        f"Docked bar pinned (gap={bottom_gap}px), live tap {rev_before}->{rev_after}->{rev_restored}, "
                        f"3-method drawer expand/collapse verified",
                        ss,
                        {"bottom_gap_px": bottom_gap, "rev_before": rev_before, "rev_after": rev_after},
                    )

                run_case("TC-MOB-04", "iPhone 14 Pro (390x844) — Docked Financial Bar, Live Tap & Expandable Drawer", "Mobile iPhone", tc_mob_04)
            finally:
                iphone_ctx.close()

            # ==================================================================
            # PROFILE 2: iPad Mini (768x1024) — Tablet Adaptive Layout
            # ==================================================================
            ipad_ctx = browser.new_context(
                viewport={"width": 768, "height": 1024},
                device_scale_factor=2,
                is_mobile=False,
                has_touch=True,
                ignore_https_errors=True,
            )
            try:
                tpage = ipad_ctx.new_page()
                tpage.add_init_script(f"localStorage.setItem('uno_erp_user_session', {session_json!r});")
                tpage.goto(f"{base_url}/guide/tours/{TOUR_ID}", wait_until="networkidle", timeout=30000)
                tpage.wait_for_timeout(2200)

                def tc_mob_05() -> Tuple[str, Optional[str], Dict[str, Any]]:
                    geo = _verify_2d_freeze_panes(tpage, "iPad Mini (768x1024)")
                    ss = snap(tpage, "mob_05_ipad_mini_2d_freeze.png", "iPad Mini (768x1024) 2D Freeze-Pane Scrolled Geometry")
                    tpage.get_by_test_id("excursion-matrix-scroll-container").evaluate("el => { el.scrollLeft = 0; el.scrollTop = 0; }")
                    time.sleep(0.3)
                    return (
                        f"iPad Mini 2D freeze panes locked: dx_anchor={geo['dx_anchor']}px, dy_anchor={geo['dy_anchor']}px, "
                        f"dx_pax={geo['dx_pax']}px (all <= 2.5px)",
                        ss,
                        geo,
                    )

                run_case("TC-MOB-05", "iPad Mini (768x1024) — 2D Excel Freeze-Pane Geometry (<=2.5px)", "Tablet iPad Mini", tc_mob_05)

                def tc_mob_06() -> Tuple[str, Optional[str], Dict[str, Any]]:
                    tpage.evaluate("window.scrollTo(0, 0)")
                    time.sleep(0.4)
                    slim = tpage.locator("#summary-section-all")
                    assert slim.is_visible(), "Tablet (>=768px) slim breakdown summary bar not visible"
                    assert not tpage.get_by_test_id("mobile-docked-summary-bar").is_visible(), (
                        "Mobile docked bottom bar should be hidden at >= 768px viewport"
                    )
                    ss = snap(tpage, "mob_06_ipad_mini_adaptive_layout.png", "iPad Mini (768x1024) Adaptive Slim Summary Layout")
                    return "Adaptive 768px layout verified: slim breakdown visible, mobile docked bar hidden", ss, {}

                run_case("TC-MOB-06", "iPad Mini (768x1024) — Adaptive Tablet Financial Summary Layout", "Tablet iPad Mini", tc_mob_06)
            finally:
                ipad_ctx.close()
        finally:
            browser.close()

    finished_dt = datetime.now(timezone.utc)
    total_sec = round(time.perf_counter() - t_start, 2)
    passed = sum(1 for c in cases if c.passed)
    failed = sum(1 for c in cases if not c.passed)

    result = PartitionResult(
        partition_id="P3",
        partition_name="Mobile Guide Excursion Sales & Responsive Viewports",
        target_base_url=base_url,
        started_at=started_dt.isoformat(),
        finished_at=finished_dt.isoformat(),
        duration_seconds=total_sec,
        total=len(cases),
        passed=passed,
        failed=failed,
        cases=cases,
        screenshots=screenshots,
    )
    out_path = output_dir / "partition_03_mobile_responsive.json"
    write_json(out_path, result.to_dict())

    print("-" * 90, flush=True)
    print(
        f"PARTITION 3 SUMMARY: {passed}/{len(cases)} Passed, {failed} Failed, "
        f"{len(screenshots)} Screenshots in {total_sec}s -> {out_path}",
        flush=True,
    )
    print("=" * 90, flush=True)
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Partition 3: Mobile Guide & Responsive Viewports")
    parser.add_argument("--base-url", type=str, default=DEFAULT_BASE_URL)
    args = parser.parse_args()
    res = run_partition_03(args.base_url)
    sys.exit(0 if res.failed == 0 else 1)
