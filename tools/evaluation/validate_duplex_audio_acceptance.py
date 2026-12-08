#!/usr/bin/env python3
"""Validate real, consented Full-duplex/AEC/VAD acceptance evidence.

This is an evidence validator, not an audio engine. It verifies WAV assets, pinned
local AEC/VAD implementations, double-talk/privacy observations, independent review,
and owner-approved thresholds. Raw audio remains local and is never copied to reports.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
import sys
import wave
from datetime import datetime
from pathlib import Path, PurePosixPath
from typing import Any

COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
DIGEST = re.compile(r"^[0-9a-fA-F]{64}$")
REVIEWER_ID = re.compile(r"^[A-Za-z0-9_-]{3,64}$")
LOCALES = {"ar-EG", "ar-MSA", "en", "mixed"}
SCENARIOS = {"double-talk", "output-while-silent", "consent-revocation", "privacy-shield", "device-change", "noise", "headphones"}
TOP_LEVEL_KEYS = {"schemaVersion", "testedCommitSha", "pipeline", "cases", "policy"}
PIPELINE_KEYS = {"fullDuplex", "microphoneActiveDuringTts", "localOnly", "networkAccess", "audioUploaded", "aec", "vad"}
ENGINE_KEYS = {"engineId", "revision", "sha256", "licenseStatus", "licenseReference"}
CASE_KEYS = {"caseId", "locale", "scenario", "audioPath", "audioSha256", "durationSeconds", "consentGranted", "metrics", "observations", "reviewers"}
METRIC_KEYS = {"erleDb", "falsePositiveRate", "falseNegativeRate", "echoLeakageRate", "interruptLatencyMs", "speechStartLatencyMs", "droppedSpeechFrames"}
OBSERVATION_KEYS = {"microphoneActiveDuringTts", "captureStoppedOnConsentRevocation", "captureStoppedOnPrivacyShield", "deviceChangeHandled"}
REVIEWER_KEYS = {"reviewerId", "userSpeechIntact", "ttsEchoRejected", "privacyBoundaryPassed"}
POLICY_KEYS = {"status", "approvedBy", "approvedAtUtc", "approvalReference", "minimumCasesPerLocale", "minimumErleDb", "maximumFalsePositiveRate", "maximumFalseNegativeRate", "maximumEchoLeakageRate", "maximumInterruptLatencyMs", "maximumSpeechStartLatencyMs", "maximumDroppedSpeechFrames"}


def _number(value: object) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(float(value))


def _utc(value: object, label: str) -> None:
    if not isinstance(value, str) or not value.strip():
        raise ValueError(f"{label} must be an ISO-8601 UTC timestamp.")
    try:
        parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
    except ValueError as error:
        raise ValueError(f"{label} must be an ISO-8601 UTC timestamp.") from error
    if parsed.tzinfo is None or parsed.utcoffset() is None or parsed.utcoffset().total_seconds() != 0:
        raise ValueError(f"{label} must include a UTC offset.")


def _resolve_wav(raw_path: object, manifest_path: Path) -> Path:
    if not isinstance(raw_path, str) or not raw_path.strip() or "\\" in raw_path:
        raise ValueError("audioPath must be a non-empty relative path using forward slashes.")
    relative = PurePosixPath(raw_path)
    if relative.is_absolute() or "." in relative.parts or ".." in relative.parts or not relative.parts or relative.parts[0] != "audio" or Path(relative.name).suffix.lower() != ".wav":
        raise ValueError("audioPath must reference a WAV file beneath audio/ without dot segments.")
    root = manifest_path.parent
    if root.is_symlink():
        raise ValueError("Audio evidence root must not be a symbolic link.")
    current = root
    for part in relative.parts:
        current = current / part
        if current.is_symlink():
            raise ValueError(f"Audio path must not pass through symbolic links: {relative.name}.")
    try:
        resolved_root = root.resolve(strict=True)
        resolved = root.joinpath(*relative.parts).resolve(strict=True)
    except OSError as error:
        raise ValueError(f"Audio file is missing or unreadable: {relative.name}.") from error
    if not resolved.is_relative_to(resolved_root) or not resolved.is_file() or resolved.stat().st_size <= 44:
        raise ValueError(f"Audio file is empty or outside the evidence bundle: {relative.name}.")
    return resolved


def _validate_wav(path: Path) -> tuple[float, str]:
    try:
        raw = path.read_bytes()
        digest = hashlib.sha256(raw).hexdigest()
        with wave.open(str(path), "rb") as audio:
            frames = audio.getnframes()
            rate = audio.getframerate()
            channels = audio.getnchannels()
            width = audio.getsampwidth()
            compression = audio.getcomptype()
    except (OSError, wave.Error) as error:
        raise ValueError(f"WAV evidence is invalid or unreadable: {path.name}.") from error
    if compression != "NONE" or channels != 1 or width != 2 or rate != 16000 or frames <= 0:
        raise ValueError(f"WAV evidence must be PCM16 mono 16 kHz with audio frames: {path.name}.")
    return frames / rate, digest


def _validate_engine(value: object, label: str) -> list[str]:
    if not isinstance(value, dict) or set(value) != ENGINE_KEYS:
        return [f"{label} must contain exactly engineId, revision, sha256, licenseStatus, and licenseReference."]
    errors: list[str] = []
    for field in ("engineId", "revision", "licenseReference"):
        if not isinstance(value.get(field), str) or not value[field].strip():
            errors.append(f"{label}.{field} is required.")
    if value.get("licenseStatus") != "APPROVED":
        errors.append(f"{label} rights must be APPROVED before device evaluation.")
    digest = value.get("sha256")
    if not isinstance(digest, str) or not DIGEST.fullmatch(digest):
        errors.append(f"{label}.sha256 must be a full 64-character digest.")
    return errors


def _validate_policy(policy: object) -> list[str]:
    if not isinstance(policy, dict) or set(policy) != POLICY_KEYS:
        return ["policy must contain exactly the documented owner-approved audio thresholds."]
    errors: list[str] = []
    if policy.get("status") != "APPROVED":
        errors.append("Full-duplex/AEC/VAD thresholds must be explicitly APPROVED by the product owner.")
    for field in ("approvedBy", "approvalReference"):
        if not isinstance(policy.get(field), str) or not policy[field].strip():
            errors.append(f"policy.{field} is required.")
    try:
        _utc(policy.get("approvedAtUtc"), "policy.approvedAtUtc")
    except ValueError as error:
        errors.append(str(error))
    count = policy.get("minimumCasesPerLocale")
    if type(count) is not int or count < 1:
        errors.append("policy.minimumCasesPerLocale must be a positive integer.")
    if not _number(policy.get("minimumErleDb")):
        errors.append("policy.minimumErleDb must be a finite measured dB threshold.")
    for field in ("maximumFalsePositiveRate", "maximumFalseNegativeRate", "maximumEchoLeakageRate"):
        value = policy.get(field)
        if not _number(value) or not 0.0 <= float(value) <= 1.0:
            errors.append(f"policy.{field} must be a finite number between 0 and 1.")
    for field in ("maximumInterruptLatencyMs", "maximumSpeechStartLatencyMs"):
        value = policy.get(field)
        if not _number(value) or float(value) <= 0:
            errors.append(f"policy.{field} must be a finite positive number.")
    dropped = policy.get("maximumDroppedSpeechFrames")
    if type(dropped) is not int or dropped < 0:
        errors.append("policy.maximumDroppedSpeechFrames must be a non-negative integer.")
    return errors


def _validate_case(case: object, index: int, manifest_path: Path) -> tuple[dict[str, Any] | None, list[str]]:
    prefix = f"cases[{index}]"
    if not isinstance(case, dict) or set(case) != CASE_KEYS:
        return None, [f"{prefix} must contain exactly the documented audio evidence fields."]
    errors: list[str] = []
    case_id = case.get("caseId")
    if not isinstance(case_id, str) or not case_id.strip() or case_id != case_id.strip():
        errors.append(f"{prefix}.caseId must be a non-empty trimmed identifier.")
    locale = case.get("locale")
    if locale not in LOCALES:
        errors.append(f"{prefix}.locale must be one of {sorted(LOCALES)}.")
    scenario = case.get("scenario")
    if scenario not in SCENARIOS:
        errors.append(f"{prefix}.scenario must be one of {sorted(SCENARIOS)}.")
    if case.get("consentGranted") is not True:
        errors.append(f"{prefix}.consentGranted must be true for every recorded case.")

    try:
        wav_path = _resolve_wav(case.get("audioPath"), manifest_path)
        audio_duration, audio_digest = _validate_wav(wav_path)
        supplied_digest = case.get("audioSha256")
        if not isinstance(supplied_digest, str) or not DIGEST.fullmatch(supplied_digest) or supplied_digest.lower() != audio_digest:
            errors.append(f"{prefix}.audioSha256 does not match the local WAV content.")
        stated_duration = case.get("durationSeconds")
        if not _number(stated_duration) or float(stated_duration) <= 0 or abs(float(stated_duration) - audio_duration) > 0.05:
            errors.append(f"{prefix}.durationSeconds must match the measured WAV duration within 50 ms.")
    except ValueError as error:
        errors.append(f"{prefix}: {error}")
        audio_digest = ""

    metrics = case.get("metrics")
    if not isinstance(metrics, dict) or set(metrics) != METRIC_KEYS:
        errors.append(f"{prefix}.metrics must contain exactly {sorted(METRIC_KEYS)}.")
        metrics = {}
    erle = metrics.get("erleDb")
    if not _number(erle):
        errors.append(f"{prefix}.metrics.erleDb must be a finite measured dB value.")
    for field in ("falsePositiveRate", "falseNegativeRate", "echoLeakageRate"):
        value = metrics.get(field)
        if not _number(value) or not 0.0 <= float(value) <= 1.0:
            errors.append(f"{prefix}.metrics.{field} must be a finite number between 0 and 1.")
    for field in ("interruptLatencyMs", "speechStartLatencyMs"):
        value = metrics.get(field)
        if not _number(value) or float(value) <= 0:
            errors.append(f"{prefix}.metrics.{field} must be a measured positive number.")
    dropped = metrics.get("droppedSpeechFrames")
    if type(dropped) is not int or dropped < 0:
        errors.append(f"{prefix}.metrics.droppedSpeechFrames must be a non-negative integer.")

    observations = case.get("observations")
    if not isinstance(observations, dict) or set(observations) != OBSERVATION_KEYS:
        errors.append(f"{prefix}.observations must contain exactly the documented runtime observations.")
        observations = {}
    else:
        for field in OBSERVATION_KEYS:
            if type(observations.get(field)) is not bool:
                errors.append(f"{prefix}.observations.{field} must be a boolean.")
        if scenario in {"double-talk", "output-while-silent"} and observations.get("microphoneActiveDuringTts") is not True:
            errors.append(f"{prefix} must prove microphone capture remains active during TTS.")
        if scenario == "consent-revocation" and observations.get("captureStoppedOnConsentRevocation") is not True:
            errors.append(f"{prefix} must prove capture stops immediately after consent revocation.")
        if scenario == "privacy-shield" and observations.get("captureStoppedOnPrivacyShield") is not True:
            errors.append(f"{prefix} must prove Privacy Shield stops capture.")
        if scenario == "device-change" and observations.get("deviceChangeHandled") is not True:
            errors.append(f"{prefix} must prove audio-device changes are handled safely.")

    reviewers = case.get("reviewers")
    if not isinstance(reviewers, list) or len(reviewers) < 2:
        errors.append(f"{prefix}.reviewers must contain at least two independent reviewers.")
        reviewers = []
    reviewer_ids: set[str] = set()
    review_values: list[tuple[bool, bool, bool]] = []
    for r_index, reviewer in enumerate(reviewers):
        rprefix = f"{prefix}.reviewers[{r_index}]"
        if not isinstance(reviewer, dict) or set(reviewer) != REVIEWER_KEYS:
            errors.append(f"{rprefix} must contain exactly reviewerId and the three review decisions.")
            continue
        reviewer_id = reviewer.get("reviewerId")
        if not isinstance(reviewer_id, str) or not REVIEWER_ID.fullmatch(reviewer_id) or reviewer_id in reviewer_ids:
            errors.append(f"{rprefix}.reviewerId must be a unique pseudonymous identifier.")
        else:
            reviewer_ids.add(reviewer_id)
        values = tuple(reviewer.get(field) for field in ("userSpeechIntact", "ttsEchoRejected", "privacyBoundaryPassed"))
        if any(type(value) is not bool for value in values):
            errors.append(f"{rprefix} review decisions must all be booleans.")
        else:
            review_values.append(values)
    if len(review_values) >= 2 and any(value != review_values[0] for value in review_values[1:]):
        errors.append(f"{prefix} reviewers disagree; independent adjudication is required.")
    if any(not all(value) for value in review_values):
        errors.append(f"{prefix} human review found speech loss, TTS echo leakage, or a privacy-boundary failure.")

    return {
        "caseId": case_id, "locale": locale, "scenario": scenario,
        "erleDb": float(erle) if _number(erle) else None,
        "falsePositiveRate": float(metrics.get("falsePositiveRate")) if _number(metrics.get("falsePositiveRate")) else None,
        "falseNegativeRate": float(metrics.get("falseNegativeRate")) if _number(metrics.get("falseNegativeRate")) else None,
        "echoLeakageRate": float(metrics.get("echoLeakageRate")) if _number(metrics.get("echoLeakageRate")) else None,
        "interruptLatencyMs": float(metrics.get("interruptLatencyMs")) if _number(metrics.get("interruptLatencyMs")) else None,
        "speechStartLatencyMs": float(metrics.get("speechStartLatencyMs")) if _number(metrics.get("speechStartLatencyMs")) else None,
        "droppedSpeechFrames": dropped if type(dropped) is int else None,
    }, errors


def validate_report(payload: object, manifest_path: Path, expected_commit_sha: str | None = None) -> list[str]:
    if not isinstance(payload, dict) or set(payload) != TOP_LEVEL_KEYS:
        return ["Full-duplex audio report must contain exactly schemaVersion, testedCommitSha, pipeline, cases, and policy."]
    errors: list[str] = []
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    tested_sha = payload.get("testedCommitSha")
    if not isinstance(tested_sha, str) or not COMMIT_SHA.fullmatch(tested_sha):
        errors.append("testedCommitSha must be a full 40-character Git SHA.")
    elif expected_commit_sha and tested_sha.lower() != expected_commit_sha.lower():
        errors.append("testedCommitSha must equal the expected application commit SHA.")

    pipeline = payload.get("pipeline")
    if not isinstance(pipeline, dict) or set(pipeline) != PIPELINE_KEYS:
        errors.append("pipeline must contain exactly the documented Full-duplex, privacy, AEC, and VAD fields.")
    else:
        for field in ("fullDuplex", "microphoneActiveDuringTts", "localOnly"):
            if pipeline.get(field) is not True:
                errors.append(f"pipeline.{field} must be true.")
        for field in ("networkAccess", "audioUploaded"):
            if pipeline.get(field) is not False:
                errors.append(f"pipeline.{field} must be false.")
        errors.extend(_validate_engine(pipeline.get("aec"), "pipeline.aec"))
        errors.extend(_validate_engine(pipeline.get("vad"), "pipeline.vad"))

    cases = payload.get("cases")
    if not isinstance(cases, list) or not cases:
        return errors + ["cases must be a non-empty array."]
    summaries: list[dict[str, Any]] = []
    seen_ids: set[str] = set()
    seen_audio_hashes: set[str] = set()
    for index, case in enumerate(cases):
        summary, case_errors = _validate_case(case, index, manifest_path)
        errors.extend(case_errors)
        if summary is not None:
            case_id = summary["caseId"]
            if isinstance(case_id, str) and case_id in seen_ids:
                errors.append(f"Duplicate audio caseId: {case_id}.")
            elif isinstance(case_id, str):
                seen_ids.add(case_id)
            if isinstance(case, dict):
                audio_hash = case.get("audioSha256")
                if isinstance(audio_hash, str) and DIGEST.fullmatch(audio_hash):
                    if audio_hash.lower() in seen_audio_hashes:
                        errors.append(f"Duplicate audio recording is reused for case {case_id}.")
                    seen_audio_hashes.add(audio_hash.lower())
            summaries.append(summary)

    policy_errors = _validate_policy(payload.get("policy"))
    errors.extend(policy_errors)
    if policy_errors or not summaries:
        return errors
    minimum = payload["policy"]["minimumCasesPerLocale"]
    locale_counts = {locale: sum(1 for item in summaries if item["locale"] == locale) for locale in LOCALES}
    for locale, count in locale_counts.items():
        if count < minimum:
            errors.append(f"Audio locale {locale} has {count} case(s); owner policy requires {minimum}.")
        for scenario in ("double-talk", "output-while-silent"):
            if not any(item["locale"] == locale and item["scenario"] == scenario for item in summaries):
                errors.append(f"Audio locale {locale} is missing required {scenario} coverage.")
    for scenario in ("consent-revocation", "privacy-shield", "device-change"):
        if not any(item["scenario"] == scenario for item in summaries):
            errors.append(f"Audio evaluation is missing required {scenario} coverage.")

    measured = [item for item in summaries if all(item[field] is not None for field in METRIC_KEYS)]
    if measured:
        policy = payload["policy"]
        if min(item["erleDb"] for item in measured) < float(policy["minimumErleDb"]):
            errors.append("Measured AEC ERLE is below the owner-approved minimum.")
        for field, threshold in (
            ("falsePositiveRate", "maximumFalsePositiveRate"),
            ("falseNegativeRate", "maximumFalseNegativeRate"),
            ("echoLeakageRate", "maximumEchoLeakageRate"),
        ):
            if max(item[field] for item in measured) > float(policy[threshold]):
                errors.append(f"Measured {field} exceeds the owner-approved maximum.")
        for field, threshold in (
            ("interruptLatencyMs", "maximumInterruptLatencyMs"),
            ("speechStartLatencyMs", "maximumSpeechStartLatencyMs"),
        ):
            if max(item[field] for item in measured) > float(policy[threshold]):
                errors.append(f"Measured {field} exceeds the owner-approved maximum.")
        if max(item["droppedSpeechFrames"] for item in measured) > policy["maximumDroppedSpeechFrames"]:
            errors.append("Dropped speech frames exceed the owner-approved maximum.")
    return errors


def build_summary(payload: object) -> dict[str, Any]:
    cases = payload.get("cases", []) if isinstance(payload, dict) else []
    if not isinstance(cases, list):
        cases = []
    summaries = []
    for index, case in enumerate(cases):
        if not isinstance(case, dict):
            continue
        metrics = case.get("metrics") if isinstance(case.get("metrics"), dict) else {}
        summaries.append({
            "locale": case.get("locale"),
            "scenario": case.get("scenario"),
            "metrics": {key: metrics.get(key) for key in METRIC_KEYS},
        })
    return {
        "schemaVersion": 1,
        "reportType": "layal-full-duplex-aec-vad-acceptance",
        "testedCommitSha": payload.get("testedCommitSha") if isinstance(payload, dict) else None,
        "caseCount": len(summaries),
        "localeCoverage": {locale: sum(1 for item in summaries if item["locale"] == locale) for locale in sorted(LOCALES)},
        "scenarioCoverage": {scenario: sum(1 for item in summaries if item["scenario"] == scenario) for scenario in sorted(SCENARIOS)},
        "worstCaseMetrics": {
            "minimumErleDb": min((item["metrics"]["erleDb"] for item in summaries if _number(item["metrics"]["erleDb"])), default=None),
            "maximumFalsePositiveRate": max((item["metrics"]["falsePositiveRate"] for item in summaries if _number(item["metrics"]["falsePositiveRate"])), default=None),
            "maximumFalseNegativeRate": max((item["metrics"]["falseNegativeRate"] for item in summaries if _number(item["metrics"]["falseNegativeRate"])), default=None),
            "maximumEchoLeakageRate": max((item["metrics"]["echoLeakageRate"] for item in summaries if _number(item["metrics"]["echoLeakageRate"])), default=None),
            "maximumInterruptLatencyMs": max((item["metrics"]["interruptLatencyMs"] for item in summaries if _number(item["metrics"]["interruptLatencyMs"])), default=None),
            "maximumSpeechStartLatencyMs": max((item["metrics"]["speechStartLatencyMs"] for item in summaries if _number(item["metrics"]["speechStartLatencyMs"])), default=None),
            "maximumDroppedSpeechFrames": max((item["metrics"]["droppedSpeechFrames"] for item in summaries if type(item["metrics"]["droppedSpeechFrames"]) is int), default=None),
        },
        "limitations": [
            "This validator does not implement or provide an AEC/VAD engine; it validates evidence from a separately integrated candidate.",
            "Raw audio, audio hashes, reviewer IDs, and device identities are not copied into this summary.",
            "A passing report requires real consented recordings and owner-approved thresholds; synthetic unit fixtures are not field acceptance.",
        ],
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path, help="Local Full-duplex/AEC/VAD acceptance JSON.")
    parser.add_argument("--expected-commit-sha", help="Optional exact application SHA to enforce.")
    parser.add_argument("--output", type=Path, help="Optional local summary JSON path.")
    args = parser.parse_args(argv)
    if args.manifest.is_symlink():
        print("Audio acceptance manifest must not be a symbolic link.", file=sys.stderr)
        return 2
    if args.expected_commit_sha and not COMMIT_SHA.fullmatch(args.expected_commit_sha):
        print("--expected-commit-sha must be a full Git SHA.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.manifest.read_text(encoding="utf-8-sig"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read audio acceptance manifest: {error}", file=sys.stderr)
        return 2
    errors = validate_report(payload, args.manifest, args.expected_commit_sha)
    if args.output:
        if args.output.exists() and args.output.is_symlink():
            print("Summary output must not be a symbolic link.", file=sys.stderr)
            return 2
        try:
            args.output.parent.mkdir(parents=True, exist_ok=True)
            args.output.write_text(json.dumps(build_summary(payload), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        except OSError as error:
            print(f"Could not write audio acceptance summary: {error}", file=sys.stderr)
            return 2
    if errors:
        print("FULL-DUPLEX/AEC/VAD ACCEPTANCE: NO-GO")
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        return 2
    print("FULL-DUPLEX/AEC/VAD ACCEPTANCE: PASS")
    print("Measured double-talk, echo rejection, latency, privacy boundaries, and owner-approved thresholds validated.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
