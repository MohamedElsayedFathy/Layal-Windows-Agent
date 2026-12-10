from __future__ import annotations

import json
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "evaluation"))

from audit_linguistic_reference import audit_reference
REFERENCE_PATH = ROOT / "src" / "Layal.SpeechLanguage" / "Data" / "speech-language-reference.json"


class LinguisticReferenceAuditTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.reference = json.loads(REFERENCE_PATH.read_text(encoding="utf-8"))

    def test_current_reference_has_expected_coverage_and_valid_structure(self) -> None:
        report = audit_reference(self.reference)
        self.assertEqual([], report["errors"])
        self.assertEqual("PASS_WITH_WARNINGS", report["status"])
        self.assertEqual("2.6.0", report["referenceVersion"])
        self.assertEqual(452, report["summary"]["entries"])
        self.assertEqual(52, report["summary"]["topics"])
        self.assertEqual(98, report["summary"]["grammarRules"])
        self.assertEqual(150, report["summary"]["dialoguePatterns"])
        self.assertEqual(63, report["summary"]["verbParadigms"])
        self.assertEqual(152, report["summary"]["entriesByLanguageDialect"]["ar/egyptian"])
        self.assertEqual(142, report["summary"]["entriesByLanguageDialect"]["ar/msa"])
        self.assertEqual(158, report["summary"]["entriesByLanguageDialect"]["en/general"])
        self.assertTrue(report["scope"]["requiresHumanLinguisticReview"])

    def test_duplicate_entry_identifiers_are_rejected(self) -> None:
        payload = json.loads(json.dumps(self.reference))
        payload["entries"][1]["id"] = payload["entries"][0]["id"]
        report = audit_reference(payload)
        self.assertTrue(any("duplicate id" in error for error in report["errors"]))

    def test_unknown_topic_reference_is_rejected(self) -> None:
        payload = json.loads(json.dumps(self.reference))
        payload["entries"][0]["topics"] = ["missing-topic"]
        report = audit_reference(payload)
        self.assertTrue(any("unknown topic" in error for error in report["errors"]))

    def test_missing_conversation_style_prompt_is_rejected(self) -> None:
        payload = json.loads(json.dumps(self.reference))
        payload["topics"][0]["promptsEgyptian"] = []
        report = audit_reference(payload)
        self.assertTrue(any("promptsEgyptian" in error for error in report["errors"]))

    def test_invalid_dialect_evidence_weight_is_rejected(self) -> None:
        payload = json.loads(json.dumps(self.reference))
        payload["entries"][0]["dialectEvidenceWeight"] = -1
        report = audit_reference(payload)
        self.assertTrue(any("dialectEvidenceWeight" in error for error in report["errors"]))

    def test_non_object_root_is_rejected(self) -> None:
        self.assertEqual("FAIL", audit_reference([])["status"])


if __name__ == "__main__":
    unittest.main()
