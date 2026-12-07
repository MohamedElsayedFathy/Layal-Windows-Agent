import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_full_product_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_full_product_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class FullProductAcceptanceTests(unittest.TestCase):
    def test_bundle_schema_requires_every_product_gate(self):
        manifest = {
            "schemaVersion": 1,
            "testedCommitSha": "a" * 40,
            "reports": {key: f"{key}.json" for key in MODULE.REQUIRED_REPORTS},
        }
        self.assertEqual([], MODULE._validate_schema_bundle(manifest))
        manifest["reports"].pop("microphone")
        self.assertTrue(MODULE._validate_schema_bundle(manifest))

    def test_bundle_paths_reject_escape_absolute_and_symlinks(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "inside.json").write_text("{}", encoding="utf-8")
            self.assertEqual((root / "inside.json").resolve(), MODULE.resolve_bundle_file("inside.json", root))
            with self.assertRaises(ValueError):
                MODULE.resolve_bundle_file("../outside.json", root)
            with self.assertRaises(ValueError):
                MODULE.resolve_bundle_file(str(root / "inside.json"), root)
            link = root / "linked.json"
            try:
                link.symlink_to(root / "inside.json")
            except (OSError, NotImplementedError):
                self.skipTest("Symbolic links are unavailable in this test environment.")
            with self.assertRaises(ValueError):
                MODULE.resolve_bundle_file("linked.json", root)

    def test_quality_policy_requires_owner_approval_and_all_locales(self):
        policy = {
            "schemaVersion": 1,
            "status": "APPROVED",
            "approvedBy": "product-owner",
            "approvedAtUtc": "2026-12-07T12:00:00Z",
            "approvalReference": "decision-2026-12-07",
            "asr": {
                locale: {"engine": "whisper-local", "maxWer": 0.2, "maxCer": 0.1, "maxCriticalTokenErrorRate": 0.05}
                for locale in MODULE.ASR_LOCALES
            },
            "tts": {
                locale: {"engine": "voicetut-local", "minimumMosOverall": 3.8, "maximumRtf": 1.5}
                for locale in MODULE.TTS_LOCALES
            },
        }
        self.assertEqual([], MODULE.validate_threshold_policy(policy))
        policy["status"] = "PENDING"
        self.assertTrue(any("APPROVED" in error for error in MODULE.validate_threshold_policy(policy)))
        policy["status"] = "APPROVED"
        policy["tts"].pop("mixed")
        self.assertTrue(any("ar-EG, ar-MSA, en, and mixed" in error for error in MODULE.validate_threshold_policy(policy)))

    def test_speech_quality_gate_checks_selected_engines_against_owner_thresholds(self):
        thresholds = {
            "asr": {
                locale: {"engine": "asr", "maxWer": 0.2, "maxCer": 0.1, "maxCriticalTokenErrorRate": 0.1}
                for locale in MODULE.ASR_LOCALES
            },
            "tts": {
                locale: {"engine": "tts", "minimumMosOverall": 4.0, "maximumRtf": 1.0}
                for locale in MODULE.TTS_LOCALES
            },
        }
        asr = {"metrics": [
            {"locale": locale, "engine": "asr", "cases": 30, "wer": 0.1, "cer": 0.05, "criticalTokenErrorRate": 0.0}
            for locale in MODULE.ASR_LOCALES
        ]}
        tts = {"metrics": [
            {"locale": locale, "engine": "tts", "mosOverall": 4.5, "rtfWorst": 0.8}
            for locale in MODULE.TTS_LOCALES
        ]}
        expected_counts = {locale: 30 for locale in MODULE.ASR_LOCALES}
        self.assertEqual([], MODULE.validate_quality_results(thresholds, asr, tts, expected_counts))
        asr["metrics"][0]["cases"] = 29
        self.assertTrue(any(
            "Every approved case must have a hypothesis" in error
            for error in MODULE.validate_quality_results(thresholds, asr, tts, expected_counts)
        ))
        asr["metrics"][0]["cases"] = 30
        asr["metrics"][0]["wer"] = 0.8
        self.assertTrue(any(
            "exceeds approved maximum" in error
            for error in MODULE.validate_quality_results(thresholds, asr, tts, expected_counts)
        ))

    def test_performance_gate_requires_three_captures_per_tier(self):
        payload = {
            "schemaVersion": 1,
            "comparisonStatus": "complete",
            "scenario": "idle",
            "productVersion": "0.5.8",
            "tiers": {
                "low": {"captureCount": 3, "cpuPercentP95Median": 10.0, "cpuPercentP95Worst": 20.0, "workingSetMaximumBytesMedian": 100, "workingSetMaximumBytesWorst": 200, "privateBytesMaximumMedian": 300, "privateBytesMaximumWorst": 400},
                "mid": {"captureCount": 2, "cpuPercentP95Median": 10.0, "cpuPercentP95Worst": 20.0, "workingSetMaximumBytesMedian": 100, "workingSetMaximumBytesWorst": 200, "privateBytesMaximumMedian": 300, "privateBytesMaximumWorst": 400},
                "high": {"captureCount": 3, "cpuPercentP95Median": 10.0, "cpuPercentP95Worst": 20.0, "workingSetMaximumBytesMedian": 100, "workingSetMaximumBytesWorst": 200, "privateBytesMaximumMedian": 300, "privateBytesMaximumWorst": 400},
            },
        }
        errors = MODULE.validate_performance_comparison(payload)
        self.assertEqual(1, len(errors))
        self.assertIn("mid", errors[0])

    def test_performance_gate_rejects_missing_or_inconsistent_metrics(self):
        payload = {
            "schemaVersion": 1,
            "comparisonStatus": "complete",
            "scenario": "idle",
            "productVersion": "0.5.8",
            "tiers": {
                tier: {
                    "captureCount": 3,
                    "cpuPercentP95Median": 10.0,
                    "cpuPercentP95Worst": 20.0,
                    "workingSetMaximumBytesMedian": 100,
                    "workingSetMaximumBytesWorst": 200,
                    "privateBytesMaximumMedian": 300,
                    "privateBytesMaximumWorst": 400,
                }
                for tier in ("low", "mid", "high")
            },
        }
        self.assertEqual([], MODULE.validate_performance_comparison(payload))
        payload["tiers"]["mid"]["privateBytesMaximumWorst"] = 200
        errors = MODULE.validate_performance_comparison(payload)
        self.assertTrue(any("cannot be below its median" in error for error in errors))
        payload["tiers"]["mid"]["cpuPercentP95Median"] = float("nan")
        errors = MODULE.validate_performance_comparison(payload)
        self.assertTrue(any("must be between 0.0 and 100.0" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
