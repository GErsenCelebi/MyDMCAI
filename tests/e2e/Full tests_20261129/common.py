"""
Shared strongly-typed utilities for UNO ERP Baseline Test Suite ("Full tests_20261129").
Target: EXCLUSIVELY http://localhost:8001 (hard-blocked from ever touching Production uno-dmc.cz).
"""

from __future__ import annotations

import hashlib
import json
import os
import subprocess
import sys
import urllib.parse
from dataclasses import asdict, dataclass, field
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

import requests
import urllib3

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")
if hasattr(sys.stderr, "reconfigure"):
    sys.stderr.reconfigure(encoding="utf-8")

urllib3.disable_warnings(urllib3.exceptions.InsecureRequestWarning)

SUITE_DIR: Path = Path(__file__).resolve().parent
EVIDENCE_DIR: Path = SUITE_DIR / "evidence"
SCREENSHOTS_DIR: Path = EVIDENCE_DIR / "screenshots"

DEFAULT_BASE_URL: str = "http://localhost:8001"
CHROME_PATH: str = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
XUNIT_CSPROJ: str = r"C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API.Tests\Uno_API.Tests.csproj"

ADMIN_EMAIL: str = "gersencelebi@gmail.com"
ADMIN_PASSWORD: str = "FenerliErsen@1907"
MANAGER_EMAIL: str = "deniz.evren@uno-dmc.cz"
MANAGER_PASSWORD: str = "FenerliDeniz@1907"

PRODUCTION_HOST_BLOCKLIST: Tuple[str, ...] = ("uno-dmc.cz",)

LOCALDB_SERVER: str = r"(localdb)\MSSQLLocalDB"
LOCALDB_NAME: str = "UnoErpDb"


@dataclass
class AuthSession:
    email: str
    name: str
    role: str
    token: str
    user_id: Optional[int] = None
    guide_id: Optional[int] = None

    def to_headers(self, include_content_type: bool = True) -> Dict[str, str]:
        headers: Dict[str, str] = {
            "Authorization": f"Bearer {self.token}",
            "X-Auth-Token": self.token,
            "X-User-Email": self.email,
            "X-User-Role": self.role,
            "X-User-Name": urllib.parse.quote(self.name, safe=""),
        }
        if include_content_type:
            headers["Content-Type"] = "application/json"
        return headers

    def to_browser_session_dict(self) -> Dict[str, Any]:
        payload: Dict[str, Any] = {
            "email": self.email,
            "name": self.name,
            "role": self.role,
            "token": self.token,
            "loginTime": datetime.now(timezone.utc).isoformat(),
        }
        if self.user_id is not None:
            payload["id"] = self.user_id
        if self.guide_id is not None:
            payload["guideId"] = self.guide_id
        return payload

    def to_browser_session_json(self) -> str:
        return json.dumps(self.to_browser_session_dict())


@dataclass
class ScreenshotEvidence:
    filename: str
    path: str
    description: str
    sha256: str
    bytes: int
    captured_at: str


@dataclass
class TestCaseResult:
    test_id: str
    name: str
    category: str
    passed: bool
    duration_ms: float
    details: str = ""
    error: Optional[str] = None
    screenshot: Optional[str] = None
    metadata: Dict[str, Any] = field(default_factory=dict)


@dataclass
class PartitionResult:
    partition_id: str
    partition_name: str
    target_base_url: str
    started_at: str
    finished_at: str
    duration_seconds: float
    total: int
    passed: int
    failed: int
    cases: List[TestCaseResult] = field(default_factory=list)
    screenshots: List[ScreenshotEvidence] = field(default_factory=list)
    extra: Dict[str, Any] = field(default_factory=dict)

    def to_dict(self) -> Dict[str, Any]:
        return asdict(self)


def assert_non_production_target(base_url: str) -> str:
    cleaned = base_url.strip().rstrip("/")
    parsed = urllib.parse.urlparse(cleaned)
    host = (parsed.hostname or "").lower()
    for blocked in PRODUCTION_HOST_BLOCKLIST:
        if blocked in host or blocked in cleaned.lower():
            raise RuntimeError(
                f"SAFETY BLOCK: Refusing to execute baseline tests against Production target '{base_url}'. "
                f"Target MUST be local (e.g. {DEFAULT_BASE_URL})."
            )
    if host not in ("localhost", "127.0.0.1"):
        raise RuntimeError(
            f"SAFETY BLOCK: Host '{host}' is not localhost/127.0.0.1. "
            f"Baseline suite is strictly locked to local test server ({DEFAULT_BASE_URL})."
        )
    return cleaned


def login_api(base_url: str, email: str, password: str, timeout: int = 15) -> AuthSession:
    base_url = assert_non_production_target(base_url)
    resp = requests.post(
        f"{base_url}/api/auth/login",
        json={"email": email, "password": password},
        timeout=timeout,
        verify=False,
    )
    if resp.status_code != 200:
        raise AssertionError(
            f"Login failed for {email} at {base_url}/api/auth/login: HTTP {resp.status_code} -> {resp.text[:300]}"
        )
    data = resp.json()
    user = data.get("user") or {}
    token = str(data.get("token") or user.get("token") or "")
    if not token:
        raise AssertionError(f"Login for {email} returned empty token payload: {data}")
    return AuthSession(
        email=str(user.get("email") or email),
        name=str(user.get("name") or email),
        role=str(user.get("role") or ""),
        token=token,
        user_id=user.get("id"),
        guide_id=user.get("guideId"),
    )


