from __future__ import annotations

import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))

from audit_branch_inventory import inventory_branches


def git(repository: Path, *arguments: str) -> str:
    result = subprocess.run(
        ["git", "-C", str(repository), *arguments],
        check=True,
        capture_output=True,
        text=True,
    )
    return result.stdout.strip()


class BranchInventoryTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temp = tempfile.TemporaryDirectory()
        self.repository = Path(self.temp.name)
        git(self.repository, "init", "-b", "main")
        git(self.repository, "config", "user.name", "Layal Test")
        git(self.repository, "config", "user.email", "layal-tests@example.invalid")
        (self.repository / "base.txt").write_text("base\n", encoding="utf-8")
        git(self.repository, "add", "base.txt")
        git(self.repository, "commit", "-m", "base")
        self.base_sha = git(self.repository, "rev-parse", "HEAD")

    def tearDown(self) -> None:
        self.temp.cleanup()

    def commit_file(self, name: str, content: str, message: str) -> None:
        (self.repository / name).write_text(content, encoding="utf-8")
        git(self.repository, "add", name)
        git(self.repository, "commit", "-m", message)

    def test_classifies_same_merged_and_diverged_branches(self) -> None:
        git(self.repository, "switch", "-c", "feature")
        self.commit_file("feature.txt", "feature\n", "feature work")
        feature_sha = git(self.repository, "rev-parse", "HEAD")

        git(self.repository, "switch", "main")
        self.commit_file("main.txt", "main\n", "main work")
        git(self.repository, "switch", "-c", "merged")
        self.commit_file("merged.txt", "merged\n", "merged work")
        git(self.repository, "switch", "main")
        git(self.repository, "merge", "--no-ff", "merged", "-m", "merge completed branch")
        git(self.repository, "branch", "same", "main")

        report = inventory_branches(self.repository, "main")
        by_ref = {item["ref"]: item for item in report["branches"]}

        self.assertEqual("same-as-base", by_ref["same"]["classification"])
        self.assertEqual("merged-or-contained-in-base", by_ref["merged"]["classification"])
        self.assertEqual("diverged-with-unique-commits", by_ref["feature"]["classification"])
        self.assertEqual(1, by_ref["feature"]["aheadCount"])
        self.assertGreaterEqual(by_ref["feature"]["behindCount"], 1)
        self.assertEqual(feature_sha, by_ref["feature"]["headSha"])
        self.assertFalse(report["safety"]["mutatesRepository"])
        self.assertFalse(report["safety"]["deletesBranches"])
        self.assertTrue(report["safety"]["requiresHumanReviewBeforeCleanup"])

    def test_missing_base_ref_fails_without_mutating_repository(self) -> None:
        before = git(self.repository, "rev-parse", "HEAD")
        with self.assertRaises(RuntimeError):
            inventory_branches(self.repository, "missing-main")
        self.assertEqual(before, git(self.repository, "rev-parse", "HEAD"))

    def test_report_includes_unique_commit_subjects(self) -> None:
        git(self.repository, "switch", "-c", "work")
        self.commit_file("work.txt", "work\n", "preserve this unique change")
        report = inventory_branches(self.repository, "main")
        branch = next(item for item in report["branches"] if item["ref"] == "work")
        self.assertEqual("preserve this unique change", branch["uniqueCommits"][0]["subject"])


if __name__ == "__main__":
    unittest.main()
