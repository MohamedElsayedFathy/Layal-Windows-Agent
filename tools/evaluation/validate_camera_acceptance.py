#!/usr/bin/env python3
"""Validate manual hardware acceptance evidence for Layal camera recording and ONVIF."""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path, PurePosixPath

COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
RUN_ID = re.compile(r"^[a-z0-9][a-z0-9-]{2,63}$")
BASE_TESTS = {
    "cameraOpens",
    "cameraCloses",
    "consentDeniedStopsCapture",
    "consentGrantedLocalRecording",
    "recordingPlaybackCodec",
    "clipDurationLimit",
    "clipSizeLimit",
    "totalStorageLimit",
    "privacyShieldStops",
    "manualExportDelete",
    "noCredentialPersistence",
    "noNetworkUpload",
}
ONVIF_TESTS = {"invalidCredentialsRejected", "streamClosedAfterConsentRevoked"}
ALLOWED_EVIDENCE_EXTENSIONS = {".png", ".txt", ".csv", ".json"}


def validate_evidence(raw_path: object, root: Path) -> str | None:
    if not isinstance(raw_path, str) or not raw_path:
        return "Evidence path must be a non-empty relative path."
    if "\\" in raw_path:
        return "Evidence paths must use forward slashes."
    relative = PurePosixPath(raw_path)
    if relative.is_absolute() or ".." in relative.parts or "." in relative.parts:
        return "Evidence path must remain inside evidence/."
    if not relative.parts or relative.parts[0] != "evidence":
        return "Evidence files must be beneath evidence/."
    if Path(relative.name).suffix.lower() not in ALLOWED_EVIDENCE_EXTENSIONS:
        return "Evidence type must be PNG, TXT, CSV, or JSON."
    evidence_root = root / "evidence"
    if evidence_root.is_symlink():
        return "evidence/ must not be a symlink."
    current = root
    for part in relative.parts:
        current = current / part
        if current.is_symlink():
            return "Evidence paths must not pass through symlinks."
    try:
        resolved_root = evidence_root.resolve(strict=True)
        resolved = (root.joinpath(*relative.parts)).resolve(strict=True)
    except OSError:
        return f"Evidence file is missing or unreadable: {relative.name}."
    if not resolved.is_relative_to(resolved_root) or not resolved.is_file() or resolved.stat().st_size <= 0:
        return f"Evidence file is empty or outside evidence/: {relative.name}."
    return None


def validate_report(payload: object, report_path: Path) -> list[str]:
    errors: list[str] = []
    if not isinstance(payload, dict):
        return ["The camera acceptance report root must be an object."]

    required_root = {
        "schemaVersion", "appCommit", "windowsVersion", "runId",
        "cameraKind", "authorizationConfirmed", "tests", "evidence"
    }
    if set(payload) != required_root:
        errors.append("Report must contain exactly the documented camera acceptance fields.")
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    if not isinstance(payload.get("appCommit"), str) or not COMMIT_SHA.fullmatch(payload["appCommit"]):
        errors.append("appCommit must be a full 40-character commit SHA.")
    if not isinstance(payload.get("windowsVersion"), str) or not payload["windowsVersion"].strip():
        errors.append("windowsVersion is required.")
    if not isinstance(payload.get("runId"), str) or not RUN_ID.fullmatch(payload["runId"]):
        errors.append("runId must be a lowercase pseudonymous slug.")
    kind = payload.get("cameraKind")
    if not isinstance(kind, str) or kind not in {"usb", "onvif"}:
        errors.append("cameraKind must be usb or onvif.")
    if payload.get("authorizationConfirmed") is not True:
        errors.append("authorizationConfirmed must be true for hardware owned by or explicitly authorized to the tester.")

    tests = payload.get("tests")
    if not isinstance(tests, dict):
        errors.append("tests must be an object.")
        tests = {}
    expected_tests = BASE_TESTS | (ONVIF_TESTS if kind == "onvif" else set())
    if set(tests) != expected_tests:
        errors.append("tests must contain exactly the required checks for the selected cameraKind.")
    for test_name in sorted(expected_tests):
        if tests.get(test_name) != "PASS":
            errors.append(f"{test_name} must be PASS; NOT TESTED/FAIL/NOT APPLICABLE do not close the camera gate.")

    evidence = payload.get("evidence")
    if not isinstance(evidence, list) or not evidence:
        errors.append("At least one local evidence file is required.")
    else:
        root = report_path.parent.resolve()
        for item in evidence:
            error = validate_evidence(item, root)
            if error:
                errors.append(f"Evidence: {error}")

    # The strict schema deliberately has no fields for IP addresses, RTSP URLs,
    # usernames, passwords, certificate secrets, or recordings.
    return errors


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="Path to camera-hardware-acceptance.json.")
    args = parser.parse_args(argv)
    if args.report.is_symlink():
        print("Camera acceptance report must not be a symlink.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.report.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read camera acceptance report: {error}", file=sys.stderr)
        return 2
    errors = validate_report(payload, args.report)
    if errors:
        for error in errors:
            print(f"CAMERA GATE: {error}", file=sys.stderr)
        return 2
    print("PASS: camera hardware acceptance bundle is complete with local evidence.")
    print("The validator checks the report only; it does not operate or verify a camera itself.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
