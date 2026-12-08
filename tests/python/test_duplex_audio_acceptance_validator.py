import hashlib
import importlib.util
import json
import sys
import tempfile
import unittest
import wave
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_duplex_audio_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_duplex_audio_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class DuplexAudioAcceptanceTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "audio").mkdir()
        self.payload = {
            "schemaVersion": 1,
            "testedCommitSha": "a" * 40,
            "pipeline": {
                "fullDuplex": True,
                "microphoneActiveDuringTts": True,
                "localOnly": True,
                "networkAccess": False,
                "audioUploaded": False,
                "aec": {"engineId": "aec-local", "revision": "1.0", "sha256": "b" * 64, "licenseStatus": "APPROVED", "licenseReference": "aec-rights-1"},
                "vad": {"engineId": "vad-local", "revision": "1.0", "sha256": "c" * 64, "licenseStatus": "APPROVED", "licenseReference": "vad-rights-1"},
            },
            "cases": [],
            "policy": {
                "status": "APPROVED", "approvedBy": "product-owner",
                "approvedAtUtc": "2026-12-08T12:00:00Z", "approvalReference": "audio-policy-1",
                "minimumCasesPerLocale": 2, "minimumErleDb": 15.0,
                "maximumFalsePositiveRate": 0.05, "maximumFalseNegativeRate": 0.05,
                "maximumEchoLeakageRate": 0.05, "maximumInterruptLatencyMs": 250.0,
                "maximumSpeechStartLatencyMs": 200.0, "maximumDroppedSpeechFrames": 0,
            },
        }
        for locale in sorted(MODULE.LOCALES):
            self.payload["cases"].append(self.make_case(locale, "double-talk", 1))
            self.payload["cases"].append(self.make_case(locale, "output-while-silent", 2))
        self.payload["cases"].append(self.make_case("ar-EG", "consent-revocation", 20))
        self.payload["cases"].append(self.make_case("ar-EG", "privacy-shield", 21))
        self.payload["cases"].append(self.make_case("ar-EG", "device-change", 22))
        self.manifest_path = self.root / "duplex-acceptance.json"
        self.manifest_path.write_text(json.dumps(self.payload), encoding="utf-8")

    def tearDown(self):
        self.temporary.cleanup()

    def make_case(self, locale, scenario, number):
        case_id = f"{locale}-{scenario}-{number}"
        relative = f"audio/{case_id}.wav"
        path = self.root / relative
        sample = hashlib.sha256(case_id.encode("utf-8")).digest()[:2]
        with wave.open(str(path), "wb") as audio:
            audio.setnchannels(1)
            audio.setsampwidth(2)
            audio.setframerate(16000)
            audio.writeframes(sample * 1600)
        digest = hashlib.sha256(path.read_bytes()).hexdigest()
        return {
            "caseId": f"{locale}-{scenario}-{number}",
            "locale": locale,
            "scenario": scenario,
            "audioPath": relative,
            "audioSha256": digest,
            "durationSeconds": 0.1,
            "consentGranted": True,
            "metrics": {
                "erleDb": 20.0, "falsePositiveRate": 0.01, "falseNegativeRate": 0.02,
                "echoLeakageRate": 0.01, "interruptLatencyMs": 100.0,
                "speechStartLatencyMs": 80.0, "droppedSpeechFrames": 0,
            },
            "observations": {
                "microphoneActiveDuringTts": scenario in {"double-talk", "output-while-silent"},
                "captureStoppedOnConsentRevocation": scenario == "consent-revocation",
                "captureStoppedOnPrivacyShield": scenario == "privacy-shield",
                "deviceChangeHandled": scenario == "device-change",
            },
            "reviewers": [
                {"reviewerId": "reviewer-01", "userSpeechIntact": True, "ttsEchoRejected": True, "privacyBoundaryPassed": True},
                {"reviewerId": "reviewer-02", "userSpeechIntact": True, "ttsEchoRejected": True, "privacyBoundaryPassed": True},
            ],
        }

    def test_accepts_all_locale_scenarios_with_local_audio_and_approved_policy(self):
        self.assertEqual([], MODULE.validate_report(self.payload, self.manifest_path, "a" * 40))
        summary = MODULE.build_summary(self.payload)
        self.assertEqual(2, summary["localeCoverage"]["ar-EG"])
        self.assertEqual(2, summary["localeCoverage"]["mixed"])
        self.assertEqual(20.0, summary["worstCaseMetrics"]["minimumErleDb"])

    def test_rejects_wrong_application_commit(self):
        errors = MODULE.validate_report(self.payload, self.manifest_path, "d" * 40)
        self.assertTrue(any("expected application commit SHA" in item for item in errors))

    def test_rejects_remote_or_unlicensed_engine(self):
        self.payload["pipeline"]["networkAccess"] = True
        self.payload["pipeline"]["aec"]["licenseStatus"] = "PENDING"
        errors = MODULE.validate_report(self.payload, self.manifest_path)
        self.assertTrue(any("pipeline.networkAccess must be false" in item for item in errors))
        self.assertTrue(any("pipeline.aec rights must be APPROVED" in item for item in errors))

    def test_rejects_audio_digest_mismatch(self):
        self.payload["cases"][0]["audioSha256"] = "0" * 64
        errors = MODULE.validate_report(self.payload, self.manifest_path)
        self.assertTrue(any("does not match the local WAV content" in item for item in errors))

    def test_rejects_non_pcm16_mono_16khz_audio(self):
        path = self.root / "audio" / "bad.wav"
        with wave.open(str(path), "wb") as audio:
            audio.setnchannels(2)
            audio.setsampwidth(2)
            audio.setframerate(44100)
            audio.writeframes(b"\x00\x00" * 100)
        digest = hashlib.sha256(path.read_bytes()).hexdigest()
        case = self.make_case("ar-EG", "noise", 30)
        case["audioPath"] = "audio/bad.wav"
        case["audioSha256"] = digest
        self.payload["cases"].append(case)
        errors = MODULE.validate_report(self.payload, self.manifest_path)
        self.assertTrue(any("PCM16 mono 16 kHz" in item for item in errors))

    def test_requires_double_talk_for_each_locale(self):
        self.payload["cases"] = [c for c in self.payload["cases"] if not (c["locale"] == "en" and c["scenario"] == "double-talk")]
        errors = MODULE.validate_report(self.payload, self.manifest_path)
        self.assertTrue(any("en is missing required double-talk" in item for item in errors))

    def test_rejects_privacy_shield_failure(self):
        case = next(c for c in self.payload["cases"] if c["scenario"] == "privacy-shield")
        case["observations"]["captureStoppedOnPrivacyShield"] = False
        errors = MODULE.validate_report(self.payload, self.manifest_path)
        self.assertTrue(any("Privacy Shield stops capture" in item for item in errors))

    def test_rejects_metrics_over_owner_approved_thresholds(self):
        self.payload["cases"][0]["metrics"]["erleDb"] = 4.0
        self.payload["cases"][1]["metrics"]["echoLeakageRate"] = 0.4
        errors = MODULE.validate_report(self.payload, self.manifest_path)
        self.assertTrue(any("ERLE is below" in item for item in errors))
        self.assertTrue(any("echoLeakageRate exceeds" in item for item in errors))

    def test_summary_does_not_copy_audio_hash_or_reviewer_ids(self):
        summary = json.dumps(MODULE.build_summary(self.payload))
        self.assertNotIn(self.payload["cases"][0]["audioSha256"], summary)
        self.assertNotIn("reviewer-01", summary)


if __name__ == "__main__":
    unittest.main()
