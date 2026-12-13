import importlib.util
import json
import sys
import tempfile
import wave
import unittest
from unittest import mock
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "score_speech_transcripts.py"
MANIFEST_PATH = ROOT / "tests" / "TestAssets" / "Speech" / "speech-reference-set.json"
SPEC = importlib.util.spec_from_file_location("score_speech_transcripts", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class SpeechTranscriptScoringTests(unittest.TestCase):
    def test_manifest_rejects_boolean_schema_version(self):
        payload = json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))
        payload["schemaVersion"] = True
        errors = MODULE.validate_manifest(payload)
        self.assertTrue(any("schemaVersion must be integer 1" in error for error in errors))

    def test_reference_manifest_is_valid_and_has_expected_language_coverage(self):
        payload = json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))
        self.assertEqual([], MODULE.validate_manifest(payload))
        self.assertEqual(200, len(payload["cases"]))

        counts = {}
        for case in payload["cases"]:
            counts[case["locale"]] = counts.get(case["locale"], 0) + 1
            self.assertEqual("not-recorded", case["recordingStatus"])
            self.assertIsNone(case["audioAsset"])
            self.assertIsNone(case["speakerId"])
            self.assertTrue(case["consentRequired"])
            self.assertEqual({}, case["hypotheses"])

        self.assertEqual({"ar-EG": 50, "ar-MSA": 50, "en": 50, "mixed": 50}, counts)

    def test_normalization_is_conservative_for_arabic_diacritics_and_punctuation(self):
        self.assertEqual("انت عايز ايه", MODULE.normalize("إِنْتَ عايز إيه؟"))

    def test_identical_transcripts_have_zero_word_and_character_error(self):
        word_errors, words, char_errors, characters = MODULE.score_pair(
            "Please open the settings page.",
            "Please open the settings page!",
        )
        self.assertEqual(0, word_errors)
        self.assertEqual(5, words)
        self.assertEqual(0, char_errors)
        self.assertGreater(characters, 0)

    def test_empty_hypothesis_is_counted_as_deletions(self):
        word_errors, words, char_errors, characters = MODULE.score_pair("hello world", "")
        self.assertEqual((2, 2, 10, 10), (word_errors, words, char_errors, characters))

    def test_critical_token_metric_detects_lost_arabic_negation(self):
        self.assertEqual((1, 1), MODULE.score_critical_tokens("أنا مش موافق", "أنا موافق"))

    def test_critical_token_metric_detects_changed_numbers(self):
        self.assertEqual((1, 1), MODULE.score_critical_tokens("الملف رقم 42", "الملف رقم 43"))

    def test_critical_token_metric_ignores_non_critical_edits(self):
        self.assertEqual((0, 0), MODULE.score_critical_tokens("من فضلك افتح الملف", "لو سمحت افتح المستند"))

    def test_critical_token_metric_counts_missing_negation_and_number(self):
        self.assertEqual((2, 2), MODULE.score_critical_tokens("Do not upload file 12", "Upload file"))

    def test_builds_structured_locale_metrics_without_private_data(self):
        totals = {
            ("ar-EG", "whisper-test"): [1, 10, 2, 40, 3, 1, 2],
            ("en", "whisper-test"): [0, 8, 0, 32, 2, 0, 0],
        }
        report = MODULE.build_metrics_report(totals)
        self.assertEqual(1, report["schemaVersion"])
        self.assertEqual("layal-asr-transcript-metrics", report["reportType"])
        self.assertEqual(2, len(report["metrics"]))
        egyptian = report["metrics"][0]
        self.assertEqual("ar-EG", egyptian["locale"])
        self.assertEqual(3, egyptian["cases"])
        self.assertAlmostEqual(0.1, egyptian["wer"])
        self.assertAlmostEqual(0.05, egyptian["cer"])
        self.assertAlmostEqual(0.5, egyptian["criticalTokenErrorRate"])
        serialized = json.dumps(report, ensure_ascii=False)
        self.assertNotIn("audioAsset", serialized)
        self.assertNotIn("speakerId", serialized)
        self.assertNotIn("referenceText", serialized)
        self.assertIn("No target threshold", serialized)

    def test_empty_metrics_report_is_explicitly_empty(self):
        report = MODULE.build_metrics_report({})
        self.assertEqual([], report["metrics"])
        self.assertIn("release targets require", report["limitations"][-1])

    def test_metrics_report_rejects_empty_metric_denominators(self):
        with self.assertRaisesRegex(ValueError, "non-empty reference"):
            MODULE.build_metrics_report({("ar-MSA", "engine"): [0, 0, 0, 0, 1, 0, 0]})

    def test_empty_hypothesis_report_write_failure_returns_error_code(self):
        payload = json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))
        for case in payload["cases"]:
            case["hypotheses"] = {}

        with tempfile.TemporaryDirectory() as temporary:
            manifest = Path(temporary) / "manifest.json"
            output = Path(temporary) / "metrics.json"
            manifest.write_text(json.dumps(payload), encoding="utf-8")
            arguments = [
                "score_speech_transcripts.py",
                "--manifest", str(manifest),
                "--json-output", str(output),
            ]
            with mock.patch.object(sys, "argv", arguments), \
                 mock.patch.object(MODULE, "write_metrics_report", side_effect=OSError("read-only output")):
                self.assertEqual(2, MODULE.main())

    def test_invalid_locale_shape_is_reported_without_crashing(self):
        payload = {
            "schemaVersion": 1,
            "cases": [{
                "id": "bad-locale",
                "locale": [],
                "referenceText": "hello",
                "hypotheses": {}
            }]
        }
        errors = MODULE.validate_manifest(payload)
        self.assertTrue(any("unsupported locale" in error for error in errors))

    def test_duplicate_case_ids_and_invalid_hypotheses_are_reported(self):
        payload = {
            "schemaVersion": 1,
            "cases": [
                {"id": "same", "locale": "en", "referenceText": "hello", "hypotheses": {"engine": "hello"}},
                {"id": "same", "locale": "en", "referenceText": "world", "hypotheses": {"engine": 42}},
            ],
        }
        errors = MODULE.validate_manifest(payload)
        self.assertTrue(any("duplicates id" in error for error in errors))
        self.assertTrue(any("must be a string" in error for error in errors))

    @staticmethod
    def recorded_case():
        return {
            "id": "eg-recorded-001",
            "locale": "ar-EG",
            "referenceText": "أنا مش موافق على الرقم 42",
            "recordingStatus": "recorded",
            "audioAsset": "audio/eg-recorded-001.wav",
            "speakerId": "spk-001",
            "consent": {
                "granted": True,
                "recordedAt": "2026-11-17T10:00:00Z",
                "scope": "research-evaluation",
            },
            "referenceReview": {
                "status": "approved",
                "reviewerId": "rev-001",
                "reviewedAt": "2026-11-17T11:00:00Z",
            },
            "hypotheses": {"whisper_cpp_base": "أنا مش موافق على الرقم 42"},
        }

    def test_recorded_case_requires_explicit_consent_and_human_review(self):
        case = self.recorded_case()
        case["consent"]["granted"] = False
        case["referenceReview"]["status"] = "pending"
        errors = MODULE.validate_manifest({"schemaVersion": 1, "cases": [case]})
        self.assertTrue(any("consent.granted=true" in error for error in errors))
        self.assertTrue(any("cannot contain ASR hypotheses" in error for error in errors))

    def test_recorded_case_rejects_timezone_naive_consent_and_review_timestamps(self):
        case = self.recorded_case()
        case["consent"]["recordedAt"] = "2026-11-17T10:00:00"
        case["referenceReview"]["reviewedAt"] = "2026-11-17T11:00:00"
        errors = MODULE.validate_manifest({"schemaVersion": 1, "cases": [case]})
        self.assertTrue(any("consent.recordedAt must be an ISO-8601 timestamp" in error for error in errors))
        self.assertTrue(any("approved reference requires an ISO-8601 reviewedAt timestamp" in error for error in errors))

    def test_recorded_case_accepts_pseudonymous_consent_and_approved_reference(self):
        errors = MODULE.validate_manifest({"schemaVersion": 1, "cases": [self.recorded_case()]})
        self.assertEqual([], errors)

    def test_recorded_case_rejects_path_traversal_and_identifying_speaker_id(self):
        case = self.recorded_case()
        case["audioAsset"] = "audio/../../private.wav"
        case["speakerId"] = "speaker-name@example.com"
        errors = MODULE.validate_manifest({"schemaVersion": 1, "cases": [case]})
        self.assertTrue(any("relative WAV path" in error for error in errors))
        self.assertTrue(any("pseudonymous speakerId" in error for error in errors))

    def test_malformed_recording_and_review_states_are_reported_without_crashing(self):
        case = self.recorded_case()
        case["recordingStatus"] = []
        errors = MODULE.validate_manifest({"schemaVersion": 1, "cases": [case]})
        self.assertTrue(any("unsupported recordingStatus" in error for error in errors))

        case = self.recorded_case()
        case["referenceReview"]["status"] = []
        errors = MODULE.validate_manifest({"schemaVersion": 1, "cases": [case]})
        self.assertTrue(any("referenceReview.status" in error for error in errors))

    def test_not_recorded_case_cannot_reference_audio_or_consent(self):
        case = {
            "id": "eg-unrecorded",
            "locale": "ar-EG",
            "referenceText": "جملة اختبار",
            "audioAsset": "audio/hidden.wav",
            "consent": {"granted": True},
            "hypotheses": {},
        }
        errors = MODULE.validate_manifest({"schemaVersion": 1, "cases": [case]})
        self.assertTrue(any("must not reference audioAsset" in error for error in errors))
        self.assertTrue(any("must not store consent metadata" in error for error in errors))

    def test_transcript_only_cases_reject_asr_hypotheses(self):
        for recording_status in ("not-recorded", None):
            with self.subTest(recording_status=recording_status):
                case = {
                    "id": "transcript-only",
                    "locale": "en",
                    "referenceText": "Please open the settings page.",
                    "hypotheses": {"whisper_cpp_base": "Please open settings."},
                }
                if recording_status is not None:
                    case["recordingStatus"] = recording_status
                errors = MODULE.validate_manifest({"schemaVersion": 1, "cases": [case]})
                self.assertTrue(any("cannot contain ASR hypotheses" in error for error in errors))

    def test_scoring_requires_recorded_audio_and_approved_human_reference(self):
        approved = self.recorded_case()
        self.assertTrue(MODULE._is_scoring_eligible(approved))

        unrecorded = self.recorded_case()
        unrecorded["recordingStatus"] = "not-recorded"
        self.assertFalse(MODULE._is_scoring_eligible(unrecorded))

        missing_status = self.recorded_case()
        missing_status.pop("recordingStatus")
        self.assertFalse(MODULE._is_scoring_eligible(missing_status))

        pending_review = self.recorded_case()
        pending_review["referenceReview"]["status"] = "pending"
        self.assertFalse(MODULE._is_scoring_eligible(pending_review))

    def test_scoring_rejects_missing_engine_hypothesis_instead_of_lowering_denominator(self):
        first = self.recorded_case()
        second = self.recorded_case()
        second["id"] = "eg-recorded-002"
        second["referenceText"] = "أنا موافق على الرقم 43"
        second["hypotheses"] = {}

        with self.assertRaisesRegex(ValueError, "Missing ASR hypotheses.*eg-recorded-002"):
            MODULE.build_scoring_totals([first, second], ["whisper_cpp_base"])

    def test_scoring_counts_explicit_empty_hypothesis_as_deletions(self):
        case = self.recorded_case()
        case["hypotheses"]["whisper_cpp_base"] = ""
        totals = MODULE.build_scoring_totals([case], ["whisper_cpp_base"])
        word_errors, words, char_errors, characters, cases, _, _ = totals[("ar-EG", "whisper_cpp_base")]
        self.assertEqual(1, cases)
        self.assertEqual(words, word_errors)
        self.assertEqual(characters, char_errors)

    def test_scoring_rejects_unrecorded_corpus_without_claiming_metrics(self):
        case = self.recorded_case()
        case["recordingStatus"] = "not-recorded"
        with self.assertRaisesRegex(ValueError, "No recorded cases"):
            MODULE.build_scoring_totals([case], ["whisper_cpp_base"])

    def test_audio_file_check_requires_existing_file_inside_audio_directory(self):
        case = self.recorded_case()
        payload = {"schemaVersion": 1, "cases": [case]}
        with tempfile.TemporaryDirectory() as directory:
            manifest = Path(directory) / "speech-reference-set.json"
            audio_dir = Path(directory) / "audio"
            audio_dir.mkdir()
            self.assertTrue(any("does not exist" in error for error in MODULE.validate_audio_files(payload, manifest)))
            with wave.open(str(audio_dir / "eg-recorded-001.wav"), "wb") as audio:
                audio.setnchannels(1)
                audio.setsampwidth(2)
                audio.setframerate(16000)
                audio.writeframes(b"\\x00\\x00" * 160)
            self.assertEqual([], MODULE.validate_audio_files(payload, manifest))

    def test_audio_file_check_rejects_symlinked_audio_root(self):
        case = self.recorded_case()
        payload = {"schemaVersion": 1, "cases": [case]}
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            external_audio = root / "external-audio"
            external_audio.mkdir()
            manifest = root / "speech-reference-set.json"
            audio_dir = root / "audio"
            try:
                audio_dir.symlink_to(external_audio, target_is_directory=True)
            except (OSError, NotImplementedError):
                self.skipTest("Directory symlinks are unavailable on this runner.")
            errors = MODULE.validate_audio_files(payload, manifest)
            self.assertTrue(any("must be a real directory" in error for error in errors))

    def test_audio_file_check_rejects_wrong_sample_format(self):
        case = self.recorded_case()
        payload = {"schemaVersion": 1, "cases": [case]}
        with tempfile.TemporaryDirectory() as directory:
            manifest = Path(directory) / "speech-reference-set.json"
            audio_dir = Path(directory) / "audio"
            audio_dir.mkdir()
            with wave.open(str(audio_dir / "eg-recorded-001.wav"), "wb") as audio:
                audio.setnchannels(2)
                audio.setsampwidth(2)
                audio.setframerate(44100)
                audio.writeframes(b"\\x00\\x00\\x00\\x00" * 160)
            errors = MODULE.validate_audio_files(payload, manifest)
            self.assertTrue(any("mono 16 kHz / 16-bit PCM" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
