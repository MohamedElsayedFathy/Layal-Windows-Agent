import importlib.util
import json
import math
import struct
import sys
import tempfile
import unittest
import wave
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "audit_speech_recordings.py"
SPEC = importlib.util.spec_from_file_location("audit_speech_recordings", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class SpeechRecordingAuditTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "audio").mkdir()
        self.manifest = self.root / "speech-reference-set.json"

    def tearDown(self):
        self.temporary.cleanup()

    @staticmethod
    def write_wav(path: Path, samples: list[int], sample_rate: int = 16000, channels: int = 1):
        path.parent.mkdir(parents=True, exist_ok=True)
        with wave.open(str(path), "wb") as audio:
            audio.setnchannels(channels)
            audio.setsampwidth(2)
            audio.setframerate(sample_rate)
            if channels == 1:
                frames = struct.pack("<" + "h" * len(samples), *samples)
            else:
                interleaved = [sample for value in samples for sample in (value, value)]
                frames = struct.pack("<" + "h" * len(interleaved), *interleaved)
            audio.writeframes(frames)

    def recorded_case(
        self,
        case_id: str,
        locale: str = "ar-EG",
        speaker_id: str = "spk-001",
        audio_asset: str | None = None,
        approved: bool = True,
    ):
        case = {
            "id": case_id,
            "locale": locale,
            "referenceText": "لا ترفع الملف رقم 42.",
            "audioAsset": audio_asset or f"audio/{case_id}.wav",
            "recordingStatus": "recorded",
            "speakerId": speaker_id,
            "consent": {
                "granted": True,
                "recordedAt": "2026-12-13T09:00:00+02:00",
                "scope": "research-evaluation",
            },
            "referenceReview": {"status": "pending"},
            "hypotheses": {},
        }
        if approved:
            case["referenceReview"] = {
                "status": "approved",
                "reviewerId": "rev-001",
                "reviewedAt": "2026-12-13T09:30:00+02:00",
            }
        return case

    def write_manifest(self, cases):
        payload = {
            "schemaVersion": 1,
            "description": "Private local test corpus.",
            "recordingStatus": "not-recorded",
            "cases": cases,
        }
        self.manifest.write_text(json.dumps(payload, ensure_ascii=False), encoding="utf-8")
        return payload

    def test_text_only_200_case_manifest_reports_coverage_without_claiming_recordings(self):
        cases = []
        for locale, prefix in (("ar-EG", "eg"), ("ar-MSA", "msa"), ("en", "en"), ("mixed", "mix")):
            for index in range(1, 51):
                cases.append({
                    "id": f"{prefix}-{index:03d}",
                    "locale": locale,
                    "referenceText": f"Sample prompt {index}",
                    "audioAsset": None,
                    "recordingStatus": "not-recorded",
                    "speakerId": None,
                    "consentRequired": True,
                    "hypotheses": {},
                })
        self.write_manifest(cases)

        report = MODULE.build_audit_report(self.manifest)

        self.assertEqual(200, report["summary"]["promptCases"])
        self.assertEqual(0, report["summary"]["recordedSamples"])
        self.assertEqual(200, report["summary"]["notRecordedSamples"])
        self.assertEqual(0, report["summary"]["approvedReferenceSamples"])
        self.assertEqual(0, report["summary"]["distinctSpeakers"])
        self.assertEqual([], report["samples"])
        self.assertEqual(
            {"ar-EG": 50, "ar-MSA": 50, "en": 50, "mixed": 50},
            {item["locale"]: item["promptCases"] for item in report["locales"]},
        )

    def test_signal_metrics_and_speaker_coverage_are_reported_without_private_identifiers(self):
        clean_samples = [
            int(8000 * math.sin(2 * math.pi * 440 * i / 16000))
            for i in range(16000)
        ]
        self.write_wav(self.root / "audio" / "eg-001.wav", clean_samples)
        self.write_wav(self.root / "audio" / "en-001.wav", [32767] * 16000)
        cases = [
            self.recorded_case("eg-001", "ar-EG", "spk-secret-alpha"),
            self.recorded_case("en-001", "en", "spk-secret-beta", approved=False),
        ]
        original_manifest = self.write_manifest(cases)
        original_bytes = self.manifest.read_bytes()

        report = MODULE.build_audit_report(self.manifest)

        self.assertEqual(original_bytes, self.manifest.read_bytes())
        self.assertEqual(2, report["summary"]["recordedSamples"])
        self.assertEqual(1, report["summary"]["approvedReferenceSamples"])
        self.assertEqual(1, report["summary"]["pendingReferenceSamples"])
        self.assertEqual(2, report["summary"]["distinctSpeakers"])
        locale_coverage = {item["locale"]: item for item in report["locales"]}
        self.assertEqual(1, locale_coverage["ar-EG"]["distinctSpeakerCount"])
        self.assertEqual(100.0, locale_coverage["ar-EG"]["largestSpeakerSharePercent"])
        egyptian, english = report["samples"]
        self.assertEqual([1, 2], [item["caseIndex"] for item in report["samples"]])
        self.assertEqual([], egyptian["flags"])
        self.assertAlmostEqual(0.0, egyptian["clippedSamplePercent"])
        self.assertIn("clippingLikely", english["flags"])
        self.assertEqual(100.0, english["clippedSamplePercent"])

        serialized = json.dumps(report, ensure_ascii=False)
        self.assertNotIn("spk-secret-alpha", serialized)
        self.assertNotIn("spk-secret-beta", serialized)
        self.assertNotIn("rev-001", serialized)
        self.assertNotIn("referenceText", serialized)
        self.assertNotIn("eg-001", serialized)
        self.assertNotIn("en-001", serialized)
        self.assertNotIn("لا ترفع الملف", serialized)
        self.assertNotIn("audio/eg-001.wav", serialized)
        self.assertNotIn(MODULE._sha256_file(self.root / "audio" / "eg-001.wav"), serialized)
        self.assertTrue(report["policy"]["waveformMetricsAreNotSpeechRecognition"])
        self.assertTrue(all(item["humanReviewRequired"] for item in report["samples"]))

    def test_identical_audio_content_is_flagged_without_disclosing_digest(self):
        samples = [int(5000 * math.sin(2 * math.pi * 300 * i / 16000)) for i in range(8000)]
        self.write_wav(self.root / "audio" / "one.wav", samples)
        self.write_wav(self.root / "audio" / "two.wav", samples)
        self.write_manifest([
            self.recorded_case("eg-001", audio_asset="audio/one.wav"),
            self.recorded_case("eg-002", audio_asset="audio/two.wav", speaker_id="spk-002"),
        ])

        report = MODULE.build_audit_report(self.manifest)

        self.assertEqual(1, report["summary"]["duplicateAudioGroups"])
        self.assertEqual(2, report["summary"]["duplicateAudioSamples"])
        self.assertTrue(all("duplicateAudioContent" in item["flags"] for item in report["samples"]))

    def test_rejects_unsupported_wav_format(self):
        self.write_wav(self.root / "audio" / "bad.wav", [10] * 100, sample_rate=8000)
        self.write_manifest([self.recorded_case("eg-001", audio_asset="audio/bad.wav")])
        with self.assertRaisesRegex(ValueError, "WAV must be mono 16 kHz"):
            MODULE.build_audit_report(self.manifest)

    def test_rejects_traversal_audio_asset(self):
        self.write_manifest([self.recorded_case("eg-001", audio_asset="audio/../outside.wav")])
        with self.assertRaisesRegex(ValueError, "Speech manifest validation failed"):
            MODULE.build_audit_report(self.manifest)

    def test_rejects_recorded_sample_without_explicit_consent(self):
        case = self.recorded_case("eg-001")
        case["consent"]["granted"] = False
        self.write_wav(self.root / "audio" / "eg-001.wav", [1] * 16000)
        self.write_manifest([case])
        with self.assertRaisesRegex(ValueError, "explicit consent.granted=true"):
            MODULE.build_audit_report(self.manifest)

    def test_low_level_flags_are_review_prompts_not_automatic_failures(self):
        self.write_wav(self.root / "audio" / "quiet.wav", [0] * 16000)
        self.write_manifest([self.recorded_case("eg-001", audio_asset="audio/quiet.wav")])
        report = MODULE.build_audit_report(self.manifest)
        flags = report["samples"][0]["flags"]
        self.assertIn("veryLowRmsLevel", flags)
        self.assertIn("veryLowPeakLevel", flags)
        self.assertIn("mostlyLowLevelSamples", flags)
        self.assertTrue(report["policy"]["reviewFlagsAreNotAutomaticPassFail"])

    def test_write_report_refuses_repository_destinations(self):
        with tempfile.TemporaryDirectory(dir=MODULE.REPO_ROOT) as directory:
            target = Path(directory) / "report.json"
            with self.assertRaisesRegex(ValueError, "outside the Git repository"):
                MODULE.write_report({"schemaVersion": 1}, target)
            self.assertFalse(target.exists())

    def test_write_report_refuses_overwrite_without_force(self):
        target = self.root / "report.json"
        report = {"schemaVersion": 1}
        MODULE.write_report(report, target)
        with self.assertRaises(FileExistsError):
            MODULE.write_report(report, target)
        MODULE.write_report({"schemaVersion": 2}, target, force=True)
        self.assertEqual(2, json.loads(target.read_text(encoding="utf-8"))["schemaVersion"])


if __name__ == "__main__":
    unittest.main()
