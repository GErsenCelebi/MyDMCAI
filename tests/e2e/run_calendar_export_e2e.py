import os
import sys
import json
import time
import threading
from http.server import HTTPServer, SimpleHTTPRequestHandler
import urllib.parse

if hasattr(sys.stdout, 'reconfigure'):
    sys.stdout.reconfigure(encoding='utf-8')

WWWROOT = r"C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API\wwwroot"
PORT = 8001

MOCK_PROJECTS = [
    {"id": 5063, "name": "(Ajet) Bohemya'nın Işıltısı Prag Turu 3 Gece", "projectCode": "PVB2026"},
    {"id": 5064, "name": "(Ajet) Bavyera & Almanya Noel Pazarları Turu", "projectCode": "BAV2026"},
    {"id": 5065, "name": "(Ajet) Berlin'den Hamburg'a Kuzey Avrupa", "projectCode": "BER2026"}
]

MOCK_GUIDES = [
    {"id": 1, "name": "Ersen Çelebi"},
    {"id": 2, "name": "Maria Schmidt"},
    {"id": 3, "name": "Hans Gruber"}
]

MOCK_STATUSES = [
    {"id": 1, "name": "Draft"},
    {"id": 2, "name": "Proposal"},
    {"id": 3, "name": "Confirmed"},
    {"id": 4, "name": "In Progress"},
    {"id": 5, "name": "Completed"}
]

MOCK_CALENDAR_EVENTS = [
    {
        "tourId": 6098,
        "projectId": 5063,
        "tourCode": "PVB05112026",
        "destination": "Prague - Vienna - Budapest",
        "arrivalDate": "2026-11-05T00:00:00",
        "endDate": "2026-11-12T00:00:00",
        "pax": 32,
        "statusName": "Confirmed",
        "assignedGuideIds": [1],
        "assignedGuideNames": ["Ersen Çelebi"],
        "guideAssignments": [],
        "hasGuideConflict": False,
        "hotelStays": [
            { "hotelId": 101, "hotelName": "Grand Hotel Prague", "city": "Prague", "startDate": "2026-11-05", "endDate": "2026-11-08" },
            { "hotelId": 102, "hotelName": "Vienna Marriott", "city": "Vienna", "startDate": "2026-11-08", "endDate": "2026-11-10" },
            { "hotelId": 103, "hotelName": "Budapest Intercontinental", "city": "Budapest", "startDate": "2026-11-10", "endDate": "2026-11-12" }
        ],
        "cities": ["Prague", "Vienna", "Budapest"],
        "missingMainServices": []
    },
    {
        "tourId": 6099,
        "projectId": 5064,
        "tourCode": "BAV15112026",
        "destination": "Munich - Stuttgart",
        "arrivalDate": "2026-11-15T00:00:00",
        "endDate": "2026-11-22T00:00:00",
        "pax": 28,
        "statusName": "In Progress",
        "assignedGuideIds": [2],
        "assignedGuideNames": ["Maria Schmidt"],
        "guideAssignments": [],
        "hasGuideConflict": False,
        "hotelStays": [
            { "hotelId": 104, "hotelName": "Hotel Bayerischer Hof", "city": "Munich", "startDate": "2026-11-15", "endDate": "2026-11-18" },
            { "hotelId": 105, "hotelName": "Steigenberger Graf Zeppelin", "city": "Stuttgart", "startDate": "2026-11-18", "endDate": "2026-11-22" }
        ],
        "cities": ["Munich", "Stuttgart"],
        "missingMainServices": []
    },
    {
        "tourId": 6100,
        "projectId": 5065,
        "tourCode": "BER25112026",
        "destination": "Berlin - Hamburg",
        "arrivalDate": "2026-11-25T00:00:00",
        "endDate": "2026-11-30T00:00:00",
        "pax": 35,
        "statusName": "Proposal",
        "assignedGuideIds": [3],
        "assignedGuideNames": ["Hans Gruber"],
        "guideAssignments": [],
        "hasGuideConflict": False,
        "hotelStays": [
            { "hotelId": 106, "hotelName": "Hotel Adlon Kempinski", "city": "Berlin", "startDate": "2026-11-25", "endDate": "2026-11-28" },
            { "hotelId": 107, "hotelName": "The Westin Hamburg", "city": "Hamburg", "startDate": "2026-11-28", "endDate": "2026-11-30" }
        ],
        "cities": ["Berlin", "Hamburg"],
        "missingMainServices": []
    }
]

class ERPStaticAndAPIHandler(SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=WWWROOT, **kwargs)

    def do_GET(self):
        parsed = urllib.parse.urlparse(self.path)
        path = parsed.path.rstrip('/')

        # Handle API routes
        if path.lower() in ['/api/tourcalendar', '/api/tours/calendar']:
            self.send_response(200)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Access-Control-Allow-Origin', '*')
            self.end_headers()
            self.wfile.write(json.dumps(MOCK_CALENDAR_EVENTS).encode('utf-8'))
            return

        if path.lower() in ['/api/projects']:
            self.send_response(200)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Access-Control-Allow-Origin', '*')
            self.end_headers()
            self.wfile.write(json.dumps(MOCK_PROJECTS).encode('utf-8'))
            return

        if path.lower() in ['/api/tours/guides', '/api/guides']:
            self.send_response(200)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Access-Control-Allow-Origin', '*')
            self.end_headers()
            self.wfile.write(json.dumps(MOCK_GUIDES).encode('utf-8'))
            return

        if path.lower() in ['/api/tours/statuses', '/api/statuses']:
            self.send_response(200)
            self.send_header('Content-Type', 'application/json')
            self.send_header('Access-Control-Allow-Origin', '*')
            self.end_headers()
            self.wfile.write(json.dumps(MOCK_STATUSES).encode('utf-8'))
            return

        # Next.js static routing fallback:
        # If requesting a route without file extension (e.g. /tour-calendar), serve tour-calendar.html
        local_rel = parsed.path.lstrip('/')
        local_target = os.path.join(WWWROOT, local_rel)
        if not os.path.exists(local_target) and os.path.exists(local_target + '.html'):
            self.path = parsed.path + '.html'
            if parsed.query:
                self.path += '?' + parsed.query

        return super().do_GET()

def start_server():
    server = HTTPServer(('127.0.0.1', PORT), ERPStaticAndAPIHandler)
    server_thread = threading.Thread(target=server.serve_forever, daemon=True)
    server_thread.start()
    return server

def main():
    print(f"Starting embedded Uno_ERP Web Server on http://localhost:{PORT}...")
    server = start_server()
    print("Embedded server is online and serving wwwroot + Calendar API.")

    try:
        from test_tour_calendar_export import run_test
        run_test(f"http://localhost:{PORT}")
        print("\n=== VERIFICATION COMPLETE: ALL CHECKS PASSED ===")
    finally:
        print("Shutting down embedded server...")
        server.shutdown()
        print("Server stopped.")

if __name__ == "__main__":
    main()
