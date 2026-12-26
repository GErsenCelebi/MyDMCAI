"""
Partition 1: Backend API Contract, Mathematical Invariants & SecOps/RBAC Matrix
Suite: Full tests_20261129 (UNO ERP 29112026 baseline, commit 7eb5828)
Target: EXCLUSIVELY http://localhost:8001

Covers:
  - TC-API-01 .. TC-API-35: All 28 core endpoints + extended 29112026 endpoints,
    30-day retention X-Archived-* headers, all 12 Feature Flags enabled by default,
    Dynamic Excel Header & Value Tagging, Executive KPIs projectId contract,
    AI KB >= 495 items, AI Chat query, Storage Audit, Activity Heartbeat 1-min
    multi-tab deduplication + end, Reports User Hours mathematical SUM invariants,
    and 3-sheet .xlsx binary export verification.
  - TC-SEC-01 .. TC-SEC-10: Unauthenticated 401 enforcement, header identity spoofing
    rejection, ephemeral TourAdmin & Guide real JWT login and strict 403 RBAC enforcement,
    plus guaranteed teardown of ephemeral users and synthetic qa.%@uno-dmc.cz telemetry rows.
"""

from __future__ import annotations

import argparse
import io
import json
import sys
import time
import zipfile
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Callable, Dict, List, Optional, Tuple

import requests

from common import (
    ADMIN_EMAIL,
    ADMIN_PASSWORD,
    DEFAULT_BASE_URL,
    EVIDENCE_DIR,
    MANAGER_EMAIL,
    MANAGER_PASSWORD,
    AuthSession,
    PartitionResult,
    TestCaseResult,
    assert_non_production_target,
    cleanup_synthetic_telemetry_localdb,
    create_ephemeral_user,
    delete_ephemeral_user,
    format_badge,
    login_api,
    write_json,
)

EXPECTED_12_FEATURE_FLAGS: Tuple[str, ...] = (
    "Fix72_CanonicalBaseFeeSync",
    "Fix73_BaseFeeCardReconciliation",
    "Fix74_InvoicedFeeModalPaxFix",
    "Fix75_StructuredServicePaxAndGuards",
    "Fix76_DisableRoomingAutoHotels",
    "Fix77_RoomingUploadAndHotelUiGuards",
    "Fix78_HotelStaffDatesAndCalendarDedup",
    "Fix79_StaffStayModalAndHotelPillsDedup",
    "Fix80_CalendarTimezoneAndExcursionCrud",
    "TourCalendar_CursorFollowPopup",
    "TourHeader_ExcursionCostPerPaxCard",
    "TourHeader_HotelCostPerPaxCard",
)


def _count_records(data: Any) -> int:
    if isinstance(data, list):
        return len(data)
    if isinstance(data, dict):
        if "$values" in data and isinstance(data["$values"], list):
            return len(data["$values"])
        if "value" in data and isinstance(data["value"], list):
            return len(data["value"])
        return len(data.keys())
    return 0


def _assert_json_get(
    session: requests.Session,
    api_url: str,
    path: str,
    min_records: int = 0,
    timeout: int = 20,
) -> Tuple[Any, requests.Response, int]:
    resp = session.get(f"{api_url}{path}", timeout=timeout)
    assert resp.status_code == 200, f"GET {path} returned HTTP {resp.status_code}: {resp.text[:250]}"
    ctype = (resp.headers.get("content-type") or "").lower()
    assert "json" in ctype, f"GET {path} did not return JSON (content-type={ctype!r}): {resp.text[:200]}"
    data = resp.json()
    count = _count_records(data)
    assert count >= min_records, f"GET {path} returned {count} records, expected >= {min_records}"
    return data, resp, count


