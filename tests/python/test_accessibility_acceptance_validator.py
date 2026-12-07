import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_accessibility_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_accessibility_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class AccessibilityAcceptanceValidatorTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "evidence").mkdir()
        sessions = []
        for language in MODULE.LANGUAGES:
            for scale in MODULE.SCALES:
                for reader in MODULE.SCREEN_READERS:
                    session_id = f"{language}-{scale}-{reader.lower()}"
                    evidence = f"evidence/{session_id}/session.txt"
                    (self.root / evidence).parent.mkdir(parents=True, exist_ok=True)
                    (self.root / evidence).write_text("manual result reviewed", encoding="utf-8")
                    session = {
                        "id": session_id,
                        "language": language,
                        "scalePercent": scale,
                        "screenReader": reader,
                        "screenReaderVersion": "test-version",
                        "keyboardOnly": "PASS",
                        "screenReaderOutput": "PASS",
                        "highContrast": "PASS",
                        "mixedDirectionText": "PASS",
                        "scaleLayout": "PASS",
                        "evidence": [evidence],
                    }
                    sessions.append(session)
        self.payload = {
            "schemaVersion": 1,
            "appCommit": "a" * 40,
            "windowsVersion": "Windows 11 test build",
            "display": {"width": 1920, "height": 1080},
            "sessions": sessions,
        }
        self.report = self.root / "accessibility-acceptance.json"

    def tearDown(self):
        self.temporary.cleanup()

    def test_accepts_complete_twelve_combination_report(self):
        self.assertEqual([], MODULE.validate_report(self.payload, self.report))

    def test_rejects_missing_combination_and_duplicate_sessions(self):
        self.payload["sessions"].pop()
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("exactly 12" in error for error in errors))
        self.assertTrue(any("Missing acceptance combination" in error for error in errors))

        self.payload["sessions"] = self.payload["sessions"][:]
        self.payload["sessions"].append(dict(self.payload["sessions"][0]))
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("duplicates acceptance combination" in error for error in errors))

    def test_rejects_any_non_pass_acceptance_status(self):
        self.payload["sessions"][0]["screenReaderOutput"] = "USER ACCEPTED"
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("screenReaderOutput must be PASS" in error for error in errors))

    def test_rejects_missing_and_traversing_evidence(self):
        session_id = self.payload["sessions"][0]["id"]
        self.payload["sessions"][0]["evidence"] = [f"evidence/{session_id}/missing.txt"]
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("missing or unreadable" in error for error in errors))

        self.payload["sessions"][0]["evidence"] = ["evidence/../../outside.txt"]
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("stay inside" in error for error in errors))

    def test_rejects_non_integer_scale_percent(self):
        for invalid_scale in (100.0, True):
            payload = json.loads(json.dumps(self.payload))
            payload["sessions"][0]["scalePercent"] = invalid_scale
            errors = MODULE.validate_report(payload, self.report)
            self.assertTrue(any("scalePercent must be 100, 150, or 200" in error for error in errors))

    def test_rejects_boolean_schema_version(self):
        payload = json.loads(json.dumps(self.payload))
        payload["schemaVersion"] = True
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("schemaVersion must be integer 1" in error for error in errors))

    def test_rejects_reused_evidence_for_multiple_sessions(self):
        payload = json.loads(json.dumps(self.payload))
        shared = payload["sessions"][0]["evidence"][0]
        payload["sessions"][1]["evidence"] = [shared]
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("reuses an evidence path" in error for error in errors))

    def test_rejects_symlink_evidence(self):
        session_id = self.payload["sessions"][0]["id"]
        session_root = self.root / "evidence" / session_id
        session_root.mkdir(parents=True, exist_ok=True)
        target = session_root / "target.txt"
        target.write_text("evidence", encoding="utf-8")
        link = session_root / "link.txt"
        try:
            link.symlink_to(target)
        except (OSError, NotImplementedError):
            self.skipTest("Symlink creation is unavailable in this environment.")
        self.payload["sessions"][0]["evidence"] = [f"evidence/{session_id}/link.txt"]
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("symlinks" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
