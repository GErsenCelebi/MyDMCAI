import json
import os
import sys
import urllib.error
import urllib.request
import uuid
from playwright.sync_api import sync_playwright

API_BASE = os.environ.get("UNO_API_BASE", "http://localhost:8001/api").rstrip("/")
UI_BASE = os.environ.get("UNO_UI_BASE", "http://localhost:8000").rstrip("/")
ADMIN_EMAIL = os.environ.get("UNO_ADMIN_EMAIL", "gersencelebi@gmail.com")
ADMIN_PASS = os.environ.get("UNO_ADMIN_PASS", "FenerliErsen@1907")

VENICE_DOCX = r"C:\Ersen\Projects_2025\Uno_ERP\docs\itienanarysamples\Venice_Veneto_14-18_Dec_2026.docx"
MILAN_DOCX = r"C:\Ersen\Projects_2025\Uno_ERP\docs\itienanarysamples\Milan_Lombardy_14-18_Dec_2026.docx"

for target in (API_BASE, UI_BASE):
    if "uno-dmc.cz" in target.lower() or "db63111" in target.lower():
        raise RuntimeError(f"REFUSING TO RUN against Production target: {target}")

LOCAL_OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def api_json(method, path, payload=None, token=None):
    headers = {"Accept": "application/json"}
    data = None
    if payload is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(payload).encode("utf-8")
    if token:
        headers["Authorization"] = f"Bearer {token}"
    req = urllib.request.Request(f"{API_BASE}{path}", data=data, headers=headers, method=method)
    with LOCAL_OPENER.open(req, timeout=45) as resp:
        return resp.status, json.loads(resp.read().decode("utf-8"))


