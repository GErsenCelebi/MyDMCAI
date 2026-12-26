import io
import json
import sys
import openpyxl
import requests

BASE_URL = "http://localhost:8001"


def log(msg: str):
    print(f"[E2E-ValueTagging] {msg}", flush=True)


def assert_eq(actual, expected, context: str):
    if actual != expected:
        raise AssertionError(f"{context}: expected '{expected}', got '{actual}'")


def test_values_batch(headers, scope: str, field_key: str, cases: dict):
    resp = requests.post(
        f"{BASE_URL}/api/excelmapping/test-values",
        headers=headers,
        json={
            "entityScope": scope,
            "fieldKey": field_key,
            "values": list(cases.keys()),
        },
        timeout=20,
    )
    assert_eq(resp.status_code, 200, f"POST /test-values ({scope}.{field_key})")
    results = resp.json().get("results", [])
    by_raw = {r["rawValue"]: r for r in results}
    for raw_val, expected_canonical in cases.items():
        r = by_raw.get(raw_val)
        if not r or not r.get("isMatched"):
            raise AssertionError(
                f"[{scope}.{field_key}] Raw value '{raw_val}' failed to match '{expected_canonical}': {r}"
            )
        assert_eq(
            r.get("canonicalValue"),
            expected_canonical,
            f"[{scope}.{field_key}] Raw '{raw_val}'",
        )
    log(f"PASS: {scope}.{field_key} verified ({len(cases)} tag variants -> canonical values).")


def build_messy_manifest_bytes(tour_code: str = "VALTAG29112026") -> bytes:
    wb = openpyxl.Workbook()
    ws_tours = wb.active
    ws_tours.title = "Tours"
    ws_tours.append(["Tour Code", "Project", "Destination", "Arrival Date", "End Date", "Adults", "Children", "Infants", "Pax", "Status"])
    ws_tours.append([tour_code, "PRJ-VALTAG", "Prague", "29.11.2026", "03.12.2026", 2, 2, 1, 5, "Kesin"])

    ws_room = wb.create_sheet("Rooming")
    ws_room.append([
        "Booking ref", "Ad", "Soyad", "Cinsiyet", "Oda Tipi",
        "Yolcu Tipi", "PasportNo", "Pasaport Tipi", "DogunGunu", "Adres"
    ])
    # 1. Adult Male with "Bay", "DBL+CHLD", "A", "Bordo"
    ws_room.append(["Room1", "Ahmet", "Yilmaz", "Bay", "DBL+CHLD", "A", "U11111111", "Bordo", "", "Istanbul"])
    # 2. Adult Female with "F", "2+1", "Yetişkin", "Yeşil"
    ws_room.append(["Room1", "Ayse", "Yilmaz", "F", "2+1", "Yetişkin", "Z22222222", "Yeşil", "", "Istanbul"])
    # 3. Child Male with "M", "İlave Yatak", single-letter "C", "Umuma Mahsus"
    ws_room.append(["Room1", "Can", "Yilmaz", "M", "İlave Yatak", "C", "U33333333", "Umuma Mahsus", "", "Istanbul"])
    # 4. Child Female with "Bayan", "Tek Kişilik", lowercase "child", "Gri"
    ws_room.append(["Room2", "Zeynep", "Kaya", "Bayan", "Tek Kişilik", "child", "G44444444", "Gri", "", "Ankara"])
    # 5. Infant Female with "K", "SGL", single-letter "I", "Diplomatik"
    ws_room.append(["Room2", "Defne", "Kaya", "K", "SGL", "I", "D55555555", "Diplomatik", "", "Ankara"])
    # 6. Staff row ("Rehber") -> excluded from paying guest counts
    ws_room.append(["Room3", "Rehber", "Leader", "E", "S", "ADT", "U99999999", "Normal", "", "Prague"])

    buf = io.BytesIO()
    wb.save(buf)
    return buf.getvalue()


