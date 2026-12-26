"""
E2E Playwright + API verification for Option A:
1. Runtime Feature Flag: InvoiceTab_UniversalAttachmentPreview (Modernization catalog; Release 29112026 stays at exact 12 flags)
2. Backend MIME resolution & RFC 5987 Unicode Content-Disposition + X-Content-Type-Options: nosniff
3. Universal Attachment Preview Modal on Tour Invoices tab:
   - Excel (.xlsx): inline SheetJS multi-sheet table, search filter, 0 downloads
   - PDF (.pdf): inline blob iframe + Open in New Tab link, 0 downloads
   - Image (.jpeg): inline image preview + zoom controls, 0 downloads
   - Unsupported (.zip): inline fallback card + Download button, 0 downloads
   - Flag OFF toggle restores direct <a target="_blank"> View links; Flag ON restores modal buttons
"""
import io
import json
import os
import urllib.error
import urllib.request
import zipfile
from playwright.sync_api import sync_playwright

UI_BASE = "http://localhost:8000"
API_BASE = "http://localhost:8001/api"
EMAIL = "evren@uno-dmc.cz"
PASSWORD = "FenerliDerya@1907"

PROJECT_ID = 5063
TOUR_ID = 6132
ATT_XLSX_ID = 29
ATT_PDF_ID = 28
ATT_IMG_ID = 36
FLAG_KEY = "InvoiceTab_UniversalAttachmentPreview"
LOCAL_OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))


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
    with LOCAL_OPENER.open(req, timeout=20) as resp:
        body = resp.read().decode("utf-8")
        return resp.status, (json.loads(body) if body.strip() else None)


def api_raw_get(path, token=None):
    headers = {}
    if token:
        headers["Authorization"] = f"Bearer {token}"
        headers["X-Auth-Token"] = token
    req = urllib.request.Request(f"{API_BASE}{path}", headers=headers, method="GET")
    with LOCAL_OPENER.open(req, timeout=20) as resp:
        return resp.status, dict(resp.headers), resp.read()


def upload_attachment_multipart(tour_id, token, filename, content_bytes, content_type="application/octet-stream", description="E2E test"):
    boundary = "----UnoE2EBoundary987654321"
    parts = [
        f"--{boundary}\r\n".encode("utf-8"),
        f'Content-Disposition: form-data; name="file"; filename="{filename}"\r\n'.encode("utf-8"),
        f"Content-Type: {content_type}\r\n\r\n".encode("utf-8"),
        content_bytes,
        b"\r\n",
        f"--{boundary}\r\n".encode("utf-8"),
        b'Content-Disposition: form-data; name="description"\r\n\r\n',
        description.encode("utf-8"),
        b"\r\n",
        f"--{boundary}--\r\n".encode("utf-8"),
    ]
    body = b"".join(parts)
    headers = {
        "Content-Type": f"multipart/form-data; boundary={boundary}",
        "Accept": "application/json",
    }
    if token:
        headers["Authorization"] = f"Bearer {token}"
        headers["X-Auth-Token"] = token
    req = urllib.request.Request(
        f"{API_BASE}/tours/{tour_id}/attachments",
        data=body,
        headers=headers,
        method="POST",
    )
    with LOCAL_OPENER.open(req, timeout=20) as resp:
        return resp.status, json.loads(resp.read().decode("utf-8"))


def login_api():
    _, res = api_req("POST", "/auth/login", payload={"email": EMAIL, "password": PASSWORD})
    return res["token"]


def set_flag(token, key, enabled):
    st, res = api_req("PUT", f"/featureflags/{key}", token=token, payload={"isEnabled": enabled})
    assert st == 200, f"Expected 200 toggling {key}, got {st}"
    assert res["allFlags"][key] is enabled, f"Flag {key} did not update in allFlags: {res}"
    assert res["modernizationFlags"][key] is enabled, f"Flag {key} did not update in modernizationFlags: {res}"


