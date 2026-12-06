import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_release_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_release_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class ReleaseAcceptanceValidatorTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "evidence").mkdir()
        (self.root / "evidence" / "install.txt").write_text("install lifecycle evidence", encoding="utf-8")
        self.report = self.root / "release-lifecycle-acceptance.json"
        signed = []
        for name, digit in (("Layal.exe", "1"), ("Layal.dll", "2"), ("Layal-Setup-0.5.8-win-x64.exe", "3")):
            signed.append({
                "name": name,
                "sha256": digit * 64,
                "signatureValid": True,
                "timestampValid": True,
                "trustedChainValid": True,
                "signerThumbprint": digit * 40,
            })
        self.payload = {
            "schemaVersion": 1,
            "appCommit": "e" * 40,
            "windowsVersion": "Windows 11 test build",
            "runId": "release-run-001",
            "lifecycleTests": {name: "PASS" for name in MODULE.LIFECYCLE_TESTS},
            "signedArtifacts": signed,
            "evidence": ["evidence/install.txt"],
        }

    def tearDown(self):
        self.temporary.cleanup()

    def test_accepts_complete_signed_release_bundle(self):
        self.assertEqual([], MODULE.validate_report(self.payload, self.report))

    def test_rejects_bundle_missing_layal_dll_signature(self):
        payload = json.loads(json.dumps(self.payload))
        payload["signedArtifacts"] = [
            item for item in payload["signedArtifacts"] if item["name"] != "Layal.dll"
        ]
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("Layal.exe, Layal.dll, and a versioned" in error for error in errors))

    def test_rejects_boolean_schema_version(self):
        payload = json.loads(json.dumps(self.payload))
        payload["schemaVersion"] = True
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("schemaVersion must be integer 1" in error for error in errors))

    def test_rejects_unsigned_or_untrusted_signatures(self):
        payload = json.loads(json.dumps(self.payload))
        payload["signedArtifacts"][0]["signatureValid"] = False
        payload["signedArtifacts"][1]["trustedChainValid"] = False
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("signatureValid must be true" in error for error in errors))
        self.assertTrue(any("trustedChainValid must be true" in error for error in errors))

    def test_rejects_missing_timestamp_or_unverified_artifact(self):
        payload = json.loads(json.dumps(self.payload))
        payload["signedArtifacts"].pop()
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("Layal.exe, Layal.dll, and the installer must each have verified Authenticode records." in error for error in errors))
        self.assertTrue(any("versioned Layal-Setup" in error for error in errors))

        payload = json.loads(json.dumps(self.payload))
        payload["signedArtifacts"][0]["timestampValid"] = False
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("timestampValid must be true" in error for error in errors))

    def test_rejects_failed_lifecycle_and_malformed_thumbprint(self):
        payload = json.loads(json.dumps(self.payload))
        payload["lifecycleTests"]["rollbackToPrevious"] = "NOT TESTED"
        payload["signedArtifacts"][0]["signerThumbprint"] = "not-a-thumbprint"
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("rollbackToPrevious must be PASS" in error for error in errors))
        self.assertTrue(any("signerThumbprint" in error for error in errors))

    def test_rejects_unexpected_certificate_secret_fields(self):
        payload = json.loads(json.dumps(self.payload))
        payload["privateKey"] = "never store private keys in acceptance reports"
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("exactly the documented release acceptance fields" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
