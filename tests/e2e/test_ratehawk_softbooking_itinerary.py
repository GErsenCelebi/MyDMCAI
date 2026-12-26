import os
import json
import sys
import requests
from playwright.sync_api import sync_playwright

BASE_URL = os.environ.get("UNO_BASE_URL", "http://localhost:8001")
API_BASE = f"{BASE_URL}/api"
ADMIN_EMAIL = "gersencelebi@gmail.com"
ADMIN_PASS = "FenerliErsen@1907"
SCREENSHOT_PATH = r"C:\Users\ecele\.gemini\antigravity\brain\9aa5f044-1f5b-45f5-b2fd-69f94cf2c55a\sprint14_ratehawk_softbooking_matrix.png"


def login_api(session: requests.Session):
    r = session.post(f"{API_BASE}/auth/login", json={"email": ADMIN_EMAIL, "password": ADMIN_PASS}, timeout=20)
    r.raise_for_status()
    data = r.json()
    session.headers.update({"Authorization": f"Bearer {data['token']}"})
    return data


def run_api_tests(session: requests.Session):
    print("[1/5] Testing /api/ratehawk/soft-booking/multicomplete (30d distributed cache)...")
    r1 = session.post(f"{API_BASE}/ratehawk/soft-booking/multicomplete", json={"query": "Prag", "countryCode": "CZ"}, timeout=15)
    r1.raise_for_status()
    hits1 = r1.json()
    assert len(hits1) >= 1 and hits1[0]["city"] == "Prague", f"Unexpected hits1: {hits1}"

    r2 = session.post(f"{API_BASE}/ratehawk/soft-booking/multicomplete", json={"query": "Prag", "countryCode": "CZ"}, timeout=15)
    r2.raise_for_status()
    hits2 = r2.json()
    assert any("Hit" in h.get("cacheSource", "") for h in hits2), f"Expected distributed cache hit on 2nd call: {hits2}"

    print("[2/5] Testing /api/ratehawk/soft-booking/plan-route across EN/TR/DE/CZ + OpenJaw vs CircularLoop...")
    lang_cases = [
        ("Central Europe 6 nights 36 pax", "central-europe"),
        ("Endülüs turu 5 gece 40 kişi", "andalusia"),
        ("Deutschland Bayern 5 Nächte München", "germany-alpine"),
        ("Itálie 7 nocí Řím", "italy-classic"),
    ]
    for prompt, expected_key in lang_cases:
        rp = session.post(f"{API_BASE}/ratehawk/soft-booking/plan-route", json={"prompt": prompt}, timeout=15)
        rp.raise_for_status()
        plan = rp.json()
        assert plan["regionKey"] == expected_key, f"Expected {expected_key} for '{prompt}', got {plan['regionKey']}"
        assert plan["ec561Compliant"] is True

    rp_oj = session.post(f"{API_BASE}/ratehawk/soft-booking/plan-route", json={"prompt": "Central Europe 6 nights 36 pax", "routeTopology": "OpenJaw"}, timeout=15).json()
    rp_loop = session.post(f"{API_BASE}/ratehawk/soft-booking/plan-route", json={"prompt": "Central Europe 6 nights 36 pax", "routeTopology": "CircularLoop"}, timeout=15).json()
    assert rp_loop["totalCoachKm"] > rp_oj["totalCoachKm"], "CircularLoop must include return coach leg km"

    print("[3/5] Testing /api/ratehawk/soft-booking/serp-matrix 3x(3★/4★) & Elastic TPL->DBL+SGL...")
    rm = session.post(
        f"{API_BASE}/ratehawk/soft-booking/serp-matrix",
        json={
            "totalPax": 36,
            "seasonAnchorMode": "ShoulderMayOct",
            "explicitTplRooms": 2,
            "stops": [
                {"city": "Prague", "countryCode": "CZ", "nights": 2},
                {"city": "Vienna", "countryCode": "AT", "nights": 2},
                {"city": "Budapest", "countryCode": "HU", "nights": 2},
            ],
        },
        timeout=20,
    )
    rm.raise_for_status()
    mat = rm.json()
    assert mat["zeroHardBookingCallsVerified"] is True
    assert len(mat["matrixTiers"]) == 6, f"Expected 6 matrix tiers, got {len(mat['matrixTiers'])}"
    star4_alt2 = next(t for t in mat["matrixTiers"] if t["tierKey"] == "4star-alt2")
    assert star4_alt2["anyTplSubstitutedCount"] == 3, "Expected TPL->DBL+SGL substitution on all 3 stops for 4star-alt2"
    assert mat["requestedRoomMix"]["capacityCheckPax"] >= 36

    print("[4/5] Testing /save-snapshot -> ProjectItinerary -> instantiate-tour...")
    projs = session.get(f"{API_BASE}/projects", timeout=15).json()
    proj_id = projs[0]["id"] if isinstance(projs, list) else projs["items"][0]["id"]

    snap_res = session.post(
        f"{API_BASE}/ratehawk/soft-booking/save-snapshot",
        json={
            "projectId": proj_id,
            "title": "E2E Soft-Booking Quote Central Europe 4★",
            "destination": "Prague - Vienna - Budapest",
            "totalNights": 6,
            "targetPax": 36,
            "season": "Shoulder May-Oct 2026",
            "estimatedCostPerPax": 420.0,
            "targetMarginPct": 20.0,
            "description": "Automated Sprint 14 E2E soft-booking test quote",
            "snapshotPayload": [],
        },
        timeout=20,
    )
    snap_res.raise_for_status()
    saved_itin = snap_res.json()
    itin_id = saved_itin["id"]

    inst_res = session.post(f"{API_BASE}/projectitineraries/{itin_id}/instantiate-tour", json={"pax": 36}, timeout=20)
    inst_res.raise_for_status()
    tour = inst_res.json()
    assert tour["originItineraryId"] == itin_id, f"Expected originItineraryId={itin_id}, got {tour}"
    tour_id = tour["id"]

    # Clean up API test artifacts cleanly
    session.delete(f"{API_BASE}/tours/{tour_id}", timeout=15)
    session.delete(f"{API_BASE}/projectitineraries/{itin_id}", timeout=15)
    return proj_id


