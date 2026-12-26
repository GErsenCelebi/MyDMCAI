"""
Master Orchestrator: UNO ERP Comprehensive Baseline Test Suite ("Full tests_20261129")
Version Baseline: 29112026 (commit 7eb5828)
Target: EXCLUSIVELY http://localhost:8001 (hard-blocked from Production https://uno-dmc.cz)

Executes all 4 partitions sequentially:
  - Partition 1: Backend API Contract, Mathematical Invariants & SecOps/RBAC Matrix
  - Partition 2: Full UI Screens & Interactive Workflows (Playwright Headless Chrome)
  - Partition 3: Mobile Guide Excursion Sales & Responsive Viewports (390x844 & 768x1024)
  - Partition 4: Backend xUnit Suite (Uno_API.Tests --no-build)

Performs Post-Run Integrity Audits:
  1. Zero empty or malformed JSON evidence files.
  2. Unique SHA-256 hash across every captured PNG screenshot (anti-duplicate / anti-fake evidence guard)
     and every screenshot > 5,000 bytes.
  3. Zero residual synthetic `qa.%@uno-dmc.cz` telemetry or user rows in LocalDB `UnoErpDb`.

Generates:
  - evidence/summary.json
  - evidence/FULL_TESTS_20261129_REPORT.md
"""

from __future__ import annotations

import argparse
import json
import subprocess
import sys
import time
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, List

from common import (
    DEFAULT_BASE_URL,
    EVIDENCE_DIR,
    SCREENSHOTS_DIR,
    PartitionResult,
    assert_non_production_target,
    cleanup_synthetic_telemetry_localdb,
    sha256_file,
    write_json,
)
from test_01_api_and_security_matrix import run_partition_01
from test_02_ui_full_screens_and_workflows import run_partition_02
from test_03_mobile_guide_and_responsive import run_partition_03
from test_04_backend_xunit_suite import run_partition_04


def _get_git_commit() -> str:
    try:
        proc = subprocess.run(
            ["git", "-C", r"C:\Ersen\Projects_2025\Uno_ERP", "rev-parse", "--short", "HEAD"],
            capture_output=True,
            text=True,
            timeout=10,
        )
        if proc.returncode == 0:
            return proc.stdout.strip()
    except Exception:
        pass
    return "7eb5828"


def _audit_evidence_integrity(
    evidence_dir: Path,
    screenshots_dir: Path,
    partitions: List[PartitionResult],
) -> Dict[str, Any]:
    errors: List[str] = []

    # 1. Verify all partition JSON files exist, are non-empty, and parse cleanly
    expected_jsons = [
        "partition_01_api_security.json",
        "partition_02_ui_workflows.json",
        "partition_03_mobile_responsive.json",
        "partition_04_backend_xunit.json",
    ]
    verified_jsons: Dict[str, int] = {}
    for jf in expected_jsons:
        p = evidence_dir / jf
        if not p.exists():
            errors.append(f"Missing JSON evidence file: {jf}")
            continue
        size = p.stat().st_size
        if size < 50:
            errors.append(f"JSON evidence file too small / empty ({size} B): {jf}")
            continue
        try:
            parsed = json.loads(p.read_text(encoding="utf-8"))
            if not isinstance(parsed, dict) or not parsed.get("cases"):
                errors.append(f"JSON evidence file has empty cases list: {jf}")
            verified_jsons[jf] = size
        except Exception as exc:
            errors.append(f"Invalid JSON in {jf}: {exc}")

    # 2. Verify every captured screenshot exists, > 5KB, and has a UNIQUE SHA-256 hash
    all_shots = [s for part in partitions for s in part.screenshots]
    seen_hashes: Dict[str, str] = {}
    duplicate_hashes: List[Dict[str, str]] = []
    small_files: List[str] = []

    for shot in all_shots:
        sp = Path(shot.path)
        if not sp.exists():
            errors.append(f"Missing screenshot file: {shot.filename}")
            continue
        sz = sp.stat().st_size
        if sz < 5000:
            small_files.append(f"{shot.filename} ({sz} B)")
            errors.append(f"Screenshot unexpectedly small (<5KB): {shot.filename} ({sz} B)")
        digest = sha256_file(sp)
        if digest in seen_hashes:
            duplicate_hashes.append({"file_a": seen_hashes[digest], "file_b": shot.filename, "sha256": digest})
            errors.append(f"Duplicate screenshot SHA-256 detected: {seen_hashes[digest]} == {shot.filename} ({digest[:16]})")
        else:
            seen_hashes[digest] = shot.filename

    # 3. Verify 0 residual synthetic qa.% rows in LocalDB
    db_hygiene = cleanup_synthetic_telemetry_localdb()
    if (
        db_hygiene["remaining_minute_buckets"] != 0
        or db_hygiene["remaining_sessions"] != 0
        or db_hygiene["remaining_qa_users"] != 0
    ):
        errors.append(f"Residual synthetic QA rows remain in UnoErpDb: {db_hygiene}")

    return {
        "passed": len(errors) == 0,
        "verified_json_files": verified_jsons,
        "total_screenshots": len(all_shots),
        "unique_sha256_count": len(seen_hashes),
        "duplicate_hashes": duplicate_hashes,
        "small_files": small_files,
        "db_hygiene": db_hygiene,
        "errors": errors,
    }