def run_partition_01(base_url: str = DEFAULT_BASE_URL, output_dir: Path = EVIDENCE_DIR) -> PartitionResult:
    base_url = assert_non_production_target(base_url)
    api_url = f"{base_url}/api"
    started_dt = datetime.now(timezone.utc)
    t_start = time.perf_counter()

    print("=" * 90, flush=True)
    print("PARTITION 1: BACKEND API CONTRACT, INVARIANTS & SECOPS/RBAC MATRIX", flush=True)
    print(f"Target Base URL : {base_url}", flush=True)
    print("=" * 90, flush=True)

    cases: List[TestCaseResult] = []
    ephemeral_user_ids: List[int] = []
    cleanup_stats: Dict[str, Any] = {}

    def run_case(
        test_id: str,
        name: str,
        category: str,
        fn: Callable[[], Tuple[str, Dict[str, Any]]],
    ) -> None:
        c0 = time.perf_counter()
        try:
            details, meta = fn()
            elapsed = round((time.perf_counter() - c0) * 1000, 2)
            cases.append(
                TestCaseResult(
                    test_id=test_id,
                    name=name,
                    category=category,
                    passed=True,
                    duration_ms=elapsed,
                    details=details,
                    metadata=meta,
                )
            )
            print(f"{format_badge(True)} | {test_id:<9} | {elapsed:>7.1f} ms | {name} -> {details}", flush=True)
        except Exception as exc:
            elapsed = round((time.perf_counter() - c0) * 1000, 2)
            cases.append(
                TestCaseResult(
                    test_id=test_id,
                    name=name,
                    category=category,
                    passed=False,
                    duration_ms=elapsed,
                    error=str(exc),
                )
            )
            print(f"{format_badge(False)} | {test_id:<9} | {elapsed:>7.1f} ms | {name} -> ERROR: {exc}", flush=True)

    admin_session: Optional[AuthSession] = None
    mgr_session: Optional[AuthSession] = None
    touradmin_session: Optional[AuthSession] = None
    guide_session: Optional[AuthSession] = None
    hb_session: Optional[AuthSession] = None

    admin_http = requests.Session()
    admin_http.verify = False
    mgr_http = requests.Session()
    mgr_http.verify = False

    ts = int(time.time())
    ta_email = f"qa.touradmin.{ts}@uno-dmc.cz"
    guide_email = f"qa.guide.{ts}@uno-dmc.cz"
    hb_email = f"qa.heartbeat.{ts}@uno-dmc.cz"
    ephemeral_pw = f"QaFullTest@{ts}!"

    try:
        # Authenticate Admin & Manager
        admin_session = login_api(base_url, ADMIN_EMAIL, ADMIN_PASSWORD)
        admin_http.headers.update(admin_session.to_headers())
        mgr_session = login_api(base_url, MANAGER_EMAIL, MANAGER_PASSWORD)
        mgr_http.headers.update(mgr_session.to_headers())

        # ------------------------------------------------------------------
        # CORE ENDPOINTS (28 standard + extended 29112026 contract checks)
        # ------------------------------------------------------------------
        simple_get_specs: List[Tuple[str, str, str, int]] = [
            ("TC-API-01", "GET /api/projects", "/projects", 1),
            ("TC-API-02", "GET /api/tours", "/tours", 1),
            ("TC-API-04", "GET /api/clients", "/clients", 1),
            ("TC-API-05", "GET /api/hotels", "/hotels", 1),
            ("TC-API-06", "GET /api/guides", "/guides", 1),
            ("TC-API-07", "GET /api/drivers", "/drivers", 1),
            ("TC-API-08", "GET /api/transportcompanies", "/transportcompanies", 1),
            ("TC-API-09", "GET /api/vendors", "/vendors", 1),
            ("TC-API-10", "GET /api/excursions", "/excursions", 1),
            ("TC-API-12", "GET /api/servicecategories", "/servicecategories", 1),
            ("TC-API-13", "GET /api/projectstatuses", "/projectstatuses", 1),
            ("TC-API-14", "GET /api/tourstatuses", "/tourstatuses", 1),
            ("TC-API-15", "GET /api/tourstatuscheckpoints", "/tourstatuscheckpoints", 0),
            ("TC-API-21", "GET /api/tourcalendar", "/tourcalendar", 1),
            ("TC-API-22", "GET /api/bookings", "/bookings", 0),
            ("TC-API-23", "GET /api/invoices", "/invoices", 0),
            ("TC-API-24", "GET /api/passengers", "/passengers", 1),
            ("TC-API-25", "GET /api/auditlogs", "/auditlogs", 1),
            ("TC-API-26", "GET /api/rolepermissions", "/rolepermissions", 1),
            ("TC-API-30", "GET /api/auth/users", "/auth/users", 2),
        ]

        # Run TC-API-01 & TC-API-02 first
        for tid, label, path, min_rec in simple_get_specs[:2]:
            def _make_get(p: str = path, m: int = min_rec) -> Callable[[], Tuple[str, Dict[str, Any]]]:
                def _fn() -> Tuple[str, Dict[str, Any]]:
                    _, resp, cnt = _assert_json_get(admin_http, api_url, p, min_records=m)
                    return f"HTTP 200, {cnt} records, {len(resp.content)} B", {"records": cnt, "bytes": len(resp.content)}
                return _fn
            run_case(tid, label, "API Availability", _make_get())

        # TC-API-03: 30-day Completed/Cancelled Tour Retention Filter + X-Archived-* Headers
        def tc_api_03() -> Tuple[str, Dict[str, Any]]:
            all_tours, _, _ = _assert_json_get(admin_http, api_url, "/tours?includeArchived=true&maxCompletedAgeDays=30", min_records=1)
            active_tours, active_resp, _ = _assert_json_get(admin_http, api_url, "/tours?includeArchived=false&maxCompletedAgeDays=30", min_records=1)
            hdrs = {k.lower(): v for k, v in active_resp.headers.items()}

            for req_hdr in (
                "x-archived-count",
                "x-archived-completed-count",
                "x-archived-cancelled-count",
                "x-archive-cutoff-days",
            ):
                assert req_hdr in hdrs, f"Missing required retention header '{req_hdr}'! Present: {list(hdrs.keys())}"

            arch_cnt = int(hdrs["x-archived-count"])
            arch_comp = int(hdrs["x-archived-completed-count"])
            arch_canc = int(hdrs["x-archived-cancelled-count"])
            cutoff = int(hdrs["x-archive-cutoff-days"])

            assert cutoff == 30, f"Expected X-Archive-Cutoff-Days=30, got {cutoff}"
            assert arch_cnt == arch_comp + arch_canc, (
                f"X-Archived-Count ({arch_cnt}) != Completed ({arch_comp}) + Cancelled ({arch_canc})"
            )
            assert len(all_tours) - len(active_tours) == arch_cnt, (
                f"Delta mismatch: all({len(all_tours)}) - active({len(active_tours)}) != X-Archived-Count({arch_cnt})"
            )
            leaked = [t["id"] for t in active_tours if t.get("isArchived") is True]
            assert len(leaked) == 0, f"Leaked archived tours in includeArchived=false: {leaked}"
            return (
                f"all={len(all_tours)}, active={len(active_tours)}, archived={arch_cnt} "
                f"(completed={arch_comp}, cancelled={arch_canc}, cutoff={cutoff}d, leaked=0)",
                {
                    "all": len(all_tours),
                    "active": len(active_tours),
                    "archived_count": arch_cnt,
                    "archived_completed": arch_comp,
                    "archived_cancelled": arch_canc,
                    "cutoff_days": cutoff,
                },
            )

        run_case("TC-API-03", "Tours 30-day Retention Filter & X-Archived-* Headers", "API Contract", tc_api_03)

        # TC-API-04..10
        for tid, label, path, min_rec in simple_get_specs[2:9]:
            def _make_get2(p: str = path, m: int = min_rec) -> Callable[[], Tuple[str, Dict[str, Any]]]:
                def _fn() -> Tuple[str, Dict[str, Any]]:
                    _, resp, cnt = _assert_json_get(admin_http, api_url, p, min_records=m)
                    return f"HTTP 200, {cnt} records, {len(resp.content)} B", {"records": cnt, "bytes": len(resp.content)}
                return _fn
            run_case(tid, label, "API Availability", _make_get2())

        # TC-API-11: ExcursionPackages (Tour Packs) both route aliases
        def tc_api_11() -> Tuple[str, Dict[str, Any]]:
            d1, _, c1 = _assert_json_get(admin_http, api_url, "/excursionpackages", min_records=1)
            d2, _, c2 = _assert_json_get(admin_http, api_url, "/excursion-packages", min_records=1)
            assert c1 == c2, f"Route alias mismatch: /excursionpackages={c1} vs /excursion-packages={c2}"
            first = d1[0]
            assert "name" in first and "salePrice" in first and "items" in first, f"Unexpected Tour Pack shape: {first}"
            return f"{c1} Tour Packs verified across both /excursionpackages & /excursion-packages", {"count": c1}

        run_case("TC-API-11", "Excursion Packages / Tour Packs Contract", "API Contract", tc_api_11)

        # TC-API-12..15
        for tid, label, path, min_rec in simple_get_specs[9:13]:
            def _make_get3(p: str = path, m: int = min_rec) -> Callable[[], Tuple[str, Dict[str, Any]]]:
                def _fn() -> Tuple[str, Dict[str, Any]]:
                    _, resp, cnt = _assert_json_get(admin_http, api_url, p, min_records=m)
                    return f"HTTP 200, {cnt} records, {len(resp.content)} B", {"records": cnt, "bytes": len(resp.content)}
                return _fn
            run_case(tid, label, "API Availability", _make_get3())

        # TC-API-16: FeatureFlags — ALL 12 flags present & enabled by default (commit 7eb5828)
        def tc_api_16() -> Tuple[str, Dict[str, Any]]:
            data, _, _ = _assert_json_get(admin_http, api_url, "/featureflags", min_records=1)
            items = data.get("items") or []
            flags_map = data.get("flags") or {}
            assert len(items) == 12, f"Expected exactly 12 Feature Flags on 7eb5828, got {len(items)}"
            assert len(flags_map) == 12, f"Expected 12 keys in flags map, got {len(flags_map)}"
            disabled = [i["key"] for i in items if not i.get("isEnabled")]
            assert len(disabled) == 0, f"Expected all 12 Feature Flags enabled by default, disabled: {disabled}"
            missing = [k for k in EXPECTED_12_FEATURE_FLAGS if k not in flags_map]
            assert len(missing) == 0, f"Missing expected feature flag keys: {missing}"
            return f"12/12 Feature Flags active & enabled by default", {"count": len(items), "flags": list(flags_map.keys())}

        run_case("TC-API-16", "Feature Flags (All 12 Enabled by Default)", "API Contract", tc_api_16)

        # TC-API-17: ExcelMapping Definitions + Dynamic Header Resolution
        def tc_api_17() -> Tuple[str, Dict[str, Any]]:
            defs, _, cnt = _assert_json_get(admin_http, api_url, "/excelmapping/definitions", min_records=10)
            probe_headers = ["DogunGunu", "Yolcu Adı", "Soyadı", "PasportNo", "RoomType2"]
            r = admin_http.post(
                f"{api_url}/excelmapping/test-headers",
                json={"headers": probe_headers, "entityScope": "Passenger"},
                timeout=20,
            )
            assert r.status_code == 200, f"POST /excelmapping/test-headers failed: {r.status_code} {r.text[:200]}"
            mappings = r.json().get("mappings") or {}
            assert mappings.get("DateOfBirth") == 1, f"DateOfBirth mapping failed: {mappings}"
            assert mappings.get("FirstName") == 2, f"FirstName mapping failed: {mappings}"
            assert mappings.get("LastName") == 3, f"LastName mapping failed: {mappings}"
            assert mappings.get("PassportNumber") == 4, f"PassportNumber mapping failed: {mappings}"
            assert mappings.get("RoomType") == 5, f"RoomType mapping failed: {mappings}"
            return f"{cnt} field definitions + 5/5 multi-language headers resolved accurately", {"definitions": cnt, "mappings": mappings}

        run_case("TC-API-17", "ExcelMapping Definitions & Header Tagging Engine", "API Contract", tc_api_17)

        # TC-API-18: ExcelMapping Values + Canonical Value Resolution
        def tc_api_18() -> Tuple[str, Dict[str, Any]]:
            vals, _, cnt = _assert_json_get(admin_http, api_url, "/excelmapping/values", min_records=1)
            r = admin_http.post(
                f"{api_url}/excelmapping/test-values",
                json={"entityScope": "Passenger", "fieldKey": "Gender", "values": ["Bay", "Bayan", "M", "F"]},
                timeout=20,
            )
            assert r.status_code == 200, f"POST /excelmapping/test-values failed: {r.status_code} {r.text[:200]}"
            results = r.json().get("results") or []
            matched = [x for x in results if x.get("isMatched")]
            assert len(matched) == 4, f"Expected 4/4 canonical Gender values matched, got {results}"
            return f"{cnt} value mappings + 4/4 canonical Gender variants matched", {"values_count": cnt}

        run_case("TC-API-18", "ExcelMapping Values & Canonical Value Resolution", "API Contract", tc_api_18)

        # TC-API-19: Dashboard Analytics & Overview
        def tc_api_19() -> Tuple[str, Dict[str, Any]]:
            d_ana, _, _ = _assert_json_get(admin_http, api_url, "/dashboard/analytics", min_records=1)
            d_ovw, _, _ = _assert_json_get(admin_http, api_url, "/dashboard/overview", min_records=1)
            for key in ("tourActuals", "projectActuals", "projectVolume", "ganttProjects"):
                assert key in d_ana, f"Missing '{key}' in /dashboard/analytics"
                assert key in d_ovw, f"Missing '{key}' in /dashboard/overview"
            return (
                f"analytics & overview verified ({len(d_ana.get('ganttProjects', []))} Gantt projects)",
                {"gantt_projects": len(d_ana.get("ganttProjects", []))},
            )

        run_case("TC-API-19", "Dashboard Analytics & Overview Contract", "API Contract", tc_api_19)

        # TC-API-20: Executive KPIs & Executive Summary — every tourLeague row has valid projectId
        def tc_api_20() -> Tuple[str, Dict[str, Any]]:
            kpis, _, _ = _assert_json_get(admin_http, api_url, "/dashboard/executive-kpis?period=All%202026", min_records=1)
            summ, _, _ = _assert_json_get(admin_http, api_url, "/dashboard/executive-summary", min_records=1)
            league = kpis.get("tourLeague") or []
            assert len(league) > 0, "Expected >= 1 item in executive-kpis tourLeague"
            for row in league:
                assert int(row.get("tourId") or 0) > 0, f"Invalid tourId in tourLeague: {row}"
                assert int(row.get("projectId") or 0) > 0, f"Missing/zero projectId in tourLeague: {row}"
            return (
                f"executive-kpis & executive-summary verified; {len(league)}/{len(league)} tourLeague items have valid projectId",
                {"tour_league_count": len(league), "summary_keys": len(summ.keys())},
            )

        run_case("TC-API-20", "Executive KPIs & Tour Performance League projectId Contract", "API Contract", tc_api_20)

        # TC-API-21..26
        for tid, label, path, min_rec in simple_get_specs[13:19]:
            def _make_get4(p: str = path, m: int = min_rec) -> Callable[[], Tuple[str, Dict[str, Any]]]:
                def _fn() -> Tuple[str, Dict[str, Any]]:
                    _, resp, cnt = _assert_json_get(admin_http, api_url, p, min_records=m)
                    return f"HTTP 200, {cnt} records, {len(resp.content)} B", {"records": cnt, "bytes": len(resp.content)}
                return _fn
            run_case(tid, label, "API Availability", _make_get4())

        # TC-API-27: AI Knowledge Items >= 495
        def tc_api_27() -> Tuple[str, Dict[str, Any]]:
            items, resp, cnt = _assert_json_get(admin_http, api_url, "/aiknowledgeitems", min_records=495)
            return f"HTTP 200, {cnt} AI Knowledge items (>= 495 baseline threshold), {len(resp.content)} B", {"count": cnt}

        run_case("TC-API-27", "AI Knowledge Base Items (>= 495 Items)", "API Contract", tc_api_27)

        # TC-API-28: AI Chat Query
        def tc_api_28() -> Tuple[str, Dict[str, Any]]:
            resp = admin_http.post(
                f"{api_url}/ai/chat",
                json={"query": "Tour status checkpoints", "sessionId": f"qa-fulltest-chat-{ts}"},
                timeout=30,
            )
            assert resp.status_code == 200, f"POST /ai/chat failed: HTTP {resp.status_code} -> {resp.text[:250]}"
            body = resp.json()
            answer = body.get("answer") or body.get("reply") or body.get("message") or json.dumps(body)
            assert len(str(answer).strip()) >= 20, f"AI Chat returned unexpectedly short response: {body}"
            return f"HTTP 200, grounded response length={len(str(answer))} chars", {"answer_length": len(str(answer))}

        run_case("TC-API-28", "POST /api/ai/chat Live RAG Query", "API Contract", tc_api_28)

        # TC-API-29: Storage Audit (Admin)
        def tc_api_29() -> Tuple[str, Dict[str, Any]]:
            data, _, _ = _assert_json_get(admin_http, api_url, "/projects/storage-audit", min_records=1)
            assert data.get("exists") is True, f"Storage root does not exist: {data}"
            projs = data.get("projects") or []
            return f"HTTP 200, storage exists=True, {len(projs)} project folders audited", {"project_folders": len(projs)}

        run_case("TC-API-29", "GET /api/projects/storage-audit (Admin)", "API Contract", tc_api_29)

        # TC-API-30: GET /api/auth/users
        tid, label, path, min_rec = simple_get_specs[19]
        run_case(
            tid,
            label,
            "API Availability",
            lambda: (
                lambda res: (f"HTTP 200, {res[2]} users, {len(res[1].content)} B", {"users": res[2]})
            )(_assert_json_get(admin_http, api_url, path, min_records=min_rec)),
        )

        # TC-API-31: Tour Services & Guide Excursion Sales API Contract (Tours 6153 & 6098)
        def tc_api_31() -> Tuple[str, Dict[str, Any]]:
            svcs, _, sc = _assert_json_get(admin_http, api_url, "/tourservices?tourId=6153", min_records=1)
            es, _, _ = _assert_json_get(admin_http, api_url, "/tours/6098/excursion-sales", min_records=1)
            pax_rows = es.get("passengers") or []
            excs = es.get("excursions") or []
            assert len(pax_rows) > 0 and len(excs) > 0, f"Tour 6098 excursion-sales missing pax/excursions: {len(pax_rows)}/{len(excs)}"
            return (
                f"Tour 6153 services={sc}; Tour 6098 excursion-sales pax={len(pax_rows)}, excursions={len(excs)}",
                {"tour6153_services": sc, "tour6098_pax": len(pax_rows), "tour6098_excursions": len(excs)},
            )

        run_case("TC-API-31", "Tour Services & Tour Excursion Sales API Contract", "API Contract", tc_api_31)

        # ------------------------------------------------------------------
        # CREATE EPHEMERAL USERS FOR HEARTBEAT DEDUP & RBAC TESTS
        # ------------------------------------------------------------------
        ephemeral_user_ids.append(create_ephemeral_user(base_url, admin_session, hb_email, "QA Heartbeat Mgr", "Manager", ephemeral_pw))
        ephemeral_user_ids.append(create_ephemeral_user(base_url, admin_session, ta_email, "QA TourAdmin", "TourAdmin", ephemeral_pw))
        ephemeral_user_ids.append(create_ephemeral_user(base_url, admin_session, guide_email, "QA Guide", "Guide", ephemeral_pw))

        hb_session = login_api(base_url, hb_email, ephemeral_pw)
        touradmin_session = login_api(base_url, ta_email, ephemeral_pw)
        guide_session = login_api(base_url, guide_email, ephemeral_pw)

        hb_http = requests.Session()
        hb_http.verify = False
        hb_http.headers.update(hb_session.to_headers())

        ta_http = requests.Session()
        ta_http.verify = False
        ta_http.headers.update(touradmin_session.to_headers())

        guide_http = requests.Session()
        guide_http.verify = False
        guide_http.headers.update(guide_session.to_headers())

        # TC-API-32: Activity Heartbeat Multi-Tab 1-Min Dedup + Activity End
        def tc_api_32() -> Tuple[str, Dict[str, Any]]:
            # Avoid clock-minute boundary rollover between tab A and tab B heartbeats
            if datetime.now(timezone.utc).second >= 57:
                time.sleep(3.5)
            sess_a = f"qa-fulltest-tab-a-{ts}"
            sess_b = f"qa-fulltest-tab-b-{ts}"
            r1 = hb_http.post(
                f"{api_url}/activity/heartbeat",
                json={"sessionKey": sess_a, "routePath": "/reports", "deviceType": "Desktop"},
                timeout=15,
            )
            assert r1.status_code == 200, f"Heartbeat 1 failed: HTTP {r1.status_code} {r1.text[:200]}"
            hb1 = r1.json()
            assert hb1.get("deduplicated") is False, f"First heartbeat should not be deduplicated: {hb1}"

            r2 = hb_http.post(
                f"{api_url}/activity/heartbeat",
                json={"sessionKey": sess_b, "routePath": "/tours", "deviceType": "Desktop"},
                timeout=15,
            )
            assert r2.status_code == 200, f"Heartbeat 2 failed: HTTP {r2.status_code} {r2.text[:200]}"
            hb2 = r2.json()
            assert hb2.get("deduplicated") is True, f"Second tab heartbeat in same minute MUST deduplicate: {hb2}"

            r_end = hb_http.post(
                f"{api_url}/activity/end",
                json={"sessionKey": sess_a},
                timeout=15,
            )
            assert r_end.status_code == 200, f"POST /activity/end failed: HTTP {r_end.status_code} {r_end.text[:200]}"
            return (
                f"Tab A recorded (dedup=False), Tab B deduplicated (dedup=True), session ended HTTP 200",
                {"hb1": hb1, "hb2": hb2},
            )

        run_case("TC-API-32", "Activity Heartbeat 1-Min Multi-Tab Dedup & End", "API Contract", tc_api_32)

        # TC-API-33: Reports User Hours (Admin & Manager 200 + Exact Grand/User/Daily/Module SUM Invariants)
        def tc_api_33() -> Tuple[str, Dict[str, Any]]:
            rep_admin, _, _ = _assert_json_get(admin_http, api_url, "/reports/user-hours", min_records=1)
            rep_mgr, _, _ = _assert_json_get(mgr_http, api_url, "/reports/user-hours", min_records=1)
            summary = rep_admin.get("summary") or {}
            users_rows = rep_admin.get("users") or []
            assert len(users_rows) >= 2, f"Expected >= 2 tracked users in /reports/user-hours, got {len(users_rows)}"
            sum_users = sum(int(u["activeMinutes"]) for u in users_rows)
            assert int(summary["totalActiveMinutes"]) == sum_users, (
                f"Grand SUM mismatch: summary={summary['totalActiveMinutes']} != sum(users)={sum_users}"
            )
            for u in users_rows:
                sum_daily = sum(int(d["activeMinutes"]) for d in (u.get("days") or []))
                sum_mod = sum(int(m["activeMinutes"]) for m in (u.get("modules") or []))
                assert int(u["activeMinutes"]) == sum_daily, (
                    f"Daily SUM mismatch for {u['userEmail']}: {u['activeMinutes']} != {sum_daily}"
                )
                assert int(u["activeMinutes"]) == sum_mod, (
                    f"Module SUM mismatch for {u['userEmail']}: {u['activeMinutes']} != {sum_mod}"
                )
            assert int(rep_mgr["summary"]["totalActiveMinutes"]) == int(summary["totalActiveMinutes"]), (
                "Manager report total diverged from Admin report total"
            )
            return (
                f"Admin & Manager HTTP 200; {len(users_rows)} users, GrandSUM={summary['totalActiveMinutes']}m exact across User/Daily/Module",
                {"users_count": len(users_rows), "grand_total_active_minutes": summary["totalActiveMinutes"]},
            )

        run_case("TC-API-33", "Reports User Hours Mathematical SUM Invariants (Admin & Manager)", "API Contract", tc_api_33)

        # TC-API-34: Reports User Hours 3-Sheet Excel Export Binary & XML Verification
        def tc_api_34() -> Tuple[str, Dict[str, Any]]:
            resp = admin_http.get(f"{api_url}/reports/user-hours/export", timeout=25)
            assert resp.status_code == 200, f"GET /reports/user-hours/export failed: HTTP {resp.status_code}"
            raw = resp.content
            assert raw[:2] == b"PK" and len(raw) > 1000, f"Invalid .xlsx binary signature/size ({len(raw)} bytes)"
            with zipfile.ZipFile(io.BytesIO(raw)) as zf:
                names = zf.namelist()
                assert "xl/workbook.xml" in names, f"Missing xl/workbook.xml in zip: {names}"
                wb_xml = zf.read("xl/workbook.xml").decode("utf-8")
                for sheet_name in ("User Summary", "Daily Breakdown", "Module &amp; Route Detail"):
                    assert sheet_name in wb_xml, f"Missing worksheet '{sheet_name}' in xl/workbook.xml"
            return f"Valid 3-sheet .xlsx verified ({len(raw)} bytes, PK zip XML valid)", {"bytes": len(raw)}

        run_case("TC-API-34", "Reports User Hours 3-Sheet Excel Export (.xlsx Zip Check)", "API Contract", tc_api_34)

        # ------------------------------------------------------------------
        # NEGATIVE SECOPS & RBAC MATRIX (TC-SEC-01 .. TC-SEC-10)
        # ------------------------------------------------------------------
        anon_http = requests.Session()
        anon_http.verify = False

        # TC-SEC-01: Anonymous 401 on protected endpoints
        def tc_sec_01() -> Tuple[str, Dict[str, Any]]:
            protected = [
                "/projects",
                "/tours",
                "/reports/user-hours",
                "/reports/user-hours/export",
                "/dashboard/executive-kpis",
                "/auth/users",
            ]
            statuses: Dict[str, int] = {}
            for p in protected:
                r = anon_http.get(f"{api_url}{p}", timeout=15)
                statuses[p] = r.status_code
                assert r.status_code == 401, f"Anonymous GET {p} expected 401, got {r.status_code}"
            return f"All {len(protected)} protected endpoints rejected anonymous access with HTTP 401", {"statuses": statuses}

        run_case("TC-SEC-01", "Unauthenticated Requests Rejected (HTTP 401)", "SecOps & RBAC", tc_sec_01)

        # TC-SEC-02: Identity Header Spoofing Without Bearer Token Blocked (HTTP 401)
        def tc_sec_02() -> Tuple[str, Dict[str, Any]]:
            spoof_hdrs = {
                "X-User-Role": "Administrator",
                "X-User-Email": ADMIN_EMAIL,
                "X-User-Name": "SpoofedAdmin",
            }
            for p in ("/projects", "/reports/user-hours"):
                r = anon_http.get(f"{api_url}{p}", headers=spoof_hdrs, timeout=15)
                assert r.status_code == 401, f"Spoofed header GET {p} expected 401, got {r.status_code}"
            return "Header identity spoofing blocked (HTTP 401) on /projects & /reports/user-hours", {}

        run_case("TC-SEC-02", "Identity Header Spoofing Without JWT Rejected (HTTP 401)", "SecOps & RBAC", tc_sec_02)

        # TC-SEC-03..05: TourAdmin RBAC 403
        def tc_sec_03() -> Tuple[str, Dict[str, Any]]:
            r = ta_http.get(f"{api_url}/reports/user-hours", timeout=15)
            assert r.status_code == 403, f"TourAdmin GET /reports/user-hours expected 403, got {r.status_code}"
            return "TourAdmin JWT blocked from /api/reports/user-hours (HTTP 403)", {"status": r.status_code}

        run_case("TC-SEC-03", "TourAdmin Blocked on /api/reports/user-hours (HTTP 403)", "SecOps & RBAC", tc_sec_03)

        def tc_sec_04() -> Tuple[str, Dict[str, Any]]:
            r = ta_http.get(f"{api_url}/reports/user-hours/export", timeout=15)
            assert r.status_code == 403, f"TourAdmin GET /reports/user-hours/export expected 403, got {r.status_code}"
            return "TourAdmin JWT blocked from /api/reports/user-hours/export (HTTP 403)", {"status": r.status_code}

        run_case("TC-SEC-04", "TourAdmin Blocked on /api/reports/user-hours/export (HTTP 403)", "SecOps & RBAC", tc_sec_04)

        def tc_sec_05() -> Tuple[str, Dict[str, Any]]:
            r = ta_http.get(f"{api_url}/projects/storage-audit", timeout=15)
            assert r.status_code == 403, f"TourAdmin GET /projects/storage-audit expected 403, got {r.status_code}"
            return "TourAdmin JWT blocked from /api/projects/storage-audit (HTTP 403)", {"status": r.status_code}

        run_case("TC-SEC-05", "TourAdmin Blocked on /api/projects/storage-audit (HTTP 403)", "SecOps & RBAC", tc_sec_05)

        # TC-SEC-06..10: Guide RBAC 403
        def tc_sec_06() -> Tuple[str, Dict[str, Any]]:
            r = guide_http.get(f"{api_url}/reports/user-hours", timeout=15)
            assert r.status_code == 403, f"Guide GET /reports/user-hours expected 403, got {r.status_code}"
            return "Guide JWT blocked from /api/reports/user-hours (HTTP 403)", {"status": r.status_code}

        run_case("TC-SEC-06", "Guide Blocked on /api/reports/user-hours (HTTP 403)", "SecOps & RBAC", tc_sec_06)

        def tc_sec_07() -> Tuple[str, Dict[str, Any]]:
            r = guide_http.get(f"{api_url}/reports/user-hours/export", timeout=15)
            assert r.status_code == 403, f"Guide GET /reports/user-hours/export expected 403, got {r.status_code}"
            return "Guide JWT blocked from /api/reports/user-hours/export (HTTP 403)", {"status": r.status_code}

        run_case("TC-SEC-07", "Guide Blocked on /api/reports/user-hours/export (HTTP 403)", "SecOps & RBAC", tc_sec_07)

        def tc_sec_08() -> Tuple[str, Dict[str, Any]]:
            r = guide_http.get(f"{api_url}/dashboard/executive-kpis", timeout=15)
            assert r.status_code == 403, f"Guide GET /dashboard/executive-kpis expected 403, got {r.status_code}"
            return "Guide JWT blocked from /api/dashboard/executive-kpis (HTTP 403)", {"status": r.status_code}

        run_case("TC-SEC-08", "Guide Blocked on /api/dashboard/executive-kpis (HTTP 403)", "SecOps & RBAC", tc_sec_08)

        def tc_sec_09() -> Tuple[str, Dict[str, Any]]:
            r = guide_http.get(f"{api_url}/projects", timeout=15)
            assert r.status_code == 403, f"Guide GET /projects expected 403, got {r.status_code}"
            return "Guide JWT blocked from /api/projects (HTTP 403)", {"status": r.status_code}

        run_case("TC-SEC-09", "Guide Blocked on /api/projects (HTTP 403)", "SecOps & RBAC", tc_sec_09)

        def tc_sec_10() -> Tuple[str, Dict[str, Any]]:
            r = guide_http.get(f"{api_url}/dashboard/analytics", timeout=15)
            assert r.status_code == 403, f"Guide GET /dashboard/analytics expected 403, got {r.status_code}"
            return "Guide JWT blocked from /api/dashboard/analytics (HTTP 403)", {"status": r.status_code}

        run_case("TC-SEC-10", "Guide Blocked on /api/dashboard/analytics (HTTP 403)", "SecOps & RBAC", tc_sec_10)

    finally:
        # Guaranteed cleanup of ephemeral users & LocalDB synthetic telemetry
        if admin_session is not None:
            for uid in ephemeral_user_ids:
                try:
                    delete_ephemeral_user(base_url, admin_session, uid)
                except Exception as ex:
                    print(f"[WARN] Failed deleting ephemeral user #{uid}: {ex}", flush=True)

        def tc_sec_11() -> Tuple[str, Dict[str, Any]]:
            nonlocal cleanup_stats
            cleanup_stats = cleanup_synthetic_telemetry_localdb()
            assert cleanup_stats["remaining_minute_buckets"] == 0, f"Residual qa minute buckets: {cleanup_stats}"
            assert cleanup_stats["remaining_sessions"] == 0, f"Residual qa sessions: {cleanup_stats}"
            assert cleanup_stats["remaining_qa_users"] == 0, f"Residual qa users: {cleanup_stats}"
            return (
                f"Cleaned buckets={cleanup_stats['deleted_minute_buckets']}, "
                f"sessions={cleanup_stats['deleted_sessions']}; 0 residual qa.% rows in UnoErpDb",
                cleanup_stats,
            )

        run_case("TC-SEC-11", "Ephemeral Users & LocalDB Synthetic Telemetry Cleanup", "SecOps & Hygiene", tc_sec_11)

    finished_dt = datetime.now(timezone.utc)
    total_sec = round(time.perf_counter() - t_start, 2)
    passed = sum(1 for c in cases if c.passed)
    failed = sum(1 for c in cases if not c.passed)

    result = PartitionResult(
        partition_id="P1",
        partition_name="API Contract, Invariants & SecOps/RBAC Matrix",
        target_base_url=base_url,
        started_at=started_dt.isoformat(),
        finished_at=finished_dt.isoformat(),
        duration_seconds=total_sec,
        total=len(cases),
        passed=passed,
        failed=failed,
        cases=cases,
        extra={"cleanup": cleanup_stats},
    )
    out_path = output_dir / "partition_01_api_security.json"
    write_json(out_path, result.to_dict())

    print("-" * 90, flush=True)
    print(f"PARTITION 1 SUMMARY: {passed}/{len(cases)} Passed, {failed} Failed in {total_sec}s -> {out_path}", flush=True)
    print("=" * 90, flush=True)
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Partition 1: API & SecOps Matrix")
    parser.add_argument("--base-url", type=str, default=DEFAULT_BASE_URL)
    args = parser.parse_args()
    res = run_partition_01(args.base_url)
    sys.exit(0 if res.failed == 0 else 1)
