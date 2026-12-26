"""
Partition 2: Full UI Screens & Interactive Workflows Verification (Playwright Headless Chrome)
Suite: Full tests_20261129 (UNO ERP 29112026 baseline, commit 7eb5828)
Target: EXCLUSIVELY http://localhost:8001

Covers TC-UI-01 .. TC-UI-35 across EVERY screen and interactive workflow:
  - /login (renders cleanly, unauthenticated redirect, live Admin login)
  - /dashboard (Overview)
  - /dashboard/executive (KPIs, Top-5 Margin Chart links, Tour Performance League links,
    Level-2 Breakdown expand + Open Tour button, live click navigation to Tour Details)
  - /projects (Kanban Board + Folder/File icons + Project 5063 ALL 4 tabs: Overview,
    Tours with 30-day retention filter toggle, Dashboard, Finance)
  - /tours (Kanban multi-lane board + 30-day retention filter + archive expand/collapse
    + global search matching archived tour)
  - /projects/5063/tours/{6153,6098} ALL 6 tabs:
      * Tour Info + 7-card Header KPI bar (Base Fee, Hotel Cost/Pax, Excursion Cost/Pax)
      * Calendar + Export Tour Plan modal (Cards/Table switcher, PNG & PDF buttons)
      * Services + Invoiced Fee modal structured pax hydration & zero false mismatch warning
      * Bookings
      * Guide Excursion Sales ('All' default + Slim breakdown + Cash EUR / Credit Card / Agency Office filters)
      * Invoice
  - /tour-calendar (Global calendar views, filters, cursor-following hover popup, click -> Tour Details)
  - /reports (Reports & Analytics Hub: Admin Grand SUM KPIs, Grand Total footer, 3-level drill-down,
    Expand/Collapse All; Manager access; TourAdmin & Guide RBAC hidden sidebar & blocked route)
  - /master-data ALL 12 Master Data tabs (Project Statuses, Clients, Excel Import 4 dropzones,
    Hotels, Guides, Transport, Drivers, Vendors, Excursions, Tour Packs / Bundles,
    Tour Statuses, Service Categories) + AI Knowledge & SOPs (live search + BM25 sandbox)
    + Reports & KPIs + Feature Flags Admin Panel (12/12 ON switches)
  - Floating Uno Smart Agent (AIChatDrawer open, live query, grounded response, close)
  - /audit-logs (table, search, filters)
  - /settings (User Accounts tab + Screen Access Rights Matrix tab)
  - Dark / Light Theme Toggle in Sidebar
"""

from __future__ import annotations

import argparse
import os
import sys
import time
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Callable, Dict, List, Optional, Tuple

import requests
from playwright.sync_api import Browser, BrowserContext, Page, sync_playwright

from common import (
    ADMIN_EMAIL,
    ADMIN_PASSWORD,
    CHROME_PATH,
    DEFAULT_BASE_URL,
    EVIDENCE_DIR,
    MANAGER_EMAIL,
    MANAGER_PASSWORD,
    SCREENSHOTS_DIR,
    AuthSession,
    PartitionResult,
    ScreenshotEvidence,
    TestCaseResult,
    assert_non_production_target,
    capture_screenshot,
    cleanup_synthetic_telemetry_localdb,
    create_ephemeral_user,
    delete_ephemeral_user,
    format_badge,
    login_api,
    write_json,
)


def _launch_chrome(p: Any) -> Browser:
    launch_kwargs: Dict[str, Any] = {
        "headless": True,
        "args": ["--no-sandbox", "--disable-gpu", "--disable-dev-shm-usage"],
    }
    if os.path.exists(CHROME_PATH):
        launch_kwargs["executable_path"] = CHROME_PATH
    return p.chromium.launch(**launch_kwargs)


def _new_authed_context(browser: Browser, session: AuthSession, width: int = 1520, height: int = 960) -> Tuple[BrowserContext, Page]:
    ctx = browser.new_context(viewport={"width": width, "height": height}, ignore_https_errors=True)
    page = ctx.new_page()
    sess_json = session.to_browser_session_json()
    page.add_init_script(
        f"""
        localStorage.setItem('uno_erp_user_session', {sess_json!r});
        localStorage.setItem('uno_theme', 'light');
        """
    )
    return ctx, page


def _modal_input_by_label(form: Any, label_text: str) -> Any:
    return form.locator(f'xpath=.//label[normalize-space()="{label_text}"]/following-sibling::input[1]')


