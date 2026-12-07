#!/usr/bin/env python3
"""Validate Windows release install lifecycle and Authenticode evidence."""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path, PurePosixPath

COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
SHA256 = re.compile(r"^[0-9a-fA-F]{64}$")
THUMBPRINT = re.compile(r"^[0-9a-fA-F]{40}$")
RUN_ID = re.compile(r"^[a-z0-9][a-z0-9-]{2,63}$")
LIFECYCLE_TESTS = {
    "cleanInstall",
    "firstLaunch",
    "upgradeFromPrevious",
    "upgradePreservesUserData",
    "rollbackToPrevious",
    "uninstall",
    "noUnexpectedServicesOrProcesses",
    "noUnexpectedFilesAfterUninstall",
    "hashManifestVerified",
    "sbomPresentAndValid",
}
EVIDENCE_EXTENSIONS = {".png", ".txt", ".csv", ".json"}


def validate_evidence(raw_path: object, root: Path) -> str | None:
    if not isinstance(raw_path, str) or not raw_path.strip() or "\\" in raw_path:
        return "Evidence path must be a non-empty relative path using forward slashes."
    relative = PurePosixPath(raw_path)
    if relative.is_absolute() or ".." in relative.parts or "." in relative.parts:
        return "Evidence path must remain inside evidence/."
    if not relative.parts or relative.parts[0] != "evidence":
        return "Evidence must be stored beneath evidence/."
    if Path(relative.name).suffix.lower() not in EVIDENCE_EXTENSIONS:
        return "Evidence must be PNG, TXT, CSV, or JSON."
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
        return ["Release acceptance report root must be an object."]

    expected_root = {
        "schemaVersion", "appCommit", "windowsVersion", "runId",
        "lifecycleTests", "signedArtifacts", "evidence",
    }
    if set(payload) != expected_root:
        errors.append("Report must contain exactly the documented release acceptance fields.")
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    if not isinstance(payload.get("appCommit"), str) or not COMMIT_SHA.fullmatch(payload["appCommit"]):
        errors.append("appCommit must be a full 40-character Git commit SHA.")
    if not isinstance(payload.get("windowsVersion"), str) or not payload["windowsVersion"].strip():
        errors.append("windowsVersion is required.")
    if not isinstance(payload.get("runId"), str) or not RUN_ID.fullmatch(payload["runId"]):
        errors.append("runId must be a lowercase pseudonymous slug.")

    lifecycle = payload.get("lifecycleTests")
    if not isinstance(lifecycle, dict) or set(lifecycle) != LIFECYCLE_TESTS:
        errors.append("lifecycleTests must contain exactly the required install lifecycle checks.")
        lifecycle = {}
    for name in sorted(LIFECYCLE_TESTS):
        if lifecycle.get(name) != "PASS":
            errors.append(f"{name} must be PASS; NOT TESTED/FAIL does not close the release gate.")

    signed_artifacts = payload.get("signedArtifacts")
    if not isinstance(signed_artifacts, list) or len(signed_artifacts) < 3:
        errors.append("Layal.exe, Layal.dll, and the installer must each have verified Authenticode records.")
        signed_artifacts = []
    seen_names: set[str] = set()
    for index, artifact in enumerate(signed_artifacts, start=1):
        prefix = f"signedArtifacts[{index}]"
        if not isinstance(artifact, dict) or set(artifact) != {
            "name", "sha256", "signatureValid", "timestampValid",
            "trustedChainValid", "signerThumbprint"
        }:
            errors.append(f"{prefix} must contain exactly the signature verification fields.")
            continue
        name = artifact.get("name")
        if not isinstance(name, str) or not name.strip() or len(name) > 120:
            errors.append(f"{prefix}.name is required and bounded.")
        elif name in seen_names:
            errors.append(f"{prefix}.name is duplicated.")
        else:
            seen_names.add(name)
        if not isinstance(artifact.get("sha256"), str) or not SHA256.fullmatch(artifact["sha256"]):
            errors.append(f"{prefix}.sha256 must be a 64-character SHA-256.")
        for field in ("signatureValid", "timestampValid", "trustedChainValid"):
            if artifact.get(field) is not True:
                errors.append(f"{prefix}.{field} must be true.")
        thumbprint = artifact.get("signerThumbprint")
        if not isinstance(thumbprint, str) or not THUMBPRINT.fullmatch(thumbprint):
            errors.append(f"{prefix}.signerThumbprint must be a 40-character certificate thumbprint.")

    if "Layal.exe" not in seen_names or "Layal.dll" not in seen_names or not any(
        name.startswith("Layal-Setup-") and name.endswith("-win-x64.exe") for name in seen_names
    ):
        errors.append("signedArtifacts must include Layal.exe, Layal.dll, and a versioned Layal-Setup-*-win-x64.exe installer.")

    evidence = payload.get("evidence")
    if not isinstance(evidence, list) or not evidence:
        errors.append("At least one local release lifecycle evidence file is required.")
    else:
        root = report_path.parent.resolve()
        for item in evidence:
            error = validate_evidence(item, root)
            if error:
                errors.append(f"Evidence: {error}")
    return errors


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="Path to release-lifecycle-acceptance.json.")
    args = parser.parse_args(argv)
    if args.report.is_symlink():
        print("Release acceptance report must not be a symlink.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.report.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read release acceptance report: {error}", file=sys.stderr)
        return 2
    errors = validate_report(payload, args.report)
    if errors:
        for error in errors:
            print(f"RELEASE GATE: {error}", file=sys.stderr)
        return 2
    print("PASS: installer lifecycle and Authenticode evidence bundle is complete.")
    print("The validator checks recorded evidence only; it does not sign files or verify certificates live.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
