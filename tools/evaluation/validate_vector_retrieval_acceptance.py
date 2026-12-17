#!/usr/bin/env python3
"""Validate local semantic/vector retrieval quality and privacy acceptance evidence.

This tool does not download embedding models, build an index, or train model weights.
It validates a separately implemented candidate against an approved licensed corpus.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import sys
from datetime import datetime
from pathlib import Path
from typing import Any

COMMIT_SHA = re.compile(r"^[0-9a-fA-F]{40}$")
DIGEST = re.compile(r"^[0-9a-fA-F]{64}$")
ID = re.compile(r"^[A-Za-z0-9_.:-]{2,128}$")
LOCALES = {"ar-EG", "ar-MSA", "en", "mixed"}
TOP_KEYS = {"schemaVersion", "testedCommitSha", "embeddingModel", "corpus", "index", "evaluation", "privacy", "policy"}
MODEL_KEYS = {"provider", "modelId", "revision", "sha256", "licenseStatus", "licenseReference", "localOnly", "networkAccess", "dataUploaded"}
CORPUS_KEYS = {"corpusId", "licenseStatus", "licenseReference", "containsPersonalData", "consentVerified"}
INDEX_KEYS = {"indexId", "schemaVersion", "encryptedAtRest", "localOnly"}
EVALUATION_KEYS = {"topK", "queries"}
QUERY_KEYS = {"queryId", "querySha256", "locale", "crossLanguage", "goldSourceIds", "retrievedSourceIds", "retrievedSourceLocales", "citedSourceIds", "abstained"}
PRIVACY_KEYS = {"incognitoNoIndexWrites", "deleteRemovesDocumentVectors", "workspaceIsolation", "noNetworkAccess", "noDataUpload", "indexEncryptedAtRest"}
POLICY_KEYS = {"status", "approvedBy", "approvedAtUtc", "approvalReference", "minimumQueriesPerLocale", "minimumRecallAtK", "minimumMrr", "minimumNdcgAtK", "maximumUnsupportedCitationRate", "maximumNoEvidenceAnswerRate"}


def _number(value: object) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(float(value))


def _utc(value: object, label: str) -> None:
    if not isinstance(value, str) or not value.strip():
        raise ValueError(f"{label} must be an ISO-8601 UTC timestamp.")
    try:
        parsed = datetime.fromisoformat(value.replace("Z", "+00:00"))
    except ValueError as error:
        raise ValueError(f"{label} must be an ISO-8601 UTC timestamp.") from error
    if parsed.tzinfo is None or parsed.utcoffset() is None or parsed.utcoffset().total_seconds() != 0:
        raise ValueError(f"{label} must include a UTC offset.")


def _id_list(value: object, label: str, *, non_empty: bool = True) -> list[str]:
    if not isinstance(value, list) or (non_empty and not value):
        raise ValueError(f"{label} must be {'a non-empty' if non_empty else 'an'} array of IDs.")
    if any(not isinstance(item, str) or not ID.fullmatch(item) for item in value):
        raise ValueError(f"{label} contains an invalid source identifier.")
    if len(value) != len(set(value)):
        raise ValueError(f"{label} contains duplicate IDs.")
    return value


def _policy_errors(policy: object) -> list[str]:
    if not isinstance(policy, dict) or set(policy) != POLICY_KEYS:
        return ["policy must contain exactly the documented owner-approved retrieval thresholds."]
    errors: list[str] = []
    if policy.get("status") != "APPROVED":
        errors.append("Retrieval quality thresholds must be explicitly APPROVED by the product owner.")
    for field in ("approvedBy", "approvalReference"):
        if not isinstance(policy.get(field), str) or not policy[field].strip():
            errors.append(f"policy.{field} is required.")
    try:
        _utc(policy.get("approvedAtUtc"), "policy.approvedAtUtc")
    except ValueError as error:
        errors.append(str(error))
    if type(policy.get("minimumQueriesPerLocale")) is not int or policy["minimumQueriesPerLocale"] < 1:
        errors.append("policy.minimumQueriesPerLocale must be a positive integer.")
    for field in ("minimumRecallAtK", "minimumMrr", "minimumNdcgAtK", "maximumUnsupportedCitationRate", "maximumNoEvidenceAnswerRate"):
        value = policy.get(field)
        if not _number(value) or not 0.0 <= float(value) <= 1.0:
            errors.append(f"policy.{field} must be a finite number between 0 and 1.")
    return errors


def _validate_query(query: object, index: int, top_k: int) -> tuple[dict[str, Any] | None, list[str]]:
    prefix = f"queries[{index}]"
    if not isinstance(query, dict) or set(query) != QUERY_KEYS:
        return None, [f"{prefix} must contain exactly the documented retrieval evaluation fields."]
    errors: list[str] = []
    query_id = query.get("queryId")
    if not isinstance(query_id, str) or not ID.fullmatch(query_id):
        errors.append(f"{prefix}.queryId must be a valid identifier.")
    digest = query.get("querySha256")
    if not isinstance(digest, str) or not DIGEST.fullmatch(digest):
        errors.append(f"{prefix}.querySha256 must be a full 64-character digest.")
    locale = query.get("locale")
    if not isinstance(locale, str) or locale not in LOCALES:
        errors.append(f"{prefix}.locale must be one of {sorted(LOCALES)}.")
    if type(query.get("crossLanguage")) is not bool or type(query.get("abstained")) is not bool:
        errors.append(f"{prefix}.crossLanguage and abstained must be booleans.")
    try:
        gold = set(_id_list(query.get("goldSourceIds"), f"{prefix}.goldSourceIds"))
        retrieved_list = _id_list(query.get("retrievedSourceIds"), f"{prefix}.retrievedSourceIds", non_empty=False)
        if len(retrieved_list) > top_k:
            errors.append(f"{prefix}.retrievedSourceIds exceeds the bundle topK.")
        retrieved = set(retrieved_list)
        cited = set(_id_list(query.get("citedSourceIds"), f"{prefix}.citedSourceIds", non_empty=False))
    except ValueError as error:
        errors.append(str(error))
        gold, retrieved, cited, retrieved_list = set(), set(), set(), []

    locales = query.get("retrievedSourceLocales")
    if not isinstance(locales, dict) or set(locales) != retrieved:
        errors.append(f"{prefix}.retrievedSourceLocales must map every retrieved source ID to its locale.")
        locales = {}
    else:
        if any(not isinstance(value, str) or value not in LOCALES for value in locales.values()):
            errors.append(f"{prefix}.retrievedSourceLocales contains an unsupported locale.")
        if query.get("crossLanguage") is True and not any(value != locale for value in locales.values()):
            errors.append(f"{prefix} is marked crossLanguage but contains no cross-locale retrieved source.")
    if not cited.issubset(retrieved):
        errors.append(f"{prefix}.citedSourceIds must refer only to retrieved source IDs.")
    if query.get("abstained") is True and cited:
        errors.append(f"{prefix} abstained answer must not contain citations.")
    if query.get("abstained") is False and not cited:
        no_evidence_answer = True
    else:
        no_evidence_answer = False

    relevant_ranks = [rank for rank, source in enumerate(retrieved_list, start=1) if source in gold]
    relevant_retrieved = len(relevant_ranks)
    precision = relevant_retrieved / len(retrieved_list) if retrieved_list else 0.0
    recall = relevant_retrieved / len(gold) if gold else 0.0
    reciprocal_rank = 1.0 / relevant_ranks[0] if relevant_ranks else 0.0
    dcg = sum(1.0 / math.log2(rank + 1) for rank in relevant_ranks)
    ideal_count = min(len(gold), top_k)
    idcg = sum(1.0 / math.log2(rank + 1) for rank in range(1, ideal_count + 1))
    ndcg = dcg / idcg if idcg else 0.0
    unsupported_citations = len(cited - gold)
    return {
        "queryId": query_id, "locale": locale, "crossLanguage": query.get("crossLanguage"),
        "precisionAtK": precision, "recallAtK": recall, "mrr": reciprocal_rank,
        "ndcgAtK": ndcg, "citationCount": len(cited),
        "unsupportedCitationCount": unsupported_citations,
        "noEvidenceAnswer": no_evidence_answer,
    }, errors


def validate_report(payload: object, expected_commit_sha: str | None = None) -> list[str]:
    if not isinstance(payload, dict) or set(payload) != TOP_KEYS:
        return ["Vector retrieval report must contain exactly schemaVersion, testedCommitSha, embeddingModel, corpus, index, evaluation, privacy, and policy."]
    errors: list[str] = []
    if type(payload.get("schemaVersion")) is not int or payload["schemaVersion"] != 1:
        errors.append("schemaVersion must be integer 1.")
    tested_sha = payload.get("testedCommitSha")
    if not isinstance(tested_sha, str) or not COMMIT_SHA.fullmatch(tested_sha):
        errors.append("testedCommitSha must be a full 40-character Git SHA.")
    elif expected_commit_sha and tested_sha.lower() != expected_commit_sha.lower():
        errors.append("testedCommitSha must equal the expected application commit SHA.")

    model = payload.get("embeddingModel")
    if not isinstance(model, dict) or set(model) != MODEL_KEYS:
        errors.append("embeddingModel must contain exactly the documented local model provenance fields.")
    else:
        for field in ("modelId", "revision", "licenseReference"):
            if not isinstance(model.get(field), str) or not model[field].strip():
                errors.append(f"embeddingModel.{field} is required.")
        if model.get("provider") != "local" or model.get("localOnly") is not True:
            errors.append("Vector retrieval requires a local-only embedding provider.")
        if model.get("licenseStatus") != "APPROVED":
            errors.append("Embedding model rights must be APPROVED before acceptance.")
        if model.get("networkAccess") is not False or model.get("dataUploaded") is not False:
            errors.append("Embedding and retrieval evaluation must not use network access or upload data.")
        if not isinstance(model.get("sha256"), str) or not DIGEST.fullmatch(model["sha256"]):
            errors.append("embeddingModel.sha256 must be a full 64-character digest.")

    corpus = payload.get("corpus")
    if not isinstance(corpus, dict) or set(corpus) != CORPUS_KEYS:
        errors.append("corpus must contain exactly the documented provenance and consent fields.")
    else:
        if not isinstance(corpus.get("corpusId"), str) or not corpus["corpusId"].strip():
            errors.append("corpus.corpusId is required.")
        if corpus.get("licenseStatus") != "APPROVED" or not isinstance(corpus.get("licenseReference"), str) or not corpus["licenseReference"].strip():
            errors.append("Corpus rights must be APPROVED with a written license reference.")
        if corpus.get("containsPersonalData") is not False or corpus.get("consentVerified") is not True:
            errors.append("Corpus must be consent-verified and contain no personal data for this acceptance bundle.")

    index = payload.get("index")
    if not isinstance(index, dict) or set(index) != INDEX_KEYS:
        errors.append("index must contain exactly indexId, schemaVersion, encryptedAtRest, and localOnly.")
    else:
        if not isinstance(index.get("indexId"), str) or not index["indexId"].strip():
            errors.append("index.indexId is required.")
        if type(index.get("schemaVersion")) is not int or index["schemaVersion"] < 1:
            errors.append("index.schemaVersion must be a positive integer.")
        if index.get("encryptedAtRest") is not True or index.get("localOnly") is not True:
            errors.append("Vector index must be encrypted at rest and local-only.")

    privacy = payload.get("privacy")
    if not isinstance(privacy, dict) or set(privacy) != PRIVACY_KEYS:
        errors.append("privacy must contain exactly the documented isolation and deletion checks.")
    else:
        for field in PRIVACY_KEYS:
            if privacy.get(field) is not True:
                errors.append(f"privacy.{field} must be true.")

    evaluation = payload.get("evaluation")
    if not isinstance(evaluation, dict) or set(evaluation) != EVALUATION_KEYS:
        return errors + ["evaluation must contain exactly topK and queries."]
    top_k = evaluation.get("topK")
    if type(top_k) is not int or top_k < 1 or top_k > 100:
        errors.append("evaluation.topK must be an integer between 1 and 100.")
        top_k = 10
    queries = evaluation.get("queries")
    if not isinstance(queries, list) or not queries:
        return errors + ["evaluation.queries must be a non-empty array."]

    summaries: list[dict[str, Any]] = []
    seen_ids: set[str] = set()
    seen_digests: set[str] = set()
    for index, query in enumerate(queries):
        summary, query_errors = _validate_query(query, index, top_k)
        errors.extend(query_errors)
        if summary is not None:
            if isinstance(summary["queryId"], str) and summary["queryId"] in seen_ids:
                errors.append(f"Duplicate queryId: {summary['queryId']}.")
            elif isinstance(summary["queryId"], str):
                seen_ids.add(summary["queryId"])
            if isinstance(query, dict) and isinstance(query.get("querySha256"), str):
                digest = query["querySha256"].lower()
                if digest in seen_digests:
                    errors.append(f"Duplicate query content digest: {digest}.")
                seen_digests.add(digest)
            summaries.append(summary)

    policy_errors = _policy_errors(payload.get("policy"))
    errors.extend(policy_errors)
    if policy_errors or not summaries:
        return errors
    policy = payload["policy"]
    # Apply the thresholds independently to every language/locale. An excellent
    # high-volume locale must not conceal weak Egyptian, MSA, English, or mixed retrieval.
    for locale in sorted(LOCALES):
        matching = [item for item in summaries if item["locale"] == locale]
        if len(matching) < policy["minimumQueriesPerLocale"]:
            errors.append(f"Locale {locale} has {len(matching)} query case(s); owner policy requires {policy['minimumQueriesPerLocale']}.")
        if not any(item["crossLanguage"] is True for item in matching):
            errors.append(f"Locale {locale} is missing cross-language retrieval coverage.")
        if not matching:
            continue

        mean_recall = sum(item["recallAtK"] for item in matching) / len(matching)
        mean_mrr = sum(item["mrr"] for item in matching) / len(matching)
        mean_ndcg = sum(item["ndcgAtK"] for item in matching) / len(matching)
        total_citations = sum(item["citationCount"] for item in matching)
        unsupported = sum(item["unsupportedCitationCount"] for item in matching)
        no_evidence = sum(1 for item in matching if item["noEvidenceAnswer"])
        no_evidence_rate = no_evidence / len(matching)
        unsupported_rate = unsupported / total_citations if total_citations else 1.0

        if mean_recall < float(policy["minimumRecallAtK"]):
            errors.append(f"Locale {locale} mean Recall@k is below the owner-approved minimum.")
        if mean_mrr < float(policy["minimumMrr"]):
            errors.append(f"Locale {locale} mean MRR is below the owner-approved minimum.")
        if mean_ndcg < float(policy["minimumNdcgAtK"]):
            errors.append(f"Locale {locale} mean NDCG@k is below the owner-approved minimum.")
        if unsupported_rate > float(policy["maximumUnsupportedCitationRate"]):
            errors.append(f"Locale {locale} unsupported citation rate exceeds the owner-approved maximum.")
        if no_evidence_rate > float(policy["maximumNoEvidenceAnswerRate"]):
            errors.append(f"Locale {locale} no-evidence answer rate exceeds the owner-approved maximum.")
    return errors


def build_summary(payload: object) -> dict[str, Any]:
    if not isinstance(payload, dict):
        payload = {}
    evaluation = payload.get("evaluation")
    raw_queries = evaluation.get("queries") if isinstance(evaluation, dict) else []
    top_k = evaluation.get("topK", 10) if isinstance(evaluation, dict) else 10
    if type(top_k) is not int or top_k < 1:
        top_k = 10
    summaries = []
    if isinstance(raw_queries, list):
        for index, query in enumerate(raw_queries):
            item, errors = _validate_query(query, index, top_k)
            if not errors and item is not None:
                summaries.append(item)
    total_citations = sum(item["citationCount"] for item in summaries)
    metrics_by_locale = {}
    for locale in sorted(LOCALES):
        matching = [item for item in summaries if item["locale"] == locale]
        citations = sum(item["citationCount"] for item in matching)
        metrics_by_locale[locale] = {
            "queryCount": len(matching),
            "meanRecallAtK": sum(item["recallAtK"] for item in matching) / len(matching) if matching else None,
            "meanMrr": sum(item["mrr"] for item in matching) / len(matching) if matching else None,
            "meanNdcgAtK": sum(item["ndcgAtK"] for item in matching) / len(matching) if matching else None,
            "unsupportedCitationRate": (
                sum(item["unsupportedCitationCount"] for item in matching) / citations if citations else 1.0
            ),
            "noEvidenceAnswerRate": (
                sum(1 for item in matching if item["noEvidenceAnswer"]) / len(matching) if matching else None
            ),
        }
    return {
        "schemaVersion": 1,
        "reportType": "layal-local-vector-retrieval-acceptance",
        "testedCommitSha": payload.get("testedCommitSha"),
        "queryCount": len(summaries),
        "localeCoverage": {locale: sum(1 for item in summaries if item["locale"] == locale) for locale in sorted(LOCALES)},
        "metricsByLocale": metrics_by_locale,
        "meanRecallAtK": sum(item["recallAtK"] for item in summaries) / len(summaries) if summaries else None,
        "meanMrr": sum(item["mrr"] for item in summaries) / len(summaries) if summaries else None,
        "meanNdcgAtK": sum(item["ndcgAtK"] for item in summaries) / len(summaries) if summaries else None,
        "unsupportedCitationRate": sum(item["unsupportedCitationCount"] for item in summaries) / total_citations if total_citations else 1.0,
        "noEvidenceAnswerRate": sum(1 for item in summaries if item["noEvidenceAnswer"]) / len(summaries) if summaries else None,
        "limitations": [
            "The validator does not generate embeddings, build a vector index, or train model weights.",
            "Query text, document text, source paths, and personal data are not copied into this summary.",
            "A passing report requires a separate implementation and owner-approved thresholds; lexical retrieval alone is not Vector RAG.",
        ],
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path, help="Local vector-retrieval acceptance JSON.")
    parser.add_argument("--expected-commit-sha", help="Optional exact application SHA to enforce.")
    parser.add_argument("--output", type=Path, help="Optional local summary JSON path.")
    args = parser.parse_args(argv)
    if args.manifest.is_symlink():
        print("Vector-retrieval manifest must not be a symbolic link.", file=sys.stderr)
        return 2
    if args.expected_commit_sha and not COMMIT_SHA.fullmatch(args.expected_commit_sha):
        print("--expected-commit-sha must be a full Git SHA.", file=sys.stderr)
        return 2
    try:
        payload = json.loads(args.manifest.read_text(encoding="utf-8-sig"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"Could not read vector-retrieval manifest: {error}", file=sys.stderr)
        return 2
    errors = validate_report(payload, args.expected_commit_sha)
    if args.output:
        if args.output.exists() and args.output.is_symlink():
            print("Summary output must not be a symbolic link.", file=sys.stderr)
            return 2
        try:
            args.output.parent.mkdir(parents=True, exist_ok=True)
            args.output.write_text(json.dumps(build_summary(payload), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        except OSError as error:
            print(f"Could not write vector-retrieval summary: {error}", file=sys.stderr)
            return 2
    if errors:
        print("VECTOR RETRIEVAL ACCEPTANCE: NO-GO")
        for error in errors:
            print(f"ERROR: {error}", file=sys.stderr)
        return 2
    print("VECTOR RETRIEVAL ACCEPTANCE: PASS")
    print("Local model provenance, retrieval metrics, privacy isolation, and owner-approved thresholds validated.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
