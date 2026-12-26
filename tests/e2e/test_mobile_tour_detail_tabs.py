"""
E2E Verification Suite for Mobile (Android & iOS) Tour Detail & Project Detail Tabs:
- Checks Android Small (360x740), Android Standard (390x844), iPhone SE (375x667),
  and Desktop (1440x900).
- On every mobile viewport, verifies:
  1. Zero bounding-box overlap between Tour header KPI cards and the Tour Tabs bar.
  2. No horizontal document overflow (scrollWidth <= innerWidth + 1).
  3. All 6 Tour tabs (info, calendar, services, bookings, excursions, invoice) are
     single-line, reachable via scroll/tap, unoccluded, and activate their tab panel.
  4. Calendar filter chips (All Items, hotels, flights, excursions) fit within the
     viewport without clipping on the right edge.
  5. Project Detail tabs (overview, itinerary, tours, dashboard, finance) have zero
     header overlap and every tab is cleanly tappable on Android 360x740.
  6. Zero uncaught JS page errors, console errors, or HTTP 5xx responses.

Hard safety guard: REFUSES to run against Production (uno-dmc.cz / db63111).
"""
from __future__ import annotations

import glob
import json
import os
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.request
from playwright.sync_api import sync_playwright

os.environ["NO_PROXY"] = "localhost,127.0.0.1"
os.environ["no_proxy"] = "localhost,127.0.0.1"

UI_BASE = os.environ.get("UNO_UI_BASE", "http://localhost:8001").rstrip("/")
API_BASE = os.environ.get("UNO_API_BASE", f"{UI_BASE}/api").rstrip("/")
ADMIN_EMAIL = os.environ.get("UNO_ADMIN_EMAIL", "gersencelebi@gmail.com")
ADMIN_PASS = os.environ.get("UNO_ADMIN_PASS", "FenerliErsen@1907")

API_DLL = r"C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API\bin\Debug\net10.0\Uno_API.dll"
API_CWD = r"C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API"

for bad in ("uno-dmc.cz", "db63111"):
    if bad in UI_BASE.lower() or bad in API_BASE.lower():
        raise RuntimeError(f"REFUSING TO RUN against Production: {UI_BASE} / {API_BASE}")

ANDROID_UA = (
    "Mozilla/5.0 (Linux; Android 14; SM-S918B) AppleWebKit/537.36 "
    "(KHTML, like Gecko) Chrome/131.0.6778.135 Mobile Safari/537.36"
)
IPHONE_UA = (
    "Mozilla/5.0 (iPhone; CPU iPhone OS 17_6 like Mac OS X) AppleWebKit/605.1.15 "
    "(KHTML, like Gecko) Version/17.6 Mobile/15E148 Safari/604.1"
)

VIEWPORTS = [
    {"name": "Android Small 360x740", "width": 360, "height": 740, "is_mobile": True, "has_touch": True, "ua": ANDROID_UA},
    {"name": "Android Standard 390x844", "width": 390, "height": 844, "is_mobile": True, "has_touch": True, "ua": ANDROID_UA},
    {"name": "iPhone SE 375x667", "width": 375, "height": 667, "is_mobile": True, "has_touch": True, "ua": IPHONE_UA},
    {"name": "Desktop 1440x900", "width": 1440, "height": 900, "is_mobile": False, "has_touch": False, "ua": None},
]


def is_port_open(host: str, port: int) -> bool:
    try:
        with socket.create_connection((host, port), timeout=1.5):
            return True
    except OSError:
        return False


def find_browser_exe() -> str | None:
    candidates = [
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    ] + sorted(
        glob.glob(os.path.expandvars(r"%LOCALAPPDATA%\ms-playwright\chromium-*\chrome-win*\chrome.exe")),
        reverse=True,
    ) + [
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    ]
    for c in candidates:
        if os.path.exists(c):
            return c
    return None