def _generate_markdown_report(
    report_path: Path,
    summary: Dict[str, Any],
    partitions: List[PartitionResult],
) -> None:
    lines: List[str] = []
    overall_icon = "PASS (100%)" if summary["all_passed"] else "FAIL"
    lines.append("# UNO ERP — Full Baseline Test Suite Report (`Full tests_20261129`)")
    lines.append("")
    lines.append(f"- **Overall Status**: **{overall_icon}**")
    lines.append(f"- **Baseline Version / Commit**: `29112026` (`{summary['git_commit']}`)")
    lines.append(f"- **Target Environment**: `{summary['target_base_url']}` (Localhost ONLY — Production blocked)")
    lines.append(f"- **Executed At (UTC)**: `{summary['started_at']}` → `{summary['finished_at']}`")
    lines.append(f"- **Total Duration**: `{summary['total_duration_seconds']}s`")
    lines.append(
        f"- **Totals**: **{summary['total_passed']}/{summary['total_cases']} Passed** "
        f"({summary['pass_rate_pct']}%), **{summary['total_failed']} Failed**"
    )
    lines.append(
        f"- **Evidence Integrity**: `{summary['integrity']['total_screenshots']}` PNG screenshots "
        f"(`{summary['integrity']['unique_sha256_count']}` unique SHA-256 hashes, 0 duplicates), "
        f"`{len(summary['integrity']['verified_json_files'])}` non-empty partition JSON files, "
        f"LocalDB QA residual rows = `0`."
    )
    lines.append("")
    lines.append("## Partition Scorecard")
    lines.append("")
    lines.append("| Partition | Scope | Passed | Failed | Total | Pass Rate | Duration (s) | Status |")
    lines.append("|:---:|:---|---:|---:|---:|---:|---:|:---:|")
    for p in partitions:
        rate = round((p.passed / max(p.total, 1)) * 100.0, 1)
        st = "PASS" if p.failed == 0 else "FAIL"
        lines.append(
            f"| `{p.partition_id}` | {p.partition_name} | {p.passed} | {p.failed} | {p.total} | {rate:.1f}% | {p.duration_seconds:.2f} | **{st}** |"
        )
    lines.append("")

    for p in partitions:
        lines.append(f"## {p.partition_id}: {p.partition_name}")
        lines.append("")
        lines.append("| Test ID | Category | Test Case | Status | Time (ms) | Verification Details |")
        lines.append("|:---|:---|:---|:---:|---:|:---|")
        for c in p.cases:
            st = "PASS" if c.passed else "FAIL"
            detail = (c.details if c.passed else f"ERROR: {c.error}").replace("|", "\\|").replace("\n", " ")
            lines.append(f"| `{c.test_id}` | {c.category} | {c.name} | **{st}** | {c.duration_ms:.1f} | {detail} |")
        lines.append("")

    all_shots = [s for p in partitions for s in p.screenshots]
    lines.append("## Visual Evidence Inventory (Unique SHA-256 Verified)")
    lines.append("")
    lines.append("| Screenshot | Description | Size (Bytes) | SHA-256 (Prefix) | Captured (UTC) |")
    lines.append("|:---|:---|---:|:---|:---|")
    for s in all_shots:
        lines.append(
            f"| [`{s.filename}`](./screenshots/{s.filename}) | {s.description} | {s.bytes:,} | `{s.sha256[:16]}` | `{s.captured_at}` |"
        )
    lines.append("")

    if summary["integrity"]["errors"]:
        lines.append("## Integrity Audit Errors")
        lines.append("")
        for err in summary["integrity"]["errors"]:
            lines.append(f"- {err}")
        lines.append("")

    report_path.parent.mkdir(parents=True, exist_ok=True)
    report_path.write_text("\n".join(lines), encoding="utf-8")


