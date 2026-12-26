import json
import os
import sys
import urllib.error
import urllib.request
import uuid

API_BASE = os.environ.get("UNO_API_BASE", "http://localhost:8001/api").rstrip("/")
POSTER_PATH = r"C:\Users\ecele\.gemini\antigravity\brain\cfed7083-2dbb-407d-ba44-4f1240c42ae6\.user_uploaded\media_1797129569385_1e3297b7.jpg"
ADMIN_EMAIL = os.environ.get("UNO_ADMIN_EMAIL", "gersencelebi@gmail.com")
ADMIN_PASS = os.environ.get("UNO_ADMIN_PASS", "FenerliErsen@1907")

if "uno-dmc.cz" in API_BASE.lower() or "db63111" in API_BASE.lower():
    raise RuntimeError("REFUSING TO RUN against Production!")

LOCAL_OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))

EXPECTED_POSTER_CODES = {
    "BUDPRG-6N",
    "BUDPRG-7N",
    "BUDPRG-8N",
    "BUDPRG-9N",
    "BUDPRG",
    "BGYBSL",
    "BERHAJ",
    "HAJBER",
    "HAMMUC",
    "MUCHAM",
    "SZGBUD",
    "STRSTR",
    "VIEBER",
    "STRDUS",
    "MUCZRH",
    "FRAMUC",
    "DUSSTR",
    "WAWBER",
    "NUEVIE",
    "GVAZRH",
    "HAMBER",
}


def post_json(url, payload, token=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    req = urllib.request.Request(
        url,
        data=json.dumps(payload).encode("utf-8"),
        headers=headers,
        method="POST",
    )
    with LOCAL_OPENER.open(req, timeout=30) as resp:
        return json.loads(resp.read().decode("utf-8"))


def post_multipart_poster(url, file_path, fields, token):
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
        f'Content-Disposition: form-data; name="file"; filename="{filename}"\r\nContent-Type: image/jpeg\r\n\r\n'.encode(
            "utf-8"
        )
    )
    parts.append(file_bytes)
    parts.append(f"\r\n--{boundary}--\r\n".encode("utf-8"))
    body = b"".join(parts)

    req = urllib.request.Request(
        url,
        data=body,
        headers={
            "Authorization": f"Bearer {token}",
            "Content-Type": f"multipart/form-data; boundary={boundary}",
        },
        method="POST",
    )
    with LOCAL_OPENER.open(req, timeout=60) as resp:
        return json.loads(resp.read().decode("utf-8"))


