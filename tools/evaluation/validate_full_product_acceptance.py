#!/usr/bin/env python3
"""Fail-closed, evidence-backed orchestration of Layal's full product acceptance gates.

This tool validates local acceptance manifests and reports. It never records audio,
captures hardware, signs binaries, changes legal decisions, or marks human tests as passed.
"""
from __future__ import annotations

import argparse
import hashlib
import importlib.util
import json
import math
import re
import statistics
import sys
from collections import defaultdict
from datetime import datetime
from pathlib import Path, PurePosixPath
from types import ModuleType
from typing import Any

REPO_ROOT = Path(__file__).resolve().parents[2]
COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
REQUIRED_REPORTS = {
    "accessibility",
    "camera",
    "microphone",
    "integration",
    "storage",
    "release",
    "asrManifest",
    "asrBenchmark",
    "ttsManifest",
    "performanceComparison",
    "legalDecision",
    "qualityThresholds",
    "vectorRetrieval",
    "semanticVision",
    "duplexAudio",
}
DOMAIN_VALIDATORS = {
    "vectorRetrieval": "validate_vector_retrieval_acceptance.py",
    "semanticVision": "validate_semantic_vision_acceptance.py",
    "duplexAudio": "validate_duplex_audio_acceptance.py",
}
ASR_LOCALES = {"ar-EG", "ar-MSA", "en", "mixed"}
MINIMUM_ASR_RECORDED_CASES_PER_LOCALE = 30
TTS_LOCALES = {"ar-EG", "ar-MSA", "en", "mixed"}
ASR_THRESHOLDS = {"engine", "maxWer", "maxCer", "maxCriticalTokenErrorRate", "maximumRtf"}
TTS_THRESHOLDS = {"engine", "minimumMosOverall", "maximumRtf"}
THRESHOLD_KEYS = {
    "schemaVersion", "status", "approvedBy", "approvedAtUtc",
    "approvalReference", "asr", "tts",
}


def _load_module(name: str, path: Path) -> ModuleType:
    spec = importlib.util.spec_from_file_location(name, path)
    if spec is None or spec.loader is None:
        raise RuntimeError(f"Could not load validator module: {path.name}")
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


def resolve_bundle_file(raw_path: object, bundle_root: Path) -> Path:
    if not isinstance(raw_path, str) or not raw_path.strip() or "\\" in raw_path:
        raise ValueError("Bundle file paths must be non-empty relative paths using forward slashes.")
    relative = PurePosixPath(raw_path)
    if relative.is_absolute() or "." in relative.parts or ".." in relative.parts:
        raise ValueError("Bundle file paths must not be absolute or contain dot segments.")
    current = bundle_root
    if current.is_symlink():
        raise ValueError("Bundle root must not be a symbolic link.")
    for part in relative.parts:
        current = current / part
        if current.is_symlink():
            raise ValueError(f"Bundle path must not pass through symbolic links: {relative.name}.")
    try:
        resolved_root = bundle_root.resolve(strict=True)
        resolved = bundle_root.joinpath(*relative.parts).resolve(strict=True)
    except OSError as error:
        raise ValueError(f"Bundle file is missing or unreadable: {relative.name}.") from error
    if not resolved.is_relative_to(resolved_root) or not resolved.is_file():
        raise ValueError(f"Bundle path is not a regular file beneath the bundle root: {relative.name}.")
    return resolved


def load_json(path: Path, label: str) -> Any:
    if path.is_symlink():
        raise ValueError(f"{label} must not be a symbolic link.")
    try:
        return json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        raise ValueError(f"Could not read {label}: {error}") from error


def _finite_number(value: object, label: str, minimum: float, maximum: float) -> float:
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        raise ValueError(f"{label} must be a finite number.")
    number = float(value)
    if not math.isfinite(number) or number < minimum or number > maximum:
        raise ValueError(f"{label} must be between {minimum} and {maximum}.")
    return number


