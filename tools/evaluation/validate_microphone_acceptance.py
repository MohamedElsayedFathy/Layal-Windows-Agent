#!/usr/bin/env python3
"""Validate real Windows microphone/voice-session acceptance evidence without audio uploads."""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path, PurePosixPath

COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
RUN_ID = re.compile(r"^[a-z0-9][a-z0-9-]{2,63}$")
REQUIRED_TESTS = {
    "permissionDeniedNoCapture",
    "consentGrantedCapture",
    "pcm16Mono16k",
    "noiseFloorCalibration",
    "speechStartsInQuietRoom",
    "highNoiseDisablesAutoEndpoint",
    "manualStopWorksInHighNoise",
    "endOfSpeechAfterSilence",
    "microphonePausedDuringTts",
    "manualTtsInterruption",
    "cancelStopsCapture",
    "temporaryAudioCleanup",
    "noAudioNetworkTransfer",
}
LANGUAGES = {"ar-EG", "ar-MSA", "en", "mixed"}
LANGUAGE_TESTS = {"speechStartsInQuietRoom", "endOfSpeechAfterSilence"}
REQUIRED_SESSION_TESTS = REQUIRED_TESTS - LANGUAGE_TESTS
EVIDENCE_EXTENSIONS = {".png", ".txt", ".csv", ".json"}


def evidence_error(raw_path: object, root: Path) -> str | None:
    if not isinstance(raw_path, str) or not raw_path.strip() or "\\" in raw_path:
        return "Evidence path must be a non-empty relative path using forward slashes."
    relative = PurePosixPath(raw_path)
    if relative.is_absolute() or ".." in relative.parts or "." in relative.parts:
        return "Evidence path must remain inside evidence/."
    if not relative.parts or relative.parts[0] != "evidence":
        return "Evidence must be stored beneath evidence/."
    if Path(relative.name).suffix.lower() not in EVIDENCE_EXTENSIONS:
        return "Evidence must be PNG, TXT, CSV, or JSON; raw audio is not accepted."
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
        return ["Microphone acceptance report root must be an object."]
    expected = {
        "schemaVersion", "appCommit", "windowsVersion", "runId",
        "microphoneClass", "sampleRateHz", "channels", "bitsPerSample",
        "languageResults", "tests", "evidence",
    }
    if set(payload) != expected:
        errors.append("Report must contain exactly the documented microphone acceptance fields.")
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    if not isinstance(payload.get("appCommit"), str) or not COMMIT_SHA.fullmatch(payload["appCommit"]):
        errors.append("appCommit must be a full 40-character Git commit SHA.")
    if not isinstance(payload.get("windowsVersion"), str) or not payload["windowsVersion"].strip():
        errors.append("windowsVersion is required.")
    if not isinstance(payload.get("runId"), str) or not RUN_ID.fullmatch(payload["runId"]):
        errors.append("runId must be a lowercase pseudonymous slug.")
    if not isinstance(payload.get("microphoneClass"), str) or not payload["microphoneClass"].strip():
        errors.append("microphoneClass must describe a test microphone without serial number or personal name.")
    if (
        type(payload.get("sampleRateHz")) is not int or payload["sampleRateHz"] != 16000
        or type(payload.get("channels")) is not int or payload["channels"] != 1
        or type(payload.get("bitsPerSample")) is not int or payload["bitsPerSample"] != 16
    ):
        errors.append("Microphone input must be verified as PCM16 mono 16 kHz using integer format values.")
    tests = payload.get("tests")
    if not isinstance(tests, dict) or set(tests) != REQUIRED_SESSION_TESTS:
        errors.append("tests must contain exactly the required session-wide microphone acceptance checks.")
        tests = {}
    for name in sorted(REQUIRED_SESSION_TESTS):
        if tests.get(name) != "PASS":
            errors.append(f"{name} must be PASS; NOT TESTED/FAIL does not close this gate.")

    language_results = payload.get("languageResults")
    if not isinstance(language_results, dict) or set(language_results) != LANGUAGES:
        errors.append("languageResults must contain exactly ar-EG, ar-MSA, en, and mixed.")
        language_results = {}
    root = report_path.parent.resolve()
    for locale in sorted(LANGUAGES):
        prefix = f"languageResults[{locale}]"
        result = language_results.get(locale)
        if not isinstance(result, dict) or set(result) != {"tests", "evidence"}:
            errors.append(f"{prefix} must contain exactly tests and evidence.")
            continue

        locale_tests = result.get("tests")
        if not isinstance(locale_tests, dict) or set(locale_tests) != LANGUAGE_TESTS:
            errors.append(f"{prefix}.tests must contain exactly the language-specific speech checks.")
            locale_tests = {}
        for name in sorted(LANGUAGE_TESTS):
            if locale_tests.get(name) != "PASS":
                errors.append(f"{prefix}.{name} must be PASS for this locale.")

        locale_evidence = result.get("evidence")
        if not isinstance(locale_evidence, list) or not locale_evidence:
            errors.append(f"{prefix}.evidence must contain at least one locale-specific evidence file.")
        else:
            for item in locale_evidence:
                error = evidence_error(item, root)
                if error:
                    errors.append(f"{prefix}.evidence: {error}")

    evidence = payload.get("evidence")
    if not isinstance(evidence, list) or not evidence:
        errors.append("At least one local microphone acceptance evidence file is required.")
    else:
        root = report_path.parent.resolve()
        for item in evidence:
            error = evidence_error(item, root)
            if error:
                errors.append(f"Evidence: {error}")
    return errors


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="Path to microphone-hardware-acceptance.json.")
    args = parser.parse_args(argv)
    if args.report.is_symlink():
        print("Microphone acceptance report must not be a symlink.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.report.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read microphone acceptance report: {error}", file=sys.stderr)
        return 2
    errors = validate_report(payload, args.report)
    if errors:
        for error in errors:
            print(f"MICROPHONE GATE: {error}", file=sys.stderr)
        return 2
    print("PASS: microphone hardware acceptance bundle is complete.")
    print("No raw audio is stored by this validator; human/device evidence still requires review.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
