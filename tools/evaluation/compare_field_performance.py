#!/usr/bin/env python3
"""Aggregate repeated Layal field captures without inventing unmeasured metrics.

The operator explicitly labels every capture as low, mid, or high hardware.
The label is not inferred from host metadata. Only completed schema-v1 captures
from Collect-LayalFieldPerformance.ps1 are accepted.
"""
from __future__ import annotations

import argparse
import csv
import json
import math
import os
import re
import statistics
import sys
import tempfile
from datetime import datetime, timezone
from pathlib import Path

TIERS = ("low", "mid", "high")
COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
MINIMUM_CAPTURES_PER_TIER = 3


class CaptureError(ValueError):
    """A field capture is incomplete, malformed, or incomparable."""


def _number(value: object, label: str, *, maximum: float | None = None) -> float:
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        raise CaptureError(f"{label} must be a finite number.")
    result = float(value)
    if not math.isfinite(result) or result < 0:
        raise CaptureError(f"{label} must be a finite non-negative number.")
    if maximum is not None and result > maximum:
        raise CaptureError(f"{label} must not exceed {maximum}.")
    return result


def _positive_integer(value: object, label: str) -> int:
    if isinstance(value, bool) or not isinstance(value, int) or value < 1:
        raise CaptureError(f"{label} must be a positive integer.")
    return value


def parse_capture_spec(spec: str) -> tuple[str, Path]:
    tier, separator, raw_path = spec.partition("=")
    tier = tier.strip().lower()
    if not separator or tier not in TIERS or not raw_path.strip():
        raise CaptureError(
            "Each --capture must be TIER=PATH, where TIER is low, mid, or high."
        )
    path = Path(raw_path.strip()).expanduser()
    if path.is_symlink():
        raise CaptureError(f"Capture manifest must not be a symbolic link: {path.name}")
    return tier, path


def load_capture(tier: str, path: Path) -> dict[str, object]:
    if tier not in TIERS:
        raise CaptureError(f"Unsupported hardware tier: {tier}")
    if path.is_symlink():
        raise CaptureError(f"Capture manifest must not be a symbolic link: {path.name}")
    try:
        resolved = path.resolve(strict=True)
        payload = json.loads(resolved.read_text(encoding="utf-8-sig"))
    except OSError as exc:
        raise CaptureError(f"Cannot read capture manifest {path.name}: {exc}") from exc
    except json.JSONDecodeError as exc:
        raise CaptureError(f"Capture manifest {path.name} is not valid JSON: {exc}") from exc

    if not isinstance(payload, dict):
        raise CaptureError(f"Capture manifest {path.name} must contain a JSON object.")
    if payload.get("schemaVersion") != 1:
        raise CaptureError(f"Capture manifest {path.name} must use schemaVersion 1.")
    if payload.get("captureStatus") != "complete":
        raise CaptureError(f"Capture manifest {path.name} is not marked complete.")

    app_commit_sha = payload.get("appCommitSha")
    if not isinstance(app_commit_sha, str) or not COMMIT_SHA.fullmatch(app_commit_sha):
        raise CaptureError(f"Capture manifest {path.name} must identify the exact tested appCommitSha as a full Git SHA.")
    scenario = payload.get("scenario")
    if not isinstance(scenario, str) or not scenario.strip():
        raise CaptureError(f"Capture manifest {path.name} has no scenario label.")
    duration = _number(payload.get("durationSeconds"), "durationSeconds")
    if duration <= 0:
        raise CaptureError("durationSeconds must be greater than zero.")
    sample_count = _positive_integer(payload.get("sampleCount"), "sampleCount")
    if sample_count < 2:
        raise CaptureError("A field capture must contain at least two samples.")

    application = payload.get("application")
    if not isinstance(application, dict) or application.get("processName") != "Layal":
        raise CaptureError("Capture must identify the measured process as Layal.")
    product_version = application.get("productVersion")
    if not isinstance(product_version, str) or not product_version.strip():
        raise CaptureError("Capture must identify the Layal productVersion.")

    summary = payload.get("summary")
    if not isinstance(summary, dict):
        raise CaptureError("Capture must contain a summary object.")
    cpu_p95 = _number(summary.get("cpuPercentP95"), "summary.cpuPercentP95", maximum=100.0)
    working_set = _positive_integer(summary.get("workingSetMaximumBytes"), "summary.workingSetMaximumBytes")
    private_bytes = _positive_integer(summary.get("privateBytesMaximum"), "summary.privateBytesMaximum")

    return {
        "tier": tier,
        "appCommitSha": app_commit_sha.lower(),
        "scenario": scenario.strip(),
        "productVersion": product_version.strip(),
        "durationSeconds": duration,
        "sampleCount": sample_count,
        "cpuPercentP95": cpu_p95,
        "workingSetMaximumBytes": working_set,
        "privateBytesMaximum": private_bytes,
    }