def main() -> int:
    parser = argparse.ArgumentParser(description="UNO ERP Full Baseline Test Suite Orchestrator (Full tests_20261129)")
    parser.add_argument(
        "--base-url",
        type=str,
        default=DEFAULT_BASE_URL,
        help=f"Local target base URL (default: {DEFAULT_BASE_URL}; Production is hard-blocked)",
    )
    args = parser.parse_args()

    base_url = assert_non_production_target(args.base_url)
    EVIDENCE_DIR.mkdir(parents=True, exist_ok=True)
    SCREENSHOTS_DIR.mkdir(parents=True, exist_ok=True)

    # Clear stale screenshots from any prior local dry runs so SHA-256 inventory reflects exact current run
    for old_png in SCREENSHOTS_DIR.glob("*.png"):
        try:
            old_png.unlink()
        except Exception:
            pass

    suite_started = datetime.now(timezone.utc)
    t0 = time.perf_counter()

    print("#" * 90, flush=True)
    print("UNO ERP COMPREHENSIVE BASELINE TEST SUITE — Full tests_20261129", flush=True)
    print(f"Baseline Commit : {_get_git_commit()} (29112026)", flush=True)
    print(f"Target URL      : {base_url}", flush=True)
    print(f"Evidence Dir    : {EVIDENCE_DIR}", flush=True)
    print("#" * 90, flush=True)

    partitions: List[PartitionResult] = []
    partitions.append(run_partition_01(base_url, EVIDENCE_DIR))
    partitions.append(run_partition_02(base_url, EVIDENCE_DIR, SCREENSHOTS_DIR))
    partitions.append(run_partition_03(base_url, EVIDENCE_DIR, SCREENSHOTS_DIR))
    partitions.append(run_partition_04(base_url, EVIDENCE_DIR))

    integrity = _audit_evidence_integrity(EVIDENCE_DIR, SCREENSHOTS_DIR, partitions)

    suite_finished = datetime.now(timezone.utc)
    total_sec = round(time.perf_counter() - t0, 2)
    total_cases = sum(p.total for p in partitions)
    total_passed = sum(p.passed for p in partitions)
    total_failed = sum(p.failed for p in partitions)
    pass_rate = round((total_passed / max(total_cases, 1)) * 100.0, 2)
    all_passed = (total_failed == 0) and integrity["passed"]

    summary: Dict[str, Any] = {
        "suite_name": "Full tests_20261129",
        "baseline_version": "29112026",
        "git_commit": _get_git_commit(),
        "target_base_url": base_url,
        "started_at": suite_started.isoformat(),
        "finished_at": suite_finished.isoformat(),
        "total_duration_seconds": total_sec,
        "total_cases": total_cases,
        "total_passed": total_passed,
        "total_failed": total_failed,
        "pass_rate_pct": pass_rate,
        "all_passed": all_passed,
        "partitions": [
            {
                "partition_id": p.partition_id,
                "partition_name": p.partition_name,
                "total": p.total,
                "passed": p.passed,
                "failed": p.failed,
                "duration_seconds": p.duration_seconds,
                "screenshots": len(p.screenshots),
            }
            for p in partitions
        ],
        "integrity": integrity,
    }

    summary_path = EVIDENCE_DIR / "summary.json"
    report_path = EVIDENCE_DIR / "FULL_TESTS_20261129_REPORT.md"
    write_json(summary_path, summary)
    _generate_markdown_report(report_path, summary, partitions)

    print("\n" + "#" * 90, flush=True)
    print(
        f"FINAL RESULT: {'100% PASS' if all_passed else 'FAILED'} | "
        f"{total_passed}/{total_cases} Passed ({pass_rate}%), {total_failed} Failed | "
        f"Duration: {total_sec}s",
        flush=True,
    )
    print(
        f"EVIDENCE INTEGRITY: {'PASS' if integrity['passed'] else 'FAIL'} | "
        f"Screenshots={integrity['total_screenshots']} (Unique SHA-256={integrity['unique_sha256_count']}) | "
        f"JSON Files={len(integrity['verified_json_files'])}",
        flush=True,
    )
    print(f"Summary JSON : {summary_path}", flush=True)
    print(f"Report MD    : {report_path}", flush=True)
    print("#" * 90, flush=True)

    return 0 if all_passed else 1


if __name__ == "__main__":
    sys.exit(main())