def create_ephemeral_user(
    base_url: str,
    admin_session: AuthSession,
    email: str,
    name: str,
    role: str,
    password: str,
) -> int:
    base_url = assert_non_production_target(base_url)
    resp = requests.post(
        f"{base_url}/api/Auth/users",
        headers=admin_session.to_headers(),
        json={
            "email": email,
            "name": name,
            "role": role,
            "password": password,
            "isActive": True,
        },
        timeout=15,
        verify=False,
    )
    if resp.status_code not in (200, 201):
        raise AssertionError(
            f"Failed creating ephemeral {role} user '{email}': HTTP {resp.status_code} -> {resp.text[:300]}"
        )
    body = resp.json()
    return int(body["id"])


def delete_ephemeral_user(base_url: str, admin_session: AuthSession, user_id: int) -> bool:
    base_url = assert_non_production_target(base_url)
    resp = requests.delete(
        f"{base_url}/api/Auth/users/{user_id}",
        headers=admin_session.to_headers(),
        timeout=15,
        verify=False,
    )
    return resp.status_code in (200, 204, 404)


def cleanup_synthetic_telemetry_localdb() -> Dict[str, Any]:
    """
    Removes synthetic QA telemetry rows (qa.%@uno-dmc.cz and qa-fulltest-%) from local LocalDB UnoErpDb,
    and verifies zero residual synthetic rows remain.
    """
    sql = (
        "SET NOCOUNT ON; "
        "DELETE FROM UserActivityMinuteBuckets WHERE LOWER(UserEmail) LIKE 'qa.%@uno-dmc.cz' OR SessionKey LIKE 'qa-fulltest-%'; "
        "DECLARE @deletedBuckets INT = @@ROWCOUNT; "
        "DELETE FROM UserActivitySessions WHERE LOWER(UserEmail) LIKE 'qa.%@uno-dmc.cz' OR SessionKey LIKE 'qa-fulltest-%'; "
        "DECLARE @deletedSessions INT = @@ROWCOUNT; "
        "DECLARE @remBuckets INT = (SELECT COUNT(*) FROM UserActivityMinuteBuckets WHERE LOWER(UserEmail) LIKE 'qa.%@uno-dmc.cz' OR SessionKey LIKE 'qa-fulltest-%'); "
        "DECLARE @remSessions INT = (SELECT COUNT(*) FROM UserActivitySessions WHERE LOWER(UserEmail) LIKE 'qa.%@uno-dmc.cz' OR SessionKey LIKE 'qa-fulltest-%'); "
        "DECLARE @remUsers INT = (SELECT COUNT(*) FROM Users WHERE LOWER(Email) LIKE 'qa.%@uno-dmc.cz'); "
        "SELECT CONCAT(@deletedBuckets, ',', @deletedSessions, ',', @remBuckets, ',', @remSessions, ',', @remUsers);"
    )
    proc = subprocess.run(
        [
            "sqlcmd",
            "-S",
            LOCALDB_SERVER,
            "-d",
            LOCALDB_NAME,
            "-h",
            "-1",
            "-W",
            "-Q",
            sql,
        ],
        capture_output=True,
        text=True,
        timeout=25,
    )
    if proc.returncode != 0:
        raise RuntimeError(
            f"LocalDB synthetic telemetry cleanup failed (rc={proc.returncode}): {proc.stdout} {proc.stderr}"
        )
    lines = [ln.strip() for ln in proc.stdout.splitlines() if ln.strip() and "," in ln]
    if not lines:
        raise RuntimeError(f"Unexpected sqlcmd output during cleanup: {proc.stdout!r}")
    parts = [int(x) for x in lines[-1].split(",")]
    return {
        "deleted_minute_buckets": parts[0],
        "deleted_sessions": parts[1],
        "remaining_minute_buckets": parts[2],
        "remaining_sessions": parts[3],
        "remaining_qa_users": parts[4],
    }


def sha256_file(path: Path | str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def capture_screenshot(
    page: Any,
    screenshots_dir: Path,
    filename: str,
    description: str,
    full_page: bool = False,
) -> ScreenshotEvidence:
    screenshots_dir.mkdir(parents=True, exist_ok=True)
    target = screenshots_dir / filename
    page.screenshot(path=str(target), full_page=full_page)
    size = target.stat().st_size
    digest = sha256_file(target)
    return ScreenshotEvidence(
        filename=filename,
        path=str(target),
        description=description,
        sha256=digest,
        bytes=size,
        captured_at=datetime.now(timezone.utc).isoformat(),
    )


def write_json(path: Path, payload: Dict[str, Any]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    serialized = json.dumps(payload, indent=2, ensure_ascii=False)
    if not serialized or serialized.strip() in ("{}", "[]"):
        raise RuntimeError(f"Refusing to write empty JSON evidence file: {path}")
    path.write_text(serialized, encoding="utf-8")


def format_badge(passed: bool) -> str:
    return "[PASS]" if passed else "[FAIL]"