def validate_threshold_policy(payload: object) -> list[str]:
    errors: list[str] = []
    if not isinstance(payload, dict) or set(payload) != THRESHOLD_KEYS:
        return ["Quality thresholds must contain exactly the documented approval and ASR/TTS policy fields."]
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("Quality threshold schemaVersion must be integer 1.")
    if payload.get("status") != "APPROVED":
        errors.append("Speech quality thresholds must be explicitly APPROVED by the product owner.")
    if not isinstance(payload.get("approvedBy"), str) or not payload["approvedBy"].strip():
        errors.append("Quality threshold approval must identify the approving product owner.")
    timestamp = payload.get("approvedAtUtc")
    if not isinstance(timestamp, str) or not timestamp.strip():
        errors.append("Quality threshold approval requires an ISO-8601 timestamp.")
    else:
        try:
            parsed = datetime.fromisoformat(timestamp.replace("Z", "+00:00"))
            if parsed.tzinfo is None or parsed.utcoffset() is None:
                errors.append("Quality threshold approval timestamp must include a timezone.")
        except ValueError:
            errors.append("Quality threshold approval timestamp must be valid ISO-8601.")
    reference = payload.get("approvalReference")
    if not isinstance(reference, str) or not reference.strip() or len(reference) > 200:
        errors.append("Quality threshold approvalReference must cite the written owner decision.")

    asr = payload.get("asr")
    if not isinstance(asr, dict) or set(asr) != ASR_LOCALES:
        errors.append("ASR thresholds must cover exactly ar-EG, ar-MSA, en, and mixed.")
        asr = {}
    for locale in sorted(ASR_LOCALES):
        record = asr.get(locale)
        if not isinstance(record, dict) or set(record) != ASR_THRESHOLDS:
            errors.append(f"ASR threshold for {locale} must contain engine, maxWer, maxCer, and maxCriticalTokenErrorRate.")
            continue
        if record.get("engine") != "whisper_cpp_base":
            errors.append(
                f"ASR threshold for {locale} must select whisper_cpp_base because this bundle only accepts the pinned Whisper.cpp benchmark."
            )
        for field in ("maxWer", "maxCer", "maxCriticalTokenErrorRate"):
            try:
                _finite_number(record.get(field), f"ASR {locale} {field}", 0.0, 1.0)
            except ValueError as error:
                errors.append(str(error))
        try:
            _finite_number(record.get("maximumRtf"), f"ASR {locale} maximumRtf", 0.000001, 3600.0)
        except ValueError as error:
            errors.append(str(error))

    tts = payload.get("tts")
    if not isinstance(tts, dict) or set(tts) != TTS_LOCALES:
        errors.append("TTS thresholds must cover exactly ar-EG, ar-MSA, en, and mixed.")
        tts = {}
    for locale in sorted(TTS_LOCALES):
        record = tts.get(locale)
        if not isinstance(record, dict) or set(record) != TTS_THRESHOLDS:
            errors.append(f"TTS threshold for {locale} must contain engine, minimumMosOverall, and maximumRtf.")
            continue
        if not isinstance(record.get("engine"), str) or not record["engine"].strip():
            errors.append(f"TTS threshold for {locale} requires a selected engine.")
        try:
            _finite_number(record.get("minimumMosOverall"), f"TTS {locale} minimumMosOverall", 1.0, 5.0)
        except ValueError as error:
            errors.append(str(error))
        try:
            _finite_number(record.get("maximumRtf"), f"TTS {locale} maximumRtf", 0.000001, 3600.0)
        except ValueError as error:
            errors.append(str(error))
    return errors


def build_asr_metrics(manifest_path: Path) -> tuple[dict[str, Any] | None, list[str]]:
    module = _load_module(
        "layal_full_acceptance_score_speech",
        REPO_ROOT / "tools" / "evaluation" / "score_speech_transcripts.py",
    )
    errors: list[str] = []
    payload = load_json(manifest_path, "ASR corpus manifest")
    errors.extend(module.validate_manifest(payload))
    if errors:
        return None, errors
    errors.extend(module.validate_audio_files(payload, manifest_path))
    if errors:
        return None, errors

    totals: dict[tuple[str, str], list[int]] = defaultdict(lambda: [0, 0, 0, 0, 0, 0, 0])
    locale_cases: dict[str, int] = defaultdict(int)
    for case in payload["cases"]:
        if not module._is_scoring_eligible(case):
            continue
        locale = case["locale"]
        locale_cases[locale] += 1
        hypotheses = case.get("hypotheses", {})
        if not hypotheses:
            errors.append(f"Recorded, approved ASR case '{case['id']}' has no engine hypothesis.")
            continue
        for engine, hypothesis in hypotheses.items():
            word_errors, words, char_errors, characters = module.score_pair(case["referenceText"], hypothesis)
            critical_errors, critical_count = module.score_critical_tokens(case["referenceText"], hypothesis)
            values = totals[(locale, engine)]
            values[0] += word_errors
            values[1] += words
            values[2] += char_errors
            values[3] += characters
            values[4] += 1
            values[5] += critical_errors
            values[6] += critical_count
    for locale in sorted(ASR_LOCALES):
        count = locale_cases.get(locale, 0)
        if count < MINIMUM_ASR_RECORDED_CASES_PER_LOCALE:
            errors.append(
                f"ASR corpus has {count} recorded, human-approved WAV case(s) for {locale}; "
                f"at least {MINIMUM_ASR_RECORDED_CASES_PER_LOCALE} are required for an initial quality gate."
            )
    if errors:
        return None, errors
    return module.build_metrics_report(dict(totals)), []