def login_ui(page):
    page.goto(f"{UI_BASE}/login", wait_until="networkidle")
    page.locator('input[type="text"]').first.fill(EMAIL)
    page.locator('input[type="password"]').first.fill(PASSWORD)
    page.locator('button[type="submit"]').click()
    page.wait_for_url(lambda u: "/login" not in u, timeout=20000)


def make_minimal_zip():
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        zf.writestr("readme.txt", "UNO ERP E2E test archive")
    return buf.getvalue()


def main():
    token = login_api()
    temp_attachment_ids = []
    flag_was_toggled = False
    passed = 0

    try:
        # 1. Feature Flag API parity
        _, ff_default = api_req("GET", "/featureflags", token=token)
        assert len(ff_default["flags"]) == 12, f"Expected exact 12 Release29112026 flags, got {len(ff_default['flags'])}"
        _, ff_all = api_req("GET", "/featureflags?includeModernization=true", token=token)
        assert ff_all["flags"].get(FLAG_KEY) is True, f"Expected {FLAG_KEY}=True in Development, got {ff_all['flags']}"
        print(f"[PASS] FeatureFlag API parity verified (12 Release flags; {FLAG_KEY}=True in Modernization)")
        passed += 2

        # Ensure flag is ON before UI tests
        set_flag(token, FLAG_KEY, True)

        # 2. Backend MIME & Security Headers on existing Tour 6132 attachments
        st, hdrs, body = api_raw_get(f"/tours/{TOUR_ID}/attachments/{ATT_XLSX_ID}/view", token=token)
        assert st == 200 and len(body) > 0
        ct = hdrs.get("Content-Type", "")
        cd = hdrs.get("Content-Disposition", "")
        nosniff = hdrs.get("X-Content-Type-Options", "")
        assert "spreadsheetml.sheet" in ct, f"Expected xlsx MIME, got {ct}"
        assert cd.lower().startswith("inline"), f"Expected inline Content-Disposition, got {cd}"
        assert nosniff.lower() == "nosniff", f"Expected nosniff, got {nosniff}"
        passed += 3

        st, hdrs, body = api_raw_get(f"/tours/{TOUR_ID}/attachments/{ATT_PDF_ID}/view", token=token)
        assert st == 200 and len(body) > 0
        assert hdrs.get("Content-Type", "").startswith("application/pdf"), f"Unexpected PDF MIME: {hdrs}"
        assert hdrs.get("Content-Disposition", "").lower().startswith("inline")
        passed += 2

        st, hdrs, body = api_raw_get(f"/tours/{TOUR_ID}/attachments/{ATT_IMG_ID}/view", token=token)
        assert st == 200 and len(body) > 0
        assert hdrs.get("Content-Type", "").startswith("image/jpeg"), f"Unexpected IMG MIME: {hdrs}"
        assert hdrs.get("Content-Disposition", "").lower().startswith("inline")
        passed += 2
        print("[PASS] Existing Tour 6132 XLSX, PDF, and JPEG /view headers & payloads verified")

        # 3. Upload temporary PDF with application/octet-stream & Turkish/Unicode filename + temporary .zip
        pdf_bytes = b"%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n"
        st, created_unicode_pdf = upload_attachment_multipart(
            TOUR_ID,
            token,
            "fatura_\u00e7\u011f\u015f_test.pdf",
            pdf_bytes,
            content_type="application/octet-stream",
            description="E2E MIME & Unicode test",
        )
        assert st == 200 and created_unicode_pdf.get("id")
        unicode_pdf_id = created_unicode_pdf["id"]
        temp_attachment_ids.append(unicode_pdf_id)
        assert created_unicode_pdf.get("fileType") == "application/pdf", (
            f"Expected resolved FileType=application/pdf, got {created_unicode_pdf.get('fileType')}"
        )

        st, hdrs, _ = api_raw_get(f"/tours/{TOUR_ID}/attachments/{unicode_pdf_id}/view", token=token)
        assert st == 200
        assert hdrs.get("Content-Type", "").startswith("application/pdf"), f"Expected resolved PDF MIME, got {hdrs}"
        cd_uni = hdrs.get("Content-Disposition", "")
        assert "filename*=utf-8''" in cd_uni.lower(), f"Expected RFC 5987 filename*, got {cd_uni}"
        passed += 3
        print(f"[PASS] Backend inferred application/pdf from .pdf + octet-stream & RFC 5987 header: {cd_uni}")

        st, created_zip = upload_attachment_multipart(
            TOUR_ID,
            token,
            "test_archive.zip",
            make_minimal_zip(),
            content_type="application/zip",
            description="E2E unsupported preview fallback test",
        )
        assert st == 200 and created_zip.get("id")
        zip_id = created_zip["id"]
        temp_attachment_ids.append(zip_id)

        # 4. Playwright UI verification on Tour 6132 Invoices tab
        with sync_playwright() as p:
            browser = p.chromium.launch(channel="msedge", headless=True)
            context = browser.new_context(viewport={"width": 1440, "height": 900}, accept_downloads=True)
            page = context.new_page()

            downloads_triggered = []
            page.on("download", lambda d: downloads_triggered.append(d.suggested_filename))

            login_ui(page)
            page.goto(f"{UI_BASE}/projects/{PROJECT_ID}/tours/{TOUR_ID}", wait_until="networkidle")

            # Click Invoice tab
            invoice_tab = page.locator("button", has_text="Invoice").first
            invoice_tab.wait_for(state="visible", timeout=15000)
            invoice_tab.click()

            # Wait for XLSX View button
            xlsx_view_btn = page.locator(f'[data-testid="attachment-view-btn-{ATT_XLSX_ID}"]')
            xlsx_view_btn.wait_for(state="visible", timeout=15000)

            # Verify color-coded badges (XLS, PDF, IMG, ZIP)
            page_text = page.locator("body").inner_text()
            for expected_badge in ["XLS", "PDF", "IMG", "ZIP"]:
                assert expected_badge in page_text, f"Missing expected badge {expected_badge}"
            passed += 1

            # Verify Download link intact
            dl_link = page.locator(f'a[href*="/tours/{TOUR_ID}/attachments/{ATT_XLSX_ID}/download"]')
            assert dl_link.count() >= 1 and dl_link.first.get_attribute("download") is not None
            passed += 1

            # 4a. Excel (.xlsx) inline preview
            xlsx_view_btn.click()
            modal = page.locator('[data-testid="attachment-preview-modal"]')
            modal.wait_for(state="visible", timeout=10000)
            table = modal.locator('[data-testid="excel-preview-table"]')
            table.wait_for(state="visible", timeout=15000)
            sheet_tabs = modal.locator('[data-testid="excel-sheet-tab"]')
            assert sheet_tabs.count() >= 1, "Expected at least 1 Excel sheet tab"
            row_count_before = table.locator("tbody tr").count()
            assert row_count_before > 0, "Expected Excel rows > 0"

            # Search filter
            search_input = modal.locator('[data-testid="excel-search-input"]')
            search_input.fill("__no_such_cell_value_xyz__")
            page.wait_for_timeout(150)
            assert modal.locator('[data-testid="excel-preview-table"]').count() == 0, "Search should filter out non-matching rows"
            search_input.fill("")
            page.wait_for_timeout(150)
            assert modal.locator('[data-testid="excel-preview-table"] tbody tr').count() == row_count_before
            assert modal.locator('[data-testid="attachment-preview-open-tab"]').count() == 0, "Excel should not show Open in New Tab"
            modal.locator('[data-testid="attachment-preview-close"]').click()
            modal.wait_for(state="hidden", timeout=5000)
            passed += 4
            print(f"[PASS] Excel (.xlsx) modal preview verified ({sheet_tabs.count()} sheet(s), {row_count_before} rows, live search)")

            # 4b. PDF (.pdf) inline preview
            page.locator(f'[data-testid="attachment-view-btn-{ATT_PDF_ID}"]').click()
            modal.wait_for(state="visible", timeout=10000)
            pdf_frame = modal.locator('[data-testid="pdf-preview-frame"]')
            pdf_frame.wait_for(state="visible", timeout=15000)
            pdf_src = pdf_frame.get_attribute("src") or ""
            assert pdf_src.startswith("blob:"), f"Expected blob: PDF src, got {pdf_src}"
            assert modal.locator('[data-testid="attachment-preview-open-tab"]').count() == 1
            modal.locator('[data-testid="attachment-preview-close"]').click()
            modal.wait_for(state="hidden", timeout=5000)
            passed += 2
            print("[PASS] PDF inline iframe modal preview + Open in New Tab verified")

            # 4c. Image (.jpeg) inline preview + zoom
            page.locator(f'[data-testid="attachment-view-btn-{ATT_IMG_ID}"]').click()
            modal.wait_for(state="visible", timeout=10000)
            img = modal.locator('[data-testid="image-preview-img"]')
            img.wait_for(state="visible", timeout=15000)
            natural_w = img.evaluate("el => el.naturalWidth")
            assert natural_w > 0, f"Expected image naturalWidth > 0, got {natural_w}"
            assert modal.locator('[data-testid="image-zoom-label"]').inner_text().strip() == "100%"
            modal.locator('[data-testid="image-zoom-in"]').click()
            assert modal.locator('[data-testid="image-zoom-label"]').inner_text().strip() == "125%"
            modal.locator('[data-testid="attachment-preview-close"]').click()
            modal.wait_for(state="hidden", timeout=5000)
            passed += 2
            print(f"[PASS] Image inline preview + zoom verified (naturalWidth={natural_w}px)")

            # 4d. Unsupported (.zip) fallback preview
            page.locator(f'[data-testid="attachment-view-btn-{zip_id}"]').click()
            modal.wait_for(state="visible", timeout=10000)
            fallback = modal.locator('[data-testid="unsupported-preview-fallback"]')
            fallback.wait_for(state="visible", timeout=5000)
            assert "not supported" in fallback.inner_text().lower()
            assert modal.locator('[data-testid="unsupported-download-btn"]').count() == 1
            modal.locator('[data-testid="attachment-preview-close"]').click()
            modal.wait_for(state="hidden", timeout=5000)
            passed += 2
            print("[PASS] Unsupported (.zip) clean fallback preview verified")

            assert len(downloads_triggered) == 0, f"Unexpected browser download(s) triggered on View: {downloads_triggered}"
            passed += 1

            # 5. Live Feature Flag OFF -> ON toggle verification
            flag_was_toggled = True
            set_flag(token, FLAG_KEY, False)
            page.reload(wait_until="networkidle")
            page.locator("button", has_text="Invoice").first.click()
            off_link = page.locator(f'[data-testid="attachment-view-link-{ATT_XLSX_ID}"]')
            off_link.wait_for(state="visible", timeout=15000)
            assert off_link.get_attribute("target") == "_blank"
            assert page.locator(f'[data-testid="attachment-view-btn-{ATT_XLSX_ID}"]').count() == 0
            passed += 2
            print(f"[PASS] {FLAG_KEY}=False restores legacy <a target='_blank'> View links")

            set_flag(token, FLAG_KEY, True)
            flag_was_toggled = False
            page.reload(wait_until="networkidle")
            page.locator("button", has_text="Invoice").first.click()
            page.locator(f'[data-testid="attachment-view-btn-{ATT_XLSX_ID}"]').wait_for(state="visible", timeout=15000)
            passed += 1
            print(f"[PASS] {FLAG_KEY}=True restores Universal Attachment Preview Modal")

            browser.close()

        print(f"\nALL {passed} ASSERTIONS PASSED SUCCESSFULLY!")
    finally:
        if flag_was_toggled:
            try:
                set_flag(token, FLAG_KEY, True)
            except Exception as ex:
                print(f"[WARN] Failed restoring flag {FLAG_KEY}=True: {ex}")
        for att_id in temp_attachment_ids:
            try:
                api_req("DELETE", f"/tours/{TOUR_ID}/attachments/{att_id}", token=token)
                print(f"[CLEANUP] Deleted temporary attachment #{att_id}")
            except Exception as ex:
                print(f"[WARN] Failed deleting temporary attachment #{att_id}: {ex}")


if __name__ == "__main__":
    main()