def find_browser_exe():
    import glob
    candidates = sorted(
        glob.glob(os.path.expandvars(r"%LOCALAPPDATA%\ms-playwright\chromium-*\chrome-win*\chrome.exe")),
        reverse=True,
    ) + [
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    ]
    for c in candidates:
        if os.path.exists(c):
            return c
    return None


def run_ui_tests(login_data: dict, proj_id: int, session: requests.Session):
    print(f"[5/5] Testing Playwright UI Stage 1 & 2 on /projects/{proj_id} ...")
    with sync_playwright() as p:
        exe = find_browser_exe()
        browser = p.chromium.launch(executable_path=exe, headless=True) if exe else p.chromium.launch(headless=True)
        context = browser.new_context(viewport={"width": 1440, "height": 950})
        page = context.new_page()

        page.goto(f"{BASE_URL}/login", wait_until="domcontentloaded", timeout=30000)
        u = login_data.get("user") or login_data
        session_obj = {
            "email": u.get("email", ADMIN_EMAIL),
            "name": u.get("name", "G. Ersen Çelebi"),
            "role": u.get("role", "Administrator"),
            "token": login_data.get("token"),
            "loginTime": "2026-12-10T00:00:00.000Z",
        }
        page.evaluate(
            "(payload) => { localStorage.setItem('uno_erp_user_session', JSON.stringify(payload)); }",
            session_obj,
        )
        page.goto(f"{BASE_URL}/projects/{proj_id}?tab=itinerary", wait_until="networkidle", timeout=30000)

        # Wait for Soft-Booking launcher button inside Project Itinerary tab (or click Itinerary tab if needed)
        try:
            page.locator("[data-testid='open-softbooking-wizard-btn']").wait_for(state="visible", timeout=10000)
        except Exception:
            page.get_by_role("button", name="Itinerary", exact=False).first.click(timeout=10000)
            page.locator("[data-testid='open-softbooking-wizard-btn']").wait_for(state="visible", timeout=15000)
        page.locator("[data-testid='open-softbooking-wizard-btn']").click()

        page.locator("[data-testid='ratehawk-softbooking-modal']").wait_for(state="visible", timeout=10000)
        prompt_box = page.locator("[data-testid='softbooking-prompt-input']")
        prompt_box.fill("Orta Avrupa 6 gece Prag Viyana Budapeşte 36 kişi")
        page.locator("[data-testid='softbooking-plan-route-btn']").click()
        page.wait_for_timeout(400)
        page.locator("[data-testid='softbooking-build-matrix-btn']").click()

        page.locator("[data-testid='softbooking-matrix-results']").wait_for(state="visible", timeout=15000)
        page.locator("[data-testid='tpl-sub-badge-4star-alt2']").wait_for(state="visible", timeout=10000)
        assert page.locator("[data-testid^='softbooking-tier-']").count() == 6

        page.screenshot(path=SCREENSHOT_PATH, full_page=False)
        print(f"Saved screenshot to {SCREENSHOT_PATH}")

        # Click save snapshot on 4star-alt2 and confirm success toast, then cleanup via API
        page.locator("[data-testid='save-snapshot-4star-alt2']").click()
        page.locator("[data-testid='softbooking-save-success']").wait_for(state="visible", timeout=15000)
        browser.close()

    # Delete UI-created RH-SB snapshot so workspace stays clean
    itins = session.get(f"{API_BASE}/projectitineraries?projectId={proj_id}", timeout=15).json()
    for it in itins:
        if str(it.get("itineraryCode", "")).startswith("RH-SB-") and "Central Europe" in str(it.get("title", "")):
            session.delete(f"{API_BASE}/projectitineraries/{it['id']}", timeout=15)


if __name__ == "__main__":
    sess = requests.Session()
    login_data = login_api(sess)
    proj_id = run_api_tests(sess)
    run_ui_tests(login_data, proj_id, sess)
    print("ALL SPRINT 14 SOFT-BOOKING TESTS PASSED (EXIT 0)")