def validate_asr_benchmark(
    payload: object,
    manifest_path: Path,
    manifest_payload: object,
) -> tuple[dict[str, float], list[str]]:
    """Verify real Whisper RTF evidence against the exact consented WAV manifest."""
    errors: list[str] = []
    if not isinstance(payload, dict):
        return {}, ["Whisper benchmark report must be a JSON object."]
    required_root = {
        "schemaVersion", "runId", "createdAt", "engine", "device",
        "policy", "summary", "samples", "failures",
    }
    if set(payload) != required_root:
        errors.append("Whisper benchmark report must contain exactly the documented root fields.")
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("Whisper benchmark report schemaVersion must be integer 1.")
    if not isinstance(payload.get("runId"), str) or not payload["runId"].strip():
        errors.append("Whisper benchmark report runId is required.")
    created_at = payload.get("createdAt")
    if not isinstance(created_at, str) or not created_at.strip():
        errors.append("Whisper benchmark report createdAt is required.")
    else:
        try:
            created = datetime.fromisoformat(created_at.replace("Z", "+00:00"))
            if created.tzinfo is None or created.utcoffset() is None:
                errors.append("Whisper benchmark createdAt must include a timezone.")
        except ValueError:
            errors.append("Whisper benchmark createdAt must be valid ISO-8601.")

    engine = payload.get("engine")
    if not isinstance(engine, dict):
        errors.append("Whisper benchmark engine identity is missing.")
        engine = {}
    if engine.get("id") != "whisper_cpp_base":
        errors.append("The ASR benchmark must use the pinned production engine id whisper_cpp_base.")
    for field in ("runtimeArchiveSha256", "executableSha256", "modelSha256"):
        value = engine.get(field)
        if not isinstance(value, str) or not re.fullmatch(r"[0-9a-fA-F]{64}", value):
            errors.append(f"Whisper benchmark engine.{field} must be a SHA-256 digest.")

    policy = payload.get("policy")
    if not isinstance(policy, dict):
        errors.append("Whisper benchmark policy record is missing.")
        policy = {}
    for field in (
        "localOnly", "networkAccess", "audioUploaded",
        "sourceManifestModified", "humanReferenceRequired",
        "wallClockIncludesProcessStartup",
    ):
        expected = field not in {"networkAccess", "audioUploaded", "sourceManifestModified"}
        if policy.get(field) is not expected:
            errors.append(f"Whisper benchmark policy.{field} must be {str(expected).lower()}.")

    if not isinstance(manifest_payload, dict) or not isinstance(manifest_payload.get("cases"), list):
        return {}, errors + ["ASR source manifest must contain a cases array."]

    scorer = _load_module(
        "layal_full_acceptance_asr_benchmark_scorer",
        REPO_ROOT / "tools" / "evaluation" / "score_speech_transcripts.py",
    )
    expected_cases = {
        case["id"]: case
        for case in manifest_payload["cases"]
        if isinstance(case, dict) and scorer._is_scoring_eligible(case)
    }
    summary = payload.get("summary")
    if not isinstance(summary, dict):
        errors.append("Whisper benchmark summary is missing.")
        summary = {}
    if type(summary.get("eligibleSamples")) is not int or summary["eligibleSamples"] != len(expected_cases):
        errors.append("Whisper benchmark eligibleSamples must equal the count of consented, human-approved WAV cases.")
    if type(summary.get("passedSamples")) is not int or summary["passedSamples"] != len(expected_cases):
        errors.append("Every consented, human-approved WAV case must pass the Whisper benchmark.")
    if type(summary.get("failedSamples")) is not int or summary["failedSamples"] != 0:
        errors.append("Whisper benchmark failedSamples must be integer zero.")
    failures = payload.get("failures")
    if not isinstance(failures, list) or failures:
        errors.append("Whisper benchmark failures must be an empty array; partial benchmark reports cannot pass.")

    samples = payload.get("samples")
    if not isinstance(samples, list):
        errors.append("Whisper benchmark samples must be an array.")
        samples = []
    observed_ids: set[str] = set()
    rtfs_by_locale: dict[str, list[float]] = defaultdict(list)
    for index, sample in enumerate(samples, start=1):
        prefix = f"Whisper benchmark samples[{index}]"
        if not isinstance(sample, dict):
            errors.append(f"{prefix} must be an object.")
            continue
        case_id = sample.get("caseId")
        if not isinstance(case_id, str) or case_id not in expected_cases:
            errors.append(f"{prefix}.caseId does not identify an eligible source-manifest case.")
            continue
        if case_id in observed_ids:
            errors.append(f"Whisper benchmark duplicates caseId {case_id}.")
            continue
        observed_ids.add(case_id)
        source_case = expected_cases[case_id]
        locale = sample.get("locale")
        if locale != source_case.get("locale") or locale not in ASR_LOCALES:
            errors.append(f"Whisper benchmark locale does not match source manifest for case {case_id}.")
        if sample.get("status") != "passed":
            errors.append(f"Whisper benchmark case {case_id} is not marked passed.")
        transcript = sample.get("transcript")
        if not isinstance(transcript, str) or not transcript.strip():
            errors.append(f"Whisper benchmark case {case_id} has an empty transcript.")
        hypotheses = source_case.get("hypotheses")
        if not isinstance(hypotheses, dict) or hypotheses.get("whisper_cpp_base") != transcript:
            errors.append(f"Whisper benchmark transcript does not match the scored ASR manifest for case {case_id}.")
        audio_digest = sample.get("audioSha256")
        if not isinstance(audio_digest, str) or not re.fullmatch(r"[0-9a-fA-F]{64}", audio_digest):
            errors.append(f"Whisper benchmark case {case_id} has no valid audio SHA-256.")
        else:
            relative_audio = PurePosixPath(source_case["audioAsset"])
            audio_path = manifest_path.parent.joinpath(*relative_audio.parts)
            try:
                actual_digest = hashlib.sha256(audio_path.read_bytes()).hexdigest()
            except OSError as error:
                errors.append(f"Cannot hash source WAV for case {case_id}: {error}.")
            else:
                if actual_digest.lower() != audio_digest.lower():
                    errors.append(f"Whisper benchmark audio SHA-256 does not match source WAV for case {case_id}.")
        try:
            duration = _finite_number(sample.get("audioDurationSeconds"), f"{prefix}.audioDurationSeconds", 0.000001, 120.0)
            wall_clock = _finite_number(sample.get("wallClockMs"), f"{prefix}.wallClockMs", 0.000001, 300000.0)
            rtf = _finite_number(sample.get("realTimeFactor"), f"{prefix}.realTimeFactor", 0.000001, 3600.0)
            calculated_rtf = (wall_clock / 1000.0) / duration
            if not math.isclose(rtf, calculated_rtf, rel_tol=0.02, abs_tol=0.00001):
                errors.append(f"Whisper benchmark case {case_id} RTF does not match measured wall-clock time and WAV duration.")
            if isinstance(locale, str) and locale in ASR_LOCALES:
                rtfs_by_locale[locale].append(rtf)
        except ValueError as error:
            errors.append(str(error))

    missing_ids = sorted(set(expected_cases) - observed_ids)
    if missing_ids:
        errors.append(f"Whisper benchmark is missing {len(missing_ids)} eligible source case(s).")
    if len(observed_ids) != len(expected_cases):
        errors.append("Whisper benchmark sample count must equal the eligible source-manifest case count.")

    for locale in sorted(ASR_LOCALES):
        if len(rtfs_by_locale.get(locale, [])) < MINIMUM_ASR_RECORDED_CASES_PER_LOCALE:
            errors.append(
                f"Whisper benchmark has {len(rtfs_by_locale.get(locale, []))} measured RTF sample(s) for {locale}; "
                f"at least {MINIMUM_ASR_RECORDED_CASES_PER_LOCALE} are required."
            )

    all_rtfs = [sample.get("realTimeFactor") for sample in samples if isinstance(sample, dict)]
    if all_rtfs and all(isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(float(value)) for value in all_rtfs):
        reported_median = summary.get("medianRealTimeFactor")
        actual_median = statistics.median(float(value) for value in all_rtfs)
        if not isinstance(reported_median, (int, float)) or isinstance(reported_median, bool) or not math.isclose(
            float(reported_median), actual_median, rel_tol=0.02, abs_tol=0.00001
        ):
            errors.append("Whisper benchmark medianRealTimeFactor does not match the sample measurements.")

    return {
        locale: max(values)
        for locale, values in rtfs_by_locale.items()
        if values
    }, errors


