#!/usr/bin/env python3
"""Score actual local TTS WAV samples using human ratings and measured generation time."""
from __future__ import annotations

import argparse
import json
import math
import os
import statistics
import sys
import tempfile
import wave
from collections import defaultdict
from datetime import datetime, timezone
from pathlib import Path, PurePosixPath

LOCALES = {"ar-EG", "ar-MSA", "en", "mixed"}
RATING_FIELDS = {"naturalness", "intelligibility", "pronunciation", "dialectFit"}
MINIMUM_SAMPLES_PER_LOCALE = 5
MINIMUM_DISTINCT_RATERS_PER_SAMPLE = 3


class TtsEvaluationError(ValueError):
    pass


def _valid_label(value: object, field: str, maximum: int = 80) -> str:
    if not isinstance(value, str) or not value.strip() or len(value.strip()) > maximum:
        raise TtsEvaluationError(f"{field} must be a non-empty string of at most {maximum} characters.")
    return value.strip()


def _positive_number(value: object, field: str, maximum: float = 3600.0) -> float:
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        raise TtsEvaluationError(f"{field} must be a finite positive number.")
    number = float(value)
    if not math.isfinite(number) or number <= 0 or number > maximum:
        raise TtsEvaluationError(f"{field} must be finite, greater than zero, and at most {maximum}.")
    return number


def _audio_path(raw_path: object, manifest_root: Path) -> Path:
    if not isinstance(raw_path, str) or not raw_path.strip() or "\\" in raw_path:
        raise TtsEvaluationError("audioPath must be a relative path using forward slashes.")
    relative = PurePosixPath(raw_path)
    if relative.is_absolute() or ".." in relative.parts or "." in relative.parts:
        raise TtsEvaluationError("audioPath must remain inside audio/.")
    if not relative.parts or relative.parts[0] != "audio" or Path(relative.name).suffix.lower() != ".wav":
        raise TtsEvaluationError("audioPath must reference a WAV file beneath audio/.")
    current = manifest_root
    for part in relative.parts:
        current = current / part
        if current.is_symlink():
            raise TtsEvaluationError("Audio path must not pass through symlinks.")
    try:
        audio_root = (manifest_root / "audio").resolve(strict=True)
        resolved = manifest_root.joinpath(*relative.parts).resolve(strict=True)
    except OSError as error:
        raise TtsEvaluationError(f"Audio file is missing or unreadable: {relative.name}.") from error
    if not resolved.is_relative_to(audio_root) or not resolved.is_file() or resolved.stat().st_size <= 44:
        raise TtsEvaluationError(f"Audio file is empty or outside audio/: {relative.name}.")
    return resolved


def _measure_wav_duration(path: Path) -> float:
    try:
        with wave.open(str(path), "rb") as audio:
            if audio.getcomptype() != "NONE":
                raise TtsEvaluationError(f"{path.name} must be an uncompressed PCM WAV.")
            frames = audio.getnframes()
            rate = audio.getframerate()
            channels = audio.getnchannels()
            width = audio.getsampwidth()
    except (wave.Error, OSError) as error:
        raise TtsEvaluationError(f"Could not read WAV metadata for {path.name}: {error}") from error
    if frames <= 0 or rate <= 0 or channels not in (1, 2) or width not in (2, 3, 4):
        raise TtsEvaluationError(f"{path.name} must be mono/stereo PCM with a valid duration.")
    duration = frames / float(rate)
    if not math.isfinite(duration) or duration <= 0 or duration > 300:
        raise TtsEvaluationError(f"{path.name} duration must be >0 and <=300 seconds.")
    return duration


