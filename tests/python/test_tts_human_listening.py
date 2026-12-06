import importlib.util
import json
import sys
import tempfile
import unittest
import wave
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "score_tts_human_listening.py"
SPEC = importlib.util.spec_from_file_location("score_tts_human_listening", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class TtsHumanListeningTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.root = Path(self.temporary.name)
        (self.root / "audio").mkdir()
        self.manifest = self.root / "tts-human-listening-manifest.json"
        self.samples = []
        for locale in MODULE.LOCALES:
            for sample_index in range(5):
                filename = f"{locale}-{sample_index}.wav"
                path = self.root / "audio" / filename
                with wave.open(str(path), "wb") as audio:
                    audio.setnchannels(1)
                    audio.setsampwidth(2)
                    audio.setframerate(16000)
                    audio.writeframes(b"\x00\x00" * 16000)
                ratings = []
                for rater_index in range(3):
                    ratings.append({
                        "raterId": f"reviewer-{rater_index}",
                        "naturalness": 4,
                        "intelligibility": 5,
                        "pronunciation": 4,
                        "dialectFit": 5,
                    })
                self.samples.append({
                    "sampleId": f"{locale}-sample-{sample_index}",
                    "locale": locale,
                    "engine": "VoiceTut",
                    "textCaseId": f"text-case-{sample_index}",
                    "evaluationAuthorization": "APPROVED",
                    "modelRightsReviewed": True,
                    "generationWallSeconds": 0.5,
                    "audioPath": f"audio/{filename}",
                    "ratings": ratings,
                })
        self.write_manifest()

    def tearDown(self):
        self.temporary.cleanup()

    def write_manifest(self):
        self.manifest.write_text(json.dumps({
            "schemaVersion": 1,
            "evaluationPurpose": "internal-tts-quality-evaluation",
            "samples": self.samples,
        }), encoding="utf-8")

    def test_manifest_rejects_boolean_schema_version(self):
        payload = json.loads({
            "schemaVersion": 1,
            "evaluationPurpose": "internal-tts-quality-evaluation",
            "samples": self.samples,
        }.__class__.__name__) if False else {
            "schemaVersion": True,
            "evaluationPurpose": "internal-tts-quality-evaluation",
            "samples": self.samples,
        }
        self.manifest.write_text(json.dumps(payload), encoding="utf-8")
        with self.assertRaisesRegex(MODULE.TtsEvaluationError, "schemaVersion must be integer 1"):
            MODULE.load_samples(self.manifest)

    def test_scores_mos_and_real_wav_rtf_for_each_locale(self):
        samples = MODULE.load_samples(self.manifest)
        report = MODULE.build_report(samples)
        self.assertEqual(4, len(report["metrics"]))
        metric = next(item for item in report["metrics"] if item["locale"] == "ar-EG")
        self.assertEqual(5, metric["sampleCount"])
        self.assertEqual(15, metric["humanRatingCount"])
        self.assertEqual(4.5, metric["mosOverall"])
        self.assertEqual(0.5, metric["rtfMedian"])
        self.assertEqual(0.5, metric["rtfWorst"])
        serialized = json.dumps(report)
        self.assertNotIn("reviewer-0", serialized)
        self.assertNotIn("text-case-", serialized)
        self.assertNotIn("audio/", serialized)

    def test_mos_weights_samples_equally_when_rater_counts_differ(self):
        samples = MODULE.load_samples(self.manifest)
        egyptian_sample = next(sample for sample in samples if sample["locale"] == "ar-EG")
        egyptian_sample["ratings"].append({
            "raterId": "additional-reviewer",
            "naturalness": 1,
            "intelligibility": 1,
            "pronunciation": 1,
            "dialectFit": 1,
        })
        report = MODULE.build_report(samples)
        metric = next(item for item in report["metrics"] if item["locale"] == "ar-EG")
        self.assertEqual(16, metric["humanRatingCount"])
        self.assertAlmostEqual(4.325, metric["mosOverall"], places=3)

    def test_requires_five_samples_per_locale_and_engine_pair(self):
        second_engine = []
        for sample in self.samples:
            if sample["locale"] == "ar-EG" and not sample["sampleId"].endswith("-4"):
                split = dict(sample)
                split["sampleId"] += "-second-engine"
                split["engine"] = "AlternateEngine"
                second_engine.append(split)
        self.samples.extend(second_engine)
        self.write_manifest()
        with self.assertRaisesRegex(MODULE.TtsEvaluationError, "every locale/engine pair"):
            MODULE.build_report(MODULE.load_samples(self.manifest))

    def test_rejects_missing_locale_coverage(self):
        self.samples = [sample for sample in self.samples if sample["locale"] != "mixed"]
        self.write_manifest()
        with self.assertRaisesRegex(MODULE.TtsEvaluationError, "At least five WAV samples"):
            MODULE.build_report(MODULE.load_samples(self.manifest))

    def test_requires_three_distinct_raters(self):
        self.samples[0]["ratings"] = self.samples[0]["ratings"][:2]
        self.write_manifest()
        with self.assertRaisesRegex(MODULE.TtsEvaluationError, "at least 3 human ratings"):
            MODULE.load_samples(self.manifest)

    def test_rejects_duplicate_rater_and_invalid_rating_scale(self):
        self.samples[0]["ratings"][1]["raterId"] = self.samples[0]["ratings"][0]["raterId"]
        self.write_manifest()
        with self.assertRaisesRegex(MODULE.TtsEvaluationError, "duplicate raterId"):
            MODULE.load_samples(self.manifest)

        self.samples[0]["ratings"][1]["raterId"] = "reviewer-1"
        self.samples[0]["ratings"][1]["naturalness"] = 6
        self.write_manifest()
        with self.assertRaisesRegex(MODULE.TtsEvaluationError, "scores from 1 to 5"):
            MODULE.load_samples(self.manifest)

    def test_rejects_non_string_locale_without_crashing(self):
        self.samples[0]["locale"] = []
        self.write_manifest()
        with self.assertRaisesRegex(MODULE.TtsEvaluationError, "locale must be one of"):
            MODULE.load_samples(self.manifest)

    def test_requires_audio_under_audio_directory_and_owner_authorization(self):
        self.samples[0]["audioPath"] = "../outside.wav"
        self.write_manifest()
        with self.assertRaisesRegex(MODULE.TtsEvaluationError, "remain inside audio"):
            MODULE.load_samples(self.manifest)

        self.samples[0]["audioPath"] = "audio/ar-EG-0.wav"
        self.samples[0]["modelRightsReviewed"] = False
        self.write_manifest()
        with self.assertRaisesRegex(MODULE.TtsEvaluationError, "model rights must be reviewed"):
            MODULE.load_samples(self.manifest)


if __name__ == "__main__":
    unittest.main()
