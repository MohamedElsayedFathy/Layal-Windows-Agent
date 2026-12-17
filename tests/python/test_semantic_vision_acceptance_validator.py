import importlib.util
import json
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_semantic_vision_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_semantic_vision_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class SemanticVisionAcceptanceTests(unittest.TestCase):
    def setUp(self):
        self.payload = {
            "schemaVersion": 1,
            "testedCommitSha": "a" * 40,
            "model": {
                "provider": "local",
                "modelId": "local-vision-model",
                "revision": "revision-1",
                "sha256": "b" * 64,
                "licenseStatus": "APPROVED",
                "licenseReference": "approved-license-record-1",
                "networkAccess": False,
                "dataUploaded": False,
            },
            "evaluation": {"cases": [
                self.make_case("static-1", "consented-static"),
                self.make_case("camera-1", "consented-camera-frame"),
            ]},
            "policy": {
                "status": "APPROVED",
                "approvedBy": "product-owner",
                "approvedAtUtc": "2026-12-08T12:00:00Z",
                "approvalReference": "decision-42",
                "minimumCasesPerMode": 1,
                "minimumPrecision": 0.8,
                "minimumRecall": 0.8,
                "maximumUnsupportedClaimRate": 0.1,
                "maximumLatencyMs": 1500.0,
            },
        }

    @staticmethod
    def make_case(case_id, mode):
        return {
            "caseId": case_id,
            "captureMode": mode,
            "imageSha256": "c" * 64,
            "latencyMs": 500.0,
            "predictions": [
                {"predictionId": "p-car", "label": "car", "confidence": 0.95},
                {"predictionId": "p-road", "label": "road", "confidence": 0.9},
            ],
            "reviewers": [
                {"reviewerId": "reviewer-01", "groundTruthLabels": ["car", "road"], "supportedPredictionIds": ["p-car", "p-road"]},
                {"reviewerId": "reviewer-02", "groundTruthLabels": ["car", "road"], "supportedPredictionIds": ["p-car", "p-road"]},
            ],
        }

    def test_accepts_two_modes_with_owner_approved_policy_and_independent_review(self):
        self.assertEqual([], MODULE.validate_report(self.payload, "a" * 40))
        summary = MODULE.build_summary(self.payload)
        self.assertEqual(1.0, summary["precision"])
        self.assertEqual(1.0, summary["recall"])
        self.assertEqual(0.0, summary["unsupportedClaimRate"])

    def test_rejects_commit_mismatch(self):
        errors = MODULE.validate_report(self.payload, "d" * 40)
        self.assertTrue(any("expected application commit SHA" in item for item in errors))

    def test_rejects_missing_camera_frame_coverage(self):
        self.payload["evaluation"]["cases"].pop()
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("consented-camera-frame" in item for item in errors))

    def test_rejects_unapproved_or_remote_model(self):
        self.payload["model"]["licenseStatus"] = "PENDING"
        self.payload["model"]["networkAccess"] = True
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("rights must be APPROVED" in item for item in errors))
        self.assertTrue(any("remain local" in item for item in errors))

    def test_rejects_reviewer_disagreement_on_ground_truth(self):
        self.payload["evaluation"]["cases"][0]["reviewers"][1]["groundTruthLabels"] = ["car"]
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("disagree on ground-truth" in item for item in errors))

    def test_rejects_reviewer_disagreement_on_prediction_support(self):
        self.payload["evaluation"]["cases"][0]["reviewers"][1]["supportedPredictionIds"] = ["p-car"]
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("disagree on visual support" in item for item in errors))

    def test_static_images_cannot_hide_a_weak_camera_frame_path(self):
        self.payload["evaluation"]["cases"] = [
            self.make_case(f"static-{index}", "consented-static")
            for index in range(20)
        ] + [self.make_case("camera-weak", "consented-camera-frame")]
        camera_case = self.payload["evaluation"]["cases"][-1]
        camera_case["predictions"] = [
            prediction for prediction in camera_case["predictions"]
            if prediction["predictionId"] == "p-car"
        ]
        for reviewer in camera_case["reviewers"]:
            reviewer["supportedPredictionIds"] = ["p-car"]

        summary = MODULE.build_summary(self.payload)
        self.assertGreater(summary["recall"], 0.8,
                           "The combined average is deliberately high in this regression case.")
        self.assertLess(summary["metricsByCaptureMode"]["consented-camera-frame"]["recall"], 0.8)
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("consented-camera-frame recall" in item for item in errors))

    def test_rejects_unsupported_predictions_over_approved_threshold(self):
        for case in self.payload["evaluation"]["cases"]:
            for reviewer in case["reviewers"]:
                reviewer["supportedPredictionIds"] = ["p-car"]
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("unsupported-claim rate exceeds" in item for item in errors))

    def test_rejects_unapproved_thresholds(self):
        self.payload["policy"]["status"] = "PENDING"
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("explicitly APPROVED" in item for item in errors))

    def test_rejects_malformed_image_digest_and_confidence(self):
        self.payload["evaluation"]["cases"][0]["imageSha256"] = "not-a-digest"
        self.payload["evaluation"]["cases"][0]["predictions"][0]["confidence"] = 1.5
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("imageSha256" in item for item in errors))
        self.assertTrue(any("confidence" in item for item in errors))

    def test_summary_omits_raw_image_digests_and_reviewer_ids(self):
        summary = json.dumps(MODULE.build_summary(self.payload))
        self.assertNotIn("c" * 64, summary)
        self.assertNotIn("reviewer-01", summary)


if __name__ == "__main__":
    unittest.main()
