#!/usr/bin/env python3
"""Validate human-reviewed local semantic-vision acceptance evidence.

The validator never opens images, calls a model, or invents model quality. Raw images
remain in a local evidence store; this manifest carries only SHA-256 digests, labels,
model provenance, and pseudonymous review decisions.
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

COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
DIGEST = re.compile(r"^[0-9a-fA-F]{64}$")
REVIEWER_ID = re.compile(r"^[A-Za-z0-9_-]{3,64}$")
CAPTURE_MODES = {"consented-static", "consented-camera-frame"}
TOP_LEVEL_KEYS = {"schemaVersion", "testedCommitSha", "model", "evaluation", "policy"}
MODEL_KEYS = {"provider", "modelId", "revision", "sha256", "licenseStatus",
              "licenseReference", "networkAccess", "dataUploaded"}
POLICY_KEYS = {"status", "approvedBy", "approvedAtUtc", "approvalReference",
               "minimumCasesPerMode", "minimumPrecision", "minimumRecall",
               "maximumUnsupportedClaimRate", "maximumLatencyMs"}


def _is_number(value: object) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(float(value))


def _labels(value: object, label: str) -> set[str]:
    if not isinstance(value, list) or not value:
        raise ValueError(f"{label} must be a non-empty array of labels.")
    result: list[str] = []
    for item in value:
        if not isinstance(item, str) or not item.strip() or item != item.strip():
            raise ValueError(f"{label} must contain non-empty trimmed strings.")
        normalized = item.casefold()
        if normalized in result:
            raise ValueError(f"{label} contains duplicate labels.")
        result.append(normalized)
    return set(result)


def _validate_utc(value: object, label: str) -> None:
    if not isinstance(value, str) or not value.strip():
        raise ValueError(f"{label} must be an ISO-8601 UTC timestamp.")
    try:
        parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
    except ValueError as error:
        raise ValueError(f"{label} must be an ISO-8601 UTC timestamp.") from error
    if parsed.tzinfo is None or parsed.utcoffset() is None or parsed.utcoffset().total_seconds() != 0:
        raise ValueError(f"{label} must include a UTC offset.")


def _validate_policy(policy: object) -> list[str]:
    errors: list[str] = []
    if not isinstance(policy, dict) or set(policy) != POLICY_KEYS:
        return ["policy must contain exactly the documented owner-approved threshold fields."]
    if policy.get("status") != "APPROVED":
        errors.append("Semantic-vision thresholds must be explicitly APPROVED by the product owner.")
    for field in ("approvedBy", "approvalReference"):
        if not isinstance(policy.get(field), str) or not policy[field].strip():
            errors.append(f"policy.{field} is required.")
    try:
        _validate_utc(policy.get("approvedAtUtc"), "policy.approvedAtUtc")
    except ValueError as error:
        errors.append(str(error))
    count = policy.get("minimumCasesPerMode")
    if type(count) is not int or count < 1:
        errors.append("policy.minimumCasesPerMode must be a positive integer.")
    for field in ("minimumPrecision", "minimumRecall", "maximumUnsupportedClaimRate"):
        value = policy.get(field)
        if not _is_number(value) or not 0.0 <= float(value) <= 1.0:
            errors.append(f"policy.{field} must be a finite number between 0 and 1.")
    latency = policy.get("maximumLatencyMs")
    if not _is_number(latency) or float(latency) <= 0:
        errors.append("policy.maximumLatencyMs must be a finite positive number.")
    return errors


def _validate_case(case: object, index: int) -> tuple[dict[str, Any] | None, list[str]]:
    prefix = f"cases[{index}]"
    errors: list[str] = []
    expected_keys = {"caseId", "captureMode", "imageSha256", "latencyMs", "predictions", "reviewers"}
    if not isinstance(case, dict) or set(case) != expected_keys:
        return None, [f"{prefix} must contain exactly caseId, captureMode, imageSha256, latencyMs, predictions, and reviewers."]
    case_id = case.get("caseId")
    if not isinstance(case_id, str) or not case_id.strip() or case_id != case_id.strip():
        errors.append(f"{prefix}.caseId must be a non-empty trimmed identifier.")
    mode = case.get("captureMode")
    if mode not in CAPTURE_MODES:
        errors.append(f"{prefix}.captureMode must be one of {sorted(CAPTURE_MODES)}.")
    digest = case.get("imageSha256")
    if not isinstance(digest, str) or not DIGEST.fullmatch(digest):
        errors.append(f"{prefix}.imageSha256 must be a 64-character SHA-256 digest.")
    latency = case.get("latencyMs")
    if not _is_number(latency) or float(latency) <= 0:
        errors.append(f"{prefix}.latencyMs must be a measured positive number.")
    predictions = case.get("predictions")
    if not isinstance(predictions, list) or not predictions:
        errors.append(f"{prefix}.predictions must be a non-empty array.")
        predictions = []
    prediction_ids: set[str] = set()
    predicted_labels: set[str] = set()
    for p_index, prediction in enumerate(predictions):
        pfx = f"{prefix}.predictions[{p_index}]"
        if not isinstance(prediction, dict) or set(prediction) != {"predictionId", "label", "confidence"}:
            errors.append(f"{pfx} must contain exactly predictionId, label, and confidence.")
            continue
        prediction_id = prediction.get("predictionId")
        if not isinstance(prediction_id, str) or not prediction_id.strip() or prediction_id in prediction_ids:
            errors.append(f"{pfx}.predictionId must be unique and non-empty.")
        else:
            prediction_ids.add(prediction_id)
        label = prediction.get("label")
        if not isinstance(label, str) or not label.strip() or label != label.strip():
            errors.append(f"{pfx}.label must be a non-empty trimmed string.")
        else:
            predicted_labels.add(label.casefold())
        confidence = prediction.get("confidence")
        if not _is_number(confidence) or not 0.0 <= float(confidence) <= 1.0:
            errors.append(f"{pfx}.confidence must be a finite number between 0 and 1.")

    reviewers = case.get("reviewers")
    if not isinstance(reviewers, list) or len(reviewers) < 2:
        errors.append(f"{prefix}.reviewers must contain at least two independent human reviewers.")
        reviewers = []
    reviewer_ids: set[str] = set()
    ground_truth: set[str] | None = None
    supported_sets: list[set[str]] = []
    for r_index, reviewer in enumerate(reviewers):
        rprefix = f"{prefix}.reviewers[{r_index}]"
        if not isinstance(reviewer, dict) or set(reviewer) != {"reviewerId", "groundTruthLabels", "supportedPredictionIds"}:
            errors.append(f"{rprefix} must contain exactly reviewerId, groundTruthLabels, and supportedPredictionIds.")
            continue
        reviewer_id = reviewer.get("reviewerId")
        if not isinstance(reviewer_id, str) or not REVIEWER_ID.fullmatch(reviewer_id) or reviewer_id in reviewer_ids:
            errors.append(f"{rprefix}.reviewerId must be a unique pseudonymous identifier.")
        else:
            reviewer_ids.add(reviewer_id)
        try:
            labels = _labels(reviewer.get("groundTruthLabels"), f"{rprefix}.groundTruthLabels")
            if ground_truth is None:
                ground_truth = labels
            elif labels != ground_truth:
                errors.append(f"{prefix} reviewers disagree on ground-truth labels; adjudication is required.")
        except ValueError as error:
            errors.append(str(error))
        supported = reviewer.get("supportedPredictionIds")
        if not isinstance(supported, list) or any(not isinstance(x, str) for x in supported):
            errors.append(f"{rprefix}.supportedPredictionIds must be an array of prediction IDs.")
            continue
        supported_set = set(supported)
        if len(supported_set) != len(supported) or not supported_set.issubset(prediction_ids):
            errors.append(f"{rprefix}.supportedPredictionIds contains duplicates or unknown prediction IDs.")
        supported_sets.append(supported_set)
    if len(supported_sets) >= 2 and any(s != supported_sets[0] for s in supported_sets[1:]):
        errors.append(f"{prefix} reviewers disagree on visual support for predictions; adjudication is required.")
    return {
        "caseId": case_id,
        "captureMode": mode,
        "groundTruth": ground_truth or set(),
        "predictedLabels": predicted_labels,
        "predictionCount": len(prediction_ids),
        "unsupportedPredictionCount": (
            len(prediction_ids - supported_sets[0]) if supported_sets else 0
        ),
        "latencyMs": float(latency) if _is_number(latency) else 0.0,
    }, errors


def validate_report(payload: object, expected_commit_sha: str | None = None) -> list[str]:
    if not isinstance(payload, dict) or set(payload) != TOP_LEVEL_KEYS:
        return ["Semantic-vision report must contain exactly schemaVersion, testedCommitSha, model, evaluation, and policy."]
    errors: list[str] = []
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    tested_sha = payload.get("testedCommitSha")
    if not isinstance(tested_sha, str) or not COMMIT_SHA.fullmatch(tested_sha):
        errors.append("testedCommitSha must be a full 40-character Git SHA.")
    elif expected_commit_sha and tested_sha.lower() != expected_commit_sha.lower():
        errors.append("testedCommitSha must equal the expected application commit SHA.")

    model = payload.get("model")
    if not isinstance(model, dict) or set(model) != MODEL_KEYS:
        errors.append("model must contain exactly the documented provenance and privacy fields.")
    else:
        for field in ("modelId", "revision", "licenseReference"):
            if not isinstance(model.get(field), str) or not model[field].strip():
                errors.append(f"model.{field} is required.")
        if model.get("provider") != "local":
            errors.append("Semantic-vision acceptance requires a local model provider.")
        if model.get("licenseStatus") != "APPROVED":
            errors.append("Semantic-vision model rights must be APPROVED before acceptance.")
        if model.get("networkAccess") is not False or model.get("dataUploaded") is not False:
            errors.append("Semantic-vision evaluation must remain local with no network access or image upload.")
        digest = model.get("sha256")
        if not isinstance(digest, str) or not DIGEST.fullmatch(digest):
            errors.append("model.sha256 must be a full 64-character model digest.")

    evaluation = payload.get("evaluation")
    if not isinstance(evaluation, dict) or set(evaluation) != {"cases"}:
        errors.append("evaluation must contain exactly a cases array.")
        return errors
    cases = evaluation.get("cases")
    if not isinstance(cases, list) or not cases:
        return errors + ["evaluation.cases must be a non-empty array."]
    seen_ids: set[str] = set()
    summaries: list[dict[str, Any]] = []
    for index, case in enumerate(cases):
        summary, case_errors = _validate_case(case, index)
        errors.extend(case_errors)
        if summary:
            case_id = summary["caseId"]
            if isinstance(case_id, str) and case_id in seen_ids:
                errors.append(f"Duplicate semantic-vision caseId: {case_id}.")
            elif isinstance(case_id, str):
                seen_ids.add(case_id)
            summaries.append(summary)

    policy_errors = _validate_policy(payload.get("policy"))
    errors.extend(policy_errors)
    if policy_errors or not summaries:
        return errors
    mode_counts = {mode: sum(1 for item in summaries if item["captureMode"] == mode) for mode in CAPTURE_MODES}
    minimum = payload["policy"]["minimumCasesPerMode"]
    for mode, count in mode_counts.items():
        if count < minimum:
            errors.append(f"Semantic-vision mode {mode} has {count} case(s); owner policy requires {minimum}.")

    def calculate_metrics(items: list[dict[str, Any]]) -> dict[str, float]:
        true_positive = false_positive = false_negative = unsupported = prediction_total = 0
        for item in items:
            truth = item["groundTruth"]
            predicted = item["predictedLabels"]
            true_positive += len(truth & predicted)
            false_positive += len(predicted - truth)
            false_negative += len(truth - predicted)
            unsupported += item["unsupportedPredictionCount"]
            prediction_total += item["predictionCount"]
        return {
            "precision": true_positive / (true_positive + false_positive) if true_positive + false_positive else 0.0,
            "recall": true_positive / (true_positive + false_negative) if true_positive + false_negative else 0.0,
            "unsupportedClaimRate": unsupported / prediction_total if prediction_total else 1.0,
            "maximumLatencyMs": max((item["latencyMs"] for item in items), default=0.0),
        }

    thresholds = payload["policy"]
    # Evaluate each acquisition path independently. A large static-image set must not
    # hide poor camera-frame precision, recall, latency, or unsupported claims.
    for mode in sorted(CAPTURE_MODES):
        mode_items = [item for item in summaries if item["captureMode"] == mode]
        metrics = calculate_metrics(mode_items)
        if metrics["precision"] < float(thresholds["minimumPrecision"]):
            errors.append(f"Semantic-vision {mode} precision {metrics['precision']:.4f} is below the owner-approved minimum.")
        if metrics["recall"] < float(thresholds["minimumRecall"]):
            errors.append(f"Semantic-vision {mode} recall {metrics['recall']:.4f} is below the owner-approved minimum.")
        if metrics["unsupportedClaimRate"] > float(thresholds["maximumUnsupportedClaimRate"]):
            errors.append(f"Semantic-vision {mode} unsupported-claim rate exceeds the owner-approved maximum.")
        if metrics["maximumLatencyMs"] > float(thresholds["maximumLatencyMs"]):
            errors.append(f"Semantic-vision {mode} measured latency exceeds the owner-approved maximum.")
    return errors


def build_summary(payload: object) -> dict[str, Any]:
    if not isinstance(payload, dict):
        payload = {}
    evaluation = payload.get("evaluation")
    raw_cases = evaluation.get("cases") if isinstance(evaluation, dict) else []
    if not isinstance(raw_cases, list):
        raw_cases = []
    cases: list[dict[str, Any]] = []
    for index, case in enumerate(raw_cases):
        item, errors = _validate_case(case, index)
        if not errors and item is not None:
            cases.append(item)
    tp = fp = fn = unsupported = total = 0
    for item in cases:
        truth, predicted = item["groundTruth"], item["predictedLabels"]
        tp += len(truth & predicted)
        fp += len(predicted - truth)
        fn += len(truth - predicted)
        unsupported += item["unsupportedPredictionCount"]
        total += item["predictionCount"]

    metrics_by_mode: dict[str, dict[str, float]] = {}
    for mode in sorted(CAPTURE_MODES):
        mode_items = [item for item in cases if item["captureMode"] == mode]
        mode_tp = mode_fp = mode_fn = mode_unsupported = mode_total = 0
        for item in mode_items:
            truth, predicted = item["groundTruth"], item["predictedLabels"]
            mode_tp += len(truth & predicted)
            mode_fp += len(predicted - truth)
            mode_fn += len(truth - predicted)
            mode_unsupported += item["unsupportedPredictionCount"]
            mode_total += item["predictionCount"]
        metrics_by_mode[mode] = {
            "caseCount": len(mode_items),
            "precision": mode_tp / (mode_tp + mode_fp) if mode_tp + mode_fp else 0.0,
            "recall": mode_tp / (mode_tp + mode_fn) if mode_tp + mode_fn else 0.0,
            "unsupportedClaimRate": mode_unsupported / mode_total if mode_total else 1.0,
            "maximumMeasuredLatencyMs": max((item["latencyMs"] for item in mode_items), default=None),
        }
    return {
        "schemaVersion": 1,
        "reportType": "layal-semantic-vision-acceptance",
        "testedCommitSha": payload.get("testedCommitSha"),
        "caseCount": len(cases),
        "captureModes": {
            mode: sum(1 for item in cases if item["captureMode"] == mode)
            for mode in sorted(CAPTURE_MODES)
        },
        "metricsByCaptureMode": metrics_by_mode,
        "precision": tp / (tp + fp) if tp + fp else 0.0,
        "recall": tp / (tp + fn) if tp + fn else 0.0,
        "unsupportedClaimRate": unsupported / total if total else 1.0,
        "maximumMeasuredLatencyMs": max((item["latencyMs"] for item in cases), default=None),
        "limitations": [
            "Metrics are computed from reviewer-adjudicated labels; the validator does not inspect image pixels.",
            "Image SHA-256 values are retained only as identifiers; raw images and reviewer IDs are not copied into this summary.",
            "Passing this report does not identify people or establish persistent object identity.",
        ],
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path, help="Local semantic-vision acceptance JSON.")
    parser.add_argument("--expected-commit-sha", help="Optional exact application SHA to enforce.")
    parser.add_argument("--output", type=Path, help="Optional local summary JSON path.")
    args = parser.parse_args(argv)
    if args.manifest.is_symlink():
        print("Semantic-vision manifest must not be a symbolic link.", file=sys.stderr)
        return 2
    if args.expected_commit_sha and not COMMIT_SHA.fullmatch(args.expected_commit_sha):
        print("--expected-commit-sha must be a full Git SHA.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.manifest.read_text(encoding="utf-8-sig"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read semantic-vision manifest: {error}", file=sys.stderr)
        return 2
    errors = validate_report(payload, args.expected_commit_sha)
    if args.output:
        if args.output.exists() and args.output.is_symlink():
            print("Summary output must not be a symbolic link.", file=sys.stderr)
            return 2
        try:
            args.output.parent.mkdir(parents=True, exist_ok=True)
            summary = build_summary(payload)
            args.output.write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        except OSError as error:
            print(f"Could not write semantic-vision summary: {error}", file=sys.stderr)
            return 2
    if errors:
        print("SEMANTIC VISION ACCEPTANCE: NO-GO")
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        return 2
    print("SEMANTIC VISION ACCEPTANCE: PASS")
    print("Owner-approved metrics, local model provenance, dual human review, and both capture modes validated.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
