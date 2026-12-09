#!/usr/bin/env python3
"""Inventory Git branches without modifying or deleting any ref."""
from __future__ import annotations

import argparse
import csv
import json
import subprocess
import sys
from pathlib import Path
from typing import Any


def run_git(repository: Path, *arguments: str, check: bool = True) -> subprocess.CompletedProcess[str]:
    result = subprocess.run(
        ["git", "-C", str(repository), *arguments],
        check=False,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
    )
    if check and result.returncode != 0:
        detail = result.stderr.strip() or result.stdout.strip() or f"git exited {result.returncode}"
        raise RuntimeError(detail)
    return result


def _classify(repository: Path, base_ref: str, ref: str) -> dict[str, Any]:
    comparison = run_git(repository, "rev-list", "--left-right", "--count", f"{base_ref}...{ref}", check=False)
    if comparison.returncode != 0:
        return {
            "classification": "unrelated-or-unavailable",
            "aheadCount": None,
            "behindCount": None,
            "uniqueCommits": [],
            "error": comparison.stderr.strip() or "Unable to compare this ref with the base.",
        }

    try:
        behind_count, ahead_count = (int(value) for value in comparison.stdout.strip().split())
    except (ValueError, TypeError):
        raise RuntimeError(f"Unexpected git rev-list output for {ref!r}: {comparison.stdout!r}")

    unique_result = run_git(
        repository, "log", "--format=%H%x09%s", "--reverse", f"{base_ref}..{ref}", check=False
    )
    unique_commits: list[dict[str, str]] = []
    if unique_result.returncode == 0:
        for line in unique_result.stdout.splitlines():
            commit_sha, separator, subject = line.partition("\t")
            if separator:
                unique_commits.append({"sha": commit_sha, "subject": subject})

    ancestor = run_git(repository, "merge-base", "--is-ancestor", ref, base_ref, check=False)
    if ahead_count == 0 and behind_count == 0:
        classification = "same-as-base"
    elif ancestor.returncode == 0:
        classification = "merged-or-contained-in-base"
    elif ahead_count > 0 and behind_count > 0:
        classification = "diverged-with-unique-commits"
    elif ahead_count > 0:
        classification = "ahead-of-base"
    else:
        classification = "behind-base-without-unique-commits"

    return {
        "classification": classification,
        "aheadCount": ahead_count,
        "behindCount": behind_count,
        "uniqueCommits": unique_commits,
        "error": None,
    }


def inventory_branches(repository: Path, base_ref: str = "main", remote: str = "origin") -> dict[str, Any]:
    repo = repository.resolve()
    if not (repo / ".git").exists():
        raise RuntimeError(f"Repository path does not contain a .git directory: {repo}")

    base_check = run_git(repo, "rev-parse", "--verify", f"{base_ref}^{{commit}}", check=False)
    if base_check.returncode != 0:
        raise RuntimeError(f"Base ref is not available: {base_ref}")

    raw_refs = run_git(
        repo,
        "for-each-ref",
        "--format=%(refname)%09%(refname:short)%09%(objectname)",
        "refs/heads",
        f"refs/remotes/{remote}",
    ).stdout

    refs: list[tuple[str, str, str]] = []
    for line in raw_refs.splitlines():
        full_ref, separator, remainder = line.partition("\t")
        if not separator:
            continue
        short_ref, separator, sha = remainder.partition("\t")
        if not separator or not sha:
            continue
        if short_ref == f"{remote}/HEAD" or short_ref.endswith("/HEAD"):
            continue
        refs.append((full_ref, short_ref, sha))

    records: list[dict[str, Any]] = []
    for full_ref, short_ref, sha in sorted(refs, key=lambda item: item[1].casefold()):
        kind = "local" if full_ref.startswith("refs/heads/") else "remote-tracking"
        comparison = _classify(repo, base_ref, full_ref)
        records.append({
            "ref": short_ref,
            "fullRef": full_ref,
            "kind": kind,
            "headSha": sha,
            **comparison,
        })

    summary: dict[str, int] = {}
    for record in records:
        label = str(record["classification"])
        summary[label] = summary.get(label, 0) + 1

    return {
        "schemaVersion": 1,
        "repository": str(repo),
        "baseRef": base_ref,
        "remote": remote,
        "branchCount": len(records),
        "classificationCounts": dict(sorted(summary.items())),
        "branches": records,
        "safety": {
            "mutatesRepository": False,
            "deletesBranches": False,
            "rebasesBranches": False,
            "requiresHumanReviewBeforeCleanup": True,
        },
    }


def write_json(path: Path, payload: dict[str, Any]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def write_csv(path: Path, records: list[dict[str, Any]]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    fields = ["ref", "fullRef", "kind", "headSha", "classification", "aheadCount", "behindCount", "uniqueCommitCount", "error"]
    with path.open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=fields)
        writer.writeheader()
        for item in records:
            writer.writerow({
                "ref": item["ref"],
                "fullRef": item["fullRef"],
                "kind": item["kind"],
                "headSha": item["headSha"],
                "classification": item["classification"],
                "aheadCount": item["aheadCount"],
                "behindCount": item["behindCount"],
                "uniqueCommitCount": len(item["uniqueCommits"]),
                "error": item["error"] or "",
            })


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repository", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--base-ref", default="main")
    parser.add_argument("--remote", default="origin")
    parser.add_argument("--json-output", type=Path)
    parser.add_argument("--csv-output", type=Path)
    args = parser.parse_args(argv)

    try:
        report = inventory_branches(args.repository, args.base_ref, args.remote)
    except (OSError, RuntimeError) as error:
        print(f"BRANCH INVENTORY: {error}", file=sys.stderr)
        return 2

    if args.json_output:
        write_json(args.json_output, report)
    if args.csv_output:
        write_csv(args.csv_output, report)

    print(json.dumps({
        "branchCount": report["branchCount"],
        "baseRef": report["baseRef"],
        "classificationCounts": report["classificationCounts"],
        "jsonOutput": str(args.json_output) if args.json_output else None,
        "csvOutput": str(args.csv_output) if args.csv_output else None,
        "mutatesRepository": False,
        "deletesBranches": False,
    }, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