def percentile(values: list[float], fraction: float) -> float:
    if not values:
        raise CaptureError("Cannot calculate a percentile from an empty series.")
    ordered = sorted(values)
    position = (len(ordered) - 1) * fraction
    lower = math.floor(position)
    upper = math.ceil(position)
    if lower == upper:
        return float(ordered[lower])
    weight = position - lower
    return float(ordered[lower] * (1.0 - weight) + ordered[upper] * weight)


def build_comparison(specs: list[str]) -> dict[str, object]:
    if not specs:
        raise CaptureError("Provide at least one --capture TIER=PATH.")

    captures_by_tier: dict[str, list[dict[str, object]]] = {tier: [] for tier in TIERS}
    for spec in specs:
        tier, path = parse_capture_spec(spec)
        captures_by_tier[tier].append(load_capture(tier, path))

    for tier in TIERS:
        count = len(captures_by_tier[tier])
        if count < MINIMUM_CAPTURES_PER_TIER:
            raise CaptureError(
                f"Tier '{tier}' has {count} capture(s); at least "
                f"{MINIMUM_CAPTURES_PER_TIER} are required."
            )

    captures = [capture for tier in TIERS for capture in captures_by_tier[tier]]
    commit_shas = {capture["appCommitSha"] for capture in captures}
    scenarios = {capture["scenario"] for capture in captures}
    versions = {capture["productVersion"] for capture in captures}
    if len(commit_shas) != 1:
        raise CaptureError("All captures must target the exact same tested appCommitSha.")
    if len(scenarios) != 1:
        raise CaptureError("All captures must use the same scenario label.")
    if len(versions) != 1:
        raise CaptureError("All captures must use the same Layal productVersion.")

    tier_reports: dict[str, dict[str, object]] = {}
    for tier in TIERS:
        items = captures_by_tier[tier]
        cpu = [float(item["cpuPercentP95"]) for item in items]
        working_set = [float(item["workingSetMaximumBytes"]) for item in items]
        private_bytes = [float(item["privateBytesMaximum"]) for item in items]
        tier_reports[tier] = {
            "captureCount": len(items),
            "cpuPercentP95Median": round(statistics.median(cpu), 2),
            "cpuPercentP95Worst": round(max(cpu), 2),
            "workingSetMaximumBytesMedian": int(statistics.median(working_set)),
            "workingSetMaximumBytesWorst": int(max(working_set)),
            "privateBytesMaximumMedian": int(statistics.median(private_bytes)),
            "privateBytesMaximumWorst": int(max(private_bytes)),
        }

    return {
        "schemaVersion": 1,
        "comparisonStatus": "complete",
        "generatedAtUtc": datetime.now(timezone.utc).isoformat(),
        "testedCommitSha": next(iter(commit_shas)),
        "scenario": next(iter(scenarios)),
        "productVersion": next(iter(versions)),
        "minimumCapturesPerTier": MINIMUM_CAPTURES_PER_TIER,
        "tiers": tier_reports,
        "limitations": [
            "Hardware tiers are supplied by the operator; this tool does not infer device class.",
            "The report aggregates capture-level summaries; it does not combine raw samples.",
            "GPU/VRAM per process, temperature, first-token latency, WER, CER, and MOS remain unmeasured unless separately evaluated.",
            "Device identifiers, usernames, absolute input paths, transcripts, and audio are not copied into the comparison report.",
        ],
    }


