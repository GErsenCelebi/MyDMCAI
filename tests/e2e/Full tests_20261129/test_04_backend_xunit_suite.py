"""
Partition 4: Backend xUnit Test Suite (Uno_API.Tests.csproj)
Suite: Full tests_20261129 (UNO ERP 29112026 baseline, commit 7eb5828)

Runs `dotnet test Uno_API.Tests.csproj --no-build --verbosity normal` so it NEVER
rebuilds or touches the live running localhost:8001 Uno_API.dll process while verifying
all 44+ compiled backend unit/integration tests at exact commit 7eb5828.
"""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
import time
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, List

from common import (
    DEFAULT_BASE_URL,
    EVIDENCE_DIR,
    XUNIT_CSPROJ,
    PartitionResult,
    TestCaseResult,
    assert_non_production_target,
    format_badge,
    write_json,
)

PASSED_LINE_RE = re.compile(r"^\s*Passed\s+(.+?)\s+\[(< 1 ms|\d+(?:\.\d+)?\s*(?:ms|s))\]\s*$")
FAILED_LINE_RE = re.compile(r"^\s*Failed\s+(.+?)\s+\[(< 1 ms|\d+(?:\.\d+)?\s*(?:ms|s))\]\s*$")
SUMMARY_TOTAL_RE = re.compile(r"Total tests:\s*(\d+)")
SUMMARY_PASSED_RE = re.compile(r"Passed:\s*(\d+)")
SUMMARY_FAILED_RE = re.compile(r"Failed:\s*(\d+)")
SUMMARY_SKIPPED_RE = re.compile(r"Skipped:\s*(\d+)")


def _parse_duration_ms(raw: str) -> float:
    s = raw.strip()
    if s.startswith("<"):
        return 0.5
    if s.endswith("ms"):
        return float(s[:-2].strip())
    if s.endswith("s"):
        return round(float(s[:-1].strip()) * 1000.0, 2)
    return 0.0


def run_partition_04(base_url: str = DEFAULT_BASE_URL, output_dir: Path = EVIDENCE_DIR) -> PartitionResult:
    base_url = assert_non_production_target(base_url)
    started_dt = datetime.now(timezone.utc)
    t_start = time.perf_counter()

    print("=" * 90, flush=True)
    print("PARTITION 4: BACKEND XUNIT SUITE (dotnet test --no-build --verbosity normal)", flush=True)
    print(f"Project         : {XUNIT_CSPROJ}", flush=True)
    print("=" * 90, flush=True)

    csproj_path = Path(XUNIT_CSPROJ)
    if not csproj_path.exists():
        raise FileNotFoundError(f"xUnit test project not found: {XUNIT_CSPROJ}")

    cmd = ["dotnet", "test", str(csproj_path), "--no-build", "--verbosity", "normal"]
    proc = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=180)
    combined = (proc.stdout or "") + "\n" + (proc.stderr or "")

    cases: List[TestCaseResult] = []
    idx = 0
    for line in combined.splitlines():
        m_pass = PASSED_LINE_RE.match(line)
        if m_pass:
            idx += 1
            tname, dur_str = m_pass.group(1).strip(), m_pass.group(2)
            dur_ms = _parse_duration_ms(dur_str)
            tid = f"TC-UNIT-{idx:02d}"
            cases.append(
                TestCaseResult(
                    test_id=tid,
                    name=tname,
                    category="Backend xUnit",
                    passed=True,
                    duration_ms=dur_ms,
                    details=f"Passed [{dur_str}]",
                )
            )
            print(f"{format_badge(True)} | {tid:<10} | {dur_ms:>7.1f} ms | {tname}", flush=True)
            continue

        m_fail = FAILED_LINE_RE.match(line)
        if m_fail:
            idx += 1
            tname, dur_str = m_fail.group(1).strip(), m_fail.group(2)
            dur_ms = _parse_duration_ms(dur_str)
            tid = f"TC-UNIT-{idx:02d}"
            cases.append(
                TestCaseResult(
                    test_id=tid,
                    name=tname,
                    category="Backend xUnit",
                    passed=False,
                    duration_ms=dur_ms,
                    error=f"xUnit test failed [{dur_str}]",
                )
            )
            print(f"{format_badge(False)} | {tid:<10} | {dur_ms:>7.1f} ms | {tname}", flush=True)

    m_tot = SUMMARY_TOTAL_RE.search(combined)
    m_pas = SUMMARY_PASSED_RE.search(combined)
    m_fai = SUMMARY_FAILED_RE.search(combined)
    m_ski = SUMMARY_SKIPPED_RE.search(combined)

    summary_total = int(m_tot.group(1)) if m_tot else len(cases)
    summary_passed = int(m_pas.group(1)) if m_pas else sum(1 for c in cases if c.passed)
    summary_failed = int(m_fai.group(1)) if m_fai else sum(1 for c in cases if not c.passed)
    summary_skipped = int(m_ski.group(1)) if m_ski else 0

    if proc.returncode != 0 or summary_failed > 0 or summary_total == 0:
        if len(cases) == 0:
            cases.append(
                TestCaseResult(
                    test_id="TC-UNIT-00",
                    name="dotnet test execution",
                    category="Backend xUnit",
                    passed=False,
                    duration_ms=round((time.perf_counter() - t_start) * 1000, 2),
                    error=f"dotnet test failed (rc={proc.returncode}): {combined[-1000:]}",
                )
            )

    finished_dt = datetime.now(timezone.utc)
    total_sec = round(time.perf_counter() - t_start, 2)
    passed_cnt = sum(1 for c in cases if c.passed)
    failed_cnt = sum(1 for c in cases if not c.passed)
    if proc.returncode != 0 and failed_cnt == 0:
        failed_cnt = 1

    extra: Dict[str, Any] = {
        "command": " ".join(cmd),
        "exit_code": proc.returncode,
        "dotnet_summary_total": summary_total,
        "dotnet_summary_passed": summary_passed,
        "dotnet_summary_failed": summary_failed,
        "dotnet_summary_skipped": summary_skipped,
    }

    result = PartitionResult(
        partition_id="P4",
        partition_name="Backend xUnit Suite (Uno_API.Tests)",
        target_base_url=base_url,
        started_at=started_dt.isoformat(),
        finished_at=finished_dt.isoformat(),
        duration_seconds=total_sec,
        total=len(cases),
        passed=passed_cnt,
        failed=failed_cnt,
        cases=cases,
        extra=extra,
    )
    out_path = output_dir / "partition_04_backend_xunit.json"
    write_json(out_path, result.to_dict())

    print("-" * 90, flush=True)
    print(
        f"PARTITION 4 SUMMARY: {passed_cnt}/{len(cases)} Passed, {failed_cnt} Failed "
        f"(dotnet rc={proc.returncode}, total={summary_total}, skipped={summary_skipped}) in {total_sec}s -> {out_path}",
        flush=True,
    )
    print("=" * 90, flush=True)
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Partition 4: Backend xUnit Suite")
    parser.add_argument("--base-url", type=str, default=DEFAULT_BASE_URL)
    args = parser.parse_args()
    res = run_partition_04(args.base_url)
    sys.exit(0 if res.failed == 0 else 1)