def validate_quality_results(
    thresholds: dict[str, Any],
    asr_report: dict[str, Any],
    tts_report: dict[str, Any],
    expected_asr_case_counts: dict[str, int] | None = None,
    asr_worst_rtf_by_locale: dict[str, float] | None = None,
) -> list[str]:
    errors: list[str] = []
    asr_metrics = {
        (item["locale"], item["engine"]): item
        for item in asr_report.get("metrics", [])
    }
    tts_metrics = {
        (item["locale"], item["engine"]): item
        for item in tts_report.get("metrics", [])
    }
    for locale in sorted(ASR_LOCALES):
        spec = thresholds["asr"][locale]
        selected = asr_metrics.get((locale, spec["engine"]))
        if selected is None:
            errors.append(f"No ASR metrics exist for selected engine {spec['engine']} in {locale}.")
            continue
        if expected_asr_case_counts is not None:
            expected_count = expected_asr_case_counts.get(locale, 0)
            measured_count = selected.get("cases")
            if type(measured_count) is not int or measured_count != expected_count:
                errors.append(
                    f"ASR {locale}/{spec['engine']} covers {measured_count!r} case(s), "
                    f"but {expected_count} recorded and human-approved WAV cases exist. "
                    "Every approved case must have a hypothesis from the selected engine."
                )
        for metric, limit_key in (
            ("wer", "maxWer"),
            ("cer", "maxCer"),
            ("criticalTokenErrorRate", "maxCriticalTokenErrorRate"),
        ):
            observed = selected.get(metric)
            if observed is None or not isinstance(observed, (int, float)) or isinstance(observed, bool):
                errors.append(f"ASR {locale}/{spec['engine']} has no measured {metric}; it cannot pass the approved threshold.")
            elif float(observed) > float(spec[limit_key]):
                errors.append(
                    f"ASR {locale}/{spec['engine']} {metric}={float(observed):.4f} exceeds approved maximum {float(spec[limit_key]):.4f}."
                )
        if asr_worst_rtf_by_locale is None or locale not in asr_worst_rtf_by_locale:
            errors.append(f"ASR {locale}/{spec['engine']} has no measured Whisper RTF evidence.")
        elif asr_worst_rtf_by_locale[locale] > float(spec["maximumRtf"]):
            errors.append(
                f"ASR {locale}/{spec['engine']} worst RTF={asr_worst_rtf_by_locale[locale]:.4f} "
                f"exceeds approved maximum {float(spec['maximumRtf']):.4f}."
            )

    for locale in sorted(TTS_LOCALES):
        spec = thresholds["tts"][locale]
        selected = tts_metrics.get((locale, spec["engine"]))
        if selected is None:
            errors.append(f"No TTS MOS/RTF metrics exist for selected engine {spec['engine']} in {locale}.")
            continue
        mos = selected.get("mosOverall")
        rtf = selected.get("rtfWorst")
        if not isinstance(mos, (int, float)) or isinstance(mos, bool):
            errors.append(f"TTS {locale}/{spec['engine']} has no measured overall MOS.")
        elif float(mos) < float(spec["minimumMosOverall"]):
            errors.append(
                f"TTS {locale}/{spec['engine']} MOS={float(mos):.3f} is below approved minimum {float(spec['minimumMosOverall']):.3f}."
            )
        if not isinstance(rtf, (int, float)) or isinstance(rtf, bool):
            errors.append(f"TTS {locale}/{spec['engine']} has no measured worst-case RTF.")
        elif float(rtf) > float(spec["maximumRtf"]):
            errors.append(
                f"TTS {locale}/{spec['engine']} worst RTF={float(rtf):.4f} exceeds approved maximum {float(spec['maximumRtf']):.4f}."
            )
    return errors


