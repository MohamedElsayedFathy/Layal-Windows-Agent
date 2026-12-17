#!/usr/bin/env python3
"""Fail-closed provenance, consent, privacy, and split-leakage preflight for training data.

The tool only validates a locally supplied manifest and asset digests. It never trains,
downloads data/models, uploads samples, opens private conversations, or changes artifacts.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import stat
import sys
from collections import Counter, defaultdict
from datetime import datetime
from pathlib import Path, PurePosixPath
from typing import Any

LOCALES = {"ar-EG", "ar-MSA", "en", "mixed"}
SPLITS = {"train", "validation", "test"}
ALLOWED_EXTENSIONS = {".wav", ".txt", ".jsonl", ".csv"}
MAX_RECORDS = 100_000
MAX_ASSET_BYTES = 250 * 1024 * 1024
DIGEST = re.compile(r"^[0-9a-fA-F]{64}$")
IDENTIFIER = re.compile(r"^[A-Za-z0-9][A-Za-z0-9_.:-]{1,127}$")
PSEUDONYMOUS_SPEAKER = re.compile(r"^spk-[a-z0-9][a-z0-9-]{2,30}$")
TOP_LEVEL_KEYS = {"schemaVersion", "datasetId", "createdAtUtc", "ownerApproval", "dataBoundary", "splitPolicy", "records"}
OWNER_KEYS = {"status", "approvedBy", "approvedAtUtc", "approvalReference"}
BOUNDARY_KEYS = {
    "localOnly", "incognitoExcluded", "privateConversationExcluded",
    "credentialsRedacted", "personalDataReviewed", "networkUploadDisabled",
}
SPLIT_POLICY_KEYS = {"speakerDisjoint", "sourceDisjoint"}
RECORD_KEYS = {
    "recordId", "locale", "assetPath", "sha256", "speakerId", "sourceId",
    "split", "consentGranted", "consentReference", "rightsStatus", "rightsReference",
}


def _valid_utc(value: object) -> bool:
    if not isinstance(value, str) or not value.strip():
        return False
    try:
        parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
    except ValueError:
        return False
    return parsed.tzinfo is not None and parsed.utcoffset() is not None and parsed.utcoffset().total_seconds() == 0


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


def _reject_reparse_components(path: Path, label: str) -> None:
    absolute = Path(os.path.abspath(path))
    current = Path(absolute.anchor)
    for component in absolute.parts[1:]:
        current = current / component
        if _is_reparse_point(current):
            raise ValueError(f"{label} must not pass through symbolic links or Windows reparse points.")


def _sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def _resolve_asset(raw_path: object, dataset_root: Path, record_id: str) -> Path:
    if not isinstance(raw_path, str) or not raw_path.strip() or "\\" in raw_path or ":" in raw_path:
        raise ValueError(f"Record {record_id} assetPath must be a relative path using forward slashes.")
    relative = PurePosixPath(raw_path)
    if (
        relative.is_absolute()
        or "." in relative.parts
        or ".." in relative.parts
        or not relative.parts
        or relative.parts[0] != "assets"
        or relative.suffix.casefold() not in ALLOWED_EXTENSIONS
    ):
        raise ValueError(f"Record {record_id} assetPath must remain beneath assets/ and use an allowed data-file extension.")

    candidate = dataset_root.joinpath(*relative.parts)
    _reject_reparse_components(candidate, f"Record {record_id} asset")
    try:
        root = dataset_root.resolve(strict=True)
        resolved = candidate.resolve(strict=True)
    except OSError as error:
        raise ValueError(f"Record {record_id} asset is missing or unreadable.") from error
    if not resolved.is_relative_to(root) or not resolved.is_file():
        raise ValueError(f"Record {record_id} asset is not a regular file beneath the dataset root.")
    size = resolved.stat().st_size
    if size <= 0 or size > MAX_ASSET_BYTES:
        raise ValueError(f"Record {record_id} asset must be between 1 byte and {MAX_ASSET_BYTES} bytes.")
    return resolved


def validate_manifest(payload: object, manifest_path: Path, expected_dataset_id: str | None = None) -> list[str]:
    errors: list[str] = []
    if not isinstance(payload, dict) or set(payload) != TOP_LEVEL_KEYS:
        return ["Training dataset manifest must contain exactly the documented provenance, privacy, split, and records fields."]
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")

    dataset_id = payload.get("datasetId")
    if not isinstance(dataset_id, str) or not IDENTIFIER.fullmatch(dataset_id):
        errors.append("datasetId must be a stable identifier.")
    elif expected_dataset_id and dataset_id != expected_dataset_id:
        errors.append("datasetId does not match --expected-dataset-id.")

    if not _valid_utc(payload.get("createdAtUtc")):
        errors.append("createdAtUtc must be a timezone-aware UTC ISO-8601 timestamp.")

    approval = payload.get("ownerApproval")
    if not isinstance(approval, dict) or set(approval) != OWNER_KEYS:
        errors.append("ownerApproval must contain exactly status, approvedBy, approvedAtUtc, and approvalReference.")
    else:
        if approval.get("status") != "APPROVED":
            errors.append("Dataset use must be explicitly APPROVED by the product owner.")
        for field in ("approvedBy", "approvalReference"):
            if not isinstance(approval.get(field), str) or not approval[field].strip():
                errors.append(f"ownerApproval.{field} is required.")
        if not _valid_utc(approval.get("approvedAtUtc")):
            errors.append("ownerApproval.approvedAtUtc must be a timezone-aware UTC ISO-8601 timestamp.")

    boundary = payload.get("dataBoundary")
    if not isinstance(boundary, dict) or set(boundary) != BOUNDARY_KEYS:
        errors.append("dataBoundary must contain exactly the documented local-only, consent, and privacy attestations.")
    else:
        for field in BOUNDARY_KEYS:
            if boundary.get(field) is not True:
                errors.append(f"dataBoundary.{field} must be true before training data can be admitted.")

    split_policy = payload.get("splitPolicy")
    if not isinstance(split_policy, dict) or set(split_policy) != SPLIT_POLICY_KEYS:
        errors.append("splitPolicy must contain exactly speakerDisjoint and sourceDisjoint.")
    else:
        for field in SPLIT_POLICY_KEYS:
            if split_policy.get(field) is not True:
                errors.append(f"splitPolicy.{field} must be true to prevent cross-split leakage.")

    records = payload.get("records")
    if not isinstance(records, list) or not records:
        return errors + ["records must be a non-empty array."]
    if len(records) > MAX_RECORDS:
        return errors + [f"records exceeds the configured maximum of {MAX_RECORDS}."]

    try:
        manifest_absolute = Path(os.path.abspath(manifest_path))
        _reject_reparse_components(manifest_absolute, "Dataset manifest")
        if not manifest_absolute.is_file():
            return errors + ["Dataset manifest file does not exist."]
        dataset_root = manifest_absolute.parent.resolve(strict=True)
        _reject_reparse_components(dataset_root, "Dataset root")
        if _is_reparse_point(dataset_root / "assets"):
            return errors + ["Dataset assets directory must not be a symbolic link or Windows reparse point."]
    except OSError:
        return errors + ["Dataset root is missing or unreadable."]

    seen_ids: set[str] = set()
    seen_digests: dict[str, str] = {}
    speakers_by_split: dict[str, set[str]] = defaultdict(set)
    sources_by_split: dict[str, set[str]] = defaultdict(set)
    speakers_global: dict[str, str] = {}
    sources_global: dict[str, str] = {}
    locale_split_counts: Counter[tuple[str, str]] = Counter()

    for index, record in enumerate(records):
        prefix = f"records[{index}]"
        if not isinstance(record, dict) or set(record) != RECORD_KEYS:
            errors.append(f"{prefix} must contain exactly the documented record provenance fields.")
            continue

        record_id = record.get("recordId")
        if not isinstance(record_id, str) or not IDENTIFIER.fullmatch(record_id):
            errors.append(f"{prefix}.recordId must be a valid stable identifier.")
            continue
        if record_id in seen_ids:
            errors.append(f"Duplicate training recordId: {record_id}.")
        seen_ids.add(record_id)

        locale = record.get("locale")
        if not isinstance(locale, str) or locale not in LOCALES:
            errors.append(f"Record {record_id} locale must be one of {sorted(LOCALES)}.")
        split = record.get("split")
        if not isinstance(split, str) or split not in SPLITS:
            errors.append(f"Record {record_id} split must be one of {sorted(SPLITS)}.")

        speaker_id = record.get("speakerId")
        if not isinstance(speaker_id, str) or not PSEUDONYMOUS_SPEAKER.fullmatch(speaker_id):
            errors.append(f"Record {record_id} requires a pseudonymous speakerId.")
        elif isinstance(split, str) and split in SPLITS:
            prior_split = speakers_global.get(speaker_id)
            if prior_split is not None and prior_split != split:
                errors.append(f"Speaker leakage: a speaker appears in both {prior_split} and {split} splits.")
            speakers_global[speaker_id] = split
            speakers_by_split[split].add(speaker_id)

        source_id = record.get("sourceId")
        if not isinstance(source_id, str) or not IDENTIFIER.fullmatch(source_id):
            errors.append(f"Record {record_id} requires a stable sourceId.")
        elif isinstance(split, str) and split in SPLITS:
            prior_split = sources_global.get(source_id)
            if prior_split is not None and prior_split != split:
                errors.append(f"Source leakage: a source appears in both {prior_split} and {split} splits.")
            sources_global[source_id] = split
            sources_by_split[split].add(source_id)

        if isinstance(locale, str) and locale in LOCALES and isinstance(split, str) and split in SPLITS:
            locale_split_counts[(locale, split)] += 1

        if record.get("consentGranted") is not True:
            errors.append(f"Record {record_id} does not have explicit consentGranted=true.")
        for field in ("consentReference", "rightsReference"):
            if not isinstance(record.get(field), str) or not record[field].strip():
                errors.append(f"Record {record_id} requires {field}.")
        if record.get("rightsStatus") != "APPROVED":
            errors.append(f"Record {record_id} source rights must be APPROVED.")

        digest = record.get("sha256")
        if not isinstance(digest, str) or not DIGEST.fullmatch(digest):
            errors.append(f"Record {record_id} sha256 must be a full 64-character digest.")
        else:
            try:
                asset = _resolve_asset(record.get("assetPath"), dataset_root, record_id)
                actual_digest = _sha256_file(asset)
                if actual_digest.lower() != digest.lower():
                    errors.append(f"Record {record_id} asset SHA-256 does not match the manifest.")
                previous_split = seen_digests.get(actual_digest.lower())
                if previous_split is not None:
                    if previous_split != split:
                        errors.append(f"Duplicate asset content crosses dataset splits (record {record_id}).")
                    else:
                        errors.append(f"Duplicate asset content is reused in the same split (record {record_id}).")
                if isinstance(split, str) and split in SPLITS:
                    seen_digests[actual_digest.lower()] = split
            except (OSError, ValueError) as error:
                errors.append(str(error))

    for locale in sorted(LOCALES):
        for split in sorted(SPLITS):
            if locale_split_counts[(locale, split)] < 1:
                errors.append(f"Locale {locale} is missing at least one {split} record.")

    return errors


def build_summary(payload: object) -> dict[str, Any]:
    records = payload.get("records", []) if isinstance(payload, dict) else []
    if not isinstance(records, list):
        records = []
    locale_split_counts = {
        locale: {split: 0 for split in sorted(SPLITS)}
        for locale in sorted(LOCALES)
    }
    speakers: set[str] = set()
    sources: set[str] = set()
    for record in records:
        if not isinstance(record, dict):
            continue
        locale, split = record.get("locale"), record.get("split")
        if locale in LOCALES and split in SPLITS:
            locale_split_counts[locale][split] += 1
        if isinstance(record.get("speakerId"), str):
            speakers.add(record["speakerId"])
        if isinstance(record.get("sourceId"), str):
            sources.add(record["sourceId"])
    return {
        "schemaVersion": 1,
        "reportType": "layal-training-dataset-preflight",
        "datasetId": payload.get("datasetId") if isinstance(payload, dict) else None,
        "recordCount": len(records),
        "localeSplitCounts": locale_split_counts,
        "pseudonymousSpeakerCount": len(speakers),
        "sourceCount": len(sources),
        "limitations": [
            "This preflight validates consent/provenance attestations, local asset hashes, privacy declarations, and split isolation only.",
            "It does not inspect the semantic correctness or personal-data content of training assets.",
            "It does not train, fine-tune, download, upload, or promote any model.",
            "Owner approvals must refer to retained written permissions and a separately reviewed dataset.",
        ],
    }



def _write_summary(
    output_path: Path,
    manifest_path: Path,
    payload: object,
    summary: dict[str, Any],
) -> None:
    """Create a new summary file without overwriting the manifest or any dataset asset."""
    output_absolute = Path(os.path.abspath(output_path))
    manifest_absolute = Path(os.path.abspath(manifest_path))

    _reject_reparse_components(output_absolute.parent, "Summary output directory")
    if _is_reparse_point(output_absolute):
        raise ValueError("Summary output must not be a symbolic link or Windows reparse point.")

    try:
        manifest_resolved = manifest_absolute.resolve(strict=True)
        output_resolved = output_absolute.resolve(strict=False)
        dataset_root = manifest_resolved.parent
        assets_root = (dataset_root / "assets").resolve(strict=True)
    except OSError as error:
        raise ValueError("Summary output could not be safely resolved against the validated dataset.") from error

    path_key = lambda value: os.path.normcase(os.path.normpath(str(value)))
    if path_key(output_resolved) == path_key(manifest_resolved):
        raise ValueError("Summary output must not overwrite the dataset manifest.")
    if output_resolved.is_relative_to(assets_root):
        raise ValueError("Summary output must be outside the dataset assets/ directory.")

    records = payload.get("records", []) if isinstance(payload, dict) else []
    for record in records if isinstance(records, list) else []:
        if not isinstance(record, dict) or not isinstance(record.get("recordId"), str):
            continue
        asset = _resolve_asset(record.get("assetPath"), dataset_root, record["recordId"])
        if path_key(output_resolved) == path_key(asset.resolve(strict=True)):
            raise ValueError("Summary output must not overwrite a dataset asset.")

    try:
        output_absolute.parent.mkdir(parents=True, exist_ok=True)
        _reject_reparse_components(output_absolute.parent, "Summary output directory")
        if _is_reparse_point(output_absolute):
            raise ValueError("Summary output must not be a symbolic link or Windows reparse point.")

        # Exclusive creation refuses to truncate an existing file or follow a destination link.
        flags = os.O_WRONLY | os.O_CREAT | os.O_EXCL
        if hasattr(os, "O_BINARY"):
            flags |= os.O_BINARY
        descriptor = os.open(str(output_absolute), flags, 0o600)
        try:
            with os.fdopen(descriptor, "w", encoding="utf-8", newline="\n") as stream:
                stream.write(json.dumps(summary, ensure_ascii=False, indent=2) + "\n")
        except Exception:
            try:
                os.unlink(output_absolute)
            except OSError:
                pass
            raise
    except FileExistsError as error:
        raise ValueError("Summary output already exists; refusing to overwrite it.") from error


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path)
    parser.add_argument("--expected-dataset-id")
    parser.add_argument(
        "--output",
        type=Path,
        help="Create a new summary file outside assets/; existing files are never overwritten.",
    )
    args = parser.parse_args(argv)

    if args.manifest.is_symlink():
        print("Training dataset manifest must not be a symbolic link.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.manifest.read_text(encoding="utf-8-sig"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read training dataset manifest: {error}", file=sys.stderr)
        return 2

    errors = validate_manifest(payload, args.manifest, args.expected_dataset_id)
    if errors:
        print("TRAINING DATASET PREFLIGHT: NO-GO")
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        return 2

    summary = build_summary(payload)
    if args.output:
        try:
            _write_summary(args.output, args.manifest, payload, summary)
        except (OSError, ValueError) as error:
            print(f"Could not safely write training dataset summary: {error}", file=sys.stderr)
            return 2

    print("TRAINING DATASET PREFLIGHT: PASS")
    print(f"Validated {summary['recordCount']} consented, rights-approved, digest-verified records across four locales and three disjoint splits.")
    print("No training was started; a product-approved training objective, hardware preflight, and independent evaluation remain required.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
