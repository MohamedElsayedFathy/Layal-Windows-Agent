import csv
import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_release_legal_readiness.py"
SPEC = importlib.util.spec_from_file_location("validate_release_legal_readiness", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class ReleaseLegalReadinessTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        self.register = self.root / "asset-register.csv"
        self.decision = self.root / "legal-decision.json"
        self.license = self.root / "LICENSE"
        self.license.write_text("Owner-approved license text", encoding="utf-8")
        self.asset_paths = ["assets/one.png", "assets/two.glb"]
        with self.register.open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=["asset_path", "legal_review_status"])
            writer.writeheader()
            for path in self.asset_paths:
                writer.writerow({"asset_path": path, "legal_review_status": "APPROVED"})
        self.payload = {
            "schemaVersion": 1,
            "projectLicense": {
                "status": "APPROVED",
                "licenseDesignation": "MIT",
                "licenseFile": "LICENSE",
                "approvedBy": "rights-holder",
                "approvedAtUtc": "2026-12-06T10:00:00Z",
                "approvalReference": "decision:license:001",
            },
            "assets": [
                {
                    "assetPath": path,
                    "decision": "APPROVED",
                    "reviewer": "legal-reviewer",
                    "reviewedAtUtc": "2026-12-06T10:10:00Z",
                    "approvalReference": f"decision:asset:{index:03d}",
                }
                for index, path in enumerate(self.asset_paths, start=1)
            ],
        }

    def tearDown(self):
        self.temporary.cleanup()

    def test_accepts_owner_approved_project_license_and_all_assets(self):
        self.assertEqual([], MODULE.validate_decision(self.payload, self.asset_paths, self.root))

    def test_requires_a_bounded_printable_owner_approved_license_label(self):
        payload = json.loads(json.dumps(self.payload))
        payload["projectLicense"]["licenseDesignation"] = "   "
        errors = MODULE.validate_decision(payload, self.asset_paths, self.root)
        self.assertTrue(any("licenseDesignation must be a non-empty" in error for error in errors))

        payload["projectLicense"]["licenseDesignation"] = "Owner-approved proprietary designation"
        self.assertEqual([], MODULE.validate_decision(payload, self.asset_paths, self.root))

    def test_rejects_boolean_schema_version(self):
        payload = json.loads(json.dumps(self.payload))
        payload["schemaVersion"] = True
        errors = MODULE.validate_decision(payload, self.asset_paths, self.root)
        self.assertTrue(any("schemaVersion must be integer 1" in error for error in errors))

    def test_rejects_blank_rights_holder_identity(self):
        payload = json.loads(json.dumps(self.payload))
        payload["projectLicense"]["approvedBy"] = "   "
        errors = MODULE.validate_decision(payload, self.asset_paths, self.root)
        self.assertTrue(any("must identify the approving rights holder" in error for error in errors))

    def test_rejects_pending_project_license_and_missing_license_file(self):
        payload = json.loads(json.dumps(self.payload))
        payload["projectLicense"]["status"] = "PENDING"
        payload["projectLicense"]["licenseFile"] = "MISSING-LICENSE"
        errors = MODULE.validate_decision(payload, self.asset_paths, self.root)
        self.assertTrue(any("must be APPROVED" in error for error in errors))
        self.assertTrue(any("LICENSE file is missing" in error for error in errors))

    def test_rejects_any_pending_or_unlisted_asset(self):
        payload = json.loads(json.dumps(self.payload))
        payload["assets"][0]["decision"] = "PENDING"
        payload["assets"].pop()
        errors = MODULE.validate_decision(payload, self.asset_paths, self.root)
        self.assertTrue(any("must be APPROVED" in error for error in errors))
        self.assertTrue(any("Missing asset rights decision" in error for error in errors))

    def test_rejects_unregistered_asset_and_duplicate_decisions(self):
        payload = json.loads(json.dumps(self.payload))
        payload["assets"][1]["assetPath"] = "assets/not-in-register.png"
        errors = MODULE.validate_decision(payload, self.asset_paths, self.root)
        self.assertTrue(any("absent from the current register" in error for error in errors))

        payload = json.loads(json.dumps(self.payload))
        payload["assets"][1]["assetPath"] = payload["assets"][0]["assetPath"]
        errors = MODULE.validate_decision(payload, self.asset_paths, self.root)
        self.assertTrue(any("Duplicate legal decision" in error for error in errors))

    def test_rejects_pending_status_in_asset_register_even_with_json_approval(self):
        with self.register.open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=["asset_path", "legal_review_status"])
            writer.writeheader()
            writer.writerow({"asset_path": self.asset_paths[0], "legal_review_status": "PENDING"})
            writer.writerow({"asset_path": self.asset_paths[1], "legal_review_status": "APPROVED"})
        assets, errors = MODULE.read_asset_register(self.register)
        self.assertEqual(self.asset_paths, assets)
        self.assertTrue(any("not APPROVED" in error for error in errors))

    def test_rejects_missing_human_reviewer_and_timestamp(self):
        payload = json.loads(json.dumps(self.payload))
        payload["assets"][0]["reviewer"] = ""
        payload["assets"][0]["reviewedAtUtc"] = "yesterday"
        errors = MODULE.validate_decision(payload, self.asset_paths, self.root)
        self.assertTrue(any("human reviewer" in error for error in errors))
        self.assertTrue(any("timezone-aware review timestamp" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
