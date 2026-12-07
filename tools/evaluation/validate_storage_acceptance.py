#!/usr/bin/env python3
"""Validate DPAPI/SQLite migration and backup-restore acceptance evidence on Windows."""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path, PurePosixPath

COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
RUN_ID = re.compile(r"^[a-z0-9][a-z0-9-]{2,63}$")
REQUIRED_TESTS = {
    "legacyJsonMigration",
    "preserveOriginalLegacySnapshot",
    "migrationMarkerWrittenAfterCommit",
    "invalidLegacyFileFailsClosed",
    "sqliteIntegrityCheck",
    "dpapiRecordCiphertextOnly",
    "differentWindowsAccountCannotDecrypt",
    "backupRestoreRoundTrip",
    "partialFailureRecovery",
    "explicitDeleteRemovesLegacyArtifacts",
    "sameProfileReopenAfterRestart",
}
EVIDENCE_EXTENSIONS = {".png", ".txt", ".csv", ".json"}


def validate_evidence(raw_path: object, root: Path) -> str | None:
    if not isinstance(raw_path, str) or not raw_path.strip() or "\\" in raw_path:
        return "Evidence must be a non-empty relative path using forward slashes."
    relative = PurePosixPath(raw_path)
    if relative.is_absolute() or ".." in relative.parts or "." in relative.parts:
        return "Evidence must remain inside evidence/."
    if not relative.parts or relative.parts[0] != "evidence":
        return "Evidence must be beneath evidence/."
    if Path(relative.name).suffix.lower() not in EVIDENCE_EXTENSIONS:
        return "Evidence must be PNG, TXT, CSV, or JSON."
    evidence_root = root / "evidence"
    if evidence_root.is_symlink():
        return "evidence/ must not be a symlink."
    current = root
    for part in relative.parts:
        current = current / part
        if current.is_symlink():
            return "Evidence paths must not pass through symlinks."
    try:
        base = evidence_root.resolve(strict=True)
        target = root.joinpath(*relative.parts).resolve(strict=True)
    except OSError:
        return f"Evidence file is missing or unreadable: {relative.name}."
    if not target.is_relative_to(base) or not target.is_file() or target.stat().st_size <= 0:
        return f"Evidence file is empty or outside evidence/: {relative.name}."
    return None


def validate_report(payload: object, report_path: Path) -> list[str]:
    errors: list[str] = []
    if not isinstance(payload, dict):
        return ["Storage acceptance report root must be an object."]
    expected = {
        "schemaVersion", "appCommit", "windowsVersion", "runId",
        "testAccountIsolationConfirmed", "tests", "evidence",
    }
    if set(payload) != expected:
        errors.append("Report must contain exactly the documented storage acceptance fields.")
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    if not isinstance(payload.get("appCommit"), str) or not COMMIT_SHA.fullmatch(payload["appCommit"]):
        errors.append("appCommit must be a full 40-character Git commit SHA.")
    if not isinstance(payload.get("windowsVersion"), str) or not payload["windowsVersion"].strip():
        errors.append("windowsVersion is required.")
    if not isinstance(payload.get("runId"), str) or not RUN_ID.fullmatch(payload["runId"]):
        errors.append("runId must be a lowercase pseudonymous slug.")
    if payload.get("testAccountIsolationConfirmed") is not True:
        errors.append("testAccountIsolationConfirmed must be true; verify using a separate test Windows account.")

    tests = payload.get("tests")
    if not isinstance(tests, dict) or set(tests) != REQUIRED_TESTS:
        errors.append("tests must contain exactly the required DPAPI/SQLite acceptance checks.")
        tests = {}
    for test_name in sorted(REQUIRED_TESTS):
        if tests.get(test_name) != "PASS":
            errors.append(f"{test_name} must be PASS; NOT TESTED/FAIL does not close this gate.")

    evidence = payload.get("evidence")
    if not isinstance(evidence, list) or not evidence:
        errors.append("At least one local evidence file is required.")
    else:
        root = report_path.parent.resolve()
        for item in evidence:
            error = validate_evidence(item, root)
            if error:
                errors.append(f"Evidence: {error}")

    # The schema intentionally excludes usernames, profile paths, database bytes,
    # plaintext records, DPAPI blobs, and exported memory/diagnostic content.
    return errors


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="Path to storage-migration-acceptance.json.")
    args = parser.parse_args(argv)
    if args.report.is_symlink():
        print("Storage acceptance report must not be a symlink.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.report.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read storage acceptance report: {error}", file=sys.stderr)
        return 2
    errors = validate_report(payload, args.report)
    if errors:
        for error in errors:
            print(f"STORAGE GATE: {error}", file=sys.stderr)
        return 2
    print("PASS: DPAPI/SQLite migration acceptance bundle is complete.")
    print("The validator checks evidence structure only; run the tests on real separate Windows accounts.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
