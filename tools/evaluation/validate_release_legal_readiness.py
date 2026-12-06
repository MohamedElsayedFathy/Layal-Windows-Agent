#!/usr/bin/env python3
"""Fail-closed validation of the project license and per-asset rights approvals."""
from __future__ import annotations

import argparse
import csv
import json
import re
import sys
from datetime import datetime
from pathlib import Path, PurePosixPath

SPDX_EXPRESSION = re.compile(r"^[A-Za-z0-9.+() \-]+$")
APPROVAL_REFERENCE = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._:/#-]{2,199}$")
ASSET_DECISION_KEYS = {"assetPath", "decision", "reviewer", "reviewedAtUtc", "approvalReference"}
PROJECT_LICENSE_KEYS = {
    "status", "licenseDesignation", "licenseFile",
    "approvedBy", "approvedAtUtc", "approvalReference",
}


def valid_timestamp(value: object) -> bool:
    if not isinstance(value, str) or not value:
        return False
    try:
        parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
        return parsed.tzinfo is not None
    except ValueError:
        return False


def valid_approval_reference(value: object) -> bool:
    return isinstance(value, str) and bool(APPROVAL_REFERENCE.fullmatch(value))


def validate_license_file(raw_path: object, repository_root: Path) -> str | None:
    if not isinstance(raw_path, str) or not raw_path.strip() or "\\" in raw_path:
        return "licenseFile must be a repository-relative path."
    relative = PurePosixPath(raw_path)
    if relative.is_absolute() or ".." in relative.parts or "." in relative.parts:
        return "licenseFile must not escape the repository root."
    current = repository_root
    for part in relative.parts:
        current = current / part
        if current.is_symlink():
            return "licenseFile must not pass through symlinks."
    try:
        target = repository_root.joinpath(*relative.parts).resolve(strict=True)
    except OSError:
        return "The selected project LICENSE file is missing."
    if not target.is_relative_to(repository_root.resolve()) or not target.is_file() or target.stat().st_size <= 0:
        return "The selected project LICENSE file is empty or outside the repository."
    return None


def read_asset_register(register_path: Path) -> tuple[list[str], list[str]]:
    errors: list[str] = []
    try:
        with register_path.open("r", encoding="utf-8-sig", newline="") as stream:
            reader = csv.DictReader(stream)
            required = {"asset_path", "legal_review_status"}
            if not reader.fieldnames or not required.issubset(set(reader.fieldnames)):
                return [], ["Asset register is missing asset_path or legal_review_status columns."]
            assets: list[str] = []
            for row_number, row in enumerate(reader, start=2):
                asset_path = (row.get("asset_path") or "").strip()
                if not asset_path:
                    errors.append(f"Asset register row {row_number} has an empty asset_path.")
                    continue
                if asset_path in assets:
                    errors.append(f"Asset register duplicates asset path: {asset_path}.")
                    continue
                assets.append(asset_path)
                if (row.get("legal_review_status") or "").strip().upper() != "APPROVED":
                    errors.append(f"Asset rights review is not APPROVED: {asset_path}.")
            return assets, errors
    except (OSError, UnicodeError, csv.Error) as error:
        return [], [f"Could not read asset register: {error}"]


def validate_decision(
    decision: object,
    asset_paths: list[str],
    repository_root: Path,
) -> list[str]:
    errors: list[str] = []
    if not isinstance(decision, dict):
        return ["Legal decision document root must be a JSON object."]
    if set(decision) != {"schemaVersion", "projectLicense", "assets"}:
        errors.append("Legal decision document must contain exactly schemaVersion, projectLicense, and assets.")
    if type(decision.get("schemaVersion")) is not int or decision["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")

    license_record = decision.get("projectLicense")
    if not isinstance(license_record, dict) or set(license_record) != PROJECT_LICENSE_KEYS:
        errors.append("projectLicense must contain exactly the documented approval fields.")
    else:
        if license_record.get("status") != "APPROVED":
            errors.append("Project-wide license decision must be APPROVED by the rights holder.")
        designation = license_record.get("licenseDesignation")
        if (
            not isinstance(designation, str)
            or not designation.strip()
            or len(designation.strip()) > 120
            or not designation.isprintable()
        ):
            errors.append("licenseDesignation must be a non-empty, printable owner-approved label of at most 120 characters.")
        # This field is a manual rights-holder assertion. The validator deliberately
        # does not claim to parse SPDX grammar or verify the SPDX identifier catalogue.
        if not license_record.get("approvedBy") or not isinstance(license_record.get("approvedBy"), str):
            errors.append("Project license approval must identify the approving rights holder.")
        if not valid_timestamp(license_record.get("approvedAtUtc")):
            errors.append("Project license approval must have a timezone-aware ISO-8601 timestamp.")
        if not valid_approval_reference(license_record.get("approvalReference")):
            errors.append("Project license approval must cite a written decision reference.")
        license_error = validate_license_file(license_record.get("licenseFile"), repository_root)
        if license_error:
            errors.append(license_error)

    asset_decisions = decision.get("assets")
    if not isinstance(asset_decisions, list):
        errors.append("assets must be an array with one decision per registered asset.")
        return errors

    decisions_by_path: dict[str, dict] = {}
    for index, record in enumerate(asset_decisions, start=1):
        prefix = f"assets[{index}]"
        if not isinstance(record, dict) or set(record) != ASSET_DECISION_KEYS:
            errors.append(f"{prefix} must contain exactly the documented asset approval fields.")
            continue
        path = record.get("assetPath")
        if not isinstance(path, str) or not path:
            errors.append(f"{prefix}.assetPath is required.")
            continue
        if path in decisions_by_path:
            errors.append(f"Duplicate legal decision for asset: {path}.")
            continue
        decisions_by_path[path] = record

        if record.get("decision") != "APPROVED":
            errors.append(f"Asset rights decision must be APPROVED: {path}.")
        if not isinstance(record.get("reviewer"), str) or not record["reviewer"].strip():
            errors.append(f"Asset approval must identify a human reviewer: {path}.")
        if not valid_timestamp(record.get("reviewedAtUtc")):
            errors.append(f"Asset approval must include a timezone-aware review timestamp: {path}.")
        if not valid_approval_reference(record.get("approvalReference")):
            errors.append(f"Asset approval must cite written permission or a legal decision: {path}.")

    expected = set(asset_paths)
    actual = set(decisions_by_path)
    for path in sorted(expected - actual):
        errors.append(f"Missing asset rights decision: {path}.")
    for path in sorted(actual - expected):
        errors.append(f"Decision references an asset absent from the current register: {path}.")

    return errors


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--asset-register", type=Path, default=Path("docs/ASSET_RIGHTS_REGISTER.csv"))
    parser.add_argument("--decision", type=Path, default=Path("docs/RELEASE_LEGAL_DECISION.json"))
    parser.add_argument("--repository-root", type=Path, default=Path("."))
    args = parser.parse_args(argv)

    root = args.repository_root.resolve()
    try:
        decision = json.loads(args.decision.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read legal decision document: {error}", file=sys.stderr)
        return 2

    asset_paths, register_errors = read_asset_register(args.asset_register)
    errors = list(register_errors)
    errors.extend(validate_decision(decision, asset_paths, root))
    if errors:
        for error in errors:
            print(f"LEGAL RELEASE GATE: {error}", file=sys.stderr)
        print("NO-GO: project license and asset rights are not cleared.", file=sys.stderr)
        return 2

    print(f"PASS: project license and all {len(asset_paths)} registered asset rights have documented approvals.")
    print("This is a completeness check, not a legal opinion; retain the underlying written approvals.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
