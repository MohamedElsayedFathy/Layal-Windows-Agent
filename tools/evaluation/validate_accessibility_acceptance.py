#!/usr/bin/env python3
"""Validate a manual, evidence-backed main-window accessibility acceptance bundle.

This tool validates the report and evidence files. It does not launch screen readers,
change Windows display settings, or claim that a human test was performed.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path, PurePosixPath

LANGUAGES = ("ar", "en")
SCALES = (100, 150, 200)
SCREEN_READERS = ("Narrator", "NVDA")
STATUS_FIELDS = (
    "keyboardOnly",
    "screenReaderOutput",
    "highContrast",
    "mixedDirectionText",
    "scaleLayout",
)
SESSION_ID = re.compile(r"^[a-z0-9][a-z0-9-]{2,63}$")
COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
EVIDENCE_EXTENSIONS = {".png", ".txt", ".csv", ".json"}


def _valid_non_empty_string(value: object, maximum: int = 120) -> bool:
    return isinstance(value, str) and 0 < len(value.strip()) <= maximum


def validate_evidence_path(raw_path: object, report_root: Path) -> str | None:
    if not isinstance(raw_path, str) or not raw_path.strip():
        return "Evidence path must be a non-empty relative path."
    if "\\" in raw_path:
        return "Evidence paths must use forward slashes."
    relative = PurePosixPath(raw_path)
    if relative.is_absolute() or not relative.parts or ".." in relative.parts or "." in relative.parts:
        return "Evidence paths must stay inside the bundle evidence/ directory."
    if relative.parts[0] != "evidence":
        return "Evidence must be stored beneath evidence/."
    if Path(relative.name).suffix.lower() not in EVIDENCE_EXTENSIONS:
        return "Evidence must be PNG, TXT, CSV, or JSON."
    evidence_root = report_root / "evidence"
    if evidence_root.is_symlink():
        return "The evidence/ directory must not be a symlink."

    candidate = report_root.joinpath(*relative.parts)
    current = report_root
    for part in relative.parts:
        current = current / part
        if current.is_symlink():
            return "Evidence paths must not pass through symlinks."

    try:
        resolved_root = evidence_root.resolve(strict=True)
        resolved = candidate.resolve(strict=True)
    except OSError:
        return f"Evidence file is missing or unreadable: {relative.name}."
    if not resolved.is_relative_to(resolved_root):
        return "Evidence resolves outside evidence/."
    if not resolved.is_file() or resolved.stat().st_size <= 0:
        return f"Evidence file is empty or not a file: {relative.name}."
    return None


def validate_report(payload: object, report_path: Path) -> list[str]:
    errors: list[str] = []
    if not isinstance(payload, dict):
        return ["The report root must be a JSON object."]
    allowed_root = {"schemaVersion", "appCommit", "windowsVersion", "display", "sessions"}
    if set(payload) != allowed_root:
        errors.append("The report must contain exactly schemaVersion, appCommit, windowsVersion, display, and sessions.")
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    if not isinstance(payload.get("appCommit"), str) or not COMMIT_SHA.fullmatch(payload["appCommit"]):
        errors.append("appCommit must be a full 40-character Git commit SHA.")
    if not _valid_non_empty_string(payload.get("windowsVersion"), 80):
        errors.append("windowsVersion must identify the tested Windows version/build.")

    display = payload.get("display")
    if not isinstance(display, dict) or set(display) != {"width", "height"}:
        errors.append("display must contain exactly positive width and height values.")
    elif any(
        isinstance(display.get(field), bool) or
        not isinstance(display.get(field), int) or
        not 320 <= display[field] <= 16384
        for field in ("width", "height")
    ):
        errors.append("display width and height must be integers between 320 and 16384.")

    sessions = payload.get("sessions")
    if not isinstance(sessions, list):
        errors.append("sessions must be an array.")
        return errors
    if len(sessions) != len(LANGUAGES) * len(SCALES) * len(SCREEN_READERS):
        errors.append("sessions must contain exactly 12 language × scale × screen-reader combinations.")

    seen_combinations: set[tuple[str, int, str]] = set()
    seen_ids: set[str] = set()
    seen_evidence_paths: set[str] = set()
    report_root = report_path.parent.resolve()

    for index, session in enumerate(sessions, start=1):
        prefix = f"Session #{index}"
        if not isinstance(session, dict):
            errors.append(f"{prefix} must be an object.")
            continue
        allowed_session = {
            "id", "language", "scalePercent", "screenReader",
            "screenReaderVersion", *STATUS_FIELDS, "evidence"
        }
        if set(session) != allowed_session:
            errors.append(f"{prefix} has missing or unsupported fields.")
        session_id = session.get("id")
        if not isinstance(session_id, str) or not SESSION_ID.fullmatch(session_id):
            errors.append(f"{prefix} id must be a lowercase slug of 3 to 64 characters.")
        elif session_id in seen_ids:
            errors.append(f"{prefix} duplicates session id '{session_id}'.")
        else:
            seen_ids.add(session_id)

        language = session.get("language")
        scale = session.get("scalePercent")
        screen_reader = session.get("screenReader")
        if language not in LANGUAGES:
            errors.append(f"{prefix} language must be ar or en.")
        if isinstance(scale, bool) or scale not in SCALES:
            errors.append(f"{prefix} scalePercent must be 100, 150, or 200.")
        if screen_reader not in SCREEN_READERS:
            errors.append(f"{prefix} screenReader must be Narrator or NVDA.")
        if language in LANGUAGES and scale in SCALES and screen_reader in SCREEN_READERS:
            combination = (language, scale, screen_reader)
            if combination in seen_combinations:
                errors.append(f"{prefix} duplicates acceptance combination {combination}.")
            seen_combinations.add(combination)

        if not _valid_non_empty_string(session.get("screenReaderVersion"), 80):
            errors.append(f"{prefix} screenReaderVersion is required.")
        for field in STATUS_FIELDS:
            if session.get(field) != "PASS":
                errors.append(f"{prefix} {field} must be PASS; NOT TESTED/FAIL/USER ACCEPTED do not close this gate.")

        evidence = session.get("evidence")
        if not isinstance(evidence, list) or not evidence:
            errors.append(f"{prefix} must include at least one local evidence file.")
            continue
        for evidence_path in evidence:
            error = validate_evidence_path(evidence_path, report_root)
            if error:
                errors.append(f"{prefix} evidence: {error}")
                continue
            relative_evidence = PurePosixPath(evidence_path)
            if (
                not isinstance(session_id, str)
                or len(relative_evidence.parts) < 3
                or relative_evidence.parts[1].casefold() != session_id.casefold()
            ):
                errors.append(f"{prefix} evidence must be stored under evidence/{session_id}/.")
                continue
            evidence_key = relative_evidence.as_posix().casefold()
            if evidence_key in seen_evidence_paths:
                errors.append(f"{prefix} reuses an evidence path already assigned to another accessibility session.")
            else:
                seen_evidence_paths.add(evidence_key)

    expected = {
        (language, scale, screen_reader)
        for language in LANGUAGES
        for scale in SCALES
        for screen_reader in SCREEN_READERS
    }
    missing = sorted(expected - seen_combinations)
    for combination in missing:
        errors.append(f"Missing acceptance combination: language={combination[0]}, scale={combination[1]}, screenReader={combination[2]}.")

    return errors


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="Path to the completed accessibility-acceptance.json report.")
    args = parser.parse_args(argv)

    if args.report.is_symlink():
        print("The acceptance report must not be a symlink.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.report.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read acceptance report: {error}", file=sys.stderr)
        return 2

    errors = validate_report(payload, args.report)
    if errors:
        for error in errors:
            print(f"ACCESSIBILITY GATE: {error}", file=sys.stderr)
        return 2

    print("PASS: 12 main-window accessibility combinations are complete with local evidence.")
    print("This validates the acceptance bundle structure; the PASS results remain human-entered observations.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