def api_multipart(path, file_path, fields, token):
    boundary = f"----UnoBoundary{uuid.uuid4().hex}"
    parts = []
    for k, v in fields.items():
        parts.append(f"--{boundary}\r\n".encode("utf-8"))
        parts.append(f'Content-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode("utf-8"))

    with open(file_path, "rb") as fh:
        file_bytes = fh.read()
    filename = os.path.basename(file_path)
    parts.append(f"--{boundary}\r\n".encode("utf-8"))
    parts.append(
        (
            f'Content-Disposition: form-data; name="file"; filename="{filename}"\r\n'
            f"Content-Type: application/vnd.openxmlformats-officedocument.wordprocessingml.document\r\n\r\n"
        ).encode("utf-8")
    )
    parts.append(file_bytes)
    parts.append(f"\r\n--{boundary}--\r\n".encode("utf-8"))
    body = b"".join(parts)

    req = urllib.request.Request(
        f"{API_BASE}{path}",
        data=body,
        headers={
            "Authorization": f"Bearer {token}",
            "Content-Type": f"multipart/form-data; boundary={boundary}",
        },
        method="POST",
    )
    with LOCAL_OPENER.open(req, timeout=45) as resp:
        return resp.status, json.loads(resp.read().decode("utf-8"))


def main():
    assert os.path.exists(VENICE_DOCX), f"Missing sample file: {VENICE_DOCX}"
    assert os.path.exists(MILAN_DOCX), f"Missing sample file: {MILAN_DOCX}"

    st, login = api_json("POST", "/auth/login", {"email": ADMIN_EMAIL, "password": ADMIN_PASS})
    assert st == 200 and login.get("token"), f"Login failed: {st}"
    token = login["token"]
    print(f"[PASS] Authenticated against {API_BASE}")

    # 1. Venice DOCX via /api/ai/upload-inquiry
    st, venice = api_multipart("/ai/upload-inquiry", VENICE_DOCX, {}, token)
    assert st == 200, f"Venice upload failed: {st}"
    assert "venice" in venice["detectedCorridor"].lower(), venice
    assert "budapest-vienna-prague" not in venice["detectedCorridor"].lower(), venice
    assert venice["detectedPax"] == 36, venice
    assert venice["detectedNights"] == 4, venice
    assert venice["detectedDays"] == 5, venice
    assert venice["detectedDblRooms"] == 14, venice
    assert venice["detectedTplRooms"] == 2, venice
    assert venice["detectedSglRooms"] == 2, venice
    assert venice["detectedStartDate"] == "2026-12-14", venice
    assert "dec" in venice["detectedSeason"].lower(), venice
    print(
        f"[PASS] /ai/upload-inquiry Venice: corridor={venice['detectedCorridor']}, "
        f"season={venice['detectedSeason']}, mix={venice['detectedRoomMixSummary']}"
    )

    # 2. Milan DOCX via /api/ai/upload-inquiry
    st, milan = api_multipart("/ai/upload-inquiry", MILAN_DOCX, {}, token)
    assert st == 200, f"Milan upload failed: {st}"
    assert "milan" in milan["detectedCorridor"].lower(), milan
    assert "budapest-vienna-prague" not in milan["detectedCorridor"].lower(), milan
    assert milan["detectedPax"] == 36, milan
    assert milan["detectedNights"] == 4, milan
    assert milan["detectedStartDate"] == "2026-12-14", milan
    print(f"[PASS] /ai/upload-inquiry Milan: corridor={milan['detectedCorridor']}, start={milan['detectedStartDate']}")

    # 3. Venice suggestedPrompt via /api/ai/chat -> SoftBooking-Pipeline
    chat_query = venice["suggestedPrompt"] + " (master data)"
    st, chat_resp = api_json("POST", "/ai/chat", {"query": chat_query, "category": "Itinerary"}, token=token)
    assert st == 200, f"/ai/chat failed: {st}"
    assert chat_resp.get("mode") == "SoftBooking-Pipeline", chat_resp
    assert "venice" in (chat_resp.get("answer") or "").lower(), chat_resp
    print("[PASS] /api/ai/chat routed Venice brief through SoftBooking-Pipeline cleanly")

    # 4. Dynamic arbitrary EU corridor solver
    st, plan = api_json(
        "POST",
        "/ratehawk/soft-booking/plan-route",
        {"prompt": "Milan Bergamo Como 5 nights 36 pax"},
        token=token,
    )
    assert st == 200, plan
    stop_cities = [s["city"] for s in plan.get("stops", [])]
    assert stop_cities == ["Milan", "Bergamo", "Como"], f"Unexpected corridor stops: {stop_cities}"
    assert plan["regionKey"] == "custom-corridor", plan
    print(f"[PASS] Dynamic plan-route resolved custom corridor: {stop_cities}")

    # 5. Multicomplete 80+ city gazetteer (Milan + Mestre -> Venice)
    st, milan_hits = api_json("POST", "/ratehawk/soft-booking/multicomplete", {"query": "Milan"}, token=token)
    assert st == 200 and any(h["city"] == "Milan" for h in milan_hits), milan_hits
    st, mestre_hits = api_json("POST", "/ratehawk/soft-booking/multicomplete", {"query": "Mestre"}, token=token)
    assert st == 200 and any(h["city"] == "Venice" for h in mestre_hits), mestre_hits
    print("[PASS] Multicomplete returned Milan & Venice [Mestre] from 80+ EU gazetteer")

    # 6. /api/itinerary-softbooking/quote-file for Milan
    st, qf = api_multipart(
        "/itinerary-softbooking/quote-file",
        MILAN_DOCX,
        {"masterDataOnly": "true", "targetMarginPct": "20"},
        token,
    )
    assert st == 200, qf
    assert qf["brief"]["legs"][0]["city"] == "Milan", qf["brief"]
    assert qf["brief"]["totalPax"] == 36, qf["brief"]
    assert len(qf.get("tiers", [])) > 0, qf
    print(f"[PASS] /api/itinerary-softbooking/quote-file returned {len(qf['tiers'])} tier(s) for Milan (36 pax)")

    # 7. Playwright Edge UI verification on http://localhost:8000
    with sync_playwright() as p:
        browser = p.chromium.launch(channel="msedge", headless=True)
        context = browser.new_context(viewport={"width": 1440, "height": 950})
        page = context.new_page()
        try:
            page.goto(f"{UI_BASE}/login", wait_until="networkidle", timeout=30000)
            page.locator('input[type="text"]').first.fill(ADMIN_EMAIL)
            page.locator('input[type="password"]').first.fill(ADMIN_PASS)
            page.locator('button[type="submit"]').click()
            page.wait_for_url(lambda u: "/login" not in u, timeout=25000)

            # 7a. /tour-calendar Import Route-Guide button (Issue #165)
            page.goto(f"{UI_BASE}/tour-calendar", wait_until="networkidle", timeout=30000)
            rg_btn = page.locator('[data-testid="tour-calendar-import-route-guide-btn"]')
            rg_btn.wait_for(state="visible", timeout=15000)
            rg_btn.click()
            page.locator('[data-testid="route-guide-analyze-btn"]').wait_for(state="visible", timeout=10000)
            # Close modal via its X button inside fixed backdrop
            page.keyboard.press("Escape")
            close_x = page.locator('div.fixed button:has(svg.lucide-x)').first
            if close_x.count() > 0:
                close_x.click()
                page.wait_for_timeout(300)
            print("[PASS] Playwright UI: /tour-calendar 'Import Route-Guide' button opens RouteGuideUploadModal")

            # 7b. Soft-Booking Wizard: upload Milan docx -> structured table + hydrated stops
            page.locator('button[aria-label="Open Uno Smart Agent"]').click()
            page.locator('button:has-text("Itinerary")').first.click()
            page.locator('button:has-text("EU Soft-Booking Matrix")').first.click()

            modal = page.locator('[data-testid="ratehawk-softbooking-modal"]')
            modal.wait_for(state="visible", timeout=10000)
            page.locator('[data-testid="toggle-master-data-hotels-only"]').check()
            page.locator('[data-testid="softbooking-doc-upload"]').set_input_files(MILAN_DOCX)
            page.locator('[data-testid="softbooking-doc-quote-btn"]').click()

            page.locator('[data-testid="softbooking-doc-quote-table"]').wait_for(state="visible", timeout=20000)
            modal_txt = modal.inner_text()
            assert "1. Milan" in modal_txt, f"Expected Stage 1 stop chip to hydrate to '1. Milan', got:\n{modal_txt[:600]}"
            assert "1. Prague" not in modal_txt, "Stage 1 still showed stale '1. Prague' stop after Milan upload!"
            print("[PASS] Playwright UI: Milan upload rendered structured quote table & hydrated Stage 1 stop to '1. Milan'")
        finally:
            browser.close()

    print("\nALL ITINERARY BRIEF, DYNAMIC CORRIDOR & TOUR CALENDAR UI ASSERTIONS PASSED!")


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print(f"FAIL: {exc}", file=sys.stderr)
        sys.exit(1)
