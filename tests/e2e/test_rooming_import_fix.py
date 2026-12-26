"""
E2E Test: Rooming List Import and Column Resolution Verification
Verifies:
1. First Name ('Ad') and Last Name ('Soyad') are cleanly separated and never identical (e.g. DİLEK AYDINOĞLU, RAHMİ AYDINLIOĞLU).
2. Passenger count is correctly detected and imported (25 Pax).
3. Explicit Room assignments from manifest (Booking ref: Room1, Room2...) are strictly preserved and not scrambled.
4. Passport numbers (PasportNo) and Addresses (Adres) are properly saved.
5. AI InspectExcel does NOT misclassify 'PaxType' (Adult/Child) as unmapped room types.
"""

import sys
import os
import requests
import json

if sys.platform == 'win32':
    sys.stdout.reconfigure(encoding='utf-8')

BASE_URL = os.environ.get("API_URL", "http://localhost:8001")
EXCEL_PATH = r"C:\Users\ecele\.gemini\antigravity\brain\da3d7774-c465-41fb-9db4-d75aebe21ab7\.user_uploaded\media_1795642388559_b353d91c.xlsx"

def run_tests():
    print(f"=== Starting E2E Rooming Import Verification against {BASE_URL} ===")
    
    if not os.path.exists(EXCEL_PATH):
        print(f"FAILED: Excel test file not found at {EXCEL_PATH}")
        sys.exit(1)

    # ----------------------------------------------------
    # STEP 0: Authenticate
    # ----------------------------------------------------
    print("\n[Step 0] Authenticating with Uno ERP backend...")
    login_payload = {
        "email": "evren@uno-dmc.cz",
        "password": "FenerliDerya@1907"
    }
    auth_res = requests.post(f"{BASE_URL}/api/Auth/login", json=login_payload)
    assert auth_res.status_code == 200, f"Auth failed with HTTP {auth_res.status_code}: {auth_res.text}"
    token = auth_res.json().get("token") or auth_res.json().get("jwt")
    headers = {"Authorization": f"Bearer {token}"}
    print("  PASS: Authenticated successfully.")

    # ----------------------------------------------------
    # TEST 1: InspectExcel AI Endpoint
    # ----------------------------------------------------
    print("\n--- Test 1: Testing /api/ai/inspect-excel ---")
    with open(EXCEL_PATH, "rb") as f:
        files = {"file": ("TourImport_PRG26112026.xlsx", f, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")}
        res = requests.post(f"{BASE_URL}/api/ai/inspect-excel", files=files, headers=headers)
        
    assert res.status_code == 200, f"InspectExcel failed with status {res.status_code}: {res.text}"
    insp_data = res.json()
    print("InspectExcel response:")
    print(f"  TourCode: {insp_data.get('matchedTourCode')}")
    print(f"  PaxDetected: {insp_data.get('paxDetected')}")
    print(f"  Sheets: {insp_data.get('sheets')}")
    print(f"  Inconsistencies count: {len(insp_data.get('inconsistencies', []))}")

    assert insp_data.get("paxDetected") == 25, f"Expected 25 pax detected, got {insp_data.get('paxDetected')}"

    # Verify NO UnmappedRoomType warnings for Adult or Child
    unmapped_room_issues = [
        inc for inc in insp_data.get("inconsistencies", [])
        if inc.get("category") == "UnmappedRoomType" and any(k in inc.get("title", "") for k in ["Adult", "Child"])
    ]
    if unmapped_room_issues:
        print("FAILED: Found false-positive UnmappedRoomType issues for Adult/Child:")
        for issue in unmapped_room_issues:
            print(f"  - {issue.get('title')}: {issue.get('description')}")
        sys.exit(1)
    else:
        print("  PASS: Zero false-positive unmapped room type issues for Adult/Child.")

    # ----------------------------------------------------
    # TEST 2: Import Manifest via /api/tourimport/import
    # ----------------------------------------------------
    print("\n--- Test 2: Testing /api/tourimport/import commit ---")
    with open(EXCEL_PATH, "rb") as f:
        files = {"roomingFile": ("TourImport_PRG26112026.xlsx", f, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")}
        data = {
            "targetTourCode": "PRG26112026",
            "autoGenerateHotels": "false"
        }
        res = requests.post(f"{BASE_URL}/api/tourimport/import", files=files, data=data, headers=headers)

    assert res.status_code == 200, f"Import failed with status {res.status_code}: {res.text}"
    import_result = res.json()
    tour_id = import_result.get("tourId")
    print(f"  Import Success: TourId={tour_id}, TourCode={import_result.get('tourCode')}, PassengersCount={import_result.get('passengersCount')}")
    assert tour_id is not None and tour_id > 0, "tourId missing from import result"

    # ----------------------------------------------------
    # TEST 3: Verify Stored Tour and Passenger Details
    # ----------------------------------------------------
    print(f"\n--- Test 3: Verifying Stored Tour #{tour_id} Passengers from Database ---")
    res = requests.get(f"{BASE_URL}/api/tours/{tour_id}", headers=headers)
    assert res.status_code == 200, f"Failed to get tour: {res.text}"
    tour_data = res.json()
    passengers = tour_data.get("passengers", [])
    print(f"  Total passengers retrieved: {len(passengers)}")
    assert len(passengers) == 25, f"Expected 25 passengers in database, got {len(passengers)}"

    # Check for name != surname
    same_name_surname = [p for p in passengers if p.get("firstName", "").strip().upper() == p.get("lastName", "").strip().upper()]
    assert len(same_name_surname) == 0, f"Found passengers where firstName == lastName: {same_name_surname}"
    print("  PASS: All 25 passengers have distinct FirstName and LastName.")

    # Check specific known passengers
    dilek = next((p for p in passengers if "DİLEK" in p.get("firstName", "").upper() or "DILEK" in p.get("firstName", "").upper()), None)
    assert dilek is not None, "Dilek not found in passengers"
    assert "AYDINOĞLU" in dilek.get("lastName", "").upper() or "AYDINOGLU" in dilek.get("lastName", "").upper(), f"Dilek's surname wrong: {dilek.get('lastName')}"
    assert "36274095" in (dilek.get("passportNo") or ""), f"Dilek's passport missing or wrong: {dilek.get('passportNo')}"
    assert "Atatürk" in (dilek.get("address") or "") or "Ataşehir" in (dilek.get("address") or ""), f"Dilek's address missing or wrong: {dilek.get('address')}"
    print(f"  PASS: Dilek verified: Name={dilek.get('firstName')} {dilek.get('lastName')}, Passport={dilek.get('passportNo')}, Room={dilek.get('roomNumber')}")

    duru = next((p for p in passengers if "DURU" in p.get("firstName", "").upper()), None)
    assert duru is not None, "Duru not found in passengers"
    assert "AYDINLIOĞLU" in duru.get("lastName", "").upper() or "AYDINLIOGLU" in duru.get("lastName", "").upper(), f"Duru's surname wrong: {duru.get('lastName')}"
    assert duru.get("roomNumber") == dilek.get("roomNumber"), f"Duru and Dilek are in different rooms: Duru={duru.get('roomNumber')}, Dilek={dilek.get('roomNumber')}"
    print(f"  PASS: Duru & Dilek both in Room {dilek.get('roomNumber')}.")

    rahmi = next((p for p in passengers if "RAHMİ" in p.get("firstName", "").upper() or "RAHMI" in p.get("firstName", "").upper()), None)
    assert rahmi is not None, "Rahmi not found in passengers"
    assert "AYDINLIOĞLU" in rahmi.get("lastName", "").upper() or "AYDINLIOGLU" in rahmi.get("lastName", "").upper(), f"Rahmi's surname wrong: {rahmi.get('lastName')}"
    assert "39684223" in (rahmi.get("passportNo") or ""), f"Rahmi's passport missing: {rahmi.get('passportNo')}"

    elif_p = next((p for p in passengers if "ELİF" in p.get("firstName", "").upper() or "ELIF" in p.get("firstName", "").upper()), None)
    assert elif_p is not None, "Elif not found in passengers"
    assert "AYDINLIOĞLU" in elif_p.get("lastName", "").upper() or "AYDINLIOGLU" in elif_p.get("lastName", "").upper(), f"Elif's surname wrong: {elif_p.get('lastName')}"

    assert rahmi.get("roomNumber") == elif_p.get("roomNumber"), f"Rahmi and Elif separated! Rahmi={rahmi.get('roomNumber')}, Elif={elif_p.get('roomNumber')}"
    assert rahmi.get("roomNumber") == 2, f"Expected Room 2 for Rahmi & Elif, got {rahmi.get('roomNumber')}"
    print(f"  PASS: Rahmi & Elif both preserved in Room {rahmi.get('roomNumber')}.")

    print("\nALL E2E VERIFICATION TESTS PASSED SUCCESSFULLY!")

if __name__ == "__main__":
    run_tests()
