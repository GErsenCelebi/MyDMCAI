import requests
import json
import sys
import os

if sys.platform == 'win32':
    sys.stdout.reconfigure(encoding='utf-8')

BASE_URL = "http://localhost:8001"
FILE_PATH = r"C:\Users\ecele\.gemini\antigravity\brain\da3d7774-c465-41fb-9db4-d75aebe21ab7\.user_uploaded\media_1795133855676_7f5a48ff.xlsx"

def run_tests():
    print("=" * 70)
    print(" UNO ERP UNIFIED EXCEL IMPORT & AI REVENUE VERIFICATION SUITE")
    print(" Coordination Handle: @01-AI_team & Scrum Team")
    print("=" * 70)

    # 1. Authenticate
    print("\n[Step 1] Authenticating with Uno ERP backend...")
    login_payload = {
        "email": "evren@uno-dmc.cz",
        "password": "FenerliDerya@1907"
    }
    auth_res = requests.post(f"{BASE_URL}/api/Auth/login", json=login_payload)
    if auth_res.status_code != 200:
        print(f"❌ Authentication failed: HTTP {auth_res.status_code} - {auth_res.text}")
        return False

    token = auth_res.json().get("token") or auth_res.json().get("jwt")
    headers = {"Authorization": f"Bearer {token}"}
    print("✅ Authenticated successfully. Bearer token acquired.")

    # 2. Inspect Excel via AI Smart Agent endpoint
    print("\n[Step 2] Testing AIChat InspectExcel Endpoint...")
    with open(FILE_PATH, "rb") as f:
        inspect_files = {"file": ("Orta_Avrupa_BVP_PVB14112026_Sales.xlsx", f, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")}
        data = {
            "contextUrl": "/projects/1/tours/6153",
            "screenTourCode": "PVB14112026",
            "screenProjectCode": "PRJ-BVP"
        }
        inspect_res = requests.post(f"{BASE_URL}/api/ai/inspect-excel", files=inspect_files, data=data, headers=headers)

    if inspect_res.status_code != 200:
        print(f"❌ InspectExcel failed: HTTP {inspect_res.status_code} - {inspect_res.text}")
        return False

    inspection = inspect_res.json()
    print("✅ Inspection Result Received:")
    print(f"  • Matched Tour Code: {inspection.get('matchedTourCode')}")
    print(f"  • Pax Detected: {inspection.get('paxDetected')}")
    print(f"  • Is Sales File: {inspection.get('isSalesFile')}")
    print(f"  • Excursion Sales Detected: {inspection.get('excursionSalesDetected')}")
    print(f"  • Excursion Sales Count: {inspection.get('excursionSalesCount')}")
    print(f"  • Total Sales Revenue: €{inspection.get('totalSalesRevenue')}")
    print(f"  • Base Services Detected: {inspection.get('baseServicesDetected')}")
    print(f"  • Has Incomplete Hotel Bookings: {inspection.get('hasIncompleteHotelBookings')}")

    assert inspection.get("matchedTourCode") == "PVB14112026", f"Expected PVB14112026, got {inspection.get('matchedTourCode')}"
    assert inspection.get("paxDetected") == 40, f"Expected 40 pax, got {inspection.get('paxDetected')}"
    assert inspection.get("isSalesFile") is True, "Expected isSalesFile to be True"
    assert inspection.get("hasIncompleteHotelBookings") is False, "Sales workbook must NOT trigger hotel booking warning!"

    # 3. Canonical Import via /api/tourimport/import
    print("\n[Step 3] Testing Canonical Single Import API (POST /api/tourimport/import)...")
    with open(FILE_PATH, "rb") as f:
        import_files = {"file": ("Orta_Avrupa_BVP_PVB14112026_Sales.xlsx", f, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")}
        import_data = {
            "targetTourCode": "PVB14112026",
            "targetProjectCode": "PRJ-BVP"
        }
        import_res = requests.post(f"{BASE_URL}/api/tourimport/import", files=import_files, data=import_data, headers=headers)

    if import_res.status_code != 200:
        print(f"❌ Canonical Import failed: HTTP {import_res.status_code} - {import_res.text}")
        return False

    import_json = import_res.json()
    print("✅ Canonical Import Result Received:")
    print(f"  • Tour Code: {import_json.get('tourCode')}")
    print(f"  • Pax: {import_json.get('pax')}")
    print(f"  • Excursion Count: {import_json.get('excursionCount')}")
    print(f"  • Excursion Sales Count: {import_json.get('excursionSalesCount')}")
    print(f"  • Base Services Count: {import_json.get('baseServicesCount')}")
    print(f"  • Total Revenue: €{import_json.get('totalRevenue')}")
    print(f"  • Message: {import_json.get('message')}")

    assert import_json.get("tourCode") == "PVB14112026", "Tour code mismatch"
    assert import_json.get("pax") == 40, f"Expected 40 pax, got {import_json.get('pax')}"
    assert import_json.get("excursionCount", 0) >= 7, f"Expected at least 7 excursions, got {import_json.get('excursionCount')}"
    assert import_json.get("excursionSalesCount", 0) > 0, "Expected non-zero excursion sales count"
    assert import_json.get("baseServicesCount", 0) >= 2, "Expected Agency Fee and CityTax base services"
    assert import_json.get("totalRevenue", 0) > 0, "Expected non-zero revenue"

    # 4. Query Database via Tours API
    print("\n[Step 4] Querying Tour #6153 state from Database...")
    tour_res = requests.get(f"{BASE_URL}/api/tours/6153", headers=headers)
    if tour_res.status_code != 200:
        print(f"❌ Failed to fetch tour: HTTP {tour_res.status_code}")
        return False

    tour_data = tour_res.json()
    print("✅ Database Tour #6153 Confirmed:")
    print(f"  • Tour Code: {tour_data.get('tourCode')}")
    print(f"  • Destination: {tour_data.get('destination')}")
    print(f"  • Pax: {tour_data.get('pax')} (Adults: {tour_data.get('adults')}, Children: {tour_data.get('children')})")
    
    services = tour_data.get("tourServices", [])
    print(f"  • Total Services in DB: {len(services)}")
    exc_services = [s for s in services if s.get("serviceCategoryId") == 6]
    base_services = [s for s in services if s.get("serviceCategoryId") == 8 or "fee" in (s.get("description") or "").lower() or "tax" in (s.get("description") or "").lower()]
    print(f"  • Excursion Services in DB: {len(exc_services)}")
    for es in exc_services:
        print(f"    - {es.get('description')}: Qty {es.get('quantity')}, Total €{es.get('totalAmount')}")
    print(f"  • Base Invoiced Services in DB: {len(base_services)}")
    for bs in base_services:
        print(f"    - {bs.get('description')}: Qty {bs.get('quantity')}, Total €{bs.get('totalAmount')}")

    print("\n" + "=" * 70)
    print("🎉 ALL TESTS PASSED! Unified Excel Import verified flawlessly.")
    print("=" * 70)
    return True

if __name__ == "__main__":
    success = run_tests()
    sys.exit(0 if success else 1)
