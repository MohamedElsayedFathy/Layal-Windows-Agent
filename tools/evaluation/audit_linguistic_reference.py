#!/usr/bin/env python3
"""Audit the structure and coverage of Layal's multilingual linguistic reference."""
from __future__ import annotations

import argparse
import json
import sys
from collections import Counter
from pathlib import Path
from typing import Any


COLLECTIONS = ("entries", "topics", "grammarRules", "dialoguePatterns", "verbParadigms")
DIALECTS = {
    ("ar", "egyptian"),
    ("ar", "msa"),
    ("en", "general"),
}


def _nonempty(value: object) -> bool:
    return isinstance(value, str) and bool(value.strip())


def _required_text(item: dict[str, Any], fields: tuple[str, ...], label: str, errors: list[str]) -> None:
    for field in fields:
        if not _nonempty(item.get(field)):
            errors.append(f"{label}.{field} is required and must be a non-empty string.")


def _required_string_list(item: dict[str, Any], field: str, label: str, errors: list[str]) -> None:
    value = item.get(field)
    if not isinstance(value, list) or not value or any(not _nonempty(entry) for entry in value):
        errors.append(f"{label}.{field} must be a non-empty array of non-empty strings.")


def _unique_ids(items: list[Any], collection: str, errors: list[str]) -> set[str]:
    seen: set[str] = set()
    duplicates: set[str] = set()
    for index, item in enumerate(items):
        label = f"{collection}[{index}]"
        if not isinstance(item, dict):
            errors.append(f"{label} must be an object.")
            continue
        identifier = item.get("id")
        if not _nonempty(identifier):
            errors.append(f"{label}.id is required.")
            continue
        if identifier in seen:
            duplicates.add(identifier)
            errors.append(f"{collection} contains duplicate id {identifier!r}.")
        seen.add(identifier)
    return seen


def audit_reference(payload: object) -> dict[str, Any]:
    errors: list[str] = []
    warnings: list[str] = []
    if not isinstance(payload, dict):
        return {
            "status": "FAIL",
            "errors": ["Reference root must be a JSON object."],
            "warnings": [],
            "summary": {},
        }

    _required_text(payload, ("referenceVersion", "coverageNote"), "reference", errors)
    collections: dict[str, list[Any]] = {}
    for name in COLLECTIONS:
        value = payload.get(name)
        if not isinstance(value, list) or not value:
            errors.append(f"reference.{name} must be a non-empty array.")
            collections[name] = []
        else:
            collections[name] = value

    topic_ids = _unique_ids(collections["topics"], "topics", errors)
    _unique_ids(collections["entries"], "entries", errors)
    _unique_ids(collections["grammarRules"], "grammarRules", errors)
    _unique_ids(collections["dialoguePatterns"], "dialoguePatterns", errors)
    _unique_ids(collections["verbParadigms"], "verbParadigms", errors)

    entry_coverage: Counter[str] = Counter()
    optional_missing: Counter[str] = Counter()
    for index, item in enumerate(collections["entries"]):
        if not isinstance(item, dict):
            continue
        label = f"entries[{index}]"
        _required_text(item, (
            "term", "language", "dialect", "meaningArabic", "meaningEnglish",
        ), label, errors)
        _required_string_list(item, "examples", label, errors)
        linked_topics = item.get("topics")
        if not isinstance(linked_topics, list) or not linked_topics:
            errors.append(f"{label}.topics must link to at least one known topic.")
        else:
            for topic_id in linked_topics:
                if not isinstance(topic_id, str) or topic_id not in topic_ids:
                    errors.append(f"{label} links to unknown topic {topic_id!r}.")
        language = item.get("language")
        dialect = item.get("dialect")
        if _nonempty(language) and _nonempty(dialect):
            key = f"{language}/{dialect}"
            entry_coverage[key] += 1
            if (language, dialect) not in DIALECTS:
                warnings.append(f"{label} uses an unregistered language/dialect pair {key}.")
        # The current C# contract defaults this optional field to zero when absent.
        if "dialectEvidenceWeight" in item:
            weight = item.get("dialectEvidenceWeight")
            if type(weight) is not int or weight < 0:
                errors.append(f"{label}.dialectEvidenceWeight must be a non-negative integer when present.")
        for optional in ("pronunciation", "transliteration", "usageNotesArabic", "usageNotesEnglish"):
            if not _nonempty(item.get(optional)):
                optional_missing[optional] += 1

    prompt_fields = ("promptsArabicFusha", "promptsEgyptian", "promptsEnglish")
    for index, item in enumerate(collections["topics"]):
        if not isinstance(item, dict):
            continue
        label = f"topics[{index}]"
        _required_text(item, ("nameArabic", "nameEnglish", "descriptionArabic", "descriptionEnglish"), label, errors)
        _required_string_list(item, "keywords", label, errors)
        for field in prompt_fields:
            _required_string_list(item, field, label, errors)

    for index, item in enumerate(collections["grammarRules"]):
        if not isinstance(item, dict):
            continue
        label = f"grammarRules[{index}]"
        _required_text(item, (
            "language", "dialect", "category", "titleArabic", "titleEnglish",
            "explanationArabic", "explanationEnglish", "pattern",
        ), label, errors)
        _required_string_list(item, "examples", label, errors)
        _required_string_list(item, "keywords", label, errors)

    for index, item in enumerate(collections["dialoguePatterns"]):
        if not isinstance(item, dict):
            continue
        label = f"dialoguePatterns[{index}]"
        _required_text(item, (
            "intent", "language", "dialect", "situationArabic", "situationEnglish",
        ), label, errors)
        for field in ("triggers", "utterances", "replies"):
            _required_string_list(item, field, label, errors)

    for index, item in enumerate(collections["verbParadigms"]):
        if not isinstance(item, dict):
            continue
        label = f"verbParadigms[{index}]"
        _required_text(item, (
            "lemma", "language", "dialect", "meaningArabic", "meaningEnglish",
            "past", "present", "future", "imperative", "verbalNoun",
        ), label, errors)

    counts = {name: len(items) for name, items in collections.items()}
    counts["entriesByLanguageDialect"] = dict(sorted(entry_coverage.items()))
    counts["optionalMissingFields"] = dict(sorted(optional_missing.items()))
    if any(optional_missing.values()):
        warnings.append(
            "Pronunciation, transliteration, and usage notes are optional in the current schema; "
            "their missing counts are reported for editorial review, not treated as structural failure."
        )

    return {
        "status": "FAIL" if errors else ("PASS_WITH_WARNINGS" if warnings else "PASS"),
        "referenceVersion": payload.get("referenceVersion"),
        "errors": errors,
        "warnings": warnings,
        "summary": counts,
        "scope": {
            "checksStructureAndCrossReferences": True,
            "validatesLinguisticCorrectness": False,
            "validatesAudioRecognitionOrSynthesisQuality": False,
            "requiresHumanLinguisticReview": True,
        },
    }


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reference", type=Path, help="Path to speech-language-reference.json.")
    parser.add_argument("--json-output", type=Path)
    parser.add_argument("--fail-on-warnings", action="store_true")
    args = parser.parse_args(argv)

    try:
        payload = json.loads(args.reference.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        print(f"LINGUISTIC REFERENCE AUDIT: {error}", file=sys.stderr)
        return 2

    report = audit_reference(payload)
    if args.json_output:
        args.json_output.parent.mkdir(parents=True, exist_ok=True)
        args.json_output.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    print(json.dumps(report, ensure_ascii=False, indent=2))
    if report["errors"] or (args.fail_on_warnings and report["warnings"]):
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