def api_req(method: str, path: str, token: str | None = None, payload=None):
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    headers = {"Accept": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
        headers["X-Auth-Token"] = token
    data = None
    if payload is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(f"{API_BASE}{path}", data=data, headers=headers, method=method)
    with opener.open(req, timeout=30) as resp:
        raw = resp.read().decode("utf-8")
        return resp.status, (json.loads(raw) if raw.strip() else None)


def login_and_pick_tour() -> tuple[dict, int, int]:
    st, auth = api_req("POST", "/auth/login", payload={"email": ADMIN_EMAIL, "password": ADMIN_PASS})
    assert st == 200 and auth and auth.get("token"), f"Login failed: {st}"
    token = auth["token"]
    st, tours = api_req("GET", "/tours", token=token)
    assert st == 200 and isinstance(tours, list) and len(tours) > 0, f"No tours found: {st}"
    picked = None
    for t in tours:
        proj_id = t.get("projectId") or (t.get("project") or {}).get("id")
        tid = t.get("id")
        if proj_id and proj_id > 0 and tid and tid > 0:
            picked = (int(proj_id), int(tid))
            break
    assert picked is not None, "Could not find a tour with a valid projectId"
    return auth, picked[0], picked[1]


def seed_session(context, auth: dict) -> None:
    from datetime import datetime, timezone
    from urllib.parse import urlparse

    user = auth.get("user") or {}
    token = auth.get("token") or user.get("token")
    session = {
        "email": user.get("email") or ADMIN_EMAIL,
        "name": user.get("name") or "Administrator",
        "role": user.get("role") or "Administrator",
        "guideId": user.get("guideId"),
        "token": token,
        "loginTime": user.get("loginTime") or datetime.now(timezone.utc).isoformat(),
    }
    session_payload = json.dumps(session)
    parsed = urlparse(UI_BASE)
    domain = parsed.hostname or "localhost"
    context.add_cookies([
        {
            "name": "uno_session",
            "value": "1",
            "domain": domain,
            "path": "/",
            "secure": parsed.scheme == "https",
            "sameSite": "Lax",
        },
        {
            "name": "uno_token",
            "value": token,
            "domain": domain,
            "path": "/",
            "secure": parsed.scheme == "https",
            "sameSite": "Lax",
        },
    ])
    context.add_init_script(f"window.localStorage.setItem('uno_erp_user_session', {json.dumps(session_payload)});")


def assert_no_header_kpi_overlap(page, vp_name: str, kpi_selector: str, tabs_selector: str) -> None:
    res = page.evaluate("""([kpiSel, tabsSel]) => {
        const tabsBar = document.querySelector(tabsSel);
        if (!tabsBar) return { ok: false, reason: 'tabs bar missing' };
        const tabsRect = tabsBar.getBoundingClientRect();
        const kpiContainer = document.querySelector(kpiSel);
        const kpiRects = [];
        if (kpiContainer) {
            const cRect = kpiContainer.getBoundingClientRect();
            kpiRects.push({ label: 'kpi-container', bottom: cRect.bottom, top: cRect.top });
            kpiContainer.querySelectorAll('[data-kpi-card="true"], [data-testid="kpi-card-item"]').forEach((el, idx) => {
                const r = el.getBoundingClientRect();
                kpiRects.push({ label: `card-${idx}`, bottom: r.bottom, top: r.top });
            });
        }
        const header = document.querySelector('header');
        const headerRect = header ? header.getBoundingClientRect() : null;
        return {
            ok: true,
            tabsTop: tabsRect.top,
            tabsBottom: tabsRect.bottom,
            headerBottom: headerRect ? headerRect.bottom : null,
            scrollWidth: document.documentElement.scrollWidth,
            innerWidth: window.innerWidth,
            kpiRects,
        };
    }""", [kpi_selector, tabs_selector])
    assert res["ok"], f"[{vp_name}] {res.get('reason')}"
    assert res["scrollWidth"] <= res["innerWidth"] + 1, (
        f"[{vp_name}] Horizontal document overflow: scrollWidth={res['scrollWidth']} > innerWidth={res['innerWidth']}"
    )
    if res["headerBottom"] is not None:
        assert res["headerBottom"] <= res["tabsTop"] + 1, (
            f"[{vp_name}] Header spills into tab bar: headerBottom={res['headerBottom']} > tabsTop={res['tabsTop']}"
        )
    for item in res["kpiRects"]:
        assert item["bottom"] <= res["tabsTop"] + 1, (
            f"[{vp_name}] KPI overlap ({item['label']}): bottom={item['bottom']} > tabsTop={res['tabsTop']}"
        )


def assert_tab_tappable_and_active(page, vp: dict, tabs_bar_sel: str, tab_test_id: str, tab_key: str, is_mobile: bool) -> None:
    btn = page.locator(f'[data-testid="{tab_test_id}"]')
    assert btn.count() == 1, f"[{vp['name']}] Missing tab button {tab_test_id}"

    # Scroll horizontally inside the tab bar so the button is centered and unoccluded
    page.evaluate("""([barSel, tid]) => {
        const bar = document.querySelector(barSel);
        const b = document.querySelector(`[data-testid="${tid}"]`);
        if (bar && b) {
            const barRect = bar.getBoundingClientRect();
            const bRect = b.getBoundingClientRect();
            const targetLeft = bar.scrollLeft + (bRect.left - barRect.left) - (bar.clientWidth / 2) + (bRect.width / 2);
            bar.scrollTo({ left: Math.max(0, targetLeft), behavior: 'instant' });
        }
    }""", [tabs_bar_sel, tab_test_id])
    page.wait_for_timeout(150)

    info = page.evaluate("""([tid]) => {
        const b = document.querySelector(`[data-testid="${tid}"]`);
        const r = b.getBoundingClientRect();
        const cx = r.left + r.width / 2;
        const cy = r.top + r.height / 2;
        const topEl = document.elementFromPoint(cx, cy);
        const unoccluded = Boolean(topEl && (topEl === b || b.contains(topEl)));
        return {
            height: r.height,
            width: r.width,
            left: r.left,
            right: r.right,
            innerWidth: window.innerWidth,
            unoccluded,
            topTag: topEl ? `${topEl.tagName}.${topEl.className}` : 'null',
            text: b.textContent ? b.textContent.trim() : '',
        };
    }""", [tab_test_id])

    assert info["height"] <= 52, f"[{vp['name']}] Tab {tab_key} ({info['text']}) wrapped onto multiple lines: height={info['height']}"
    assert info["unoccluded"], (
        f"[{vp['name']}] Tab {tab_key} ({info['text']}) is occluded at center by <{info['topTag']}>"
    )
    if is_mobile:
        btn.tap(timeout=10000)
    else:
        btn.click(timeout=10000)
    page.wait_for_timeout(350)

    aria_selected = btn.get_attribute("aria-selected")
    assert aria_selected == "true", f"[{vp['name']}] Tab {tab_key} did not become aria-selected=true after tap/click"


def test_tour_detail_viewport(browser, auth: dict, project_id: int, tour_id: int, vp: dict) -> None:
    ctx_kwargs = {
        "viewport": {"width": vp["width"], "height": vp["height"]},
        "is_mobile": vp["is_mobile"],
        "has_touch": vp["has_touch"],
    }
    if vp["ua"]:
        ctx_kwargs["user_agent"] = vp["ua"]
    context = browser.new_context(**ctx_kwargs)
    seed_session(context, auth)
    page = context.new_page()

    page_errors: list[str] = []
    console_errors: list[str] = []
    http_5xx: list[str] = []

    page.on("pageerror", lambda err: page_errors.append(str(err)))
    page.on("console", lambda msg: console_errors.append(msg.text) if msg.type == "error" and "favicon" not in msg.text.lower() else None)
    page.on("response", lambda resp: http_5xx.append(f"{resp.status} {resp.url}") if resp.status >= 500 else None)

    try:
        tour_url = f"{UI_BASE}/projects/{project_id}/tours/{tour_id}"
        page.goto(tour_url, wait_until="domcontentloaded", timeout=45000)
        page.wait_for_selector('[data-testid="tour-tabs-bar"]', timeout=30000)
        page.wait_for_load_state("networkidle", timeout=25000)
        page.wait_for_timeout(400)

        assert_no_header_kpi_overlap(page, vp["name"], '[data-testid="tour-header-kpi-bar"]', '[data-testid="tour-tabs-bar"]')

        # Verify mobile scroll helper button visibility on mobile
        scroll_next = page.locator('[data-testid="tour-tabs-scroll-next"]')
        if vp["is_mobile"]:
            assert scroll_next.is_visible(), f"[{vp['name']}] Scroll next button should be visible on mobile"
            # Tap scroll helper once to verify it advances scrollLeft
            before = page.evaluate("() => document.querySelector('[data-testid=\"tour-tabs-bar\"]').scrollLeft")
            scroll_next.tap()
            page.wait_for_timeout(350)
            after = page.evaluate("() => document.querySelector('[data-testid=\"tour-tabs-bar\"]').scrollLeft")
            assert after > before, f"[{vp['name']}] Scroll next button did not scroll tabs bar ({before} -> {after})"

        # Test ALL 6 tour tabs
        for tab_key in ("info", "calendar", "services", "bookings", "excursions", "invoice"):
            assert_tab_tappable_and_active(
                page, vp, '[data-testid="tour-tabs-bar"]', f"tour-tab-{tab_key}", tab_key, vp["is_mobile"]
            )
            if tab_key == "calendar":
                # Verify Calendar filter pills fit without clipping on mobile
                filter_check = page.evaluate("""() => {
                    const labels = ['All Items', 'hotels', 'flights', 'excursions'];
                    const btns = Array.from(document.querySelectorAll('button')).filter(b => {
                        const t = (b.textContent || '').trim().toLowerCase();
                        return t.startsWith('all items') || t === 'hotels' || t === 'flights' || t === 'excursions';
                    });
                    return {
                        innerWidth: window.innerWidth,
                        items: btns.map(b => {
                            const r = b.getBoundingClientRect();
                            return { text: b.textContent.trim(), left: r.left, right: r.right, top: r.top, bottom: r.bottom };
                        })
                    };
                }""")
                assert len(filter_check["items"]) >= 4, f"[{vp['name']}] Calendar filter buttons missing: {filter_check['items']}"
                for it in filter_check["items"]:
                    assert it["left"] >= -1 and it["right"] <= filter_check["innerWidth"] + 1, (
                        f"[{vp['name']}] Calendar filter chip clipped: {it} (innerWidth={filter_check['innerWidth']})"
                    )
            if tab_key == "invoice":
                page.wait_for_timeout(300)
                body_text = page.locator("body").inner_text()
                assert len(body_text.strip()) > 0

        # Project Detail check on Android Small 360x740
        if vp["width"] == 360:
            proj_url = f"{UI_BASE}/projects/{project_id}"
            page.goto(proj_url, wait_until="domcontentloaded", timeout=45000)
            page.wait_for_selector('[data-testid="project-tabs-bar"]', timeout=30000)
            page.wait_for_load_state("networkidle", timeout=25000)
            page.wait_for_timeout(400)

            assert_no_header_kpi_overlap(page, f"{vp['name']} (Project)", '__none__', '[data-testid="project-tabs-bar"]')
            for ptab in ("overview", "itinerary", "tours", "dashboard", "finance"):
                assert_tab_tappable_and_active(
                    page, vp, '[data-testid="project-tabs-bar"]', f"project-tab-{ptab}", ptab, vp["is_mobile"]
                )
            print(f"[PASS] {vp['name']} Project Detail: all 5 tabs reachable, single-line, unoccluded, 0 overlap")

        assert not page_errors, f"[{vp['name']}] Uncaught page errors: {page_errors}"
        assert not http_5xx, f"[{vp['name']}] HTTP 5xx responses: {http_5xx}"
        # Filter noisy non-app network aborts if any
        app_console_errors = [e for e in console_errors if "net::ERR_ABORTED" not in e]
        assert not app_console_errors, f"[{vp['name']}] Console errors: {app_console_errors}"
        print(f"[PASS] {vp['name']} Tour Detail (#{tour_id}): 0 KPI overlap, 6/6 tabs tapped, calendar filters unclipped, 0 errors")
    finally:
        context.close()


def main() -> int:
    started_proc = None
    if ("localhost:8001" in UI_BASE or "localhost:8001" in API_BASE) and not is_port_open("127.0.0.1", 8001):
        env = os.environ.copy()
        env["ASPNETCORE_ENVIRONMENT"] = "Development"
        env["ASPNETCORE_URLS"] = "http://localhost:8001"
        started_proc = subprocess.Popen(
            ["dotnet", API_DLL],
            cwd=API_CWD,
            env=env,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        )
        for _ in range(60):
            if is_port_open("127.0.0.1", 8001):
                break
            time.sleep(0.5)
        else:
            if started_proc:
                started_proc.terminate()
            raise RuntimeError("Local Uno_API failed to start on port 8001")

    try:
        auth, project_id, tour_id = login_and_pick_tour()
        print(f"[INFO] Target={UI_BASE} API={API_BASE} Project=#{project_id} Tour=#{tour_id}")

        exe = find_browser_exe()
        with sync_playwright() as p:
            launch_kwargs = {"headless": True}
            if exe:
                launch_kwargs["executable_path"] = exe
            browser = p.chromium.launch(**launch_kwargs)
            try:
                for vp in VIEWPORTS:
                    test_tour_detail_viewport(browser, auth, project_id, tour_id, vp)
            finally:
                browser.close()
        print("[ALL PASS] Mobile & Desktop Tour Detail + Project Detail tab checks succeeded!")
        return 0
    finally:
        if started_proc:
            started_proc.terminate()
            try:
                started_proc.wait(timeout=5)
            except Exception:
                started_proc.kill()


if __name__ == "__main__":
    sys.exit(main())