def validate_performance_comparison(
    payload: object,
    expected_commit_sha: str | None = None,
) -> list[str]:
    if not isinstance(payload, dict):
        return ["Performance comparison must be a JSON object."]
    errors: list[str] = []
    comparison_sha = payload.get("testedCommitSha")
    if not isinstance(comparison_sha, str) or not COMMIT_SHA.fullmatch(comparison_sha):
        errors.append("Performance comparison must identify testedCommitSha as a full Git SHA.")
    elif expected_commit_sha is not None and comparison_sha.lower() != expected_commit_sha.lower():
        errors.append("Performance comparison testedCommitSha must equal the acceptance bundle testedCommitSha.")
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("Performance comparison schemaVersion must be integer 1.")
    if payload.get("comparisonStatus") != "complete":
        errors.append("Performance comparison must have comparisonStatus=complete.")
    if not isinstance(payload.get("scenario"), str) or not payload["scenario"].strip():
        errors.append("Performance comparison must identify one comparable scenario.")
    if not isinstance(payload.get("productVersion"), str) or not payload["productVersion"].strip():
        errors.append("Performance comparison must identify the measured Layal productVersion.")
    tiers = payload.get("tiers")
    if not isinstance(tiers, dict) or set(tiers) != {"low", "mid", "high"}:
        errors.append("Performance comparison must contain low, mid, and high hardware tiers.")
        return errors
    for tier in ("low", "mid", "high"):
        record = tiers.get(tier)
        if not isinstance(record, dict):
            errors.append(f"Performance tier {tier} is missing.")
            continue
        count = record.get("captureCount")
        if type(count) is not int or count < 3:
            errors.append(f"Performance tier {tier} needs at least three completed comparable captures.")
        try:
            cpu_median = _finite_number(record.get("cpuPercentP95Median"), f"{tier}.cpuPercentP95Median", 0.0, 100.0)
            cpu_worst = _finite_number(record.get("cpuPercentP95Worst"), f"{tier}.cpuPercentP95Worst", 0.0, 100.0)
            if cpu_worst < cpu_median:
                errors.append(f"Performance tier {tier} CPU worst value cannot be below its median.")
        except ValueError as error:
            errors.append(str(error))
        for metric in (
            "workingSetMaximumBytesMedian",
            "workingSetMaximumBytesWorst",
            "privateBytesMaximumMedian",
            "privateBytesMaximumWorst",
        ):
            value = record.get(metric)
            if type(value) is not int or value <= 0:
                errors.append(f"Performance tier {tier} {metric} must be a positive integer byte count.")
        for median_name, worst_name in (
            ("workingSetMaximumBytesMedian", "workingSetMaximumBytesWorst"),
            ("privateBytesMaximumMedian", "privateBytesMaximumWorst"),
        ):
            median_value, worst_value = record.get(median_name), record.get(worst_name)
            if type(median_value) is int and type(worst_value) is int and worst_value < median_value:
                errors.append(f"Performance tier {tier} {worst_name} cannot be below its median.")
    return errors