def main():
    log("=== Starting E2E Field Value Tagging & Canonical Mapping Suite ===")

    # Step 0: Login
    login_resp = requests.post(
        f"{BASE_URL}/api/Auth/login",
        json={"email": "evren@uno-dmc.cz", "password": "FenerliDerya@1907"},
        timeout=15,
    )
    assert_eq(login_resp.status_code, 200, "Auth login")
    token = login_resp.json()["token"]
    headers = {"Authorization": f"Bearer {token}"}
    log("PASS: Authenticated with backend.")

    # Step 1: Verify Definitions & AllowedValues across Groups A, B, and C
    defs_resp = requests.get(f"{BASE_URL}/api/excelmapping/definitions", headers=headers, timeout=15)
    assert_eq(defs_resp.status_code, 200, "GET /definitions")
    defs = defs_resp.json()
    scope_field_pairs = {(d["entityScope"], d["fieldKey"]): d for d in defs}

    expected_enum_fields = [
        ("Passenger", "PaxType"),
        ("Passenger", "RoomType"),
        ("Passenger", "Gender"),
        ("Passenger", "PassportType"),
        ("Passenger", "StaffRole"),
        ("Hotel", "PricingBasis"),
        ("Tour", "TourStatus"),
        ("Project", "ProjectStatus"),
        ("Project", "Currency"),
        ("Sales", "BooleanFlag"),
        ("Sales", "PaymentMethod"),
        ("Booking", "BookingStatus"),
    ]
    for scope, fk in expected_enum_fields:
        d = scope_field_pairs.get((scope, fk))
        if not d or not d.get("allowedValues"):
            raise AssertionError(f"Missing seeded AllowedValues for {scope}.{fk}")
    log(f"PASS: All {len(expected_enum_fields)} value-tagged fields across Groups A, B, and C exist in DB.")

    # Step 2: Test Group A, B, C Value Resolution via API
    test_values_batch(headers, "Passenger", "PaxType", {
        "C": "Children",
        "child": "Children",
        "Children": "Children",
        "CHD": "Children",
        "Çocuk": "Children",
        "Kids": "Children",
        "2-11": "Children",
        "I": "Infant",
        "Bebek": "Infant",
        "Infant": "Infant",
        "A": "Adult",
        "ADT": "Adult",
        "Yetişkin": "Adult",
        "Adult": "Adult",
    })

    test_values_batch(headers, "Passenger", "RoomType", {
        "DBL+EB": "DBL+EB",
        "DBL+CHLD": "DBL+EB",
        "DBL + CHLD": "DBL+EB",
        "2+1": "DBL+EB",
        "İlave Yatak": "DBL+EB",
        "Double + Extra Bed": "DBL+EB",
        "S": "Single",
        "SGL": "Single",
        "Tek Kişilik": "Single",
        "D": "Double",
        "DBL": "Double",
        "French Bed": "Double",
        "TWN": "Twin",
        "Ayrı Yatak": "Twin",
        "2 Beds": "Twin",
        "TRP": "Triple",
        "3": "Triple",
        "Üç Kişilik": "Triple",
    })

    test_values_batch(headers, "Passenger", "Gender", {
        "F": "Female",
        "Bayan": "Female",
        "Kadın": "Female",
        "Mrs.": "Female",
        "Frau": "Female",
        "Female (Adult)": "Female",
        "M": "Male",
        "Bay": "Male",
        "Erkek": "Male",
        "Mr": "Male",
        "Herr": "Male",
        "X": "Other",
        "Diğer": "Other",
    })

    test_values_batch(headers, "Passenger", "PassportType", {
        "Umuma Mahsus": "Regular",
        "Bordo": "Regular",
        "Ordinary": "Regular",
        "U": "Regular",
        "Yeşil": "Special",
        "Hususi": "Special",
        "Gri": "Service",
        "Hizmet": "Service",
        "Siyah": "Diplomatic",
        "Diplomatik": "Diplomatic",
    })

    test_values_batch(headers, "Passenger", "StaffRole", {
        "Rehber": "Guide",
        "Tour Leader": "Guide",
        "Průvodce": "Guide",
        "Şoför": "Driver",
        "Kaptan": "Driver",
        "Busfahrer": "Driver",
    })

    test_values_batch(headers, "Hotel", "PricingBasis", {
        "Kişi Başı": "Pax",
        "PP": "Pax",
        "Per Pax": "Pax",
        "Oda Başı": "Room",
        "Per Room": "Room",
        "Pro Zimmer": "Room",
    })

    test_values_batch(headers, "Tour", "TourStatus", {
        "Taslak": "Draft",
        "Opsiyon": "Proposal",
        "Kesin": "Confirmed",
        "Operasyonda": "In Progress",
        "Tamamlandı": "Completed",
        "İptal": "Cancelled",
    })

    test_values_batch(headers, "Project", "ProjectStatus", {
        "Planlama": "Planning",
        "Aktif": "Active",
        "Beklemede": "On Hold",
    })

    test_values_batch(headers, "Project", "Currency", {
        "€": "EUR",
        "Avro": "EUR",
        "₺": "TRL",
        "TRY": "TRL",
        "TL": "TRL",
        "$": "USD",
        "Kč": "CZK",
    })

    test_values_batch(headers, "Sales", "BooleanFlag", {
        "✓": "True",
        "Evet": "True",
        "1": "True",
        "Aldı": "True",
        "-": "False",
        "Hayır": "False",
        "0": "False",
        "☐": "False",
    })

    test_values_batch(headers, "Sales", "PaymentMethod", {
        "Nakit": "Cash EUR",
        "Elden": "Cash EUR",
        "Kredi Kartı": "Credit Card",
        "POS": "Credit Card",
        "Acenta": "Agency Office",
        "Havale": "Agency Office",
    })

    test_values_batch(headers, "Booking", "BookingStatus", {
        "Kesin": "Confirmed",
        "RQ": "Pending",
        "CNX": "Cancelled",
    })

    # Step 3: Test Dynamic Self-Learning for a New Value Tag
    learn_resp = requests.post(
        f"{BASE_URL}/api/excelmapping/learn-value-tag",
        headers=headers,
        json={
            "entityScope": "Passenger",
            "fieldKey": "PaxType",
            "canonicalValue": "Children",
            "newTag": "MinikMisafir",
        },
        timeout=15,
    )
    assert_eq(learn_resp.status_code, 200, "POST /learn-value-tag")
    test_values_batch(headers, "Passenger", "PaxType", {"MinikMisafir": "Children"})
    log("PASS: Dynamic value tag 'MinikMisafir' learned and immediately resolved to 'Children'.")

    # Step 4: Full End-to-End Excel Inspect + Commit Import with Messy Values
    tour_code = "VALTAG29112026"
    xlsx_bytes = build_messy_manifest_bytes(tour_code)

    inspect_resp = requests.post(
        f"{BASE_URL}/api/ai/inspect-excel",
        headers=headers,
        files={"file": (f"PRJ-VALTAG_{tour_code}_rooming.xlsx", xlsx_bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")},
        timeout=30,
    )
    assert_eq(inspect_resp.status_code, 200, "POST /api/ai/inspect-excel")
    insp = inspect_resp.json()
    unmapped_room_issues = [
        inc for inc in insp.get("inconsistencies", [])
        if inc.get("category") == "UnmappedRoomType"
    ]
    assert_eq(len(unmapped_room_issues), 0, f"Zero UnmappedRoomType warnings expected, got {unmapped_room_issues}")
    log("PASS: /api/ai/inspect-excel recognized DBL+CHLD, 2+1, İlave Yatak, Tek Kişilik, SGL, and S with 0 false warnings.")

    import_resp = requests.post(
        f"{BASE_URL}/api/tourimport/import",
        headers=headers,
        files={"roomingFile": (f"PRJ-VALTAG_{tour_code}_rooming.xlsx", xlsx_bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")},
        data={"targetTourCode": tour_code, "targetProjectCode": "PRJ-VALTAG", "autoGenerateHotels": "false"},
        timeout=30,
    )
    assert_eq(import_resp.status_code, 200, f"POST /api/tourimport/import ({import_resp.text})")
    imp_data = import_resp.json()
    tour_id = imp_data.get("tourId") or imp_data.get("TourId")
    assert tour_id, f"Expected tourId in import response: {imp_data}"

    tour_resp = requests.get(f"{BASE_URL}/api/Tours/{tour_id}", headers=headers, timeout=15)
    assert_eq(tour_resp.status_code, 200, f"GET /api/Tours/{tour_id}")
    tour_obj = tour_resp.json()
    pax_list = tour_obj.get("passengers", [])
    by_first = {p["firstName"]: p for p in pax_list}

    # Verify canonical DB persistence for every passenger!
    ahmet = by_first["Ahmet"]
    assert_eq(ahmet["gender"], "Male", "Ahmet Gender ('Bay' -> 'Male')")
    assert_eq(ahmet["roomType"], "DBL+EB", "Ahmet RoomType ('DBL+CHLD' -> 'DBL+EB')")
    assert_eq(ahmet["paxType"], "Adult", "Ahmet PaxType ('A' -> 'Adult')")
    assert_eq(ahmet["passportType"], "Regular", "Ahmet PassportType ('Bordo' -> 'Regular')")

    ayse = by_first["Ayse"]
    assert_eq(ayse["gender"], "Female", "Ayse Gender ('F' -> 'Female')")
    assert_eq(ayse["roomType"], "DBL+EB", "Ayse RoomType ('2+1' -> 'DBL+EB')")
    assert_eq(ayse["paxType"], "Adult", "Ayse PaxType ('Yetişkin' -> 'Adult')")
    assert_eq(ayse["passportType"], "Special", "Ayse PassportType ('Yeşil' -> 'Special')")

    can = by_first["Can"]
    assert_eq(can["gender"], "Male", "Can Gender ('M' -> 'Male')")
    assert_eq(can["roomType"], "DBL+EB", "Can RoomType ('İlave Yatak' -> 'DBL+EB')")
    assert_eq(can["paxType"], "Children", "Can PaxType ('C' -> 'Children')")
    assert_eq(can["passportType"], "Regular", "Can PassportType ('Umuma Mahsus' -> 'Regular')")

    zeynep = by_first["Zeynep"]
    assert_eq(zeynep["gender"], "Female", "Zeynep Gender ('Bayan' -> 'Female')")
    assert_eq(zeynep["roomType"], "Single", "Zeynep RoomType ('Tek Kişilik' -> 'Single')")
    assert_eq(zeynep["paxType"], "Children", "Zeynep PaxType ('child' -> 'Children')")
    assert_eq(zeynep["passportType"], "Service", "Zeynep PassportType ('Gri' -> 'Service')")

    defne = by_first["Defne"]
    assert_eq(defne["gender"], "Female", "Defne Gender ('K' -> 'Female')")
    assert_eq(defne["roomType"], "Single", "Defne RoomType ('SGL' -> 'Single')")
    assert_eq(defne["paxType"], "Infant", "Defne PaxType ('I' -> 'Infant')")
    assert_eq(defne["passportType"], "Diplomatic", "Defne PassportType ('Diplomatik' -> 'Diplomatic')")

    # Verify paying guest headcount (Rehber staff row excluded: 2 Adults + 2 Children + 1 Infant = 5 Pax)
    assert_eq(tour_obj["adults"], 2, "Tour Adults count")
    assert_eq(tour_obj["children"], 2, "Tour Children count")
    assert_eq(tour_obj["infants"], 1, "Tour Infants count")
    assert_eq(tour_obj["pax"], 5, "Tour Paying Pax count (excluding Rehber)")

    log("PASS: End-to-End workbook import persisted canonical Gender, RoomType (DBL+EB), PaxType (Children/Infant/Adult), PassportType, and Headcounts!")
    log("=== ALL E2E VALUE TAGGING TESTS PASSED 100%! ===")


if __name__ == "__main__":
    main()
