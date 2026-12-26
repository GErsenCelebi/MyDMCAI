import glob
import os
import requests

os.environ["NO_PROXY"] = "localhost,127.0.0.1"
os.environ["no_proxy"] = "localhost,127.0.0.1"

BASE_URL = os.environ.get("UNO_BASE_URL", "http://localhost:8001")
API_BASE = f"{BASE_URL}/api"
ADMIN_EMAIL = "gersencelebi@gmail.com"
ADMIN_PASS = "FenerliErsen@1907"
SAMPLES_DIR = r"C:\Ersen\Projects_2025\Uno_ERP\docs\itienanarysamples"


def run():
    session = requests.Session()
    r = session.post(f"{API_BASE}/auth/login", json={"email": ADMIN_EMAIL, "password": ADMIN_PASS}, timeout=20)
    r.raise_for_status()
    token = r.json()["token"]
    session.headers.update({"Authorization": f"Bearer {token}"})

    files = sorted(p for p in glob.glob(os.path.join(SAMPLES_DIR, "*.docx")) if not os.path.basename(p).startswith("~$"))
    assert len(files) >= 10, f"Expected 10 Italian sample .docx files in {SAMPLES_DIR}, found {len(files)}"
    print(f"Testing {len(files)} Italian itinerary sample files against /parse-file & /quote-file...")

    for path in files:
        fname = os.path.basename(path)
        with open(path, "rb") as f:
            raw = f.read()

        p_res = session.post(
            f"{API_BASE}/itinerary-softbooking/parse-file",
            files={"file": (fname, raw, "application/vnd.openxmlformats-officedocument.wordprocessingml.document")},
            data={"useLlm": "false"},
            timeout=20,
        )
        p_res.raise_for_status()
        parsed = p_res.json()
        brief = parsed.get("brief") or parsed
        assert len(brief.get("legs", [])) >= 1, f"{fname}: expected >= 1 leg, got {parsed}"
        assert brief.get("totalNights", 0) >= 1, f"{fname}: expected totalNights >= 1, got {parsed}"

        q_res = session.post(
            f"{API_BASE}/itinerary-softbooking/quote-file",
            files={"file": (fname, raw, "application/vnd.openxmlformats-officedocument.wordprocessingml.document")},
            data={"masterDataOnly": "true", "targetMarginPct": "20", "useLlm": "false"},
            timeout=25,
        )
        q_res.raise_for_status()
        quoted = q_res.json()
        assert quoted.get("zeroBookingCalls") is True, f"{fname}: zeroBookingCalls must be True"
        assert len(quoted.get("tiers", [])) >= 2, f"{fname}: expected >= 2 quote tiers"
        assert len(quoted.get("markdown", "")) > 80, f"{fname}: expected non-empty markdown output"
        print(f"  OK: {fname} -> route={brief.get('routeLabel')} | pax={brief.get('totalPax')} | tiers={len(quoted.get('tiers', []))}")

    print(f"PASS: All {len(files)} Italian soft-booking samples parsed & quoted cleanly.")


if __name__ == "__main__":
    run()