def _atomic_write(path: Path, content: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary_name = None
    try:
        with tempfile.NamedTemporaryFile(
            mode="w", encoding="utf-8", newline="", dir=path.parent,
            prefix=path.name + ".", suffix=".tmp", delete=False
        ) as temporary:
            temporary.write(content)
            temporary.flush()
            os.fsync(temporary.fileno())
            temporary_name = temporary.name
        os.replace(temporary_name, path)
    finally:
        if temporary_name and os.path.exists(temporary_name):
            os.unlink(temporary_name)


def write_reports(report: dict[str, object], output_dir: Path) -> tuple[Path, Path]:
    output_dir.mkdir(parents=True, exist_ok=True)
    json_path = output_dir / "field-performance-comparison.json"
    csv_path = output_dir / "field-performance-comparison.csv"
    _atomic_write(json_path, json.dumps(report, ensure_ascii=False, indent=2) + "\n")

    tiers = report["tiers"]
    assert isinstance(tiers, dict)
    columns = [
        "tier", "capture_count", "app_commit_sha", "scenario", "product_version",
        "cpu_percent_p95_median", "cpu_percent_p95_worst",
        "working_set_maximum_bytes_median", "working_set_maximum_bytes_worst",
        "private_bytes_maximum_median", "private_bytes_maximum_worst",
    ]
    from io import StringIO
    buffer = StringIO(newline="")
    writer = csv.DictWriter(buffer, fieldnames=columns)
    writer.writeheader()
    for tier in TIERS:
        values = tiers[tier]
        writer.writerow({
            "tier": tier,
            "capture_count": values["captureCount"],
            "app_commit_sha": report["testedCommitSha"],
            "scenario": report["scenario"],
            "product_version": report["productVersion"],
            "cpu_percent_p95_median": values["cpuPercentP95Median"],
            "cpu_percent_p95_worst": values["cpuPercentP95Worst"],
            "working_set_maximum_bytes_median": values["workingSetMaximumBytesMedian"],
            "working_set_maximum_bytes_worst": values["workingSetMaximumBytesWorst"],
            "private_bytes_maximum_median": values["privateBytesMaximumMedian"],
            "private_bytes_maximum_worst": values["privateBytesMaximumWorst"],
        })
    _atomic_write(csv_path, buffer.getvalue())
    return json_path, csv_path


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="Compare repeated Layal field captures from low, mid, and high Windows devices."
    )
    parser.add_argument(
        "--capture", action="append", default=[], metavar="TIER=PATH",
        help="Completed performance-capture.json; repeat at least 3 times per tier.",
    )
    parser.add_argument(
        "--output-dir", type=Path,
        default=Path("artifacts/field-performance/comparison"),
        help="Local output directory (default: artifacts/field-performance/comparison).",
    )
    args = parser.parse_args(argv)

    try:
        report = build_comparison(args.capture)
        json_path, csv_path = write_reports(report, args.output_dir)
    except (CaptureError, OSError) as exc:
        print(f"Field performance comparison failed: {exc}", file=sys.stderr)
        return 2

    print(f"Comparison complete for scenario '{report['scenario']}' and Layal {report['productVersion']}.")
    print(f"JSON: {json_path}")
    print(f"CSV: {csv_path}")
    for tier in TIERS:
        values = report["tiers"][tier]
        print(
            f"{tier}: captures={values['captureCount']}, "
            f"CPU P95 median/worst={values['cpuPercentP95Median']:.2f}%/"
            f"{values['cpuPercentP95Worst']:.2f}%"
        )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
