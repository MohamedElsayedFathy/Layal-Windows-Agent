#!/usr/bin/env python3
"""Audit consented Layal speech recordings without transcribing or changing them.

The report contains waveform-level diagnostics and aggregate corpus coverage only.
It never records audio, calls ASR, modifies the source manifest, or uploads data.
"""
from __future__ import annotations

import argparse
import hashlib
import importlib.util
import json
import math
import os
import stat
import struct
import sys
import tempfile
import wave
from collections import Counter, defaultdict
from datetime import datetime, timezone
from pathlib import Path, PurePosixPath
from typing import Any

MAX_AUDIO_BYTES = 64 * 1024 * 1024
MAX_AUDIO_SECONDS = 120.0
EXPECTED_SAMPLE_RATE = 16000
EXPECTED_CHANNELS = 1
EXPECTED_SAMPLE_WIDTH = 2
CLIPPING_SAMPLE_THRESHOLD = 32760
LOW_LEVEL_SAMPLE_THRESHOLD = 64
CLIPPING_REVIEW_PERCENT = 0.1
LOW_LEVEL_REVIEW_PERCENT = 99.5
DBFS_FLOOR = -120.0
REPO_ROOT = Path(__file__).resolve().parents[2]


def _is_within(path: Path, parent: Path) -> bool:
    try:
        path.relative_to(parent)
        return True
    except ValueError:
        return False


def _reject_reparse_ancestors(path: Path, label: str) -> None:
    absolute = Path(os.path.abspath(path))
    current = Path(absolute.anchor)
    for component in absolute.parts[1:]:
        current = current / component
        if _is_reparse_point(current):
            raise ValueError(f"{label} must not pass through symbolic links or Windows reparse points.")


def _load_scorer():
    """Reuse the existing consent, reference-review, and manifest contract."""
    path = Path(__file__).resolve().with_name("score_speech_transcripts.py")
    spec = importlib.util.spec_from_file_location("layal_speech_audit_scorer", path)
    if spec is None or spec.loader is None:
        raise RuntimeError("Could not load Layal's speech manifest validator.")
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


SCORER = _load_scorer()


def _is_reparse_point(path: Path) -> bool:
    try:
        metadata = path.lstat()
    except FileNotFoundError:
        return False
    if stat.S_ISLNK(metadata.st_mode):
        return True
    attributes = getattr(metadata, "st_file_attributes", 0)
    reparse_flag = getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400)
    return bool(attributes & reparse_flag)


def _require_no_reparse_path(root: Path, candidate: Path) -> None:
    if _is_reparse_point(root):
        raise ValueError("The audio directory must not be a symbolic link or Windows reparse point.")
    current = root
    try:
        relative = candidate.relative_to(root)
    except ValueError as error:
        raise ValueError("An audio asset resolved outside the collection audio directory.") from error
    for component in relative.parts:
        current = current / component
        if _is_reparse_point(current):
            raise ValueError("An audio asset path must not contain symbolic links or Windows reparse points.")


def _resolve_audio_path(manifest_path: Path, case: dict[str, Any]) -> Path:
    asset = case.get("audioAsset")
    if not isinstance(asset, str) or not asset:
        raise ValueError(f"Recorded case {case.get('id', '<unknown>')} has no audioAsset.")
    relative = PurePosixPath(asset)
    if (
        relative.is_absolute()
        or "\\" in asset
        or ".." in relative.parts
        or not asset.startswith("audio/")
        or relative.suffix.casefold() != ".wav"
    ):
        raise ValueError(f"Recorded case {case.get('id', '<unknown>')} has an unsafe audioAsset path.")

    manifest_root = manifest_path.parent.resolve(strict=True)
    audio_root = manifest_root / "audio"
    if _is_reparse_point(audio_root):
        raise ValueError("The audio directory must not be a symbolic link or Windows reparse point.")
    candidate = manifest_root.joinpath(*relative.parts)
    _require_no_reparse_path(audio_root, candidate)
    try:
        resolved_root = audio_root.resolve(strict=True)
        resolved = candidate.resolve(strict=True)
    except OSError as error:
        raise ValueError(f"Recorded audio for case {case.get('id', '<unknown>')} is missing or unreadable.") from error
    if not resolved.is_relative_to(resolved_root) or not resolved.is_file():
        raise ValueError(f"Recorded audio for case {case.get('id', '<unknown>')} is outside audio/.")
    size = resolved.stat().st_size
    if size <= 44 or size > MAX_AUDIO_BYTES:
        raise ValueError(
            f"Recorded audio for case {case.get('id', '<unknown>')} must be larger than 44 bytes "
            f"and no more than {MAX_AUDIO_BYTES} bytes."
        )
    return resolved


