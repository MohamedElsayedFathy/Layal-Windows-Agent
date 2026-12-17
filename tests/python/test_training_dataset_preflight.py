import hashlib
import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_training_dataset.py"
SPEC = importlib.util.spec_from_file_location("validate_training_dataset", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class TrainingDatasetPreflightTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "assets").mkdir()
        self.payload = {
            "schemaVersion": 1,
            "datasetId": "speech-corpus-001",
            "createdAtUtc": "2026-12-17T07:00:00Z",
            "ownerApproval": {
                "status": "APPROVED", "approvedBy": "rights-holder",
                "approvedAtUtc": "2026-12-17T07:00:00Z",
                "approvalReference": "written-dataset-decision-001",
            },
            "dataBoundary": {
                "localOnly": True, "incognitoExcluded": True,
                "privateConversationExcluded": True, "credentialsRedacted": True,
                "personalDataReviewed": True, "networkUploadDisabled": True,
            },
            "splitPolicy": {"speakerDisjoint": True, "sourceDisjoint": True},
            "records": [],
        }
        for locale_index, locale in enumerate(sorted(MODULE.LOCALES)):
            for split_index, split in enumerate(sorted(MODULE.SPLITS)):
                record_id = f"record-{locale_index}-{split_index}"
                asset_path = f"assets/{record_id}.txt"
                content = f"synthetic approved fixture {record_id}\n".encode("utf-8")
                (self.root / asset_path).write_bytes(content)
                self.payload["records"].append({
                    "recordId": record_id,
                    "locale": locale,
                    "assetPath": asset_path,
                    "sha256": hashlib.sha256(content).hexdigest(),
                    "speakerId": f"spk-{locale_index}-{split_index:02d}",
                    "sourceId": f"source-{locale_index}-{split_index:02d}",
                    "split": split,
                    "consentGranted": True,
                    "consentReference": f"consent-record-{record_id}",
                    "rightsStatus": "APPROVED",
                    "rightsReference": f"rights-record-{record_id}",
                })
        self.manifest = self.root / "dataset-manifest.json"
        self.write_manifest()

    def tearDown(self):
        self.temporary.cleanup()

    def write_manifest(self):
        self.manifest.write_text(json.dumps(self.payload, ensure_ascii=False), encoding="utf-8")

    def test_accepts_verified_local_records_for_each_locale_and_split(self):
        errors = MODULE.validate_manifest(self.payload, self.manifest, "speech-corpus-001")
        self.assertEqual([], errors)
        summary = MODULE.build_summary(self.payload)
        self.assertEqual(12, summary["recordCount"])
        self.assertEqual(1, summary["localeSplitCounts"]["ar-EG"]["train"])
        self.assertNotIn("record-0-0", json.dumps(summary))
        self.assertNotIn("assets/", json.dumps(summary))

    def test_rejects_unapproved_dataset_or_missing_privacy_attestations(self):
        self.payload["ownerApproval"]["status"] = "PENDING"
        self.payload["dataBoundary"]["privateConversationExcluded"] = False
        errors = MODULE.validate_manifest(self.payload, self.manifest)
        self.assertTrue(any("explicitly APPROVED" in error for error in errors))
        self.assertTrue(any("privateConversationExcluded must be true" in error for error in errors))

    def test_rejects_missing_record_consent_and_rights(self):
        self.payload["records"][0]["consentGranted"] = False
        self.payload["records"][0]["rightsStatus"] = "PENDING"
        errors = MODULE.validate_manifest(self.payload, self.manifest)
        self.assertTrue(any("does not have explicit consent" in error for error in errors))
        self.assertTrue(any("source rights must be APPROVED" in error for error in errors))

    def test_rejects_speaker_leakage_between_training_and_test(self):
        first = self.payload["records"][0]
        second = next(item for item in self.payload["records"] if item["locale"] == first["locale"] and item["split"] != first["split"])
        second["speakerId"] = first["speakerId"]
        errors = MODULE.validate_manifest(self.payload, self.manifest)
        self.assertTrue(any("Speaker leakage" in error for error in errors))

    def test_rejects_source_leakage_between_validation_and_test(self):
        first = self.payload["records"][0]
        second = next(item for item in self.payload["records"] if item["locale"] == first["locale"] and item["split"] != first["split"])
        second["sourceId"] = first["sourceId"]
        errors = MODULE.validate_manifest(self.payload, self.manifest)
        self.assertTrue(any("Source leakage" in error for error in errors))

    def test_rejects_asset_digest_mismatch(self):
        self.payload["records"][0]["sha256"] = "0" * 64
        errors = MODULE.validate_manifest(self.payload, self.manifest)
        self.assertTrue(any("SHA-256 does not match" in error for error in errors))

    def test_rejects_path_traversal_and_unapproved_file_types(self):
        self.payload["records"][0]["assetPath"] = "assets/../outside.txt"
        errors = MODULE.validate_manifest(self.payload, self.manifest)
        self.assertTrue(any("must remain beneath assets/" in error for error in errors))

        self.payload["records"][0]["assetPath"] = "assets/record-0-0.exe"
        errors = MODULE.validate_manifest(self.payload, self.manifest)
        self.assertTrue(any("allowed data-file extension" in error for error in errors))

    def test_rejects_missing_locale_split_coverage(self):
        self.payload["records"] = [
            record for record in self.payload["records"]
            if not (record["locale"] == "mixed" and record["split"] == "test")
        ]
        errors = MODULE.validate_manifest(self.payload, self.manifest)
        self.assertTrue(any("Locale mixed is missing at least one test record" in error for error in errors))


    def test_summary_output_cannot_overwrite_manifest_or_any_dataset_asset(self):
        manifest_before = self.manifest.read_bytes()
        asset_path = self.root / self.payload["records"][0]["assetPath"]
        asset_before = asset_path.read_bytes()
        summary = MODULE.build_summary(self.payload)

        with self.assertRaisesRegex(ValueError, "must not overwrite the dataset manifest"):
            MODULE._write_summary(self.manifest, self.manifest, self.payload, summary)

        with self.assertRaisesRegex(ValueError, "outside the dataset assets"):
            MODULE._write_summary(asset_path, self.manifest, self.payload, summary)

        self.assertEqual(manifest_before, self.manifest.read_bytes())
        self.assertEqual(asset_before, asset_path.read_bytes())

    def test_summary_output_refuses_to_overwrite_existing_report(self):
        output = self.root / "reports" / "summary.json"
        output.parent.mkdir()
        output.write_text("keep existing content", encoding="utf-8")

        with self.assertRaisesRegex(ValueError, "already exists"):
            MODULE._write_summary(output, self.manifest, self.payload, MODULE.build_summary(self.payload))

        self.assertEqual("keep existing content", output.read_text(encoding="utf-8"))

    def test_summary_output_creates_new_report_outside_assets(self):
        output = self.root / "reports" / "summary.json"
        MODULE._write_summary(output, self.manifest, self.payload, MODULE.build_summary(self.payload))

        written = json.loads(output.read_text(encoding="utf-8"))
        self.assertEqual(12, written["recordCount"])
        self.assertTrue(output.is_file())

    def test_rejects_boolean_schema_version_and_dataset_id_mismatch(self):
        self.payload["schemaVersion"] = True
        errors = MODULE.validate_manifest(self.payload, self.manifest, "another-dataset")
        self.assertTrue(any("schemaVersion must be integer 1" in error for error in errors))
        self.assertTrue(any("does not match --expected-dataset-id" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