def _validate_schema_bundle(manifest: object) -> list[str]:
    if not isinstance(manifest, dict) or set(manifest) != {"schemaVersion", "testedCommitSha", "reports"}:
        return ["Acceptance bundle must contain exactly schemaVersion, testedCommitSha, and reports."]
    errors: list[str] = []
    if type(manifest.get("schemaVersion")) is not int or manifest["schemaVersion"] != 1:
        errors.append("Acceptance bundle schemaVersion must be integer 1.")
    if not isinstance(manifest.get("testedCommitSha"), str) or not COMMIT_SHA.fullmatch(manifest["testedCommitSha"]):
        errors.append("testedCommitSha must be a full 40-character Git SHA.")
    reports = manifest.get("reports")
    if not isinstance(reports, dict) or set(reports) != REQUIRED_REPORTS:
        errors.append("reports must contain exactly the documented accessibility, camera, microphone, integration, storage, release, ASR, TTS, performance, legal, and threshold paths.")
    return errors


def validate_domain_acceptance_report(
    key: str,
    payload: object,
    report_path: Path,
    expected_commit_sha: str,
) -> list[str]:
    """Run the domain-specific evidence validator using the exact bundle commit."""
    filename = DOMAIN_VALIDATORS.get(key)
    if filename is None:
        raise ValueError(f"Unknown domain acceptance report: {key}")
    module = _load_module(
        f"layal_full_acceptance_{key}",
        REPO_ROOT / "tools" / "evaluation" / filename,
    )
    if key == "duplexAudio":
        # Duplex evidence includes local WAV files relative to its own manifest.
        return module.validate_report(payload, report_path, expected_commit_sha)
    return module.validate_report(payload, expected_commit_sha)


