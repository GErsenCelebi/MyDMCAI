"""
E2E Verification Suite for Operational Remarks Author Attribution (<before-@>: <text>):
1. Starts local Uno_API (http://localhost:8001) briefly if not already listening.
2. Snapshots an existing tour's original `notes` in LocalDB and restores them in `finally:`.
3. Logs in as `gersencelebi@gmail.com` and `evren@uno-dmc.cz`.
4. Verifies:
   - `gersencelebi` saving "Flight TK1767 arrives at 14:30" returns
     "gersencelebi: Flight TK1767 arrives at 14:30".
   - Re-saving unchanged text by `gersencelebi` does NOT double-prefix.
   - `evren` appending "Coach confirmed for 14:45" on line 2 preserves line 1 as
     `gersencelebi:` and prefixes line 2 as `evren:`.
   - GET /api/tours/{id} persists the exact attributed notes.
   - Clearing notes ("") returns "".
"""
from __future__ import annotations

import json
import os
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.request

API_BASE = os.environ.get("UNO_API_BASE", "http://localhost:8001/api").rstrip("/")
API_DLL = r"c:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API\bin\Debug\net10.0\Uno_API.dll"
API_CWD = r"c:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API"

if "uno-dmc.cz" in API_BASE.lower() or "db63111" in API_BASE.lower():
    raise RuntimeError(f"REFUSING TO RUN against Production: {API_BASE}")

LOCAL_OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def is_port_open(host: str, port: int) -> bool:
    try:
        with socket.create_connection((host, port), timeout=1.5):
            return True
    except OSError:
        return False


def api_req(method: str, path: str, token: str | None = None, payload=None):
    headers = {"Accept": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
        headers["X-Auth-Token"] = token
    data = None
    if payload is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(payload).encode("utf-8")
    req = urllib.request.Request(f"{API_BASE}{path}", data=data, headers=headers, method=method)
    try:
        with LOCAL_OPENER.open(req, timeout=25) as resp:
            raw = resp.read().decode("utf-8")
            return resp.status, (json.loads(raw) if raw.strip() else None)
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8", errors="replace")


def login(email: str, password: str) -> str:
    st, data = api_req("POST", "/auth/login", payload={"email": email, "password": password})
    assert st == 200 and data and data.get("token"), f"Login failed for {email}: {st} {data}"
    return data["token"]


def main() -> int:
    started_proc = None
    if "localhost:8001" in API_BASE and not is_port_open("127.0.0.1", 8001):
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
        deadline = time.time() + 45
        while time.time() < deadline:
            if is_port_open("127.0.0.1", 8001):
                break
            time.sleep(0.5)
        else:
            started_proc.terminate()
            raise RuntimeError("Local Uno_API failed to start on port 8001 within 45s")
        print("[INFO] Started local Uno_API on port 8001 for E2E verification")

    tour_id = None
    original_notes = None
    token_ersen = None
    try:
        token_ersen = login("gersencelebi@gmail.com", "FenerliErsen@1907")
        token_evren = login("evren@uno-dmc.cz", "FenerliDerya@1907")

        st, tours = api_req("GET", "/tours?includeArchived=true&maxCompletedAgeDays=3650", token=token_ersen)
        assert st == 200 and isinstance(tours, list) and len(tours) > 0, f"Failed to fetch tours: {st}"
        tour_id = tours[0]["id"]

        st, tour_before = api_req("GET", f"/tours/{tour_id}", token=token_ersen)
        assert st == 200 and isinstance(tour_before, dict), f"Failed to read tour {tour_id}: {st}"
        original_notes = tour_before.get("notes") or ""
        print(f"[INFO] Testing on Tour #{tour_id} (original notes len={len(original_notes)})")

        # 0. Start from clean empty notes for deterministic test assertions
        st, r0 = api_req("PUT", f"/tours/{tour_id}/notes", token=token_ersen, payload={"notes": ""})
        assert st == 200 and r0["notes"] == "", f"Clear failed: {st} {r0}"

        # 1. gersencelebi adds line 1
        st, r1 = api_req(
            "PUT",
            f"/tours/{tour_id}/notes",
            token=token_ersen,
            payload={"notes": "Flight TK1767 arrives at 14:30"},
        )
        assert st == 200, f"Save 1 failed: {st} {r1}"
        assert r1["notes"] == "gersencelebi: Flight TK1767 arrives at 14:30", f"Unexpected notes 1: {r1}"
        assert r1["author"] == "gersencelebi", f"Unexpected author 1: {r1}"
        print(f"[PASS] Step 1: {r1['notes']!r}")

        # 2. gersencelebi re-saves unchanged text (no double prefix)
        st, r2 = api_req(
            "PUT",
            f"/tours/{tour_id}/notes",
            token=token_ersen,
            payload={"notes": r1["notes"]},
        )
        assert st == 200 and r2["notes"] == "gersencelebi: Flight TK1767 arrives at 14:30", f"Double prefix detected: {r2}"
        print(f"[PASS] Step 2 (no double prefix): {r2['notes']!r}")

        # 3. evren appends line 2 (preserves gersencelebi on line 1, prefixes evren on line 2)
        st, r3 = api_req(
            "PUT",
            f"/tours/{tour_id}/notes",
            token=token_evren,
            payload={"notes": f"{r2['notes']}\nCoach confirmed for 14:45"},
        )
        expected_r3 = "gersencelebi: Flight TK1767 arrives at 14:30\nevren: Coach confirmed for 14:45"
        assert st == 200 and r3["notes"] == expected_r3, f"Unexpected notes 3: {r3!r} != {expected_r3!r}"
        print(f"[PASS] Step 3 (multi-author): {r3['notes']!r}")

        # 4. GET /api/tours/{id} persists exact attributed text
        st, tour_after = api_req("GET", f"/tours/{tour_id}", token=token_ersen)
        assert st == 200 and tour_after.get("notes") == expected_r3, f"Persistence mismatch: {tour_after.get('notes')!r}"
        print("[PASS] Step 4: GET /api/tours/{id} persistence verified")

        # 5. Clearing notes returns ""
        st, r5 = api_req("PUT", f"/tours/{tour_id}/notes", token=token_ersen, payload={"notes": ""})
        assert st == 200 and r5["notes"] == "", f"Clear returned: {r5}"
        print("[PASS] Step 5: Clearing notes returns empty string")

        print("ALL OPERATIONAL REMARKS AUTHOR ATTRIBUTION TESTS PASSED!")
        return 0
    finally:
        if tour_id is not None and original_notes is not None and token_ersen is not None:
            try:
                api_req("PUT", f"/tours/{tour_id}/notes", token=token_ersen, payload={"notes": original_notes})
                print(f"[CLEANUP] Restored original notes on Tour #{tour_id}")
            except Exception as ex:
                print(f"[WARN] Failed to restore Tour #{tour_id} notes: {ex}", file=sys.stderr)
        if started_proc is not None:
            started_proc.terminate()
            try:
                started_proc.wait(timeout=10)
            except Exception:
                started_proc.kill()
            print("[CLEANUP] Stopped temporary local Uno_API process")


if __name__ == "__main__":
    raise SystemExit(main())
