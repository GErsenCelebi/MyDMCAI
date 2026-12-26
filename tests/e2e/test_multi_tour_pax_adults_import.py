"""
E2E Verification Suite for Multi-Tour Dynamic Excel Import (Adults = Pax Normalization):
1. Pre-check: verifies 0 '*Client*' test records exist in LocalDB before running.
2. Creates an isolated test client via POST /api/clients.
3. Builds an in-memory dynamic multi-tour .xlsx workbook (Projects + Tours sheets) with:
   - Case 1 (Pax only = 40) -> expects adults == 40, children == 0, infants == 0, pax == 40
   - Case 2 (Adults only = 25) -> expects adults == 25, children == 0, infants == 0, pax == 25
   - Case 3 (Breakdown 33/7/2, Pax blank) -> expects adults == 33, children == 7, infants == 2, pax == 42
4. Uploads via POST /api/tourimport/dynamic-import and asserts all 3 tours via GET /api/tours/{id}.
5. Re-uploads an updated Pax-only workbook (Pax = 55) for Case 1 and asserts adults == 55, pax == 55.
6. Cleanses Tours -> Project -> Test Client in `finally:`, leaving 0 '*Client*' records in DB.
"""
from __future__ import annotations

import io
import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

import openpyxl

API_BASE = os.environ.get("UNO_API_BASE", "http://localhost:8001/api").rstrip("/")
ADMIN_EMAIL = os.environ.get("UNO_ADMIN_EMAIL", "gersencelebi@gmail.com")
ADMIN_PASS = os.environ.get("UNO_ADMIN_PASS", "FenerliErsen@1907")

if "uno-dmc.cz" in API_BASE.lower() or "db63111" in API_BASE.lower():
    raise RuntimeError(f"REFUSING TO RUN against Production: {API_BASE}")