def main():
    assert os.path.exists(POSTER_PATH), f"Poster file not found: {POSTER_PATH}"

    login = post_json(f"{API_BASE}/auth/login", {"email": ADMIN_EMAIL, "password": ADMIN_PASS})
    token = login["token"]
    print("[PASS] Authenticated as Admin against", API_BASE)

    data = post_multipart_poster(
        f"{API_BASE}/routeplans/analyze",
        POSTER_PATH,
        {"persistTemplates": "true"},
        token,
    )
    extraction = data["extraction"]
    routes = extraction["routes"]
    matches = data["matches"]

    assert extraction["routesCount"] == 21, f"Expected 21 routes, got {extraction['routesCount']}"
    actual_codes = {r["routeCode"] for r in routes}
    missing_codes = EXPECTED_POSTER_CODES - actual_codes
    assert not missing_codes, f"Missing expected poster route codes: {missing_codes}"
    print(f"[PASS] Extracted & persisted all 21 poster templates ({extraction['extractionSource']})")

    by_code = {r["routeCode"]: r for r in routes}
    budprg_anom = by_code["BUDPRG"]
    assert budprg_anom["hasAnomalyFlag"] is True and budprg_anom["anomalySuggestedNights"] == 7, budprg_anom
    framuc_anom = by_code["FRAMUC"]
    assert framuc_anom["hasAnomalyFlag"] is True and framuc_anom["anomalySuggestedNights"] == 6, framuc_anom
    print("[PASS] Both poster duration anomalies flagged: BUDPRG (17N->7N), FRAMUC (7N->6N)")

    by_tour_code = {m["tourCode"]: m for m in matches}

    def check_prefix(prefix, expected_route_prefixes, allowed_modes):
        matched_rows = [m for m in matches if m["tourCode"].upper().startswith(prefix.upper())]
        assert matched_rows, f"No tours found with prefix '{prefix}'"
        for m in matched_rows:
            if m["tourNights"] <= 0:
                continue
            rc = (m.get("matchedRouteCode") or "").upper()
            mode = m["matchMode"]
            assert any(rc.startswith(erp) for erp in expected_route_prefixes), (
                f"Tour {m['tourCode']} ({m['destination']}, {m['tourNights']}N) expected {expected_route_prefixes}, "
                f"got {rc} / {mode} ({m['resolvedCorridorLabel']})"
            )
            assert mode in allowed_modes, f"Tour {m['tourCode']} unexpected mode {mode}, expected {allowed_modes}"
        return len(matched_rows)

    print(f"[PASS] HAMBER* matched {check_prefix('HAMBER', ['HAMBER'], {'Exact', 'Adapted'})} tour(s)")
    print(f"[PASS] STRSTR* matched {check_prefix('STRSTR', ['STRSTR'], {'Exact', 'Adapted'})} tour(s)")
    print(f"[PASS] BAV-STR-STR* matched {check_prefix('BAV-STR-STR', ['STRSTR'], {'Exact', 'Adapted'})} tour(s)")
    print(f"[PASS] SMS* matched {check_prefix('SMS', ['STRSTR'], {'Exact', 'Adapted'})} tour(s)")
    print(f"[PASS] STRDUS* matched {check_prefix('STRDUS', ['STRDUS'], {'Exact', 'Adapted'})} tour(s)")
    print(f"[PASS] MUNZRH* matched {check_prefix('MUNZRH', ['MUCZRH'], {'Exact', 'Adapted'})} tour(s)")
    print(f"[PASS] VIEBER* matched {check_prefix('VIEBER', ['VIEBER'], {'Exact', 'Adapted'})} tour(s)")
    print(f"[PASS] BePV* matched {check_prefix('BePV', ['VIEBER'], {'Exact', 'Reversed'})} tour(s)")
    print(f"[PASS] KAV-HAM-BER* matched {check_prefix('KAV-HAM-BER', ['HAMBER'], {'Exact', 'Adapted'})} tour(s)")
    print(f"[PASS] KAV-BER-HAM* matched {check_prefix('KAV-BER-HAM', ['HAMBER'], {'Reversed'})} tour(s)")
    print(f"[PASS] BH* matched {check_prefix('BH', ['HAMBER'], {'Reversed'})} tour(s)")
    print(f"[PASS] OA-BUD-PRG* matched {check_prefix('OA-BUD-PRG', ['BUDPRG'], {'Exact', 'Adapted'})} tour(s)")
    print(f"[PASS] OA-PRG-BUD* matched {check_prefix('OA-PRG-BUD', ['BUDPRG'], {'Reversed'})} tour(s)")

    # Verify BVP / PVB multi-city vs single-city / explicit override behavior
    bvp_pvb_multi = []
    for m in matches:
        tc_up = m["tourCode"].upper()
        if not (tc_up.startswith("BVP") or tc_up.startswith("PVB")):
            continue
        if m["tourNights"] <= 0:
            assert m["matchMode"] == "Unmatched", f"0-night tour should stay Unmatched: {m}"
            continue
        dest_low = (m.get("destination") or "").lower()
        if "(vie-ber)" in dest_low:
            assert m["matchedRouteCode"] == "VIEBER", f"Explicit (VIE-BER) override failed on {m}"
            continue
        if m.get("resolvedOriginIata") == m.get("resolvedDestinationIata") == "PRG":
            assert m["matchMode"] == "Unmatched", f"Single-city Prague BVP tour should stay Unmatched: {m}"
            continue
        if m.get("resolvedOriginIata") == "PRG" and m.get("resolvedDestinationIata") in {"VIE", "BER"}:
            assert m["matchMode"] == "Unmatched", f"Non-poster PRG->VIE/BER tour should stay Unmatched: {m}"
            continue
        assert (m.get("matchedRouteCode") or "").startswith("BUDPRG"), f"Expected BUDPRG* on {m}"
        assert m["matchMode"] in {"Exact", "Reversed", "Adapted"}, f"Unexpected mode on {m}"
        bvp_pvb_multi.append(m)
    print(f"[PASS] Multi-city BVP/PVB corridor tours matched {len(bvp_pvb_multi)} tour(s) cleanly")

    # Verify single-city PRG* and BOH-PRG* stay Unmatched
    single_prg = [m for m in matches if m["tourCode"].upper().startswith(("PRG", "BOH-PRG"))]
    assert single_prg, "Expected PRG*/BOH-PRG* single-city tours"
    for m in single_prg:
        assert m["matchMode"] == "Unmatched", f"Single-city Prague tour {m['tourCode']} should be Unmatched, got {m}"
    print(f"[PASS] Single-city PRG*/BOH-PRG* tours stayed Unmatched ({len(single_prg)} tours)")

    # Print summary breakdown
    counts = {"Exact": 0, "Reversed": 0, "Adapted": 0, "Unmatched": 0}
    for m in matches:
        counts[m["matchMode"]] = counts.get(m["matchMode"], 0) + 1
    print(
        f"\nSummary across {len(matches)} LocalDB tours: "
        f"Exact={counts['Exact']}, Reversed={counts['Reversed']}, Adapted={counts['Adapted']}, Unmatched={counts['Unmatched']}"
    )

    unmatched_non_single = [
        m
        for m in matches
        if m["matchMode"] == "Unmatched"
        and m["tourNights"] > 0
        and not m["tourCode"].upper().startswith(("PRG", "BOH-PRG"))
        and m.get("resolvedOriginIata") != m.get("resolvedDestinationIata")
    ]
    if unmatched_non_single:
        print("Remaining Unmatched non-single-city tours:")
        for m in unmatched_non_single:
            print(f"  - {m['tourCode']} | {m['destination']} | {m['tourNights']}N | resolved={m['resolvedCorridorLabel']}")
    else:
        print("Remaining Unmatched non-single-city multi-stop tours: 0 (except single-city PRG hubs / invalid dates)")

    print("\nALL ASSERTIONS PASSED!")


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print(f"FAIL: {exc}", file=sys.stderr)
        sys.exit(1)
