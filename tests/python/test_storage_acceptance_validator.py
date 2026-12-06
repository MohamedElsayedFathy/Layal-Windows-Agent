import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_storage_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_storage_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class StorageAcceptanceValidatorTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "evidence").mkdir()
        (self.root / "evidence" / "storage.txt").write_text("migration verified", encoding="utf-8")
        self.report = self.root / "storage-migration-acceptance.json"
        self.payload = {
            "schemaVersion": 1,
            "appCommit": "d" * 40,
            "windowsVersion": "Windows 11 test build",
            "runId": "storage-run-001",
            "testAccountIsolationConfirmed": True,
            "tests": {name: "PASS" for name in MODULE.REQUIRED_TESTS},
            "evidence": ["evidence/storage.txt"],
        }

    def tearDown(self):
        self.temporary.cleanup()

    def test_accepts_complete_storage_migration_report(self):
        self.assertEqual([], MODULE.validate_report(self.payload, self.report))

    def test_rejects_boolean_schema_version(self):
        payload = json.loads(json.dumps(self.payload))
        payload["schemaVersion"] = True
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("schemaVersion must be integer 1" in error for error in errors))

    def test_rejects_unverified_separate_windows_account(self):
        self.payload["testAccountIsolationConfirmed"] = False
        self.payload["tests"]["differentWindowsAccountCannotDecrypt"] = "NOT TESTED"
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("separate test Windows account" in error for error in errors))
        self.assertTrue(any("differentWindowsAccountCannotDecrypt must be PASS" in error for error in errors))

    def test_rejects_legacy_loss_or_non_atomic_migration(self):
        self.payload["tests"]["preserveOriginalLegacySnapshot"] = "FAIL"
        self.payload["tests"]["migrationMarkerWrittenAfterCommit"] = "NOT TESTED"
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("preserveOriginalLegacySnapshot must be PASS" in error for error in errors))
        self.assertTrue(any("migrationMarkerWrittenAfterCommit must be PASS" in error for error in errors))

    def test_rejects_extra_sensitive_fields(self):
        self.payload["profilePath"] = "C:/Users/test/AppData/Local/Layal"
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("exactly the documented storage acceptance fields" in error for error in errors))

    def test_rejects_evidence_path_escape(self):
        self.payload["evidence"] = ["evidence/../../../private.txt"]
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("remain inside evidence" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
