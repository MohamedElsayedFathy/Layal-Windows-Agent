import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch
import wave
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
        for required in ("microphone", "vectorRetrieval", "semanticVision", "duplexAudio"):
            incomplete = {
                "schemaVersion": manifest["schemaVersion"],
                "testedCommitSha": manifest["testedCommitSha"],
                "reports": dict(manifest["reports"]),
            }
            incomplete["reports"].pop(required)
            self.assertTrue(
                MODULE._validate_schema_bundle(incomplete),
                f"Bundle must reject missing {required} evidence.",
            )

    def test_domain_acceptance_dispatches_expected_commit_and_audio_manifest(self):
        calls = []
        fake_module = SimpleNamespace(validate_report=lambda *args: calls.append(args) or [])
        report = {"schemaVersion": 1}
        report_path = Path("domain-report.json")
        expected_sha = "a" * 40

        with patch.object(MODULE, "_load_module", return_value=fake_module):
            self.assertEqual([], MODULE.validate_domain_acceptance_report(
                "vectorRetrieval", report, report_path, expected_sha
            ))
            self.assertEqual([], MODULE.validate_domain_acceptance_report(
                "semanticVision", report, report_path, expected_sha
            ))
            self.assertEqual([], MODULE.validate_domain_acceptance_report(
                "duplexAudio", report, report_path, expected_sha
            ))

        self.assertEqual(
            [(report, expected_sha), (report, expected_sha), (report, report_path, expected_sha)],
            calls,
        )

    def test_domain_acceptance_rejects_unknown_report_type(self):
        with self.assertRaises(ValueError):
            MODULE.validate_domain_acceptance_report(
                "unknown", {}, Path("unknown.json"), "a" * 40
            )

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
                locale: {"engine": "whisper_cpp_base", "maxWer": 0.2, "maxCer": 0.1, "maxCriticalTokenErrorRate": 0.05, "maximumRtf": 1.5}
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
        policy["asr"]["en"]["engine"] = "different-asr-engine"
        self.assertTrue(any(
            "must select whisper_cpp_base" in error
            for error in MODULE.validate_threshold_policy(policy)
        ))
        policy["asr"]["en"]["engine"] = "whisper_cpp_base"
        policy["tts"].pop("mixed")
        self.assertTrue(any("ar-EG, ar-MSA, en, and mixed" in error for error in MODULE.validate_threshold_policy(policy)))

    def test_speech_quality_gate_checks_selected_engines_against_owner_thresholds(self):
        thresholds = {
            "asr": {
                locale: {"engine": "whisper_cpp_base", "maxWer": 0.2, "maxCer": 0.1, "maxCriticalTokenErrorRate": 0.1, "maximumRtf": 1.0}
                for locale in MODULE.ASR_LOCALES
            },
            "tts": {
                locale: {"engine": "tts", "minimumMosOverall": 4.0, "maximumRtf": 1.0}
                for locale in MODULE.TTS_LOCALES
            },
        }
        asr = {"metrics": [
            {"locale": locale, "engine": "whisper_cpp_base", "cases": 30, "wer": 0.1, "cer": 0.05, "criticalTokenErrorRate": 0.0}
            for locale in MODULE.ASR_LOCALES
        ]}
        tts = {"metrics": [
            {"locale": locale, "engine": "tts", "mosOverall": 4.5, "rtfWorst": 0.8}
            for locale in MODULE.TTS_LOCALES
        ]}
        expected_counts = {locale: 30 for locale in MODULE.ASR_LOCALES}
        rtf_by_locale = {locale: 0.8 for locale in MODULE.ASR_LOCALES}
        self.assertEqual([], MODULE.validate_quality_results(thresholds, asr, tts, expected_counts, rtf_by_locale))
        asr["metrics"][0]["cases"] = 29
        self.assertTrue(any(
            "Every approved case must have a hypothesis" in error
            for error in MODULE.validate_quality_results(thresholds, asr, tts, expected_counts, rtf_by_locale)
        ))
        asr["metrics"][0]["cases"] = 30
        rtf_by_locale["ar-EG"] = 1.2
        self.assertTrue(any(
            "ASR ar-EG" in error and "worst RTF" in error
            for error in MODULE.validate_quality_results(thresholds, asr, tts, expected_counts, rtf_by_locale)
        ))
        rtf_by_locale["ar-EG"] = 0.8
        asr["metrics"][0]["wer"] = 0.8
        self.assertTrue(any(
            "exceeds approved maximum" in error
            for error in MODULE.validate_quality_results(thresholds, asr, tts, expected_counts, rtf_by_locale)
        ))

    def test_whisper_rtf_evidence_matches_audio_and_scored_hypotheses(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            audio_root = root / "audio"
            audio_root.mkdir()
            cases = []
            samples = []
            locales = sorted(MODULE.ASR_LOCALES)
            for locale in locales:
                locale_slug = locale.lower().replace("-", "_")
                for index in range(30):
                    case_id = f"{locale_slug}-{index:02d}"
                    audio_path = audio_root / f"{case_id}.wav"
                    with wave.open(str(audio_path), "wb") as audio:
                        audio.setnchannels(1)
                        audio.setsampwidth(2)
                        audio.setframerate(16000)
                        audio.writeframes(b"\x00\x00" * 160)
                    digest = __import__("hashlib").sha256(audio_path.read_bytes()).hexdigest()
                    transcript = "approved spoken phrase"
                    cases.append({
                        "id": case_id,
                        "locale": locale,
                        "audioAsset": f"audio/{case_id}.wav",
                        "recordingStatus": "recorded",
                        "referenceReview": {"status": "approved"},
                        "hypotheses": {"whisper_cpp_base": transcript},
                    })
                    samples.append({
                        "caseId": case_id,
                        "locale": locale,
                        "audioSha256": digest,
                        "audioDurationSeconds": 0.01,
                        "wallClockMs": 5.0,
                        "realTimeFactor": 0.5,
                        "transcript": transcript,
                        "status": "passed",
                    })
            manifest_path = root / "speech-reference-set.json"
            manifest_payload = {"schemaVersion": 1, "cases": cases}
            summary = {
                "eligibleSamples": len(cases),
                "passedSamples": len(samples),
                "failedSamples": 0,
                "medianWallClockMs": 5.0,
                "medianRealTimeFactor": 0.5,
            }
            benchmark = {
                "schemaVersion": 1,
                "runId": "run-20261207",
                "createdAt": "2026-12-07T12:00:00Z",
                "engine": {
                    "id": "whisper_cpp_base",
                    "runtimeArchiveSha256": "a" * 64,
                    "executableSha256": "b" * 64,
                    "modelSha256": "c" * 64,
                },
                "device": {},
                "policy": {
                    "localOnly": True,
                    "networkAccess": False,
                    "audioUploaded": False,
                    "sourceManifestModified": False,
                    "humanReferenceRequired": True,
                    "wallClockIncludesProcessStartup": True,
                },
                "summary": summary,
                "samples": samples,
                "failures": [],
            }
            rtf, errors = MODULE.validate_asr_benchmark(benchmark, manifest_path, manifest_payload)
            self.assertEqual([], errors)
            self.assertEqual({locale: 0.5 for locale in MODULE.ASR_LOCALES}, rtf)

            benchmark["samples"][0]["audioSha256"] = "0" * 64
            _, errors = MODULE.validate_asr_benchmark(benchmark, manifest_path, manifest_payload)
            self.assertTrue(any("audio SHA-256 does not match" in error for error in errors))

    def test_performance_gate_requires_three_captures_per_tier(self):
        payload = {
            "schemaVersion": 1,
            "comparisonStatus": "complete",
            "testedCommitSha": "a" * 40,
            "scenario": "idle",
            "productVersion": "0.5.8",
            "tiers": {
                "low": {"captureCount": 3, "cpuPercentP95Median": 10.0, "cpuPercentP95Worst": 20.0, "workingSetMaximumBytesMedian": 100, "workingSetMaximumBytesWorst": 200, "privateBytesMaximumMedian": 300, "privateBytesMaximumWorst": 400},
                "mid": {"captureCount": 2, "cpuPercentP95Median": 10.0, "cpuPercentP95Worst": 20.0, "workingSetMaximumBytesMedian": 100, "workingSetMaximumBytesWorst": 200, "privateBytesMaximumMedian": 300, "privateBytesMaximumWorst": 400},
                "high": {"captureCount": 3, "cpuPercentP95Median": 10.0, "cpuPercentP95Worst": 20.0, "workingSetMaximumBytesMedian": 100, "workingSetMaximumBytesWorst": 200, "privateBytesMaximumMedian": 300, "privateBytesMaximumWorst": 400},
            },
        }
        errors = MODULE.validate_performance_comparison(payload, "a" * 40)
        self.assertEqual(1, len(errors))
        self.assertIn("mid", errors[0])

    def test_performance_gate_rejects_missing_or_inconsistent_metrics(self):
        payload = {
            "schemaVersion": 1,
            "comparisonStatus": "complete",
            "testedCommitSha": "a" * 40,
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
        self.assertEqual([], MODULE.validate_performance_comparison(payload, "a" * 40))
        payload["testedCommitSha"] = "b" * 40
        self.assertTrue(any("must equal the acceptance bundle testedCommitSha" in error for error in MODULE.validate_performance_comparison(payload, "a" * 40)))
        payload["testedCommitSha"] = "a" * 40
        payload["tiers"]["mid"]["privateBytesMaximumWorst"] = 200
        errors = MODULE.validate_performance_comparison(payload, "a" * 40)
        self.assertTrue(any("cannot be below its median" in error for error in errors))
        payload["tiers"]["mid"]["cpuPercentP95Median"] = float("nan")
        errors = MODULE.validate_performance_comparison(payload, "a" * 40)
        self.assertTrue(any("must be between 0.0 and 100.0" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
