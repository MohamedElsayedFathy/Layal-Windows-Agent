import importlib.util
import json
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MODULE_PATH = ROOT / "tools" / "evaluation" / "validate_vector_retrieval_acceptance.py"
SPEC = importlib.util.spec_from_file_location("validate_vector_retrieval_acceptance", MODULE_PATH)
MODULE = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
sys.modules[SPEC.name] = MODULE
SPEC.loader.exec_module(MODULE)


class VectorRetrievalAcceptanceTests(unittest.TestCase):
    def setUp(self):
        self.payload = {
            "schemaVersion": 1,
            "testedCommitSha": "a" * 40,
            "embeddingModel": {
                "provider": "local", "modelId": "embedding-model", "revision": "rev-1",
                "sha256": "b" * 64, "licenseStatus": "APPROVED",
                "licenseReference": "embedding-rights-1", "localOnly": True,
                "networkAccess": False, "dataUploaded": False,
            },
            "corpus": {
                "corpusId": "licensed-corpus-1", "licenseStatus": "APPROVED",
                "licenseReference": "corpus-rights-1", "containsPersonalData": False,
                "consentVerified": True,
            },
            "index": {"indexId": "index-1", "schemaVersion": 1, "encryptedAtRest": True, "localOnly": True},
            "evaluation": {"topK": 3, "queries": []},
            "privacy": {
                "incognitoNoIndexWrites": True, "deleteRemovesDocumentVectors": True,
                "workspaceIsolation": True, "noNetworkAccess": True,
                "noDataUpload": True, "indexEncryptedAtRest": True,
            },
            "policy": {
                "status": "APPROVED", "approvedBy": "product-owner",
                "approvedAtUtc": "2026-12-08T12:00:00Z", "approvalReference": "rag-policy-1",
                "minimumQueriesPerLocale": 1, "minimumRecallAtK": 0.7,
                "minimumMrr": 0.7, "minimumNdcgAtK": 0.7,
                "maximumUnsupportedCitationRate": 0.0, "maximumNoEvidenceAnswerRate": 0.0,
            },
        }
        for index, locale in enumerate(sorted(MODULE.LOCALES)):
            self.payload["evaluation"]["queries"].append(self.make_query(index, locale))

    @staticmethod
    def make_query(index, locale):
        return {
            "queryId": f"query-{locale}",
            "querySha256": f"{index + 1:064x}",
            "locale": locale,
            "crossLanguage": True,
            "goldSourceIds": ["source-good"],
            "retrievedSourceIds": ["source-good", "source-other"],
            "retrievedSourceLocales": {"source-good": "ar-MSA" if locale != "ar-MSA" else "en", "source-other": "en"},
            "citedSourceIds": ["source-good"],
            "abstained": False,
        }

    def test_accepts_all_locale_cross_language_queries_and_privacy_checks(self):
        self.assertEqual([], MODULE.validate_report(self.payload, "a" * 40))
        summary = MODULE.build_summary(self.payload)
        self.assertEqual(4, summary["queryCount"])
        self.assertEqual(1.0, summary["meanRecallAtK"])
        self.assertEqual(1.0, summary["meanMrr"])
        self.assertEqual(0.0, summary["unsupportedCitationRate"])

    def test_rejects_commit_mismatch(self):
        errors = MODULE.validate_report(self.payload, "d" * 40)
        self.assertTrue(any("expected application commit SHA" in item for item in errors))

    def test_rejects_remote_or_unlicensed_embedding_model(self):
        self.payload["embeddingModel"]["networkAccess"] = True
        self.payload["embeddingModel"]["licenseStatus"] = "PENDING"
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("must not use network access" in item for item in errors))
        self.assertTrue(any("rights must be APPROVED" in item for item in errors))

    def test_rejects_unlicensed_corpus_and_unencrypted_index(self):
        self.payload["corpus"]["licenseStatus"] = "UNKNOWN"
        self.payload["index"]["encryptedAtRest"] = False
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("Corpus rights must be APPROVED" in item for item in errors))
        self.assertTrue(any("encrypted at rest" in item for item in errors))

    def test_rejects_missing_privacy_controls(self):
        self.payload["privacy"]["deleteRemovesDocumentVectors"] = False
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("privacy.deleteRemovesDocumentVectors must be true" in item for item in errors))

    def test_rejects_missing_cross_language_case(self):
        self.payload["evaluation"]["queries"][0]["crossLanguage"] = False
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("missing cross-language retrieval coverage" in item for item in errors))

    def test_rejects_unsupported_citations_and_no_evidence_answers(self):
        query = self.payload["evaluation"]["queries"][0]
        query["citedSourceIds"] = ["source-other"]
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("unsupported citation rate exceeds the owner-approved maximum" in item for item in errors))
        query["citedSourceIds"] = []
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("no-evidence answer rate exceeds the owner-approved maximum" in item for item in errors))

    def test_weak_locale_cannot_be_hidden_by_many_strong_queries_in_another_locale(self):
        # Add a large number of perfect Egyptian queries so a global average remains high.
        template = self.payload["evaluation"]["queries"][0]
        for index in range(20):
            query = json.loads(json.dumps(template))
            query["queryId"] = f"query-ar-EG-extra-{index}"
            query["querySha256"] = f"{100 + index:064x}"
            self.payload["evaluation"]["queries"].append(query)

        # Keep the English query's cross-language retrieval coverage but retrieve no gold source.
        english = next(
            item for item in self.payload["evaluation"]["queries"] if item["locale"] == "en"
        )
        english["retrievedSourceIds"] = ["source-other"]
        english["retrievedSourceLocales"] = {"source-other": "ar-MSA"}
        english["citedSourceIds"] = []
        english["abstained"] = True

        summary = MODULE.build_summary(self.payload)
        self.assertGreater(summary["meanRecallAtK"], 0.7,
                           "The global mean is deliberately buoyed by Egyptian queries.")
        self.assertLess(summary["metricsByLocale"]["en"]["meanRecallAtK"], 0.7)
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("Locale en mean Recall@k" in item for item in errors))

    def test_summary_exposes_independent_metrics_for_each_locale(self):
        summary = MODULE.build_summary(self.payload)
        self.assertEqual(set(MODULE.LOCALES), set(summary["metricsByLocale"]))
        for locale in MODULE.LOCALES:
            self.assertEqual(1, summary["metricsByLocale"][locale]["queryCount"])

    def test_rejects_retrieved_source_locale_map_mismatch(self):
        self.payload["evaluation"]["queries"][0]["retrievedSourceLocales"].pop("source-other")
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("must map every retrieved source ID" in item for item in errors))

    def test_summary_omits_query_and_source_ids(self):
        summary = json.dumps(MODULE.build_summary(self.payload))
        self.assertNotIn("query-ar-EG", summary)
        self.assertNotIn("source-good", summary)


    def test_rejects_non_string_query_locale_without_crashing(self):
        self.payload["evaluation"]["queries"][0]["locale"] = ["ar-EG"]
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any(".locale must be one of" in item for item in errors))

    def test_rejects_non_string_retrieved_source_locale_without_crashing(self):
        self.payload["evaluation"]["queries"][0]["retrievedSourceLocales"]["source-good"] = ["en"]
        errors = MODULE.validate_report(self.payload)
        self.assertTrue(any("retrievedSourceLocales contains an unsupported locale" in item for item in errors))


if __name__ == "__main__":
    unittest.main()
