import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_camera_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_camera_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class CameraAcceptanceValidatorTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "evidence").mkdir()
        (self.root / "evidence" / "session.txt").write_text("camera test evidence", encoding="utf-8")
        self.report = self.root / "camera-hardware-acceptance.json"

    def tearDown(self):
        self.temporary.cleanup()

    def create_payload(self, kind="usb"):
        required = MODULE.BASE_TESTS | (MODULE.ONVIF_TESTS if kind == "onvif" else set())
        return {
            "schemaVersion": 1,
            "appCommit": "b" * 40,
            "windowsVersion": "Windows 11 test build",
            "runId": "lab-run-001",
            "cameraKind": kind,
            "authorizationConfirmed": True,
            "tests": {name: "PASS" for name in required},
            "evidence": ["evidence/session.txt"],
        }

    def test_accepts_complete_usb_camera_acceptance_bundle(self):
        self.assertEqual([], MODULE.validate_report(self.create_payload("usb"), self.report))

    def test_rejects_boolean_schema_version(self):
        payload = self.create_payload()
        payload["schemaVersion"] = True
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("schemaVersion must be integer 1" in error for error in errors))

    def test_onvif_requires_credentials_and_revocation_tests(self):
        payload = self.create_payload("onvif")
        self.assertEqual([], MODULE.validate_report(payload, self.report))
        payload["tests"].pop("invalidCredentialsRejected")
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("exactly the required checks" in error for error in errors))

    def test_rejects_missing_hardware_authorization_or_non_pass_results(self):
        payload = self.create_payload()
        payload["authorizationConfirmed"] = False
        payload["tests"]["privacyShieldStops"] = "NOT TESTED"
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("authorizationConfirmed" in error for error in errors))
        self.assertTrue(any("privacyShieldStops must be PASS" in error for error in errors))

    def test_rejects_credentials_and_rtsp_fields_by_strict_schema(self):
        payload = self.create_payload("onvif")
        payload["rtspUrl"] = "rtsp://user:secret@192.0.2.10/stream"
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("exactly the documented camera acceptance fields" in error for error in errors))

    def test_rejects_non_string_camera_kind_without_crashing(self):
        payload = self.create_payload("usb")
        payload["cameraKind"] = []
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("cameraKind must be usb or onvif" in error for error in errors))

    def test_rejects_traversal_and_missing_evidence(self):
        payload = self.create_payload()
        payload["evidence"] = ["evidence/../../secret.txt"]
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("remain inside evidence" in error for error in errors))
        payload["evidence"] = ["evidence/missing.txt"]
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("missing or unreadable" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
