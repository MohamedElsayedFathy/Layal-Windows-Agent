import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_microphone_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_microphone_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class MicrophoneAcceptanceValidatorTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "evidence").mkdir()
        (self.root / "evidence" / "mic.txt").write_text("session hardware acceptance evidence", encoding="utf-8")
        for locale in MODULE.LANGUAGES:
            (self.root / "evidence" / locale).mkdir(parents=True, exist_ok=True)
            (self.root / "evidence" / locale / "speech.txt").write_text(
                f"{locale} speech acceptance evidence", encoding="utf-8"
            )
        self.report = self.root / "microphone-hardware-acceptance.json"
        self.payload = {
            "schemaVersion": 1,
            "appCommit": "f" * 40,
            "windowsVersion": "Windows 11 test build",
            "runId": "mic-run-001",
            "microphoneClass": "USB desktop microphone",
            "sampleRateHz": 16000,
            "channels": 1,
            "bitsPerSample": 16,
            "languageResults": {
                locale: {
                    "tests": {name: "PASS" for name in MODULE.LANGUAGE_TESTS},
                    "evidence": [f"evidence/{locale}/speech.txt"],
                }
                for locale in MODULE.LANGUAGES
            },
            "evidence": ["evidence/mic.txt"],
        }

    def tearDown(self):
        self.temporary.cleanup()

    def test_accepts_full_microphone_hardware_report(self):
        self.assertEqual([], MODULE.validate_report(self.payload, self.report))

    def test_rejects_missing_language_coverage_and_wrong_pcm_format(self):
        payload = json.loads(json.dumps(self.payload))
        payload["languageResults"].pop("ar-MSA")
        payload["sampleRateHz"] = 44100
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("languageResults must contain exactly" in error for error in errors))
        self.assertTrue(any("PCM16 mono 16 kHz" in error for error in errors))

    def test_rejects_malformed_language_values_without_crashing(self):
        self.payload["languageResults"]["ar-MSA"] = {
            "tests": [],
            "evidence": ["evidence/ar-MSA.txt"],
        }
        errors = MODULE.validate_report(self.payload, self.report)
        self.assertTrue(any("languageResults[ar-MSA].tests must contain exactly all required" in error for error in errors))

    def test_rejects_evidence_outside_the_corresponding_locale_folder(self):
        payload = json.loads(json.dumps(self.payload))
        payload["languageResults"]["ar-EG"]["evidence"] = ["evidence/en/speech.txt"]
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("must be stored under evidence/ar-EG/" in error for error in errors))

    def test_rejects_failed_speech_check_or_missing_evidence_for_one_locale(self):
        payload = json.loads(json.dumps(self.payload))
        payload["languageResults"]["ar-MSA"]["tests"]["speechStartsInQuietRoom"] = "FAIL"
        payload["languageResults"]["en"]["evidence"] = []
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("languageResults[ar-MSA].speechStartsInQuietRoom must be PASS" in error for error in errors))
        self.assertTrue(any("languageResults[en].evidence must contain" in error for error in errors))

    def test_rejects_boolean_numeric_fields_and_boolean_schema_version(self):
        payload = json.loads(json.dumps(self.payload))
        payload["channels"] = True
        payload["schemaVersion"] = True
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("schemaVersion must be integer 1" in error for error in errors))
        self.assertTrue(any("PCM16 mono 16 kHz using integer format values" in error for error in errors))

    def test_rejects_capture_without_consent_or_manual_fallback(self):
        payload = json.loads(json.dumps(self.payload))
        for locale in MODULE.LANGUAGES:
            payload["languageResults"][locale]["tests"]["permissionDeniedNoCapture"] = "FAIL"
            payload["languageResults"][locale]["tests"]["manualStopWorksInHighNoise"] = "NOT TESTED"
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("languageResults[ar-EG].permissionDeniedNoCapture must be PASS" in error for error in errors))
        self.assertTrue(any("languageResults[ar-EG].manualStopWorksInHighNoise must be PASS" in error for error in errors))

    def test_rejects_raw_audio_paths_and_private_fields(self):
        payload = json.loads(json.dumps(self.payload))
        payload["evidence"] = ["evidence/voice.wav"]
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("raw audio is not accepted" in error for error in errors))

        payload = json.loads(json.dumps(self.payload))
        payload["userName"] = "test-user"
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("exactly the documented microphone acceptance fields" in error for error in errors))

    def test_rejects_evidence_path_escape(self):
        payload = json.loads(json.dumps(self.payload))
        payload["evidence"] = ["evidence/../../secret.txt"]
        errors = MODULE.validate_report(payload, self.report)
        self.assertTrue(any("remain inside evidence" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
