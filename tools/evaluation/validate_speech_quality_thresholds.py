#!/usr/bin/env python3
"""Fail-closed, per-locale gate for consented ASR and human-rated TTS evidence.

This validator does not record audio, transcribe samples, invent MOS ratings, or select
quality thresholds. Thresholds must be approved by the product owner and every report
must come from the existing independent scoring/benchmark tools.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import sys
from datetime import datetime
from pathlib import Path
from typing import Any

LOCALES = {"ar-EG", "ar-MSA", "en", "mixed"}
SHA256 = re.compile(r"^[0-9a-fA-F]{64}$")
POLICY_KEYS = {"schemaVersion", "status", "approvedBy", "approvedAtUtc", "approvalReference", "asr", "tts"}
ASR_KEYS = {"engine", "maxWer", "maxCer", "maxCriticalTokenErrorRate", "maximumRtf"}
TTS_KEYS = {"engine", "minimumMosOverall", "maximumRtf"}


def _finite(value: object) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(float(value))


def _utc(value: object) -> bool:
    if not isinstance(value, str) or not value.strip():
        return False
    try:
        parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
    except ValueError:
        return False
    return parsed.tzinfo is not None and parsed.utcoffset() is not None and parsed.utcoffset().total_seconds() == 0


def validate_policy(payload: object) -> list[str]:
    if not isinstance(payload, dict) or set(payload) != POLICY_KEYS:
        return ["Threshold policy must contain exactly the documented approval, ASR, and TTS fields."]
    errors: list[str] = []
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    if payload.get("status") != "APPROVED":
        errors.append("Speech quality thresholds must be explicitly APPROVED by the product owner.")
    if not isinstance(payload.get("approvedBy"), str) or not payload["approvedBy"].strip():
        errors.append("approvedBy must identify the approving product owner.")
    if not _utc(payload.get("approvedAtUtc")):
        errors.append("approvedAtUtc must be a timezone-aware UTC ISO-8601 timestamp.")
    if not isinstance(payload.get("approvalReference"), str) or not payload["approvalReference"].strip():
        errors.append("approvalReference must cite the written owner decision.")

    for section, expected_keys in (("asr", ASR_KEYS), ("tts", TTS_KEYS)):
        table = payload.get(section)
        if not isinstance(table, dict) or set(table) != LOCALES:
            errors.append(f"{section.upper()} thresholds must cover exactly {sorted(LOCALES)}.")
            continue
        for locale in sorted(LOCALES):
            record = table.get(locale)
            if not isinstance(record, dict) or set(record) != expected_keys:
                errors.append(f"{section.upper()} threshold for {locale} must contain exactly {sorted(expected_keys)}.")
                continue
            engine = record.get("engine")
            if not isinstance(engine, str) or not engine.strip() or len(engine) > 120:
                errors.append(f"{section.upper()} {locale} engine must be a non-empty identifier.")
            if section == "asr":
                for field in ("maxWer", "maxCer", "maxCriticalTokenErrorRate"):
                    value = record.get(field)
                    if not _finite(value) or not 0 <= float(value) <= 1:
                        errors.append(f"ASR {locale} {field} must be a finite value between 0 and 1.")
                value = record.get("maximumRtf")
                if not _finite(value) or float(value) <= 0:
                    errors.append(f"ASR {locale} maximumRtf must be a finite positive number.")
            else:
                mos = record.get("minimumMosOverall")
                if not _finite(mos) or not 1 <= float(mos) <= 5:
                    errors.append(f"TTS {locale} minimumMosOverall must be a finite value from 1 to 5.")
                rtf = record.get("maximumRtf")
                if not _finite(rtf) or float(rtf) <= 0:
                    errors.append(f"TTS {locale} maximumRtf must be a finite positive number.")
    return errors


def _metrics_by_locale(
    payload: object,
    report_type: str,
    expected_engines: dict[str, str],
    key: str = "metrics",
) -> tuple[dict[str, dict], list[str]]:
    errors: list[str] = []
    if not isinstance(payload, dict) or payload.get("reportType") != report_type:
        return {}, [f"Expected reportType '{report_type}'."] 
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        return {}, [f"{report_type} schemaVersion must be integer 1."]
    rows = payload.get(key)
    if not isinstance(rows, list) or not rows:
        return {}, [f"{report_type} report must contain a non-empty {key} array."]
    grouped: dict[str, dict] = {}
    for index, row in enumerate(rows):
        if not isinstance(row, dict):
            errors.append(f"{report_type} {key}[{index}] must be an object.")
            continue
        locale = row.get("locale")
        engine = row.get("engine")
        if not isinstance(locale, str) or locale not in LOCALES:
            errors.append(f"{report_type} {key}[{index}].locale is invalid.")
            continue
        if not isinstance(engine, str) or not engine.strip():
            errors.append(f"{report_type} {key}[{index}].engine is required.")
            continue
        # Candidate comparisons may contain several engines for a locale. Only the
        # product-owner-selected engine is eligible for this quality gate.
        if engine != expected_engines.get(locale):
            continue
        if locale in grouped:
            errors.append(f"{report_type} contains duplicate selected-engine metrics for {locale}.")
            continue
        grouped[locale] = row
    missing = LOCALES - set(grouped)
    if missing:
        errors.append(f"{report_type} is missing selected-engine metrics for {sorted(missing)}.")
    return grouped, errors


def validate_quality(
    policy: object,
    asr_metrics: object,
    asr_benchmark: object,
    tts_metrics: object,
    minimum_asr_cases_per_locale: int = 30,
    minimum_tts_samples_per_locale: int = 5,
) -> list[str]:
    errors = validate_policy(policy)
    if errors:
        return errors

    asr_engines = {locale: policy["asr"][locale]["engine"] for locale in LOCALES}
    tts_engines = {locale: policy["tts"][locale]["engine"] for locale in LOCALES}
    asr, asr_errors = _metrics_by_locale(asr_metrics, "layal-asr-transcript-metrics", asr_engines)
    tts, tts_errors = _metrics_by_locale(tts_metrics, "layal-tts-human-listening", tts_engines)
    errors.extend(asr_errors)
    errors.extend(tts_errors)

    if not isinstance(asr_benchmark, dict):
        errors.append("Whisper benchmark must be a JSON object.")
        benchmark_by_locale = {}
    else:
        if type(asr_benchmark.get("schemaVersion")) is not int or asr_benchmark["schemaVersion"] != 1:
            errors.append("Whisper benchmark schemaVersion must be integer 1.")
        engine = asr_benchmark.get("engine")
        summary = asr_benchmark.get("summary")
        samples = asr_benchmark.get("samples")
        if not isinstance(engine, dict) or engine.get("id") != "whisper_cpp_base":
            errors.append("Whisper benchmark must identify the pinned whisper_cpp_base engine.")
        else:
            for field in ("runtimeArchiveSha256", "executableSha256", "modelSha256"):
                if not isinstance(engine.get(field), str) or not SHA256.fullmatch(engine[field]):
                    errors.append(f"Whisper benchmark engine.{field} must be a full SHA-256 digest.")
        benchmark_policy = asr_benchmark.get("policy")
        expected_policy = {
            "localOnly": True, "networkAccess": False, "audioUploaded": False,
            "sourceManifestModified": False, "humanReferenceRequired": True,
            "wallClockIncludesProcessStartup": True,
        }
        if not isinstance(benchmark_policy, dict):
            errors.append("Whisper benchmark policy must be present.")
        else:
            for field, expected in expected_policy.items():
                if benchmark_policy.get(field) is not expected:
                    errors.append(f"Whisper benchmark policy.{field} must be {str(expected).lower()}.")
        if not isinstance(summary, dict):
            errors.append("Whisper benchmark summary is missing.")
        else:
            if type(summary.get("failedSamples")) is not int or summary["failedSamples"] != 0:
                errors.append("Whisper benchmark must have zero failed samples.")
            if type(summary.get("passedSamples")) is not int or summary.get("passedSamples") <= 0:
                errors.append("Whisper benchmark must contain successful measured samples.")
            if type(summary.get("eligibleSamples")) is not int or summary.get("eligibleSamples") <= 0:
                errors.append("Whisper benchmark eligibleSamples must be a positive integer.")
            if summary.get("passedSamples") != summary.get("eligibleSamples"):
                errors.append("Every eligible consented WAV must have a measured Whisper result.")
        if not isinstance(samples, list) or not samples:
            errors.append("Whisper benchmark must contain measured samples.")
            samples = []
        if isinstance(summary, dict) and summary.get("passedSamples") != len(samples):
            errors.append("Whisper benchmark passedSamples must equal the number of measured sample records.")
        benchmark_by_locale: dict[str, list[float]] = {locale: [] for locale in LOCALES}
        seen_cases: set[str] = set()
        seen_audio_digests: set[str] = set()
        for index, sample in enumerate(samples):
            if not isinstance(sample, dict) or sample.get("locale") not in LOCALES:
                errors.append(f"Whisper benchmark sample {index} has an invalid locale.")
                continue
            case_id = sample.get("caseId")
            if not isinstance(case_id, str) or not case_id.strip() or case_id in seen_cases:
                errors.append(f"Whisper benchmark sample {index} has a missing or duplicate caseId.")
            else:
                seen_cases.add(case_id)
            audio_digest = sample.get("audioSha256")
            if not isinstance(audio_digest, str) or not SHA256.fullmatch(audio_digest) or audio_digest.lower() in seen_audio_digests:
                errors.append(f"Whisper benchmark sample {index} has a missing, invalid, or duplicate audioSha256.")
            else:
                seen_audio_digests.add(audio_digest.lower())
            rtf = sample.get("realTimeFactor")
            if not _finite(rtf) or float(rtf) <= 0:
                errors.append(f"Whisper benchmark sample {index} has an invalid realTimeFactor.")
                continue
            benchmark_by_locale[sample["locale"]].append(float(rtf))

    if errors:
        return errors

    for locale in sorted(LOCALES):
        asr_policy = policy["asr"][locale]
        asr_row = asr[locale]
        engine = asr_policy["engine"]
        if asr_row.get("engine") != engine:
            errors.append(f"ASR {locale} metrics engine does not match the approved threshold engine.")
        cases = asr_row.get("cases")
        if type(cases) is not int or cases < minimum_asr_cases_per_locale:
            errors.append(f"ASR {locale} requires at least {minimum_asr_cases_per_locale} scored, approved cases.")
        for field, threshold in (
            ("wer", "maxWer"),
            ("cer", "maxCer"),
            ("criticalTokenErrorRate", "maxCriticalTokenErrorRate"),
        ):
            measured = asr_row.get(field)
            if not _finite(measured):
                if field == "criticalTokenErrorRate":
                    errors.append(f"ASR {locale} is missing critical-token evidence.")
                else:
                    errors.append(f"ASR {locale} {field} must be a finite measured value.")
            elif float(measured) < 0:
                errors.append(f"ASR {locale} {field} must be non-negative.")
            elif field == "criticalTokenErrorRate" and float(measured) > 1:
                errors.append(f"ASR {locale} criticalTokenErrorRate must be between 0 and 1.")
            elif float(measured) > float(asr_policy[threshold]):
                errors.append(f"ASR {locale} {field} exceeds the owner-approved maximum.")
        rtf_values = benchmark_by_locale.get(locale, [])
        if len(rtf_values) < minimum_asr_cases_per_locale:
            errors.append(f"ASR {locale} benchmark requires at least {minimum_asr_cases_per_locale} measured WAV samples.")
        elif max(rtf_values) > float(asr_policy["maximumRtf"]):
            errors.append(f"ASR {locale} worst measured RTF exceeds the owner-approved maximum.")

        tts_policy = policy["tts"][locale]
        tts_row = tts[locale]
        if tts_row.get("engine") != tts_policy["engine"]:
            errors.append(f"TTS {locale} listening metrics engine does not match the approved threshold engine.")
        sample_count = tts_row.get("sampleCount")
        if type(sample_count) is not int or sample_count < minimum_tts_samples_per_locale:
            errors.append(f"TTS {locale} requires at least {minimum_tts_samples_per_locale} human-rated WAV samples.")
        mos = tts_row.get("mosOverall")
        if not _finite(mos) or not 1 <= float(mos) <= 5:
            errors.append(f"TTS {locale} MOS must be a finite human-rated value on the 1-to-5 MOS scale.")
        elif float(mos) < float(tts_policy["minimumMosOverall"]):
            errors.append(f"TTS {locale} MOS is below the owner-approved minimum.")
        rtf = tts_row.get("rtfWorst")
        if not _finite(rtf) or float(rtf) <= 0:
            errors.append(f"TTS {locale} worst RTF must be a finite positive measurement.")
        elif float(rtf) > float(tts_policy["maximumRtf"]):
            errors.append(f"TTS {locale} worst RTF exceeds the owner-approved maximum.")
    return errors


def _read_json(path: Path, label: str) -> Any:
    if path.is_symlink():
        raise ValueError(f"{label} must not be a symbolic link.")
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--thresholds", type=Path, required=True)
    parser.add_argument("--asr-metrics", type=Path, required=True)
    parser.add_argument("--asr-benchmark", type=Path, required=True)
    parser.add_argument("--tts-metrics", type=Path, required=True)
    parser.add_argument("--minimum-asr-cases-per-locale", type=int, default=30)
    parser.add_argument("--minimum-tts-samples-per-locale", type=int, default=5)
    args = parser.parse_args(argv)
    if args.minimum_asr_cases_per_locale < 1 or args.minimum_tts_samples_per_locale < 1:
        parser.error("minimum sample counts must be positive integers.")
    try:
        payloads = {
            "thresholds": _read_json(args.thresholds, "Threshold policy"),
            "asr-metrics": _read_json(args.asr_metrics, "ASR metrics"),
            "asr-benchmark": _read_json(args.asr_benchmark, "Whisper benchmark"),
            "tts-metrics": _read_json(args.tts_metrics, "TTS listening metrics"),
        }
    except (OSError, UnicodeError, json.JSONDecodeError, ValueError) as error:
        print(f"Speech quality gate: FAIL — {error}", file=sys.stderr)
        return 2
    errors = validate_quality(
        payloads["thresholds"], payloads["asr-metrics"], payloads["asr-benchmark"],
        payloads["tts-metrics"], args.minimum_asr_cases_per_locale, args.minimum_tts_samples_per_locale,
    )
    if errors:
        print("SPEECH QUALITY ACCEPTANCE: NO-GO")
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        return 2
    print("SPEECH QUALITY ACCEPTANCE: PASS — all four locales meet owner-approved ASR/TTS gates.")
    print("This is evidence validation only; it does not record speech or approve human/legal consent.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