def _to_dbfs(level: float) -> float:
    if level <= 0:
        return DBFS_FLOOR
    return max(DBFS_FLOOR, 20.0 * math.log10(level))


def _sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def inspect_wav(path: Path) -> dict[str, Any]:
    """Read PCM samples in bounded chunks and return signal-only measurements."""
    try:
        with wave.open(str(path), "rb") as audio:
            channels = audio.getnchannels()
            sample_rate = audio.getframerate()
            sample_width = audio.getsampwidth()
            frame_count = audio.getnframes()
            compression = audio.getcomptype()
            if (
                channels != EXPECTED_CHANNELS
                or sample_rate != EXPECTED_SAMPLE_RATE
                or sample_width != EXPECTED_SAMPLE_WIDTH
                or compression != "NONE"
            ):
                raise ValueError(
                    "WAV must be uncompressed mono 16 kHz / 16-bit PCM "
                    f"(found channels={channels}, rate={sample_rate}, width={sample_width}, compression={compression})."
                )
            if frame_count <= 0:
                raise ValueError("WAV contains no PCM frames.")
            duration = frame_count / float(sample_rate)
            if duration <= 0 or duration > MAX_AUDIO_SECONDS:
                raise ValueError(f"WAV duration must be greater than zero and at most {MAX_AUDIO_SECONDS:g} seconds.")

            sample_count = 0
            sum_squares = 0
            sum_samples = 0
            peak = 0
            clipped_samples = 0
            low_level_samples = 0
            while True:
                block = audio.readframes(32768)
                if not block:
                    break
                if len(block) % 2:
                    raise ValueError("WAV data contains an incomplete 16-bit PCM sample.")
                for (sample,) in struct.iter_unpack("<h", block):
                    magnitude = abs(sample)
                    sample_count += 1
                    sum_squares += sample * sample
                    sum_samples += sample
                    peak = max(peak, magnitude)
                    if magnitude >= CLIPPING_SAMPLE_THRESHOLD:
                        clipped_samples += 1
                    if magnitude < LOW_LEVEL_SAMPLE_THRESHOLD:
                        low_level_samples += 1
    except (wave.Error, EOFError, OSError) as error:
        raise ValueError(f"Could not read PCM WAV: {error}") from error

    if sample_count != frame_count:
        raise ValueError("WAV sample count does not match its declared frame count.")
    if sample_count == 0:
        raise ValueError("WAV contains no PCM samples.")

    rms = math.sqrt(sum_squares / sample_count) / 32768.0
    peak_level = peak / 32768.0
    clipped_percent = 100.0 * clipped_samples / sample_count
    low_level_percent = 100.0 * low_level_samples / sample_count
    rms_dbfs = round(_to_dbfs(rms), 3)
    peak_dbfs = round(_to_dbfs(peak_level), 3)
    dc_offset_full_scale = round((sum_samples / sample_count) / 32768.0, 6)

    flags: list[str] = []
    # These are diagnostics aligned with the existing microphone signal analyzer.
    # They prompt review only; they are not speech detection or a pass/fail quality gate.
    if rms_dbfs < -60.0:
        flags.append("veryLowRmsLevel")
    if peak_dbfs < -55.0:
        flags.append("veryLowPeakLevel")
    if clipped_percent >= CLIPPING_REVIEW_PERCENT:
        flags.append("clippingLikely")
    if low_level_percent >= LOW_LEVEL_REVIEW_PERCENT:
        flags.append("mostlyLowLevelSamples")

    return {
        "durationSeconds": round(duration, 4),
        "sampleCount": sample_count,
        "audioBytes": path.stat().st_size,
        "rmsDbfs": rms_dbfs,
        "peakDbfs": peak_dbfs,
        "dcOffsetFullScale": dc_offset_full_scale,
        "clippedSamplePercent": round(clipped_percent, 4),
        "lowLevelSamplePercent": round(low_level_percent, 3),
        "flags": flags,
    }


