#!/usr/bin/env python3
"""Validate manual live acceptance evidence for MCP, browser, API, and Windows Sandbox."""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path, PurePosixPath

COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
RUN_ID = re.compile(r"^[a-z0-9][a-z0-9-]{2,63}$")
DOMAIN_TESTS = {
    "mcp": {
        "loopbackOnly", "serverDiscovery", "schemaReviewed", "approvedToolCall",
        "declinedCallNoEffect", "timeout", "cancellation", "untrustedResultHandling",
    },
    "browser": {
        "approvedNavigation", "deniedNavigationNoEffect", "pageReadConsent",
        "approvedClick", "approvedFormSubmit", "downloadApproved", "uploadApproved",
        "uploadDeclineNoEffect", "postconditionVerified",
    },
    "api": {
        "approvedRequest", "declinedRequestNoEffect", "invalidCredentialsFailClosed",
        "timeout", "payloadLimit", "secretRedaction", "postconditionVerified",
    },
    "sandbox": {
        "identityValidated", "fileBoundary", "networkPolicyEnforced",
        "resourceLimits", "cancellationKillsProcessTree", "hostIsolation",
        "untrustedOutputHandling",
    },
}
EVIDENCE_EXTENSIONS = {".png", ".txt", ".csv", ".json"}


def validate_evidence(raw_path: object, root: Path) -> str | None:
    if not isinstance(raw_path, str) or not raw_path.strip():
        return "Evidence paths must be non-empty relative strings."
    if "\\" in raw_path:
        return "Evidence paths must use forward slashes."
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
        return ["Integration acceptance report root must be an object."]
    expected_root = {
        "schemaVersion", "appCommit", "windowsVersion", "runId",
        "authorizationConfirmed", "domains",
    }
    if set(payload) != expected_root:
        errors.append("Report must contain exactly the documented root fields.")
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    if not isinstance(payload.get("appCommit"), str) or not COMMIT_SHA.fullmatch(payload["appCommit"]):
        errors.append("appCommit must be a full 40-character Git commit SHA.")
    if not isinstance(payload.get("windowsVersion"), str) or not payload["windowsVersion"].strip():
        errors.append("windowsVersion is required.")
    if not isinstance(payload.get("runId"), str) or not RUN_ID.fullmatch(payload["runId"]):
        errors.append("runId must be a lowercase pseudonymous slug.")
    if payload.get("authorizationConfirmed") is not True:
        errors.append("authorizationConfirmed must be true for all tested apps, sites, endpoints, and MCP servers.")

    domains = payload.get("domains")
    if not isinstance(domains, dict) or set(domains) != set(DOMAIN_TESTS):
        errors.append("domains must contain exactly mcp, browser, api, and sandbox.")
        return errors

    root = report_path.parent.resolve()
    for domain, required_tests in DOMAIN_TESTS.items():
        record = domains.get(domain)
        if not isinstance(record, dict) or set(record) != {"tests", "evidence"}:
            errors.append(f"{domain} must contain exactly tests and evidence.")
            continue
        tests = record.get("tests")
        if not isinstance(tests, dict) or set(tests) != required_tests:
            errors.append(f"{domain} must contain exactly its required acceptance checks.")
            tests = {}
        for test_name in sorted(required_tests):
            if tests.get(test_name) != "PASS":
                errors.append(f"{domain}.{test_name} must be PASS; NOT TESTED/FAIL does not close this gate.")

        evidence = record.get("evidence")
        if not isinstance(evidence, list) or not evidence:
            errors.append(f"{domain} requires at least one local evidence file.")
            continue
        for item in evidence:
            error = validate_evidence(item, root)
            if error:
                errors.append(f"{domain} evidence: {error}")
                continue
            relative_evidence = PurePosixPath(item)
            if (
                len(relative_evidence.parts) < 3
                or relative_evidence.parts[1].casefold() != domain.casefold()
            ):
                errors.append(f"{domain} evidence must be stored under evidence/{domain}/.")

    # Strict schema intentionally excludes raw endpoints, URLs, API keys, auth headers,
    # browser cookies, MCP server config, local workspace paths, and personal identifiers.
    return errors


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path, help="Path to integration-live-acceptance.json.")
    args = parser.parse_args(argv)
    if args.report.is_symlink():
        print("Acceptance report must not be a symlink.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.report.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read integration acceptance report: {error}", file=sys.stderr)
        return 2
    errors = validate_report(payload, args.report)
    if errors:
        for error in errors:
            print(f"INTEGRATION GATE: {error}", file=sys.stderr)
        return 2
    print("PASS: MCP, browser, API, and Sandbox acceptance bundles are complete.")
    print("This validates human-entered evidence structure; it does not connect to any live endpoint.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