def load_samples(manifest_path: Path) -> list[dict[str, object]]:
    try:
        payload = json.loads(manifest_path.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        raise TtsEvaluationError(f"Could not read TTS evaluation manifest: {error}") from error
    if not isinstance(payload, dict) or set(payload) != {"schemaVersion", "evaluationPurpose", "samples"}:
        raise TtsEvaluationError("Manifest must contain exactly schemaVersion, evaluationPurpose, and samples.")
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        raise TtsEvaluationError("schemaVersion must be integer 1.")
    if payload.get("evaluationPurpose") != "internal-tts-quality-evaluation":
        raise TtsEvaluationError("evaluationPurpose must be internal-tts-quality-evaluation.")
    samples_payload = payload.get("samples")
    if not isinstance(samples_payload, list):
        raise TtsEvaluationError("samples must be an array.")

    seen_ids: set[str] = set()
    samples: list[dict[str, object]] = []
    root = manifest_path.parent.resolve()
    required = {
        "sampleId", "locale", "engine", "textCaseId",
        "evaluationAuthorization", "modelRightsReviewed",
        "generationWallSeconds", "audioPath", "ratings",
    }
    for index, record in enumerate(samples_payload, start=1):
        prefix = f"samples[{index}]"
        if not isinstance(record, dict) or set(record) != required:
            raise TtsEvaluationError(f"{prefix} must contain exactly the documented fields.")
        sample_id = _valid_label(record.get("sampleId"), prefix + ".sampleId", 64)
        if sample_id in seen_ids:
            raise TtsEvaluationError(f"Duplicate sampleId: {sample_id}.")
        seen_ids.add(sample_id)
        locale = record.get("locale")
        if not isinstance(locale, str) or locale not in LOCALES:
            raise TtsEvaluationError(f"{prefix}.locale must be one of {sorted(LOCALES)}.")
        engine = _valid_label(record.get("engine"), prefix + ".engine")
        text_case_id = _valid_label(record.get("textCaseId"), prefix + ".textCaseId", 80)
        if record.get("evaluationAuthorization") != "APPROVED":
            raise TtsEvaluationError(f"{prefix} must have approved internal evaluation authorization.")
        if record.get("modelRightsReviewed") is not True:
            raise TtsEvaluationError(f"{prefix} model rights must be reviewed before evaluating generated audio.")

        wall_seconds = _positive_number(record.get("generationWallSeconds"), prefix + ".generationWallSeconds")
        audio = _audio_path(record.get("audioPath"), root)
        duration = _measure_wav_duration(audio)
        ratings = record.get("ratings")
        if not isinstance(ratings, list) or len(ratings) < MINIMUM_DISTINCT_RATERS_PER_SAMPLE:
            raise TtsEvaluationError(
                f"{prefix} needs at least {MINIMUM_DISTINCT_RATERS_PER_SAMPLE} human ratings."
            )
        rater_ids: set[str] = set()
        normalized_ratings: list[dict[str, float]] = []
        for rating_index, rating in enumerate(ratings, start=1):
            if not isinstance(rating, dict) or set(rating) != {"raterId", *RATING_FIELDS}:
                raise TtsEvaluationError(f"{prefix}.ratings[{rating_index}] has unsupported fields.")
            rater_id = _valid_label(rating.get("raterId"), "raterId", 64)
            if rater_id in rater_ids:
                raise TtsEvaluationError(f"{prefix} contains duplicate raterId {rater_id}.")
            rater_ids.add(rater_id)
            values: dict[str, float] = {}
            for field in RATING_FIELDS:
                value = rating.get(field)
                if isinstance(value, bool) or not isinstance(value, int) or value < 1 or value > 5:
                    raise TtsEvaluationError(f"{prefix} {field} ratings must be integer scores from 1 to 5.")
                values[field] = float(value)
            normalized_ratings.append(values)
        if len(rater_ids) < MINIMUM_DISTINCT_RATERS_PER_SAMPLE:
            raise TtsEvaluationError(f"{prefix} requires at least three distinct human raters.")

        samples.append({
            "sampleId": sample_id,
            "locale": locale,
            "engine": engine,
            "textCaseId": text_case_id,
            "durationSeconds": duration,
            "generationWallSeconds": wall_seconds,
            "rtf": wall_seconds / duration,
            "ratings": normalized_ratings,
        })

    if not samples:
        raise TtsEvaluationError("At least one TTS sample is required.")
    return samples


def build_report(samples: list[dict[str, object]]) -> dict[str, object]:
    grouped: dict[tuple[str, str], list[dict[str, object]]] = defaultdict(list)
    for sample in samples:
        grouped[(str(sample["locale"]), str(sample["engine"]))].append(sample)

    insufficient = [
        f"{locale}/{engine} ({len(items)} sample(s))"
        for (locale, engine), items in sorted(grouped.items())
        if len(items) < MINIMUM_SAMPLES_PER_LOCALE
    ]
    missing_locales = sorted(LOCALES - {locale for locale, _ in grouped})
    if missing_locales or insufficient:
        details = []
        if missing_locales:
            details.append("missing locales: " + ", ".join(missing_locales))
        if insufficient:
            details.append("insufficient locale/engine groups: " + ", ".join(insufficient))
        raise TtsEvaluationError(
            "At least five WAV samples are required for every locale/engine pair; " + "; ".join(details)
        )

    metrics: list[dict[str, object]] = []
    for (locale, engine), items in sorted(grouped.items()):
        all_ratings = [rating for item in items for rating in item["ratings"]]
        sample_rating_means = []
        for item in items:
            means_by_dimension = {
                field: statistics.mean(rating[field] for rating in item["ratings"])
                for field in sorted(RATING_FIELDS)
            }
            sample_rating_means.append({
                "overall": statistics.mean(means_by_dimension.values()),
                **means_by_dimension,
            })

        rtfs = [float(item["rtf"]) for item in items]
        metrics.append({
            "locale": locale,
            "engine": engine,
            "sampleCount": len(items),
            "humanRatingCount": len(all_ratings),
            "mosOverall": round(statistics.mean(item["overall"] for item in sample_rating_means), 3),
            "mosByDimension": {
                field: round(statistics.mean(item[field] for item in sample_rating_means), 3)
                for field in sorted(RATING_FIELDS)
            },
            "rtfMedian": round(statistics.median(rtfs), 4),
            "rtfWorst": round(max(rtfs), 4),
        })

    return {
        "schemaVersion": 1,
        "reportType": "layal-tts-human-listening",
        "generatedAtUtc": datetime.now(timezone.utc).isoformat(),
        "scoring": {
            "ratingScale": "1 (poor) to 5 (excellent)",
            "mosOverall": "Arithmetic mean of naturalness, intelligibility, pronunciation, and dialectFit ratings from human listeners.",
            "rtf": "Recorded generation wall-clock seconds divided by PCM WAV duration seconds; lower is faster.",
        },
        "metrics": metrics,
        "limitations": [
            "Human MOS is subjective; reviewers must listen to the complete clip and use the same rubric.",
            "The report omits audio, text, reviewer identifiers, sample identifiers, and local file paths.",
            "At least five samples per locale and three distinct human raters per sample are required.",
            "No automatic release threshold is selected; the product owner must approve per-locale targets.",
        ],
    }


def write_report(report: dict[str, object], output_path: Path) -> None:
    output_path.parent.mkdir(parents=True, exist_ok=True)
    temporary_name = None
    try:
        with tempfile.NamedTemporaryFile(
            mode="w", encoding="utf-8", dir=output_path.parent,
            prefix=output_path.name + ".", suffix=".tmp", delete=False
        ) as temporary:
            temporary.write(json.dumps(report, ensure_ascii=False, indent=2) + "\n")
            temporary.flush()
            os.fsync(temporary.fileno())
            temporary_name = temporary.name
        os.replace(temporary_name, output_path)
    finally:
        if temporary_name and os.path.exists(temporary_name):
            os.unlink(temporary_name)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path, help="Path to tts-human-listening-manifest.json.")
    parser.add_argument("--output", type=Path, default=Path("artifacts/speech/tts-human-listening-report.json"))
    args = parser.parse_args(argv)
    try:
        samples = load_samples(args.manifest)
        report = build_report(samples)
        write_report(report, args.output)
    except (TtsEvaluationError, OSError) as error:
        print(f"TTS evaluation failed: {error}", file=sys.stderr)
        return 2
    print(f"PASS: scored {len(samples)} human-rated TTS samples.")
    for metric in report["metrics"]:
        print(
            f"{metric['locale']} / {metric['engine']}: samples={metric['sampleCount']}, "
            f"MOS={metric['mosOverall']:.3f}, RTF median/worst={metric['rtfMedian']:.4f}/{metric['rtfWorst']:.4f}"
        )
    print(f"Report: {args.output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
