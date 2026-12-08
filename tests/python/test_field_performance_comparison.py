import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "compare_field_performance.py"
SPEC = importlib.util.spec_from_file_location("compare_field_performance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class FieldPerformanceComparisonTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        self.specs = []
        for tier, cpu_base in (("low", 35.0), ("mid", 24.0), ("high", 14.0)):
            for index in range(3):
                manifest = self.root / f"{tier}-{index}.json"
                payload = {
                    "schemaVersion": 1,
                    "captureStatus": "complete",
                    "appCommitSha": "a" * 40,
                    "scenario": "idle-chat",
                    "durationSeconds": 60,
                    "sampleCount": 12,
                    "application": {"processName": "Layal", "productVersion": "0.5.8"},
                    "summary": {
                        "cpuPercentP95": cpu_base + index,
                        "workingSetMaximumBytes": 100_000_000 + index * 1000,
                        "privateBytesMaximum": 120_000_000 + index * 1000,
                    },
                    "device": {
                        "computerManufacturer": "private-device-value",
                        "computerModel": "private-model-value",
                    },
                }
                manifest.write_text(json.dumps(payload), encoding="utf-8")
                self.specs.append(f"{tier}={manifest}")

    def tearDown(self):
        self.temporary.cleanup()

    def test_requires_at_least_three_captures_for_each_tier(self):
        with self.assertRaisesRegex(MODULE.CaptureError, "at least 3"):
            MODULE.build_comparison(self.specs[:-1])

    def test_rejects_scenario_mismatch(self):
        manifest = self.root / "other-scenario.json"
        payload = json.loads((self.root / "low-0.json").read_text(encoding="utf-8"))
        payload["scenario"] = "screen-share"
        manifest.write_text(json.dumps(payload), encoding="utf-8")
        specs = [item for item in self.specs if not item.endswith("low-0.json")]
        specs.append(f"low={manifest}")
        with self.assertRaisesRegex(MODULE.CaptureError, "same scenario"):
            MODULE.build_comparison(specs)

    def test_rejects_tested_commit_sha_mismatch(self):
        manifest = self.root / "other-commit.json"
        payload = json.loads((self.root / "low-0.json").read_text(encoding="utf-8"))
        payload["appCommitSha"] = "b" * 40
        manifest.write_text(json.dumps(payload), encoding="utf-8")
        specs = [item for item in self.specs if not item.endswith("low-0.json")]
        specs.append(f"low={manifest}")
        with self.assertRaisesRegex(MODULE.CaptureError, "same tested appCommitSha"):
            MODULE.build_comparison(specs)

    def test_rejects_product_version_mismatch(self):
        manifest = self.root / "other-version.json"
        payload = json.loads((self.root / "mid-0.json").read_text(encoding="utf-8"))
        payload["application"]["productVersion"] = "0.5.9"
        manifest.write_text(json.dumps(payload), encoding="utf-8")
        specs = [item for item in self.specs if not item.endswith("mid-0.json")]
        specs.append(f"mid={manifest}")
        with self.assertRaisesRegex(MODULE.CaptureError, "same Layal productVersion"):
            MODULE.build_comparison(specs)

    def test_rejects_incomplete_capture_and_null_metrics(self):
        source = self.root / "low-0.json"
        payload = json.loads(source.read_text(encoding="utf-8"))
        payload["captureStatus"] = "partial"
        source.write_text(json.dumps(payload), encoding="utf-8")
        with self.assertRaisesRegex(MODULE.CaptureError, "not marked complete"):
            MODULE.build_comparison(self.specs)

        payload["captureStatus"] = "complete"
        payload["summary"]["cpuPercentP95"] = None
        source.write_text(json.dumps(payload), encoding="utf-8")
        with self.assertRaisesRegex(MODULE.CaptureError, "finite number"):
            MODULE.build_comparison(self.specs)

    def test_rejects_unknown_tier_and_invalid_capture_argument(self):
        with self.assertRaisesRegex(MODULE.CaptureError, "TIER=PATH"):
            MODULE.parse_capture_spec("ultra=performance-capture.json")

    def test_aggregates_capture_level_metrics_without_claiming_unmeasured_values(self):
        report = MODULE.build_comparison(self.specs)
        self.assertEqual("complete", report["comparisonStatus"])
        self.assertEqual(3, report["tiers"]["low"]["captureCount"])
        self.assertEqual(36.0, report["tiers"]["low"]["cpuPercentP95Median"])
        self.assertEqual(37.0, report["tiers"]["low"]["cpuPercentP95Worst"])
        self.assertIn("GPU/VRAM per process", report["limitations"][2])

    def test_report_does_not_copy_device_identifiers_or_input_paths(self):
        report = MODULE.build_comparison(self.specs)
        with tempfile.TemporaryDirectory() as output:
            json_path, csv_path = MODULE.write_reports(report, Path(output))
            text = json_path.read_text(encoding="utf-8")
            self.assertTrue(csv_path.is_file())
            self.assertNotIn("private-device-value", text)
            self.assertNotIn("private-model-value", text)
            self.assertNotIn(str(self.root), text)
            self.assertNotIn("low-0.json", text)

    def test_percentile_uses_linear_interpolation(self):
        self.assertEqual(1.5, MODULE.percentile([1.0, 2.0], 0.5))
        self.assertEqual(2.0, MODULE.percentile([1.0, 2.0], 1.0))


if __name__ == "__main__":
    unittest.main()