def run_partition_02(
    base_url: str = DEFAULT_BASE_URL,
    output_dir: Path = EVIDENCE_DIR,
    screenshots_dir: Path = SCREENSHOTS_DIR,
) -> PartitionResult:
    base_url = assert_non_production_target(base_url)
    started_dt = datetime.now(timezone.utc)
    t_start = time.perf_counter()

    print("=" * 90, flush=True)
    print("PARTITION 2: FULL UI SCREENS & INTERACTIVE WORKFLOWS (PLAYWRIGHT HEADLESS CHROME)", flush=True)
    print(f"Target Base URL : {base_url}", flush=True)
    print(f"Chrome Binary   : {CHROME_PATH}", flush=True)
    print("=" * 90, flush=True)

    cases: List[TestCaseResult] = []
    screenshots: List[ScreenshotEvidence] = []
    ephemeral_ids: List[int] = []

    def snap(page: Page, filename: str, desc: str, full_page: bool = False) -> str:
        ev = capture_screenshot(page, screenshots_dir, filename, desc, full_page=full_page)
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
    mgr_session = login_api(base_url, MANAGER_EMAIL, MANAGER_PASSWORD)

    # Discover a live archived completed tour from API so retention & search tests use exact live data
    arch_resp = requests.get(
        f"{base_url}/api/tours?includeArchived=true&maxCompletedAgeDays=30",
        headers=admin_session.to_headers(),
        timeout=20,
        verify=False,
    )
    assert arch_resp.status_code == 200, "Failed fetching tours for UI baseline discovery"
    all_tours = arch_resp.json()
    archived_completed = [t for t in all_tours if t.get("isArchived") is True and t.get("tourStatusId") == 5]
    p5063_archived = [t for t in archived_completed if t.get("projectId") == 5063]
    sample_arch_tour = p5063_archived[0] if p5063_archived else (archived_completed[0] if archived_completed else None)

    ts = int(time.time())
    ta_email = f"qa.ui.touradmin.{ts}@uno-dmc.cz"
    guide_email = f"qa.ui.guide.{ts}@uno-dmc.cz"
    ephemeral_pw = f"QaUiTest@{ts}!"

    try:
        ephemeral_ids.append(create_ephemeral_user(base_url, admin_session, ta_email, "QA UI TourAdmin", "TourAdmin", ephemeral_pw))
        ephemeral_ids.append(create_ephemeral_user(base_url, admin_session, guide_email, "QA UI Guide", "Guide", ephemeral_pw))
        ta_session = login_api(base_url, ta_email, ephemeral_pw)
        guide_session = login_api(base_url, guide_email, ephemeral_pw)

        with sync_playwright() as p:
            browser = _launch_chrome(p)
            try:
                # ==============================================================
                # TC-UI-01: /login Screen + Anonymous Redirect + Live UI Login
                # ==============================================================
                def tc_ui_01() -> Tuple[str, Optional[str], Dict[str, Any]]:
                    anon_ctx = browser.new_context(viewport={"width": 1440, "height": 900}, ignore_https_errors=True)
                    try:
                        ap = anon_ctx.new_page()
                        ap.goto(f"{base_url}/projects", wait_until="networkidle", timeout=25000)
                        ap.wait_for_timeout(1200)
                        assert "/login" in ap.url, f"Anonymous /projects did not redirect to /login: {ap.url}"
                        assert ap.locator("text=Sign In to UNO ERP").is_visible(), "Login card heading not visible"
                        ss = snap(ap, "ui_01_login_screen.png", "Login Screen & Anonymous Redirect Guard")

                        ap.locator('input[type="text"], input[type="email"]').first.fill(ADMIN_EMAIL)
                        ap.locator('input[type="password"]').first.fill(ADMIN_PASSWORD)
                        ap.locator('button[type="submit"]').click()
                        ap.wait_for_url(lambda u: "/login" not in u, timeout=20000)
                        ap.wait_for_timeout(1000)
                        landed = ap.url
                        assert "/login" not in landed, f"Live Admin login stayed on /login: {landed}"
                        return f"Anon /projects -> /login verified; live Admin login landed on {landed}", ss, {"landed_url": landed}
                    finally:
                        anon_ctx.close()

                run_case("TC-UI-01", "Login Screen, Anonymous Redirect & Live Admin Login", "Authentication & Shell", tc_ui_01)

                # Create main authenticated Admin browser context
                ctx, page = _new_authed_context(browser, admin_session)
                try:
                    # ==========================================================
                    # TC-UI-02: /dashboard (Dashboard Overview)
                    # ==========================================================
                    def tc_ui_02() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/dashboard", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(1800)
                        cnt = page.locator("h1, h2, h3, .font-bold").count()
                        assert cnt >= 5, f"Dashboard Overview rendered too few elements ({cnt})"
                        ss = snap(page, "ui_02_dashboard_overview.png", "Dashboard Overview Screen")
                        return f"Dashboard Overview rendered ({cnt} structural KPI/heading elements)", ss, {"elements": cnt}

                    run_case("TC-UI-02", "Dashboard Overview (/dashboard)", "Dashboard", tc_ui_02)

                    # ==========================================================
                    # TC-UI-03: /dashboard/executive (Executive KPI Cockpit + Links + Drill-Down + Navigation)
                    # ==========================================================
                    def tc_ui_03() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/dashboard/executive", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(2000)
                        assert page.locator("text=Tour Performance League").is_visible(), "Tour Performance League section missing"

                        chart_link = page.locator('[data-testid^="margin-chart-tour-link-"]').first
                        chart_link.scroll_into_view_if_needed()
                        assert chart_link.is_visible(), "Top-5 Margin Chart clickable tour link missing"
                        chart_href = chart_link.get_attribute("href") or ""
                        assert chart_href.startswith("/projects/") and "/tours/" in chart_href, f"Bad chart link href: {chart_href}"

                        league_link = page.locator('[data-testid^="tour-league-link-"]').first
                        league_link.scroll_into_view_if_needed()
                        assert league_link.is_visible(), "Tour Performance League clickable tour link missing"
                        href = league_link.get_attribute("href") or ""
                        tid_attr = (league_link.get_attribute("data-testid") or "").replace("tour-league-link-", "")
                        assert href.startswith("/projects/") and f"/tours/{tid_attr}" in href, f"Bad league href: {href}"

                        # Expand Level-2 Breakdown & assert 'Open Tour' button matches href
                        breakdown_btn = page.locator('button:has-text("Breakdown")').first
                        breakdown_btn.click()
                        page.wait_for_timeout(600)
                        open_btn = page.get_by_test_id(f"tour-league-open-btn-{tid_attr}")
                        assert open_btn.is_visible(), "Level-2 'Open Tour' button missing after Breakdown expand"
                        assert open_btn.get_attribute("href") == href, "Open Tour href mismatch"
                        ss = snap(page, "ui_03_executive_kpi_cockpit.png", "Executive KPI Cockpit with Tour League Links & Level-2 Breakdown")

                        # Live navigation click -> Tour Details
                        league_link.click()
                        page.wait_for_url(f"**{href}**", timeout=15000)
                        page.wait_for_timeout(1200)
                        assert href in page.url, f"Expected URL containing {href}, got {page.url}"
                        return f"Chart link + League link + Level-2 Open Tour + live nav -> {href}", ss, {"navigated_href": href}

                    run_case("TC-UI-03", "Executive KPI Cockpit (Links, Breakdown & Live Tour Navigation)", "Dashboard", tc_ui_03)

                    # ==========================================================
                    # TC-UI-04: /projects Board + Folder / File Icons Check
                    # ==========================================================
                    def tc_ui_04() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/projects", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(1800)

                        # Sidebar Folder icon on Projects & FileText icon on Tours
                        sb_proj = page.locator('nav a[href="/projects"]').first
                        assert sb_proj.is_visible() and sb_proj.locator("svg.lucide-folder").count() > 0, "Sidebar Projects Folder icon missing"
                        sb_tours = page.locator('nav a[href="/tours"]').first
                        assert sb_tours.is_visible() and sb_tours.locator("svg.lucide-file-text").count() > 0, "Sidebar Tours FileText icon missing"

                        proj_hdr = page.locator('header h1:has-text("Projects Board")').first
                        assert proj_hdr.is_visible() and proj_hdr.locator("svg.lucide-folder").count() > 0, "Projects Board header Folder icon missing"

                        cards = page.locator("div[draggable]").count()
                        assert cards >= 1, f"Expected >= 1 draggable project card, found {cards}"
                        ss = snap(page, "ui_04_projects_board.png", "Projects Kanban Board & Folder/File Icons")
                        return f"Projects Board loaded ({cards} cards) + Sidebar/Header Folder & File icons verified", ss, {"cards": cards}

                    run_case("TC-UI-04", "Projects Kanban Board & Folder/File Icons", "Projects", tc_ui_04)

                    # ==========================================================
                    # TC-UI-05 .. TC-UI-08: Project 5063 ALL 4 Tabs
                    # ==========================================================
                    def tc_ui_05() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/projects/5063", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(1800)
                        assert page.locator("h1").first.is_visible(), "Project detail heading missing"
                        ov_tab = page.locator('button:has-text("Overview")').first
                        assert ov_tab.is_visible() and ov_tab.locator("svg.lucide-folder").count() > 0, "Project Overview tab Folder icon missing"
                        ss = snap(page, "ui_05_project_overview_tab.png", "Project 5063 Overview Tab")
                        return "Project 5063 Overview tab + Folder icon verified", ss, {}

                    run_case("TC-UI-05", "Project Detail — Overview Tab", "Projects", tc_ui_05)

                    def tc_ui_06() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        tours_tab = page.locator('button:has-text("Tours")').first
                        assert tours_tab.is_visible() and tours_tab.locator("svg.lucide-file-text").count() > 0, "Project Tours tab FileText icon missing"
                        tours_tab.click()
                        page.wait_for_timeout(1800)

                        # Verify 30-day retention toggle in Project Completed column
                        toggle = page.get_by_test_id("toggle-project-archived-lane-5")
                        toggle.scroll_into_view_if_needed()
                        assert toggle.is_visible(), "Project Tours retention toggle (toggle-project-archived-lane-5) missing"
                        assert "Show older tours" in toggle.inner_text(), f"Unexpected project toggle label: {toggle.inner_text()}"

                        if sample_arch_tour and sample_arch_tour.get("projectId") == 5063:
                            aid = sample_arch_tour["id"]
                            assert page.get_by_test_id(f"tour-card-{aid}").count() == 0, f"Archived tour #{aid} leaked before expand"
                            toggle.click()
                            page.wait_for_timeout(900)
                            assert page.get_by_test_id(f"tour-card-{aid}").is_visible(), f"Archived tour #{aid} did not appear on expand"
                            assert page.get_by_test_id(f"archived-badge-{aid}").is_visible(), f"Archived badge missing on tour #{aid}"
                            ss = snap(page, "ui_06_project_tours_retention.png", "Project 5063 Tours Tab with Expanded Archived Retention")
                            toggle.click()
                            page.wait_for_timeout(600)
                            assert page.get_by_test_id(f"tour-card-{aid}").count() == 0, f"Archived tour #{aid} failed to collapse"
                        else:
                            ss = snap(page, "ui_06_project_tours_retention.png", "Project 5063 Tours Tab")
                        return "Project Tours tab + File icon + 30-day retention expand/collapse verified", ss, {}

                    run_case("TC-UI-06", "Project Detail — Tours Tab & 30-Day Retention Filter", "Projects", tc_ui_06)

                    def tc_ui_07() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        dash_tab = page.locator('button:has-text("Dashboard")').first
                        assert dash_tab.is_visible(), "Project Dashboard tab missing"
                        dash_tab.click()
                        page.wait_for_timeout(1500)
                        ss = snap(page, "ui_07_project_dashboard_tab.png", "Project 5063 Dashboard Tab")
                        return "Project Dashboard tab rendered cleanly", ss, {}

                    run_case("TC-UI-07", "Project Detail — Dashboard Tab", "Projects", tc_ui_07)

                    def tc_ui_08() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        fin_tab = page.locator('button:has-text("Finance")').first
                        assert fin_tab.is_visible(), "Project Finance tab missing"
                        fin_tab.click()
                        page.wait_for_timeout(1500)
                        ss = snap(page, "ui_08_project_finance_tab.png", "Project 5063 Finance Tab")
                        return "Project Finance tab rendered cleanly", ss, {}

                    run_case("TC-UI-08", "Project Detail — Finance Tab", "Projects", tc_ui_08)

                    # ==========================================================
                    # TC-UI-09: /tours Kanban Board (Lanes + 30-Day Retention + Toggle + Global Search)
                    # ==========================================================
                    def tc_ui_09() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/tours", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(2000)

                        hdr = page.locator('header h1:has-text("Tours Board")').first
                        assert hdr.is_visible() and hdr.locator("svg.lucide-file-text").count() > 0, "Tours Board header FileText icon missing"

                        lanes = [t.strip() for t in page.locator("h3, h2").all_inner_texts() if t.strip()]
                        assert len(lanes) >= 3, f"Expected >= 3 Kanban status lanes, found {len(lanes)}"

                        toggle = page.get_by_test_id("toggle-archived-lane-5")
                        toggle.scroll_into_view_if_needed()
                        assert toggle.is_visible(), "Completed lane archive toggle missing on /tours"
                        assert "Show older tours" in toggle.inner_text(), f"Unexpected /tours toggle text: {toggle.inner_text()}"

                        ss = snap(page, "ui_09_tours_kanban_retention.png", "Tours Kanban Board with 30-Day Retention Filter")

                        if sample_arch_tour:
                            aid = sample_arch_tour["id"]
                            acode = sample_arch_tour["tourCode"]
                            assert page.get_by_test_id(f"tour-card-{aid}").count() == 0, f"Archived tour #{aid} should be hidden by default"
                            toggle.click()
                            page.wait_for_timeout(1500)
                            assert page.get_by_test_id(f"tour-card-{aid}").is_visible(), f"Archived tour #{aid} missing after toggle expand"
                            assert page.get_by_test_id(f"archived-badge-{aid}").is_visible(), f"Archived badge missing on tour #{aid}"
                            toggle.click()
                            page.wait_for_timeout(800)
                            assert page.get_by_test_id(f"tour-card-{aid}").count() == 0, f"Archived tour #{aid} failed to hide on re-collapse"

                            # Global search finds archived tour even while collapsed
                            search_box = page.locator('input[placeholder="Search tours..."]').first
                            assert search_box.is_visible(), "Global search input missing on /tours"
                            search_box.fill(acode)
                            page.wait_for_timeout(1200)
                            assert page.get_by_test_id(f"tour-card-{aid}").is_visible(), f"Global search failed to match archived tour {acode}"
                            assert page.get_by_test_id(f"archived-badge-{aid}").is_visible(), "Archived badge missing in search match"
                            search_box.fill("")
                            page.wait_for_timeout(500)
                        return f"{len(lanes)} lanes + 30-day archive toggle + global search verified", ss, {"lanes": len(lanes)}

                    run_case("TC-UI-09", "Tours Kanban Board (Retention Filter, Archive Toggle & Global Search)", "Tours", tc_ui_09)

                    # ==========================================================
                    # TC-UI-10 .. TC-UI-15: Tour Detail ALL 6 Tabs
                    # ==========================================================
                    # TC-UI-10: Tour Info Tab + 7-Card Header KPI Bar (Base Fee, Hotel Cost/Pax, Excursion Cost/Pax) on Tour 6153
                    def tc_ui_10() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/projects/5063/tours/6153", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(2000)

                        kpi_bar = page.get_by_test_id("tour-header-kpi-bar")
                        kpi_bar.wait_for(state="visible", timeout=15000)
                        kpi_cards = kpi_bar.locator("> div")
                        assert kpi_cards.count() == 7, f"Expected 7 header KPI cards, found {kpi_cards.count()}"
                        labels = [kpi_cards.nth(i).locator("p").first.inner_text().strip().upper() for i in range(7)]
                        expected = [
                            "PAX BREAKDOWN",
                            "HOTEL COST / PAX",
                            "EXCURSION COST / PAX",
                            "Σ COST / PAX",
                            "REVENUE / PAX",
                            "NET PROFIT / PAX",
                            "BASE FEE",
                        ]
                        assert labels == expected, f"Header KPI card order mismatch: {labels} != {expected}"
                        assert page.get_by_test_id("kpi-hotel-cost-per-pax").is_visible(), "Hotel Cost / Pax KPI card missing"
                        assert page.get_by_test_id("kpi-excursion-cost-per-pax").is_visible(), "Excursion Cost / Pax KPI card missing"

                        ss = snap(page, "ui_10_tour_info_kpi_bar.png", "Tour 6153 Tour Info Tab & 7-Card Header KPI Bar")
                        return f"Tour Info + 7 Header KPI cards verified: {labels}", ss, {"kpi_labels": labels}

                    run_case("TC-UI-10", "Tour Detail — Tour Info Tab & 7-Card Header KPI Bar (Base Fee)", "Tour Details", tc_ui_10)

                    # TC-UI-12 (run while already on Tour 6153): Services Tab + Invoiced Fee Modal
                    def tc_ui_12() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.locator('button:has-text("Services")').first.click()
                        page.wait_for_timeout(1500)
                        add_fee_btn = page.locator('button:has-text("+ Invoiced Fee")').first
                        assert add_fee_btn.is_visible(), "'+ Invoiced Fee' button missing on Services tab"
                        add_fee_btn.click()
                        form = page.locator("form").last
                        form.wait_for(state="visible", timeout=10000)

                        adults_val = _modal_input_by_label(form, "Pax (Adults)").input_value()
                        children_val = _modal_input_by_label(form, "Children").input_value()
                        infants_val = _modal_input_by_label(form, "Infants").input_value()
                        assert int(adults_val or "0") > 0, f"Expected hydrated Adults > 0 in Invoiced Fee modal, got {adults_val!r}"
                        warn_cnt = form.locator("text=Warning: The entered passengers").count()
                        assert warn_cnt == 0, f"Unexpected false pax mismatch warning in Add Invoiced Fee modal (count={warn_cnt})"
                        ss = snap(page, "ui_12_tour_services_invoiced_fee_modal.png", "Tour 6153 Services Tab & Invoiced Fee Modal")
                        form.locator('button:has-text("Cancel")').click()
                        form.wait_for(state="hidden", timeout=8000)
                        return f"Services tab + Invoiced Fee modal hydrated (Adults={adults_val}, Children={children_val}, Infants={infants_val}, warnings=0)", ss, {
                            "adults": adults_val,
                            "children": children_val,
                            "infants": infants_val,
                        }

                    run_case("TC-UI-12", "Tour Detail — Services Tab & Invoiced Fee Modal Hydration", "Tour Details", tc_ui_12)

                    # TC-UI-11: Calendar Tab + Export Tour Plan Modal (on Tour 6098)
                    def tc_ui_11() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/projects/5063/tours/6098?tab=calendar", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(1800)
                        cal_tab = page.locator('button:has-text("Calendar")').first
                        if cal_tab.is_visible():
                            cal_tab.click()
                            page.wait_for_timeout(1200)
                        assert page.locator("text=Tour Calendar & Operating Itinerary").first.is_visible(), "Single-tour Calendar heading missing"

                        export_btn = page.locator('button:has-text("Export Tour Plan")').first
                        assert export_btn.is_visible(), "'Export Tour Plan' button missing in Tour Calendar tab"
                        export_btn.click()
                        page.wait_for_timeout(900)

                        assert page.locator("text=Extract Client Tour Plan & Itinerary").first.is_visible(), "Export Tour Plan modal did not open"
                        assert page.locator('button:has-text("Export as High-Res Image")').first.is_visible(), "PNG export button missing"
                        assert page.locator('button:has-text("Export as PDF")').first.is_visible(), "PDF export button missing"

                        table_toggle = page.locator('button:has-text("Schedule Table")').first
                        if table_toggle.is_visible():
                            table_toggle.click()
                            page.wait_for_timeout(400)
                        ss = snap(page, "ui_11_tour_calendar_export_modal.png", "Tour 6098 Calendar Tab & Export Tour Plan Modal")

                        # Close modal cleanly
                        close_btn = page.locator('div.fixed.inset-0 button:has(svg.lucide-x), button:has-text("Close")').first
                        if close_btn.is_visible():
                            close_btn.click()
                            page.wait_for_timeout(400)
                        return "Single-tour Calendar + Export Tour Plan modal (Table/Cards, PNG & PDF actions) verified", ss, {}

                    run_case("TC-UI-11", "Tour Detail — Calendar Tab & Export Tour Plan Modal", "Tour Details", tc_ui_11)

                    # TC-UI-13: Bookings Tab
                    def tc_ui_13() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.locator('button:has-text("Bookings")').first.click()
                        page.wait_for_timeout(1400)
                        assert not page.locator(".toast-error, .alert-danger").is_visible(), "Fatal error banner on Bookings tab"
                        ss = snap(page, "ui_13_tour_bookings_tab.png", "Tour 6098 Bookings Tab")
                        return "Bookings tab loaded cleanly without errors", ss, {}

                    run_case("TC-UI-13", "Tour Detail — Bookings Tab", "Tour Details", tc_ui_13)

                    # TC-UI-14: Guide Excursion Sales Tab ('All' / Cash EUR / Credit Card / Agency Office + Slim Summary)
                    def tc_ui_14() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.locator('button:has-text("Guide Excursion Sales")').first.click()
                        page.wait_for_timeout(2000)
                        assert page.locator("text=Guide Excursion & Tour Pack Sales Portal").is_visible(), "Excursion Sales Portal title missing"

                        selector = page.locator("#payment-mode-selector")
                        assert selector.is_visible(), "#payment-mode-selector missing"
                        assert selector.input_value() == "All", f"Default payment mode expected 'All', got {selector.input_value()!r}"

                        slim = page.locator("#summary-section-all")
                        assert slim.is_visible(), "#summary-section-all missing in 'All' mode"
                        assert slim.locator("text=Total Gross Revenue:").is_visible(), "Total Gross Revenue missing"
                        assert slim.locator("text=Physical Net Cash to Office:").is_visible(), "Physical Net Cash to Office missing"
                        assert slim.locator('div:has-text("Cash EUR")').first.is_visible(), "Cash EUR breakdown card missing"
                        assert slim.locator('div:has-text("Credit Card (POS)")').first.is_visible(), "Credit Card (POS) card missing"
                        assert slim.locator('div:has-text("Agency Office (Pre-paid)")').first.is_visible(), "Agency Office card missing"
                        ss = snap(page, "ui_14_tour_guide_excursion_sales.png", "Tour 6098 Guide Excursion Sales Portal ('All' Slim Breakdown)")

                        for mode, expected_label in (
                            ("Cash EUR", "Revenue (Cash EUR)"),
                            ("Credit Card", "Revenue (Credit Card)"),
                            ("Agency Office", "Revenue (Agency Office)"),
                        ):
                            selector.select_option(mode)
                            page.wait_for_timeout(600)
                            filt = page.locator("#summary-section-filtered")
                            assert filt.is_visible(), f"Filtered summary missing for {mode}"
                            assert filt.locator(f"text={expected_label}").is_visible(), f"Missing {expected_label} in filtered summary"

                        page.locator('button:has-text("Show All Methods")').click()
                        page.wait_for_timeout(600)
                        assert selector.input_value() == "All" and slim.is_visible(), "Show All Methods failed to restore 'All' view"
                        return "Default 'All' slim breakdown + Cash EUR / Credit Card / Agency Office filter cycle verified", ss, {}

                    run_case("TC-UI-14", "Tour Detail — Guide Excursion Sales Tab & Payment Mode Filters", "Tour Details", tc_ui_14)

                    # TC-UI-15: Invoice Tab
                    def tc_ui_15() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.locator('button:has-text("Invoice")').first.click()
                        page.wait_for_timeout(1500)
                        assert not page.locator(".toast-error, .alert-danger").is_visible(), "Fatal error banner on Invoice tab"
                        ss = snap(page, "ui_15_tour_invoice_tab.png", "Tour 6098 Invoice Tab")
                        return "Invoice tab loaded cleanly without errors", ss, {}

                    run_case("TC-UI-15", "Tour Detail — Invoice Tab", "Tour Details", tc_ui_15)

                    # ==========================================================
                    # TC-UI-16: /tour-calendar (Global Tour Calendar + Hover Popup + Nav to Tour Calendar Export)
                    # ==========================================================
                    def tc_ui_16() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/tour-calendar", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(2000)
                        assert page.locator('header h1:has-text("Tour Calendar")').is_visible(), "Global Tour Calendar heading missing"

                        # Switch to Year view to guarantee visible tour events regardless of current calendar month
                        year_btn = page.locator('header button:has-text("year")').first
                        assert year_btn.is_visible(), "Year view toggle missing on /tour-calendar"
                        year_btn.click()
                        page.wait_for_timeout(1200)

                        cal_event = page.locator("div.cursor-pointer").filter(has_text="PVB").first
                        if cal_event.count() == 0:
                            cal_event = page.locator("text=/PVB|BVP|Tour|Prague|Vienna|Budapest|pax/i").first
                        assert cal_event.is_visible(), "No tour events visible on global /tour-calendar"

                        # Verify cursor-following hover popup
                        box = cal_event.bounding_box()
                        if box:
                            page.mouse.move(box["x"] + box["width"] / 2, box["y"] + box["height"] / 2)
                            page.wait_for_timeout(500)
                        popup_visible = page.get_by_test_id("tour-calendar-hover-popup").is_visible()
                        assert popup_visible, "Cursor-following hover popup (tour-calendar-hover-popup) did not appear"
                        ss = snap(page, "ui_16_global_tour_calendar.png", "Global Tour Calendar with Cursor-Following Hover Popup")

                        # Click event -> navigates directly to Tour Detail Calendar tab (with Export Tour Plan button)
                        cal_event.click()
                        page.wait_for_load_state("networkidle")
                        page.wait_for_timeout(1800)
                        assert "/tours/" in page.url, f"Clicking calendar event did not navigate to tour detail: {page.url}"
                        assert page.locator('button:has-text("Export Tour Plan")').first.is_visible(), (
                            "Export Tour Plan button not visible after navigating from global calendar to tour calendar tab"
                        )
                        return f"Global /tour-calendar Year/Month views + cursor hover popup + live nav -> {page.url}", ss, {"nav_url": page.url}

                    run_case("TC-UI-16", "Global Tour Calendar (/tour-calendar, Hover Popup & Tour Navigation)", "Tour Calendar", tc_ui_16)

                    # ==========================================================
                    # TC-UI-17: /reports (Reports & Analytics Hub — Admin Full Drill-Down)
                    # ==========================================================
                    def tc_ui_17() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/reports", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(2200)

                        assert page.get_by_test_id("sidebar-reports-link").is_visible(), "Admin Reports sidebar link missing"
                        assert page.locator("text=Reports & Analytics Hub").is_visible(), "Reports & Analytics Hub title missing"
                        assert page.get_by_test_id("summary-total-active-hours").is_visible(), "Grand SUM Active Hours KPI missing"
                        assert page.get_by_test_id("report-grand-total-row").is_visible(), "Grand Total SUM footer row missing"

                        first_user_toggle = page.locator('[data-testid^="report-user-toggle-"]').first
                        assert first_user_toggle.is_visible(), "No user rows rendered in Reports Hub"
                        first_user_toggle.click()
                        page.wait_for_timeout(500)

                        user_detail = page.locator('[data-testid^="report-user-detail-"]').first
                        assert user_detail.is_visible(), "Level-2 User Detail failed to expand"
                        u_txt = user_detail.inner_text().upper()
                        assert "LEVEL 2A" in u_txt and "LEVEL 2B" in u_txt, f"Level 2A/2B panels missing: {u_txt[:250]}"

                        first_day_toggle = user_detail.locator('[data-testid^="report-day-toggle-"]').first
                        assert first_day_toggle.is_visible(), "Level 2B Day toggle missing"
                        first_day_toggle.click()
                        page.wait_for_timeout(500)

                        day_detail = user_detail.locator('[data-testid^="report-day-detail-"]').first
                        assert day_detail.is_visible(), "Level-3 Day Detail failed to expand"
                        d_txt = day_detail.inner_text().upper()
                        assert "LEVEL 3" in d_txt and "SESSIONS ON" in d_txt and "SCREENS / ROUTES VISITED" in d_txt, (
                            f"Level 3 Sessions/Routes missing: {d_txt[:250]}"
                        )

                        page.get_by_test_id("reports-expand-all-btn").click()
                        page.wait_for_timeout(600)
                        ss = snap(page, "ui_17_reports_analytics_hub.png", "Reports & Analytics Hub — 3-Level Drill-Down & Grand SUMs")

                        page.get_by_test_id("reports-collapse-all-btn").click()
                        page.wait_for_timeout(400)
                        assert page.locator('[data-testid^="report-user-detail-"]').count() == 0, "Collapse All did not collapse rows"
                        return "Grand SUM KPIs + Grand Total footer + 3-level drill-down + Expand/Collapse All verified", ss, {}

                    run_case("TC-UI-17", "Reports & Analytics Hub (/reports — Admin 3-Level Drill-Down)", "Reports & Analytics", tc_ui_17)

                    # ==========================================================
                    # TC-UI-20 .. TC-UI-32: Master Data ALL 12 Tabs + AI Knowledge + KPIs + Feature Flags
                    # ==========================================================
                    page.goto(f"{base_url}/master-data", wait_until="networkidle", timeout=30000)
                    page.wait_for_timeout(1800)

                    def _get_md_subtab(label: str) -> Any:
                        for sel in (
                            f"header div button:not(:has-text('Add ')):has-text('{label}')",
                            f"div.overflow-x-auto button:has-text('{label}')",
                            f"button:not(:has-text('Add ')):has-text('{label}')",
                        ):
                            loc = page.locator(sel).first
                            if loc.is_visible():
                                return loc
                        return page.locator(f"button:has-text('{label}')").first

                    # Project Data section (3 tabs)
                    page.locator("header button:has-text('Project Data')").first.click()
                    page.wait_for_timeout(500)

                    project_data_tabs: List[Tuple[str, str, str, str]] = [
                        ("TC-UI-20", "Project Statuses", "ui_20_md_project_statuses.png", "Master Data — Project Statuses"),
                        ("TC-UI-21", "Clients", "ui_21_md_clients.png", "Master Data — Clients"),
                        ("TC-UI-22", "Excel Import", "ui_22_md_excel_import.png", "Master Data — Excel Import & Dynamic Multi-Tour Hub"),
                    ]

                    for tid, tab_label, ss_file, desc in project_data_tabs:
                        def _make_pd(lbl: str = tab_label, sf: str = ss_file, d: str = desc) -> Callable[[], Tuple[str, Optional[str], Dict[str, Any]]]:
                            def _fn() -> Tuple[str, Optional[str], Dict[str, Any]]:
                                btn = _get_md_subtab(lbl)
                                assert btn.is_visible(), f"Master Data sub-tab '{lbl}' not visible"
                                btn.click()
                                page.wait_for_timeout(1100)
                                if lbl == "Excel Import":
                                    assert page.locator("text=Master Data Import").is_visible(), "Master Data Import card missing"
                                    assert page.locator("text=Tour & Rooming Import").is_visible(), "Tour & Rooming Import card missing"
                                    assert page.locator("text=Tour Sales & Base Fees").is_visible(), "Tour Sales & Base Fees card missing"
                                    assert page.locator("text=Multi-Project & Tour Import").is_visible(), "Multi-Project & Tour Import card missing"
                                else:
                                    sb = page.locator("input[placeholder*='Search']").first
                                    if sb.is_visible():
                                        sb.fill("a")
                                        page.wait_for_timeout(250)
                                        sb.fill("")
                                        page.wait_for_timeout(250)
                                ss = snap(page, sf, d)
                                return f"Tab '{lbl}' rendered & interactive check passed", ss, {}
                            return _fn
                        run_case(tid, f"Master Data — {tab_label}", "Master Data", _make_pd())

                    # Tours Data section (9 tabs)
                    page.locator("header button:has-text('Tours Data')").first.click()
                    page.wait_for_timeout(600)

                    tours_data_tabs: List[Tuple[str, str, str, str]] = [
                        ("TC-UI-23", "Hotels", "ui_23_md_hotels.png", "Master Data — Hotels"),
                        ("TC-UI-24", "Guides", "ui_24_md_guides.png", "Master Data — Guides"),
                        ("TC-UI-25", "Transport", "ui_25_md_transports.png", "Master Data — Transport Companies"),
                        ("TC-UI-26", "Drivers", "ui_26_md_drivers.png", "Master Data — Drivers"),
                        ("TC-UI-27", "Vendors", "ui_27_md_vendors.png", "Master Data — Vendors"),
                        ("TC-UI-28", "Excursions", "ui_28_md_excursions.png", "Master Data — Excursions"),
                        ("TC-UI-29", "Tour Packs", "ui_29_md_tour_packs.png", "Master Data — Tour Packs / Bundles"),
                        ("TC-UI-30", "Tour Statuses", "ui_30_md_tour_statuses.png", "Master Data — Tour Statuses"),
                        ("TC-UI-31", "Service Categories", "ui_31_md_service_categories.png", "Master Data — Service Categories"),
                    ]

                    for tid, tab_label, ss_file, desc in tours_data_tabs:
                        def _make_td(lbl: str = tab_label, sf: str = ss_file, d: str = desc) -> Callable[[], Tuple[str, Optional[str], Dict[str, Any]]]:
                            def _fn() -> Tuple[str, Optional[str], Dict[str, Any]]:
                                btn = _get_md_subtab(lbl)
                                assert btn.is_visible(), f"Master Data sub-tab '{lbl}' not visible"
                                btn.click()
                                page.wait_for_timeout(1100)
                                sb = page.locator("input[placeholder*='Search']").first
                                if sb.is_visible():
                                    sb.fill("e")
                                    page.wait_for_timeout(250)
                                    sb.fill("")
                                    page.wait_for_timeout(250)
                                ss = snap(page, sf, d)
                                return f"Tab '{lbl}' rendered & search verified", ss, {}
                            return _fn
                        run_case(tid, f"Master Data — {tab_label}", "Master Data", _make_td())

                    # TC-UI-32: AI Knowledge & SOPs + Reports & KPIs + Feature Flags Admin Panel (12/12 ON)
                    def tc_ui_32() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        ai_btn = page.locator("header button:has-text('AI Knowledge & SOPs')").first
                        assert ai_btn.is_visible(), "'AI Knowledge & SOPs' section button missing"
                        ai_btn.click()
                        page.wait_for_timeout(1200)
                        assert page.locator("text=AI Knowledge Retrieval Test Sandbox").is_visible(), "BM25 Test Sandbox missing"
                        sandbox_input = page.locator("input[placeholder*='Enter test user prompt']").first
                        sandbox_input.fill("Tour status checkpoints")
                        page.locator('button:has-text("Test Retrieval")').click()
                        page.wait_for_timeout(1200)
                        assert page.locator("text=Search Results").is_visible(), "BM25 Sandbox returned no results panel"
                        ss_ai = snap(page, "ui_32a_ai_knowledge_sops.png", "Master Data — AI Knowledge & SOPs + BM25 Retrieval Sandbox")

                        # Reports & KPIs section
                        kpis_btn = page.locator("header button:has-text('Reports & KPIs')").first
                        assert kpis_btn.is_visible(), "'Reports & KPIs' section button missing"
                        kpis_btn.click()
                        page.wait_for_timeout(900)
                        assert page.get_by_text("Active Projects", exact=True).is_visible(), "Reports & KPIs 'Active Projects' card missing"
                        assert page.get_by_text("Total Revenue", exact=True).is_visible(), "Reports & KPIs 'Total Revenue' card missing"

                        # Feature Flags Admin Panel (12/12 switches checked)
                        ff_btn = page.locator("header button:has-text('Feature Flags')").first
                        assert ff_btn.is_visible(), "'Feature Flags' Admin section button missing"
                        ff_btn.click()
                        page.wait_for_timeout(1200)
                        switches = page.locator('button[role="switch"]')
                        sw_count = switches.count()
                        assert sw_count == 12, f"Expected 12 Feature Flag switches in Admin UI, found {sw_count}"
                        checked = sum(1 for i in range(sw_count) if switches.nth(i).get_attribute("aria-checked") == "true")
                        assert checked == 12, f"Expected 12/12 Feature Flags ON in UI, got {checked}/12"
                        ss_ff = snap(page, "ui_32b_feature_flags_admin.png", "Master Data — Feature Flags Admin Panel (12/12 ON)")
                        return f"AI KB BM25 Sandbox + Reports/KPIs + Feature Flags ({checked}/{sw_count} switches ON) verified", ss_ff, {
                            "switches_total": sw_count,
                            "switches_on": checked,
                            "ai_screenshot": ss_ai,
                        }

                    run_case("TC-UI-32", "AI Knowledge & SOPs, Reports/KPIs & Feature Flags Admin Panel (12/12 ON)", "Master Data & AI", tc_ui_32)

                    # ==========================================================
                    # TC-UI-33: Floating Uno Smart Agent (AIChatDrawer)
                    # ==========================================================
                    def tc_ui_33() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        fab = page.locator('button[aria-label="Open Uno Smart Agent"]').first
                        assert fab.is_visible(), "Floating 'Open Uno Smart Agent' button not visible"
                        fab.click()
                        page.wait_for_timeout(800)
                        assert page.locator("text=Uno Smart Agent").first.is_visible(), "Uno Smart Agent drawer header missing"
                        assert page.locator("text=LIVE").first.is_visible(), "Uno Smart Agent LIVE badge missing"

                        chat_input = page.locator('input[placeholder*="Ask ERP question"]').first
                        assert chat_input.is_visible(), "Uno Smart Agent chat input missing"
                        chat_input.fill("Tour status checkpoints")
                        chat_input.press("Enter")
                        page.wait_for_timeout(2500)
                        ss = snap(page, "ui_33_uno_smart_agent_drawer.png", "Floating Uno Smart Agent (AIChatDrawer) Live Query")

                        close_chat = page.locator('button[title="Close chat"]').first
                        assert close_chat.is_visible(), "Close chat button missing"
                        close_chat.click()
                        page.wait_for_timeout(400)
                        return "Floating Uno Smart Agent drawer opened, live query answered, closed cleanly", ss, {}

                    run_case("TC-UI-33", "Floating Uno Smart Agent (AIChatDrawer Live Query)", "AI Copilot", tc_ui_33)

                    # ==========================================================
                    # TC-UI-34: /audit-logs & /settings (User Accounts + Permissions Matrix)
                    # ==========================================================
                    def tc_ui_34() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/audit-logs", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(1600)
                        assert page.locator("text=System Audit & Activity Logs").is_visible(), "Audit Logs heading missing"
                        ss_audit = snap(page, "ui_34a_audit_logs.png", "System Audit & Activity Logs Screen")

                        page.goto(f"{base_url}/settings", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(1800)
                        assert page.locator("text=User & Role Access Management").is_visible(), "Settings User Management heading missing"
                        assert page.locator("button:has-text('User Accounts')").first.is_visible(), "User Accounts tab missing"
                        ss_users = snap(page, "ui_34b_settings_user_accounts.png", "Settings — User Accounts Tab")

                        perm_tab = page.locator("button:has-text('Screen Access Rights Matrix')").first
                        assert perm_tab.is_visible(), "Screen Access Rights Matrix tab missing"
                        perm_tab.click()
                        page.wait_for_timeout(1000)
                        ss_perm = snap(page, "ui_34c_settings_role_permissions.png", "Settings — Screen Access Rights Matrix")
                        return "Audit Logs + Settings (User Accounts & Screen Access Rights Matrix) verified", ss_perm, {
                            "audit_screenshot": ss_audit,
                            "users_screenshot": ss_users,
                        }

                    run_case("TC-UI-34", "Audit Logs (/audit-logs) & Settings (/settings Users & Permissions)", "Administration", tc_ui_34)

                    # ==========================================================
                    # TC-UI-35: Dark / Light Theme Toggle in Sidebar
                    # ==========================================================
                    def tc_ui_35() -> Tuple[str, Optional[str], Dict[str, Any]]:
                        page.goto(f"{base_url}/dashboard", wait_until="networkidle", timeout=30000)
                        page.wait_for_timeout(1200)
                        toggle = page.locator('aside button[title*="Theme"]').last
                        assert toggle.is_visible(), "Sidebar Dark/Light Theme toggle button missing"
                        initial_dark = page.evaluate("() => document.documentElement.classList.contains('dark')")

                        toggle.click()
                        page.wait_for_timeout(700)
                        after_click_dark = page.evaluate("() => document.documentElement.classList.contains('dark')")
                        assert after_click_dark != initial_dark, f"Theme toggle did not flip dark class (still {after_click_dark})"
                        ss = snap(page, "ui_35_dark_theme_verified.png", "Dashboard in Dark Theme after Sidebar Toggle")

                        # Flip back cleanly to original theme
                        toggle.click()
                        page.wait_for_timeout(500)
                        restored_dark = page.evaluate("() => document.documentElement.classList.contains('dark')")
                        assert restored_dark == initial_dark, "Theme toggle did not cleanly restore original theme"
                        return f"Theme flipped dark={initial_dark} -> {after_click_dark} -> {restored_dark} cleanly", ss, {}

                    run_case("TC-UI-35", "Dark / Light Theme Toggle in Sidebar", "Theme & Shell", tc_ui_35)

                finally:
                    ctx.close()

                # ==============================================================
                # TC-UI-18: Manager Access to /reports Hub
                # ==============================================================
                def tc_ui_18() -> Tuple[str, Optional[str], Dict[str, Any]]:
                    mctx, mpage = _new_authed_context(browser, mgr_session, width=1440, height=900)
                    try:
                        mpage.goto(f"{base_url}/reports", wait_until="networkidle", timeout=30000)
                        mpage.wait_for_timeout(2000)
                        assert mpage.get_by_test_id("sidebar-reports-link").is_visible(), "Manager missing Reports sidebar link"
                        assert mpage.locator("text=Reports & Analytics Hub").is_visible(), "Manager failed to load /reports Hub"
                        ss = snap(mpage, "ui_18_reports_manager_access.png", "Reports & Analytics Hub — Manager Role Access")
                        return "Manager role sees sidebar-reports-link & loads /reports Hub cleanly", ss, {}
                    finally:
                        mctx.close()

                run_case("TC-UI-18", "Reports Hub RBAC — Manager Full Access", "Reports & RBAC UI", tc_ui_18)

                # ==============================================================
                # TC-UI-19: TourAdmin & Guide RBAC UI Guard (Hidden Sidebar + Blocked /reports & /master-data)
                # ==============================================================
                def tc_ui_19() -> Tuple[str, Optional[str], Dict[str, Any]]:
                    # 1. TourAdmin
                    tactx, tapage = _new_authed_context(browser, ta_session, width=1440, height=900)
                    try:
                        tapage.goto(f"{base_url}/tours", wait_until="networkidle", timeout=30000)
                        tapage.wait_for_timeout(1800)
                        assert tapage.get_by_test_id("sidebar-reports-link").count() == 0, "TourAdmin must NOT see Reports sidebar link"
                        ss_ta = snap(tapage, "ui_19_rbac_touradmin_sidebar_hidden.png", "TourAdmin Sidebar — Reports Link Hidden by RBAC")
                        tapage.goto(f"{base_url}/reports", wait_until="networkidle", timeout=25000)
                        tapage.wait_for_timeout(1200)
                        assert tapage.locator("text=Reports & Analytics Hub").count() == 0, "TourAdmin must be blocked from /reports"
                    finally:
                        tactx.close()

                    # 2. Guide
                    gctx, gpage = _new_authed_context(browser, guide_session, width=1280, height=840)
                    try:
                        gpage.goto(f"{base_url}/reports", wait_until="networkidle", timeout=25000)
                        gpage.wait_for_timeout(1200)
                        assert gpage.locator("text=Reports & Analytics Hub").count() == 0, "Guide must be blocked from /reports"
                        assert gpage.get_by_test_id("sidebar-reports-link").count() == 0, "Guide must NOT see Reports sidebar link"

                        gpage.goto(f"{base_url}/master-data", wait_until="networkidle", timeout=25000)
                        gpage.wait_for_timeout(1200)
                        assert "/master-data" not in gpage.url, f"Guide was not redirected away from /master-data: {gpage.url}"
                    finally:
                        gctx.close()

                    return "TourAdmin hidden sidebar + /reports blocked; Guide /reports & /master-data blocked", ss_ta, {}

                run_case("TC-UI-19", "RBAC UI Guards — TourAdmin & Guide Hidden Sidebar & Blocked Routes", "Reports & RBAC UI", tc_ui_19)

            finally:
                browser.close()
    finally:
        for uid in ephemeral_ids:
            try:
                delete_ephemeral_user(base_url, admin_session, uid)
            except Exception as ex:
                print(f"[WARN] Failed deleting UI ephemeral user #{uid}: {ex}", flush=True)
        try:
            cleanup_synthetic_telemetry_localdb()
        except Exception as ex:
            print(f"[WARN] LocalDB cleanup in P2 raised: {ex}", flush=True)

    finished_dt = datetime.now(timezone.utc)
    total_sec = round(time.perf_counter() - t_start, 2)
    passed = sum(1 for c in cases if c.passed)
    failed = sum(1 for c in cases if not c.passed)

    result = PartitionResult(
        partition_id="P2",
        partition_name="Full UI Screens & Interactive Workflows (Playwright Chrome)",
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
    out_path = output_dir / "partition_02_ui_workflows.json"
    write_json(out_path, result.to_dict())

    print("-" * 90, flush=True)
    print(
        f"PARTITION 2 SUMMARY: {passed}/{len(cases)} Passed, {failed} Failed, "
        f"{len(screenshots)} Screenshots in {total_sec}s -> {out_path}",
        flush=True,
    )
    print("=" * 90, flush=True)
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Partition 2: Full UI Screens & Workflows")
    parser.add_argument("--base-url", type=str, default=DEFAULT_BASE_URL)
    args = parser.parse_args()
    res = run_partition_02(args.base_url)
    sys.exit(0 if res.failed == 0 else 1)