def validate_bundle(manifest: object, manifest_path: Path) -> tuple[dict[str, Any], list[str]]:
    errors = _validate_schema_bundle(manifest)
    summary: dict[str, Any] = {
        "schemaVersion": 1,
        "reportType": "layal-full-product-acceptance",
        "testedCommitSha": manifest.get("testedCommitSha") if isinstance(manifest, dict) else None,
        "gates": {},
    }
    if errors:
        return summary, errors

    bundle_root = manifest_path.parent.resolve()
    tested_sha = manifest["testedCommitSha"].lower()
    paths: dict[str, Path] = {}
    for key in sorted(REQUIRED_REPORTS):
        try:
            paths[key] = resolve_bundle_file(manifest["reports"][key], bundle_root)
        except ValueError as error:
            errors.append(f"{key}: {error}")
    if errors:
        return summary, errors

    validator_files = {
        "accessibility": "validate_accessibility_acceptance.py",
        "camera": "validate_camera_acceptance.py",
        "microphone": "validate_microphone_acceptance.py",
        "integration": "validate_integration_acceptance.py",
        "storage": "validate_storage_acceptance.py",
        "release": "validate_release_acceptance.py",
    }
    for key, filename in validator_files.items():
        try:
            payload = load_json(paths[key], f"{key} acceptance report")
            module = _load_module(
                f"layal_full_acceptance_{key}",
                REPO_ROOT / "tools" / "evaluation" / filename,
            )
            report_errors = module.validate_report(payload, paths[key])
            app_commit = payload.get("appCommit") if isinstance(payload, dict) else None
            if not isinstance(app_commit, str) or app_commit.lower() != tested_sha:
                report_errors.append(f"{key} appCommit must equal testedCommitSha in the bundle.")
            if report_errors:
                errors.extend(f"{key}: {item}" for item in report_errors)
                summary["gates"][key] = "FAIL"
            else:
                summary["gates"][key] = "PASS"
        except Exception as error:
            errors.append(f"{key}: {error}")
            summary["gates"][key] = "FAIL"

    for key in sorted(DOMAIN_VALIDATORS):
        try:
            payload = load_json(paths[key], f"{key} acceptance report")
            report_errors = validate_domain_acceptance_report(
                key, payload, paths[key], tested_sha
            )
            if report_errors:
                errors.extend(f"{key}: {item}" for item in report_errors)
                summary["gates"][key] = "FAIL"
            else:
                summary["gates"][key] = "PASS"
        except Exception as error:
            errors.append(f"{key}: {error}")
            summary["gates"][key] = "FAIL"

    asr_report = None
    asr_manifest_payload = None
    asr_benchmark_rtf: dict[str, float] = {}
    try:
        asr_manifest_payload = load_json(paths["asrManifest"], "ASR corpus manifest")
        asr_report, asr_errors = build_asr_metrics(paths["asrManifest"])
        if asr_errors:
            errors.extend(f"asr: {item}" for item in asr_errors)
            summary["gates"]["asr"] = "FAIL"
        else:
            summary["gates"]["asr"] = "PASS"
    except Exception as error:
        errors.append(f"asr: {error}")
        summary["gates"]["asr"] = "FAIL"

    try:
        benchmark_payload = load_json(paths["asrBenchmark"], "Whisper ASR runtime benchmark")
        asr_benchmark_rtf, benchmark_errors = validate_asr_benchmark(
            benchmark_payload, paths["asrManifest"], asr_manifest_payload
        )
        if benchmark_errors:
            errors.extend(f"asr-benchmark: {item}" for item in benchmark_errors)
            summary["gates"]["asr-benchmark"] = "FAIL"
        else:
            summary["gates"]["asr-benchmark"] = "PASS"
    except Exception as error:
        errors.append(f"asr-benchmark: {error}")
        summary["gates"]["asr-benchmark"] = "FAIL"

    tts_report = None
    try:
        tts_module = _load_module(
            "layal_full_acceptance_score_tts",
            REPO_ROOT / "tools" / "evaluation" / "score_tts_human_listening.py",
        )
        samples = tts_module.load_samples(paths["ttsManifest"])
        tts_report = tts_module.build_report(samples)
        summary["gates"]["tts"] = "PASS"
    except Exception as error:
        errors.append(f"tts: {error}")
        summary["gates"]["tts"] = "FAIL"

    try:
        performance = load_json(paths["performanceComparison"], "field performance comparison")
        performance_errors = validate_performance_comparison(performance, tested_sha)
        if performance_errors:
            errors.extend(f"performance: {item}" for item in performance_errors)
            summary["gates"]["performance"] = "FAIL"
        else:
            summary["gates"]["performance"] = "PASS"
    except Exception as error:
        errors.append(f"performance: {error}")
        summary["gates"]["performance"] = "FAIL"

    try:
        threshold_payload = load_json(paths["qualityThresholds"], "owner-approved speech quality thresholds")
        threshold_errors = validate_threshold_policy(threshold_payload)
        if threshold_errors:
            errors.extend(f"speech-thresholds: {item}" for item in threshold_errors)
            summary["gates"]["speech-thresholds"] = "FAIL"
        elif asr_report is not None and tts_report is not None:
            asr_module = _load_module(
                "layal_full_acceptance_asr_coverage",
                REPO_ROOT / "tools" / "evaluation" / "score_speech_transcripts.py",
            )
            expected_asr_case_counts: dict[str, int] = defaultdict(int)
            for case in asr_manifest_payload.get("cases", []):
                if isinstance(case, dict) and asr_module._is_scoring_eligible(case):
                    expected_asr_case_counts[case["locale"]] += 1
            quality_errors = validate_quality_results(
                threshold_payload, asr_report, tts_report,
                dict(expected_asr_case_counts), asr_benchmark_rtf
            )
            if quality_errors:
                errors.extend(f"speech-quality: {item}" for item in quality_errors)
                summary["gates"]["speech-quality"] = "FAIL"
            else:
                summary["gates"]["speech-quality"] = "PASS"
        else:
            errors.append("Speech thresholds cannot be evaluated because ASR/TTS scoring failed.")
            summary["gates"]["speech-quality"] = "FAIL"
    except Exception as error:
        errors.append(f"speech-thresholds: {error}")
        summary["gates"]["speech-thresholds"] = "FAIL"
        summary["gates"]["speech-quality"] = "FAIL"

    try:
        legal_module = _load_module(
            "layal_full_acceptance_legal",
            REPO_ROOT / "tools" / "evaluation" / "validate_release_legal_readiness.py",
        )
        register_path = REPO_ROOT / "docs" / "ASSET_RIGHTS_REGISTER.csv"
        asset_paths, register_errors = legal_module.read_asset_register(register_path)
        decision = load_json(paths["legalDecision"], "project license and asset-rights decision")
        legal_errors = list(register_errors)
        legal_errors.extend(legal_module.validate_decision(decision, asset_paths, REPO_ROOT))
        if legal_errors:
            errors.extend(f"legal: {item}" for item in legal_errors)
            summary["gates"]["legal"] = "FAIL"
        else:
            summary["gates"]["legal"] = "PASS"
    except Exception as error:
        errors.append(f"legal: {error}")
        summary["gates"]["legal"] = "FAIL"

    try:
        manual_module = _load_module(
            "layal_full_acceptance_manual_release",
            REPO_ROOT / "tools" / "validate_release_readiness.py",
        )
        manual_evidence_path = REPO_ROOT / "docs" / "RELEASE_GATE_EVIDENCE.json"
        manual_evidence = load_json(manual_evidence_path, "manual Windows release acceptance evidence")
        manual_errors = manual_module.validate_manual_acceptance(manual_evidence, tested_sha, REPO_ROOT)
        if manual_errors:
            errors.extend(f"manual-release: {item}" for item in manual_errors)
            summary["gates"]["manual-release"] = "FAIL"
        else:
            summary["gates"]["manual-release"] = "PASS"
    except Exception as error:
        errors.append(f"manual-release: {error}")
        summary["gates"]["manual-release"] = "FAIL"

    summary["overall"] = "PASS" if not errors else "NO-GO"
    summary["limitations"] = [
        "This command validates supplied reports, local WAV assets, and approval records; it does not perform physical tests.",
        "No audio, transcripts, reviewer IDs, camera frames, user names, or secrets are copied into this summary.",
        "Passing requires owner-approved speech-quality thresholds; this tool invents no quality targets.",
        "Legal approval and Authenticode evidence remain independent human/cryptographic decisions.",
    ]
    return summary, errors


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path, help="Local full-product-acceptance.json manifest.")
    parser.add_argument("--output", type=Path, help="Optional local JSON summary output.")
    args = parser.parse_args(argv)
    if args.manifest.is_symlink():
        print("Acceptance manifest must not be a symbolic link.", file=sys.stderr)
        return 2
    try:
        manifest = json.loads(args.manifest.read_text(encoding="utf-8-sig"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read acceptance manifest: {error}", file=sys.stderr)
        return 2
    summary, errors = validate_bundle(manifest, args.manifest)
    if args.output:
        if args.output.exists() and args.output.is_symlink():
            print("Summary output must not be a symbolic link.", file=sys.stderr)
            return 2
        try:
            args.output.parent.mkdir(parents=True, exist_ok=True)
            args.output.write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        except OSError as error:
            print(f"Could not write acceptance summary: {error}", file=sys.stderr)
            return 2
    if errors:
        print("FULL PRODUCT ACCEPTANCE: NO-GO")
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        return 2
    print("FULL PRODUCT ACCEPTANCE: PASS")
    print("All supplied evidence, metrics, owner-approved thresholds, legal approvals, and manual release gates validated.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
