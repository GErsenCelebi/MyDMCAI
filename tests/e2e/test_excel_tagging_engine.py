import os
import sys
import requests
import json

BASE_URL = "http://localhost:8001"
EXCEL_PATH = r"C:\Users\ecele\.gemini\antigravity\brain\da3d7774-c465-41fb-9db4-d75aebe21ab7\.user_uploaded\media_1795642388559_b353d91c.xlsx"

def log(msg):
    print(f"[E2E-Tagging] {msg}", flush=True)

def main():
    log("=== Starting Dynamic Excel Field Tagging & Schema Taxonomy E2E Test ===")

    # Step 0: Authenticate
    login_resp = requests.post(f"{BASE_URL}/api/Auth/login", json={
        "email": "evren@uno-dmc.cz",
        "password": "FenerliDerya@1907"
    })
    if login_resp.status_code != 200:
        log(f"FAIL: Login failed with status {login_resp.status_code}: {login_resp.text}")
        sys.exit(1)

    token = login_resp.json().get("token")
    headers = {"Authorization": f"Bearer {token}"}
    log("PASS: Authenticated with JWT token.")

    # Step 1: Retrieve Taxonomy Definitions & Tags
    defs_resp = requests.get(f"{BASE_URL}/api/excelmapping/definitions?scope=Passenger", headers=headers)
    if defs_resp.status_code != 200:
        log(f"FAIL: Get definitions failed with status {defs_resp.status_code}: {defs_resp.text}")
        sys.exit(1)

    defs = defs_resp.json()
    log(f"PASS: Retrieved {len(defs)} canonical Passenger field definitions from database.")

    dob_def = next((d for d in defs if d.get("fieldKey") == "DateOfBirth"), None)
    if not dob_def:
        log("FAIL: DateOfBirth definition not found.")
        sys.exit(1)

    dob_tags = [t.get("tag") for t in dob_def.get("tags", [])]
    log(f"DateOfBirth registered tags ({len(dob_tags)}): {dob_tags}")
    for required_tag in ["BirthDay", "DogunGunu", "Dateof Birth", "Dogum tarihi", "Dogum", "DoB"]:
        if not any(required_tag.lower() in t.lower() for t in dob_tags):
            log(f"FAIL: Required tag '{required_tag}' not found in DateOfBirth tags.")
            sys.exit(1)
    log("PASS: All requested DateOfBirth synonyms verified in database taxonomy.")

    # Step 2: Test Multi-Header Schema Resolution
    test_headers = [
        "DogunGunu", "Yolcu Adı", "Soyadı", "PasportNo", "RoomType2",
        "Adres", "Telefon", "Cinsiyet", "Vizeno", "Booking ref"
    ]
    test_resp = requests.post(f"{BASE_URL}/api/excelmapping/test-headers", json={
        "headers": test_headers,
        "entityScope": "Passenger"
    }, headers=headers)

    if test_resp.status_code != 200:
        log(f"FAIL: test-headers failed: {test_resp.text}")
        sys.exit(1)

    test_data = test_resp.json()
    mappings = test_data.get("mappings", {})
    log(f"Resolved Mappings: {json.dumps(mappings, indent=2)}")

    assert mappings.get("DateOfBirth") == 1, f"Expected DateOfBirth at col 1, got {mappings.get('DateOfBirth')}"
    assert mappings.get("FirstName") == 2, f"Expected FirstName at col 2, got {mappings.get('FirstName')}"
    assert mappings.get("LastName") == 3, f"Expected LastName at col 3, got {mappings.get('LastName')}"
    assert mappings.get("PassportNumber") == 4, f"Expected PassportNumber at col 4, got {mappings.get('PassportNumber')}"
    assert mappings.get("RoomType") == 5, f"Expected RoomType at col 5, got {mappings.get('RoomType')}"
    assert mappings.get("Address") == 6, f"Expected Address at col 6, got {mappings.get('Address')}"
    assert mappings.get("Phone") == 7, f"Expected Phone at col 7, got {mappings.get('Phone')}"
    assert mappings.get("Gender") == 8, f"Expected Gender at col 8, got {mappings.get('Gender')}"
    assert mappings.get("VisaNo") == 9, f"Expected VisaNo at col 9, got {mappings.get('VisaNo')}"
    assert mappings.get("BookingRef") == 10, f"Expected BookingRef at col 10, got {mappings.get('BookingRef')}"
    log("PASS: All 10 test headers correctly mapped to target ERP canonical fields.")

    # Step 3: Self-Learning / Dynamic Tag Learning
    custom_tag = "DogumGunununTarihi"
    learn_resp = requests.post(f"{BASE_URL}/api/excelmapping/learn-tag", json={
        "targetFieldKey": "DateOfBirth",
        "newTag": custom_tag,
        "entityScope": "Passenger"
    }, headers=headers)

    if learn_resp.status_code != 200:
        log(f"FAIL: learn-tag failed: {learn_resp.text}")
        sys.exit(1)
    log(f"PASS: Dynamically learned new custom tag '{custom_tag}' for DateOfBirth.")

    # Verify that the newly learned tag resolves immediately
    retest_resp = requests.post(f"{BASE_URL}/api/excelmapping/test-headers", json={
        "headers": [custom_tag],
        "entityScope": "Passenger"
    }, headers=headers)
    retest_mappings = retest_resp.json().get("mappings", {})
    assert retest_mappings.get("DateOfBirth") == 1, f"Learned tag did not resolve: {retest_mappings}"
    log(f"PASS: Newly learned tag '{custom_tag}' instantly resolves to DateOfBirth in Tier 1.")

    # Step 4: Verification with Real Manifest File
    if os.path.exists(EXCEL_PATH):
        with open(EXCEL_PATH, "rb") as f:
            inspect_resp = requests.post(
                f"{BASE_URL}/api/ai/inspect-excel",
                headers=headers,
                files={"file": (os.path.basename(EXCEL_PATH), f, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")}
            )
        if inspect_resp.status_code == 200:
            insp = inspect_resp.json()
            log(f"PASS: AI Inspect-Excel successful (PaxDetected={insp.get('paxDetected')}, Inconsistencies={len(insp.get('inconsistencies', []))}).")
        else:
            log(f"FAIL: Inspect-Excel failed: {inspect_resp.text}")
            sys.exit(1)

    log("=== ALL E2E DYNAMIC TAGGING TESTS PASSED SUCCESSFULLY! ===")

if __name__ == "__main__":
    main()