def build_audit_report(manifest_path: Path) -> dict[str, Any]:
    """Validate the collection and calculate privacy-minimized waveform diagnostics."""
    _reject_reparse_ancestors(manifest_path, "The manifest path")
    manifest_root = manifest_path.parent.absolute()
    if _is_within(manifest_root.resolve(strict=True), REPO_ROOT):
        raise ValueError("The speech collection manifest must be stored outside the Git repository.")
    if _is_reparse_point(manifest_path):
        raise ValueError("The manifest must not be a symbolic link or Windows reparse point.")
    try:
        payload = json.loads(manifest_path.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        raise ValueError(f"Could not read speech collection manifest: {error}") from error

    errors = SCORER.validate_manifest(payload)
    if errors:
        raise ValueError("Speech manifest validation failed:\n- " + "\n- ".join(errors))
    audio_errors = SCORER.validate_audio_files(payload, manifest_path)
    if audio_errors:
        raise ValueError("Speech audio validation failed:\n- " + "\n- ".join(audio_errors))

    cases = payload["cases"]
    locale_counts: dict[str, dict[str, Any]] = {}
    speaker_counts: dict[str, Counter[str]] = defaultdict(Counter)
    recorded_records: list[dict[str, Any]] = []
    digest_to_indices: dict[str, list[int]] = defaultdict(list)

    for case_index, case in enumerate(cases, start=1):
        locale = case["locale"]
        locale_summary = locale_counts.setdefault(
            locale,
            {"promptCases": 0, "recordedSamples": 0, "approvedReferenceSamples": 0},
        )
        locale_summary["promptCases"] += 1
        if case.get("recordingStatus", "not-recorded") != "recorded":
            continue

        audio_path = _resolve_audio_path(manifest_path, case)
        measurements = inspect_wav(audio_path)
        digest = _sha256_file(audio_path)
        review = case.get("referenceReview", {})
        approved = isinstance(review, dict) and review.get("status") == "approved"
        speaker_id = case["speakerId"]

        locale_summary["recordedSamples"] += 1
        if approved:
            locale_summary["approvedReferenceSamples"] += 1
        speaker_counts[locale][speaker_id] += 1

        record = {
            "caseIndex": case_index,
            "locale": locale,
            "referenceApproved": approved,
            "humanReviewRequired": True,
            **measurements,
        }
        if digest in digest_to_indices:
            record["flags"] = sorted(set(record["flags"] + ["duplicateAudioContent"]))
            for prior_index in digest_to_indices[digest]:
                previous = recorded_records[prior_index]
                previous["flags"] = sorted(set(previous["flags"] + ["duplicateAudioContent"]))
        digest_to_indices[digest].append(len(recorded_records))
        recorded_records.append(record)

    locale_report = []
    for locale in sorted(locale_counts):
        summary = locale_counts[locale]
        per_speaker = speaker_counts[locale]
        speaker_sample_counts = list(per_speaker.values())
        locale_report.append({
            "locale": locale,
            **summary,
            "notRecordedSamples": summary["promptCases"] - summary["recordedSamples"],
            "distinctSpeakerCount": len(per_speaker),
            "minimumSamplesPerSpeaker": min(speaker_sample_counts) if speaker_sample_counts else None,
            "maximumSamplesPerSpeaker": max(speaker_sample_counts) if speaker_sample_counts else None,
            "largestSpeakerSharePercent": (
                round(100.0 * max(speaker_sample_counts) / summary["recordedSamples"], 2)
                if speaker_sample_counts and summary["recordedSamples"] else None
            ),
        })

    recorded_count = sum(item["recordedSamples"] for item in locale_counts.values())
    approved_count = sum(item["approvedReferenceSamples"] for item in locale_counts.values())
    duplicate_groups = sum(1 for indices in digest_to_indices.values() if len(indices) > 1)
    duplicate_samples = sum(len(indices) for indices in digest_to_indices.values() if len(indices) > 1)

    return {
        "schemaVersion": 1,
        "reportType": "layal-speech-recording-signal-audit",
        "generatedAtUtc": datetime.now(timezone.utc).isoformat(),
        "policy": {
            "localOnly": True,
            "audioUploaded": False,
            "asrExecuted": False,
            "sourceManifestModified": False,
            "transcriptsIncluded": False,
            "speakerIdentifiersIncluded": False,
            "audioPathsIncluded": False,
            "audioHashesIncluded": False,
            "waveformMetricsAreNotSpeechRecognition": True,
            "humanReviewRequiredForEveryRecording": True,
            "reviewFlagsAreNotAutomaticPassFail": True,
        },
        "summary": {
            "promptCases": len(cases),
            "recordedSamples": recorded_count,
            "notRecordedSamples": len(cases) - recorded_count,
            "approvedReferenceSamples": approved_count,
            "pendingReferenceSamples": recorded_count - approved_count,
            "distinctSpeakers": len({speaker for items in speaker_counts.values() for speaker in items}),
            "duplicateAudioGroups": duplicate_groups,
            "duplicateAudioSamples": duplicate_samples,
        },
        "locales": locale_report,
        "samples": recorded_records,
        "signalReviewRules": {
            "rmsDbfsBelow": -60.0,
            "peakDbfsBelow": -55.0,
            "clippedSamplePercentAtLeast": CLIPPING_REVIEW_PERCENT,
            "lowLevelSampleAmplitudeBelow": LOW_LEVEL_SAMPLE_THRESHOLD,
            "lowLevelSamplePercentAtLeast": LOW_LEVEL_REVIEW_PERCENT,
            "note": (
                "Flags are prompts for human inspection only. Low-level samples are not equivalent to silence, "
                "and waveform levels do not establish speech presence, intelligibility, pronunciation, or ASR quality."
            ),
        },
        "limitations": [
            "This report measures WAV structure, signal level, clipping indicators, duplicate audio content, and coverage only.",
            "It does not run ASR, calculate WER/CER, assess intelligibility, or approve a human transcript.",
            "A technically valid WAV still requires a human to listen to the full recording and verify that the intended words were spoken.",
            "No release threshold or automatic quality pass is defined by this tool.",
            "The report omits transcripts, speaker/reviewer identifiers, audio paths, audio hashes, and consent form identity data.",
        ],
    }


def write_report(report: dict[str, Any], output_path: Path, force: bool = False) -> None:
    parent = output_path.parent
    _reject_reparse_ancestors(parent, "The audit output path")
    parent.mkdir(parents=True, exist_ok=True)
    _reject_reparse_ancestors(parent, "The audit output path")
    if _is_within(parent.resolve(strict=True), REPO_ROOT):
        raise ValueError("The speech audit report must be stored outside the Git repository.")
    if _is_reparse_point(parent) or _is_reparse_point(output_path):
        raise ValueError("The audit output path must not be a symbolic link or Windows reparse point.")
    if output_path.exists() and not force:
        raise FileExistsError(f"Refusing to overwrite existing audit report: {output_path} (use --force).")

    temporary_name: str | None = None
    try:
        with tempfile.NamedTemporaryFile(
            mode="w",
            encoding="utf-8",
            dir=parent,
            prefix=output_path.name + ".",
            suffix=".tmp",
            delete=False,
        ) as temporary:
            json.dump(report, temporary, ensure_ascii=False, indent=2)
            temporary.write("\n")
            temporary.flush()
            os.fsync(temporary.fileno())
            temporary_name = temporary.name
        if output_path.exists() and not force:
            raise FileExistsError(f"Refusing to overwrite existing audit report: {output_path} (use --force).")
        os.replace(temporary_name, output_path)
    finally:
        if temporary_name and os.path.exists(temporary_name):
            os.unlink(temporary_name)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", type=Path, required=True, help="Local speech-reference-set.json.")
    parser.add_argument(
        "--output",
        type=Path,
        help="Local JSON report destination; defaults to speech-recording-audit.json beside the manifest.",
    )
    parser.add_argument("--force", action="store_true", help="Replace an existing report file.")
    args = parser.parse_args(argv)

    manifest = Path(os.path.abspath(args.manifest.expanduser()))
    output = Path(os.path.abspath((args.output or manifest.parent / "speech-recording-audit.json").expanduser()))
    try:
        report = build_audit_report(manifest)
        write_report(report, output, force=args.force)
    except (OSError, ValueError) as error:
        print(f"Speech recording audit blocked: {error}", file=sys.stderr)
        return 2

    print(f"Report: {output}")
    print(
        "Samples: {recorded}/{total} recorded; {approved} approved references; {pending} pending; "
        "{speakers} distinct speakers; {duplicates} duplicate audio groups.".format(
            recorded=report["summary"]["recordedSamples"],
            total=report["summary"]["promptCases"],
            approved=report["summary"]["approvedReferenceSamples"],
            pending=report["summary"]["pendingReferenceSamples"],
            speakers=report["summary"]["distinctSpeakers"],
            duplicates=report["summary"]["duplicateAudioGroups"],
        )
    )
    print("No audio was uploaded or modified; no ASR was run; signal flags require human review.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