LOCAL_OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def api_req(method: str, path: str, token: str | None = None, payload=None):
    headers = {"Accept": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    data = None
    if payload is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(f"{API_BASE}{path}", data=data, headers=headers, method=method)
    try:
        with LOCAL_OPENER.open(req, timeout=30) as resp:
            body = resp.read().decode("utf-8")
            return resp.status, (json.loads(body) if body.strip() else None)
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8", errors="replace")


def upload_workbook(xlsx_bytes: bytes, token: str, filename: str = "e2e_pax_adults.xlsx"):
    boundary = f"----UnoBoundary{uuid.uuid4().hex}"
    body = b"".join(
        [
            f"--{boundary}\r\n".encode("utf-8"),
            (
                f'Content-Disposition: form-data; name="file"; filename="{filename}"\r\n'
                "Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet\r\n\r\n"
            ).encode("utf-8"),
            xlsx_bytes,
            f"\r\n--{boundary}--\r\n".encode("utf-8"),
        ]
    )
    req = urllib.request.Request(
        f"{API_BASE}/tourimport/dynamic-import",
        data=body,
        headers={
            "Authorization": f"Bearer {token}",
            "Content-Type": f"multipart/form-data; boundary={boundary}",
        },
        method="POST",
    )
    with LOCAL_OPENER.open(req, timeout=45) as resp:
        return resp.status, json.loads(resp.read().decode("utf-8"))


def build_workbook_bytes(proj_code: str, client_name: str, tour_rows: list[list]) -> bytes:
    wb = openpyxl.Workbook()
    ws_proj = wb.active
    ws_proj.title = "Projects"
    ws_proj.append(["Project Code", "Client Name", "Description", "Start Date", "End Date", "Currency", "Status"])
    ws_proj.append([proj_code, client_name, "E2E Pax/Adults Import Test", "2027-05-01", "2027-05-31", "EUR", "Active"])

    ws_tours = wb.create_sheet("Tours")
    ws_tours.append(["Tour Code", "Project Code", "Destination", "Arrival Date", "End Date", "Adults", "Children", "Infants", "Pax", "Status"])
    for r in tour_rows:
        ws_tours.append(r)

    buf = io.BytesIO()
    wb.save(buf)
    return buf.getvalue()


def main() -> int:
    st, login = api_req("POST", "/auth/login", payload={"email": ADMIN_EMAIL, "password": ADMIN_PASS})
    assert st == 200 and login.get("token"), f"Login failed: {st} {login}"
    token = login["token"]

    created_client_id = None
    created_project_id = None
    created_tour_ids: list[int] = []

    try:
        # 1. Pre-check zero '*Client*' rows
        st, initial_clients = api_req("GET", "/clients", token=token)
        assert st == 200 and isinstance(initial_clients, list)
        leaked_before = [c for c in initial_clients if "client" in (c.get("name") or "").lower()]
        assert len(leaked_before) == 0, f"Found pre-existing '*Client*' rows: {leaked_before}"
        print(f"[PASS] Pre-check: 0 '*Client*' rows before run ({len(initial_clients)} clients)")

        # 2. Create isolated test client
        ts = int(time.time())
        client_name = f"E2E PaxAdults Test Client {ts}"
        st, created_client = api_req(
            "POST",
            "/clients",
            token=token,
            payload={"name": client_name, "location": "Prague", "email": f"pax-{ts}@test.local"},
        )
        assert st in (200, 201) and created_client.get("id"), f"Failed creating test client: {st} {created_client}"
        created_client_id = created_client["id"]
        print(f"[PASS] Created isolated Test Client #{created_client_id} ({client_name})")

        proj_code = f"E2E-PAX-{ts}"
        code_pax_only = f"E2E-PAXONLY-{ts}"
        code_adults_only = f"E2E-ADULTSONLY-{ts}"
        code_breakdown = f"E2E-BREAKDOWN-{ts}"

        # 3. Initial import with all 3 cases
        wb_bytes = build_workbook_bytes(
            proj_code,
            client_name,
            [
                [code_pax_only, proj_code, "Prague", "2027-05-02", "2027-05-06", None, None, None, 40, "Draft"],
                [code_adults_only, proj_code, "Vienna", "2027-05-07", "2027-05-11", 25, None, None, None, "Draft"],
                [code_breakdown, proj_code, "Budapest", "2027-05-12", "2027-05-16", 33, 7, 2, None, "Draft"],
            ],
        )
        st, imp_res = upload_workbook(wb_bytes, token)
        assert st == 200, f"Dynamic import failed: {st} {imp_res}"

        # 4. Verify all 3 tours via API
        st, all_tours = api_req("GET", "/tours?includeArchived=true", token=token)
        assert st == 200 and isinstance(all_tours, list)
        by_code = {t.get("tourCode"): t for t in all_tours if t.get("tourCode") in {code_pax_only, code_adults_only, code_breakdown}}
        assert len(by_code) == 3, f"Expected all 3 imported tours, found {list(by_code.keys())}"

        created_tour_ids = [t["id"] for t in by_code.values()]
        created_project_id = next(iter(by_code.values())).get("projectId")

        for code, expected in [
            (code_pax_only, (40, 0, 0, 40)),
            (code_adults_only, (25, 0, 0, 25)),
            (code_breakdown, (33, 7, 2, 42)),
        ]:
            st, detail = api_req("GET", f"/tours/{by_code[code]['id']}", token=token)
            assert st == 200, f"GET /tours/{by_code[code]['id']} failed: {st}"
            got = (detail.get("adults"), detail.get("children"), detail.get("infants"), detail.get("pax"))
            assert got == expected, f"{code}: expected (A,C,I,Pax)={expected}, got {got}"
            print(f"[PASS] {code}: verified adults={got[0]}, children={got[1]}, infants={got[2]}, pax={got[3]}")

        # 5. Re-import update path: Pax-only updated to 55
        wb_update = build_workbook_bytes(
            proj_code,
            client_name,
            [[code_pax_only, proj_code, "Prague", "2027-05-02", "2027-05-06", None, None, None, 55, "Draft"]],
        )
        st, _ = upload_workbook(wb_update, token, "e2e_pax_adults_update.xlsx")
        assert st == 200
        st, updated = api_req("GET", f"/tours/{by_code[code_pax_only]['id']}", token=token)
        assert st == 200
        got_u = (updated.get("adults"), updated.get("children"), updated.get("infants"), updated.get("pax"))
        assert got_u == (55, 0, 0, 55), f"Re-import update mismatch: expected (55, 0, 0, 55), got {got_u}"
        print(f"[PASS] Re-import update {code_pax_only}: adults={got_u[0]}, pax={got_u[3]}")
    finally:
        # 6. Deterministic cleanup: Tours -> Project -> Client
        for tid in created_tour_ids:
            st_t, _ = api_req("DELETE", f"/tours/{tid}", token=token)
            assert st_t in (200, 204, 404), f"Failed deleting Tour #{tid}: HTTP {st_t}"
        if created_project_id:
            st_p, _ = api_req("DELETE", f"/projects/{created_project_id}", token=token)
            assert st_p in (200, 204, 404), f"Failed deleting Project #{created_project_id}: HTTP {st_p}"
        if created_client_id:
            st_c, _ = api_req("DELETE", f"/clients/{created_client_id}", token=token)
            assert st_c in (200, 204), f"Failed deleting Client #{created_client_id}: HTTP {st_c}"

    if created_client_id:
        st, _ = api_req("GET", f"/clients/{created_client_id}", token=token)
        assert st == 404, f"Expected 404 for deleted client #{created_client_id}, got {st}"

    st, final_clients = api_req("GET", "/clients", token=token)
    assert st == 200
    leaked_after = [c for c in final_clients if "client" in (c.get("name") or "").lower()]
    assert len(leaked_after) == 0, f"Leftover '*Client*' rows found: {leaked_after}"
    print(f"[PASS] Post-cleanse: Test Client #{created_client_id} returned 404; 0 '*Client*' rows remain")
    print("\nALL MULTI-TOUR PAX/ADULTS IMPORT E2E ASSERTIONS PASSED!")
    return 0


if __name__ == "__main__":
    sys.exit(main())
