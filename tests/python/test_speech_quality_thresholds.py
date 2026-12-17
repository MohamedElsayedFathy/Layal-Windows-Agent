import importlib.util
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_speech_quality_thresholds.py"
SPEC = importlib.util.spec_from_file_location("validate_speech_quality_thresholds", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class SpeechQualityThresholdGateTests(unittest.TestCase):
    def setUp(self):
        self.policy = {
            "schemaVersion": 1, "status": "APPROVED", "approvedBy": "owner",
            "approvedAtUtc": "2026-12-16T12:00:00Z", "approvalReference": "speech-policy-2026-01",
            "asr": {
                locale: {"engine": "whisper_cpp_base", "maxWer": 0.2, "maxCer": 0.15,
                         "maxCriticalTokenErrorRate": 0.05, "maximumRtf": 1.0}
                for locale in MODULE.LOCALES
            },
            "tts": {
                locale: {"engine": "VoiceTut", "minimumMosOverall": 3.5, "maximumRtf": 1.0}
                for locale in MODULE.LOCALES
            },
        }
        self.asr = {
            "schemaVersion": 1, "reportType": "layal-asr-transcript-metrics",
            "metrics": [
                {"locale": locale, "engine": "whisper_cpp_base", "cases": 30,
                 "wer": 0.10, "cer": 0.08, "criticalTokenErrorRate": 0.01}
                for locale in MODULE.LOCALES
            ],
        }
        self.benchmark = {
            "schemaVersion": 1,
            "engine": {
                "id": "whisper_cpp_base",
                "runtimeArchiveSha256": "a" * 64,
                "executableSha256": "b" * 64,
                "modelSha256": "c" * 64,
            },
            "policy": {
                "localOnly": True, "networkAccess": False, "audioUploaded": False,
                "sourceManifestModified": False, "humanReferenceRequired": True,
                "wallClockIncludesProcessStartup": True,
            },
            "summary": {"failedSamples": 0, "passedSamples": 120, "eligibleSamples": 120},
            "samples": [
                {"caseId": f"case-{locale}-{index}", "locale": locale,
                 "audioSha256": f"{(locale_index * 30 + index + 1):064x}", "realTimeFactor": 0.5}
                for locale_index, locale in enumerate(sorted(MODULE.LOCALES)) for index in range(30)
            ],
        }
        self.tts = {
            "schemaVersion": 1, "reportType": "layal-tts-human-listening",
            "metrics": [
                {"locale": locale, "engine": "VoiceTut", "sampleCount": 5,
                 "mosOverall": 4.0, "rtfWorst": 0.7}
                for locale in MODULE.LOCALES
            ],
        }

    def test_accepts_approved_evidence_for_all_four_locales(self):
        self.assertEqual([], MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts))

    def test_rejects_unapproved_thresholds(self):
        self.policy["status"] = "PENDING"
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("explicitly APPROVED" in error for error in errors))

    def test_rejects_missing_locale_even_when_global_metrics_are_good(self):
        self.asr["metrics"] = [row for row in self.asr["metrics"] if row["locale"] != "ar-MSA"]
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("missing selected-engine metrics for ['ar-MSA']" in error for error in errors))

    def test_rejects_weak_msa_asr_hidden_by_other_locales(self):
        row = next(item for item in self.asr["metrics"] if item["locale"] == "ar-MSA")
        row["wer"] = 0.31
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("ASR ar-MSA wer exceeds" in error for error in errors))

    def test_rejects_missing_critical_token_measurement(self):
        row = next(item for item in self.asr["metrics"] if item["locale"] == "ar-EG")
        row["criticalTokenErrorRate"] = None
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("missing critical-token evidence" in error for error in errors))

    def test_rejects_tts_msa_mos_below_approved_minimum(self):
        row = next(item for item in self.tts["metrics"] if item["locale"] == "ar-MSA")
        row["mosOverall"] = 3.2
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("TTS ar-MSA MOS is below" in error for error in errors))


    def test_rejects_negative_asr_error_rates(self):
        row = next(item for item in self.asr["metrics"] if item["locale"] == "ar-EG")
        row["wer"] = -0.01
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("must be non-negative" in error for error in errors))

    def test_rejects_mos_outside_the_human_rating_scale(self):
        row = next(item for item in self.tts["metrics"] if item["locale"] == "ar-MSA")
        row["mosOverall"] = 5.1
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("1-to-5 MOS scale" in error for error in errors))

    def test_rejects_unknown_or_boolean_report_schema_versions(self):
        self.asr["schemaVersion"] = True
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("layal-asr-transcript-metrics schemaVersion must be integer 1" in error for error in errors))

        self.asr["schemaVersion"] = 1
        self.tts["schemaVersion"] = 2
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("layal-tts-human-listening schemaVersion must be integer 1" in error for error in errors))

    def test_rejects_boolean_whisper_schema_and_non_integer_eligible_count(self):
        self.benchmark["schemaVersion"] = True
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("Whisper benchmark schemaVersion must be integer 1" in error for error in errors))

        self.benchmark["schemaVersion"] = 1
        self.benchmark["summary"]["eligibleSamples"] = 120.0
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("eligibleSamples must be a positive integer" in error for error in errors))

    def test_rejects_failed_whisper_benchmark(self):
        self.benchmark["summary"]["failedSamples"] = 1
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("zero failed samples" in error for error in errors))

    def test_allows_alternate_candidate_rows_but_scores_only_owner_selected_engine(self):
        self.asr["metrics"].append({
            "locale": "ar-EG", "engine": "experimental-asr",
            "cases": 30, "wer": 0.9, "cer": 0.9, "criticalTokenErrorRate": 0.9,
        })
        self.tts["metrics"].append({
            "locale": "ar-EG", "engine": "candidate-voice",
            "sampleCount": 5, "mosOverall": 1.0, "rtfWorst": 2.0,
        })
        self.assertEqual([], MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts))

    def test_rejects_missing_benchmark_samples_for_a_locale(self):
        self.benchmark["samples"] = [
            item for item in self.benchmark["samples"] if item["locale"] != "ar-MSA"
        ]
        self.benchmark["summary"]["passedSamples"] = len(self.benchmark["samples"])
        self.benchmark["summary"]["eligibleSamples"] = len(self.benchmark["samples"])
        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)
        self.assertTrue(any("ASR ar-MSA benchmark requires at least" in item for item in errors))

    def test_rejects_asr_engine_mismatch(self):
        asr_row = next(item for item in self.asr["metrics"] if item["locale"] == "ar-EG")
        asr_row["engine"] = "different-model"

        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)

        self.assertTrue(any("missing selected-engine metrics for ['ar-EG']" in error for error in errors))

    def test_rejects_tts_rtf_overrun(self):
        tts_row = next(item for item in self.tts["metrics"] if item["locale"] == "ar-MSA")
        tts_row["rtfWorst"] = 1.2

        errors = MODULE.validate_quality(self.policy, self.asr, self.benchmark, self.tts)

        self.assertTrue(any("TTS ar-MSA worst RTF exceeds" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
