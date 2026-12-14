#!/usr/bin/env python3
"""Extract, batch, resume, merge, and audit user-owned Cliloc translation work."""

from __future__ import annotations

import argparse
from collections import Counter, defaultdict
from hashlib import sha256
import json
from functools import lru_cache
from html.parser import HTMLParser
from pathlib import Path
import re
import sys

from cliloc_catalog import load_translations, parse_cliloc
from korean_localization_audit import duplicate_cliloc_ids

HANGUL = re.compile(r"[\uac00-\ud7a3]")
PLACEHOLDERS = re.compile(r"\{[^{}~]*\}|%\d+|~[^~]+~")
UNCLOSED_CLILOC_PLACEHOLDER = re.compile(r"~(\d+_[A-Za-z0-9_ ]+)(?=[\"'.,!?:;)\s]|$)")
HTML_TAG = re.compile(
    r"</?(?:a|b|body|basefont|big|br|center|div|em|font|h[1-6]|head|hr|html|i|img|li|ol|p|s|small|span|strong|sub|sup|table|tbody|td|th|tr|u|ul)(?:\s+[^>]*)?/?>",
    re.I,
)
WORD = re.compile(r"[A-Za-z]+")
IDENTIFIER = re.compile(r"^(?:0x[0-9a-f]+|[A-Z][A-Z0-9_]{2,}|[A-Za-z][A-Za-z0-9]*(?:\.[A-Za-z0-9_-]+)+|[a-z]+[A-Z][A-Za-z0-9]*)$")
NPC_DIALOG_PLACEHOLDER = re.compile(r"^NPC\s+\d+\s+Dialog\s+Placeholder\s+\d+$", re.I)
SPELL_DATA_ROOT = Path(__file__).resolve().parents[1] / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/Data"
PROTECTED_PHRASES_PATH = Path(__file__).resolve().parents[1] / "Assets/Resources/Localization/ko-KR/protected-special-phrases.json"
PROTECTED_SOURCE_IDS_PATH = Path(__file__).resolve().parents[1] / "Assets/Resources/Localization/ko-KR/protected-source-ids.json"
VERIFIED_PRESERVATION_CATEGORIES = frozenset({
    "credit_aliases", "gargish_runic_samples", "escaped_symbol",
    "numbered_resource_labels", "diagnostic_predicates", "official_domain", "faction_abbreviations",
    "diagnostic_tokens", "filename_literals", "cliloc_resource_keys", "reserved_marker",
})


def _split_csharp_arguments(source: str) -> list[str]:
    arguments, start, depth = [], 0, 0
    in_string = escaped = False
    for index, char in enumerate(source):
        if in_string:
            if escaped:
                escaped = False
            elif char == "\\":
                escaped = True
            elif char == '"':
                in_string = False
        elif char == '"':
            in_string = True
        elif char in "([{":
            depth += 1
        elif char in ")]}":
            depth -= 1
        elif char == "," and depth == 0:
            arguments.append(source[start:index].strip())
            start = index + 1
    arguments.append(source[start:].strip())
    return arguments


@lru_cache(maxsize=1)
def load_words_of_power(spell_data_root: Path = SPELL_DATA_ROOT) -> frozenset[str]:
    """Read the exact cast words from ClassicUO SpellDefinition declarations."""
    words = set()
    pattern = re.compile(r"new\s+SpellDefinition\s*\(")
    for path in sorted(spell_data_root.glob("Spells*.cs")):
        content = path.read_text(encoding="utf-8-sig")
        cursor = 0
        while match := pattern.search(content, cursor):
            start = match.end()
            depth, in_string, escaped, end = 1, False, False, start
            while end < len(content) and depth:
                char = content[end]
                if in_string:
                    if escaped:
                        escaped = False
                    elif char == "\\":
                        escaped = True
                    elif char == '"':
                        in_string = False
                elif char == '"':
                    in_string = True
                elif char == "(":
                    depth += 1
                elif char == ")":
                    depth -= 1
                end += 1
            if depth:
                raise ValueError(f"unterminated SpellDefinition in {path}")
            arguments = _split_csharp_arguments(content[start:end - 1])
            # SpellDefinition has two overloads: PowerWords is argument 4
            # when the small icon is explicit, otherwise argument 3.
            for index in (4, 3):
                if index < len(arguments) and re.fullmatch(r'"[^"\n]*"', arguments[index]):
                    value = arguments[index][1:-1]
                    if value:
                        words.add(value)
                    break
            cursor = end
    return frozenset(words)


WORDS_OF_POWER_CASEFOLD = frozenset(word.casefold() for word in load_words_of_power())


@lru_cache(maxsize=1)
def load_protected_special_phrases() -> frozenset[int]:
    if not PROTECTED_PHRASES_PATH.is_file():
        return frozenset()
    raw = json.loads(PROTECTED_PHRASES_PATH.read_text(encoding="utf-8"))
    return frozenset(int(number) for number in raw)


def verified_protected_source_ids(english: dict[int, str], manifest: dict | None = None) -> dict[int, tuple[str, str]]:
    """Preserve only individually reviewed IDs whose original bytes still match."""
    if manifest is None:
        if not PROTECTED_SOURCE_IDS_PATH.is_file():
            return {}
        manifest = json.loads(PROTECTED_SOURCE_IDS_PATH.read_text(encoding="utf-8"))
    verified = {}
    def matches(number: int, expected: str) -> bool:
        value = english.get(number)
        return value is not None and sha256(value.encode("utf-8")).hexdigest() == expected
    for group in manifest.get("groups", []):
        category = group["category"]
        if category not in VERIFIED_PRESERVATION_CATEGORIES:
            raise ValueError(f"unrecognized source preservation category: {category}")
        anchor = group.get("anchor")
        if anchor and not matches(int(anchor["id"]), anchor["sha256"]):
            continue
        for raw_id, digest in group["ids"].items():
            number = int(raw_id)
            if matches(number, digest):
                if number in verified:
                    raise ValueError(f"duplicate protected source ID: {number}")
                verified[number] = (f"preserved_{category}", group["reason"])
    return verified

PRIORITY_RULES = (
    ("P0", re.compile(r"\b(item|weapon|armor|armour|shield|helm|boots|gloves|ring|amulet|property|attribute|hit chance|damage|monster|creature|npc|town|city|dungeon|combat|attack|defend|system message|you have been|you are)\b", re.I)),
    ("P1", re.compile(r"\b(tame|taming|pet|animal lore|veterinary|mastery|imbu|soul forge|runic|power scroll|artifact|artefact|slayer|bard|spell mastery|special ability)\b", re.I)),
    ("P2", re.compile(r"\b(craft|carpent|blacksmith|tailor|alchemy|fishing|mining|lumber|quest|vendor|shop|trade|expansion|gump|menu|recipe|harvest)\b", re.I)),
)
CATEGORY_RULES = (
    ("combat_system_alert", re.compile(r"\b(you have been|you are|cannot|failed|error|warning|attacked|attack|hit|damage|combat|poison|paraly|resist|heal|mana|stamina|death|killed|slain|flee)\b", re.I)),
    ("item_equipment", re.compile(r"\b(item|weapon|armor|armour|shield|helm|boots|gloves|ring|amulet|sword|bow|staff|armor|damage|resist|chance|property|attribute)\b", re.I)),
    ("monster_npc", re.compile(r"\b(monster|creature|dragon|orc|goblin|npc|vendor|guard|tamer|pet|animal|creature)\b", re.I)),
    ("place_dungeon", re.compile(r"\b(town|city|village|dungeon|cavern|forest|island|Britannia|Felucca|Trammel)\b", re.I)),
    ("combat_system", re.compile(r"\b(attack|hit|damage|combat|poison|paraly|resist|heal|mana|stamina|death|killed|slain|flee|weapon)\b", re.I)),
    ("pet_mastery_imbuing", re.compile(r"\b(tame|taming|pet|veterinary|mastery|imbu|soul forge|runic|power scroll|artifact|artefact|bard|spellweaving)\b", re.I)),
    ("craft_trade_quest", re.compile(r"\b(craft|carpent|blacksmith|tailor|alchemy|fishing|mining|lumber|quest|vendor|shop|trade|recipe|harvest)\b", re.I)),
    ("gump_menu", re.compile(r"\b(menu|gump|button|click|select|cancel|close|confirm|option|choose|continue)\b", re.I)),
    ("magic_skill", re.compile(r"\b(spell|magic|magery|skill|cast|casting|mana|meditation|focus)\b", re.I)),
)


def load_glossary(path: Path) -> dict[str, str]:
    return json.loads(path.read_text(encoding="utf-8")) if path.is_file() else {}


def placeholder_tokens(text: str) -> list[str]:
    normalized = UNCLOSED_CLILOC_PLACEHOLDER.sub(r"~\1~", text)
    return PLACEHOLDERS.findall(normalized)


def placeholder_list(text: str) -> list[str]:
    return sorted(placeholder_tokens(text))


def placeholder_name(token: str) -> str:
    content = token[1:-1].strip()
    if "_" in content:
        return content.split("_", 1)[1].strip().casefold()
    return content.casefold()


def canonicalize_placeholders(source: str, translation: str) -> tuple[str, bool]:
    source_tokens = placeholder_tokens(source)
    target_tokens = placeholder_tokens(translation)
    if not source_tokens or len(source_tokens) != len(target_tokens):
        return translation, False
    source_by_name: dict[str, list[str]] = defaultdict(list)
    target_names = Counter(placeholder_name(token) for token in target_tokens)
    source_names = Counter(placeholder_name(token) for token in source_tokens)
    if source_names != target_names or any(count != 1 for count in source_names.values()):
        return translation, False
    for token in source_tokens:
        source_by_name[placeholder_name(token)].append(token)
    corrected = []
    for token in target_tokens:
        corrected.append(source_by_name[placeholder_name(token)].pop(0))
    if corrected == target_tokens:
        return translation, False
    iterator = iter(corrected)
    return PLACEHOLDERS.sub(lambda _match: next(iterator), translation), True


def normalized_html_tags(text: str) -> list[str]:
    normalized = []
    for tag in HTML_TAG.findall(text):
        match = re.match(r"<(\/?)([A-Za-z0-9]+)", tag)
        if match:
            normalized.append("<" + match.group(1) + match.group(2).lower() + tag[match.end():])
    return normalized


def content_class(source: str, words_of_power: frozenset[str] | None = None) -> tuple[str, str | None]:
    normalized_power = source.strip().strip(" \t\r\n.,!?;:'\"()[]{}").casefold()
    folded = WORDS_OF_POWER_CASEFOLD if words_of_power is None else frozenset(word.casefold() for word in words_of_power)
    if normalized_power in folded:
        return "words_of_power", "verified cast phrase in ClassicUO SpellDefinition; preserve verbatim"
    stripped = HTML_TAG.sub("", source)
    stripped = PLACEHOLDERS.sub("", stripped).strip()
    if not stripped:
        return "format_only", "no user-facing text outside placeholders/tags"
    if not any(char.isalpha() for char in stripped):
        return "numeric_symbol", "numbers and punctuation only"
    if NPC_DIALOG_PLACEHOLDER.fullmatch(stripped):
        return "unresolved_dialog_label", None
    if IDENTIFIER.fullmatch(stripped) and ("_" in stripped or "." in stripped or any(char.isupper() for char in stripped[1:])):
        return "internal_identifier_candidate", None
    name_parts = [part.strip() for part in stripped.split(",")]
    capitalized_names = sum(bool(re.match(r"^[A-Z][A-Za-z' -]*$", part)) for part in name_parts)
    if len(stripped) > 300 and len(name_parts) >= 30 and capitalized_names / len(name_parts) >= 0.9:
        return "proper_name_catalog_candidate", None
    if IDENTIFIER.fullmatch(stripped):
        return "internal_identifier_candidate", None
    if stripped.isascii() and stripped.isalpha() and stripped.upper() == stripped:
        return "abbreviation_candidate", None
    if len(stripped) <= 4 and stripped.isascii() and stripped.isalpha():
        return "short_text_candidate", None
    for category, pattern in CATEGORY_RULES:
        if pattern.search(source):
            return category, None
    return "other_user_text", None


class _FormatOnlyTextParser(HTMLParser):
    """Independently inspect text and attributes hidden by the inventory tag regex."""

    SAFE_ATTRIBUTES = {
        "align": re.compile(r"left|right|center", re.I),
        "color": re.compile(r"#[0-9a-f]{6}", re.I),
        "face": re.compile(r"UO_[A-Za-z0-9_]+"),
        "size": re.compile(r"big|small|\d+", re.I),
    }

    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.text_parts: list[str] = []
        self.unsafe_attributes = False
        self.has_tag = False

    def handle_data(self, data: str) -> None:
        self.text_parts.append(data)

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        self.has_tag = True
        for name, value in attrs:
            allowed = self.SAFE_ATTRIBUTES.get(name)
            if allowed is None or value is None or allowed.fullmatch(value) is None:
                self.unsafe_attributes = True

    def handle_startendtag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        self.handle_starttag(tag, attrs)

    def handle_endtag(self, tag: str) -> None:
        self.has_tag = True


STRICT_FORMAT_PLACEHOLDER = re.compile(r"~\d+(?:NT)?(?:_[A-Za-z0-9_ ]+)?~")


def audit_format_only_exclusions(english: dict[int, str]) -> dict:
    """Check every auto-excluded format entry with a second, stricter parser."""
    kinds = Counter()
    suspicious_ids = []
    for number, source in english.items():
        if content_class(source)[0] != "format_only":
            continue
        if not source:
            kinds["empty"] += 1
            continue
        if not source.strip():
            kinds["whitespace"] += 1
            continue
        parser = _FormatOnlyTextParser()
        parser.feed(source)
        visible = "".join(parser.text_parts)
        has_placeholder = bool(STRICT_FORMAT_PLACEHOLDER.search(visible))
        residue = STRICT_FORMAT_PLACEHOLDER.sub("", visible)
        if residue.strip() or parser.unsafe_attributes:
            suspicious_ids.append(number)
        kind = ("mixed" if parser.has_tag and has_placeholder else
                "tag_only" if parser.has_tag else "placeholder_only")
        kinds[kind] += 1
    return {
        "inspected": sum(kinds.values()),
        "by_kind": dict(sorted(kinds.items())),
        "suspicious_count": len(suspicious_ids),
        "suspicious_ids": suspicious_ids,
    }


def priority(source: str, category: str) -> str:
    for level, pattern in PRIORITY_RULES:
        if pattern.search(source):
            return level
    return "P3"


def effective_existing(source: str, number: int, korean: dict[int, str], overlay: dict[int, str], glossary: dict[str, str]) -> str:
    if number in overlay and HANGUL.search(overlay[number]):
        return overlay[number]
    raw = korean.get(number, "")
    if HANGUL.search(raw):
        return raw
    if source in glossary and HANGUL.search(glossary[source]):
        return glossary[source]
    return raw


def build_inventory(english: dict[int, str], korean: dict[int, str], overlay: dict[int, str], glossary: dict[str, str],
                    source_preservations: dict[int, tuple[str, str]] | None = None):
    raw_records = []
    preserved_sources = verified_protected_source_ids(english) if source_preservations is None else source_preservations
    for number, source in sorted(english.items()):
        existing = effective_existing(source, number, korean, overlay, glossary)
        category, exclusion = content_class(source)
        if number in preserved_sources:
            category, exclusion = preserved_sources[number]
        preserved_phrase = number in load_protected_special_phrases()
        if preserved_phrase:
            category = "preserved_special_phrase"
            exclusion = "ID-verified original special ability/cast phrase; preserve verbatim"
        hangul_translation = bool(HANGUL.search(existing))
        untranslated = not hangul_translation
        excluded = exclusion is not None
        corrected_existing, placeholder_corrected = canonicalize_placeholders(source, existing)
        existing_format_errors = format_errors(source, corrected_existing, check_html=False) if existing else []
        raw_records.append({
            "cliloc_id": number,
            "english": source,
            "existing_korean": korean.get(number, ""),
            "source_effective_translation": existing,
            "effective_translation": corrected_existing,
            "has_korean_source_id": number in korean,
            "has_korean_source_translation": bool(HANGUL.search(korean.get(number, ""))),
            "has_overlay_translation": number in overlay and bool(HANGUL.search(overlay.get(number, ""))),
            "has_glossary_translation": source in glossary and bool(HANGUL.search(glossary.get(source, ""))),
            "needs_translation": untranslated and not excluded,
            "needs_repair": bool(existing_format_errors),
            "automatic_placeholder_correction": placeholder_corrected,
            "translation_excluded": excluded,
            "exclusion_reason": exclusion if excluded else "",
            "content_class": category,
            "content_category": category,
            "requires_manual_review": exclusion is None and category not in {
                "format_only", "numeric_symbol", "words_of_power"
            },
            "priority": priority(source, category),
            "placeholders": placeholder_list(source),
            "html_tags": normalized_html_tags(source),
            "existing_html_tags": normalized_html_tags(existing),
            "html_tag_variation": Counter(normalized_html_tags(source)) != Counter(normalized_html_tags(existing)),
            "line_breaks": source.count("\n"),
            "format_errors": existing_format_errors,
            "usage_status": ("verified_nontextual" if category in {"format_only", "numeric_symbol"}
                             else "verified_words_of_power" if category == "words_of_power"
                             else "verified_preserved_phrase" if category == "preserved_special_phrase"
                             else "verified_source_preservation" if category.startswith("preserved_")
                             else "unknown_without_reference_index_or_runtime_trace"),
            "duplicate_of_id": None,
            "same_source_as_id": None,
            "translation_reused_from_id": None,
            "reusable_translation": "",
            "is_duplicate_string": False,
            "runtime_duplicate_reused": False,
        })

    first_by_source: dict[str, int] = {}
    reusable_translation_by_source: dict[str, tuple[int, str]] = {}
    pending_by_source: dict[str, int] = {}
    for record in raw_records:
        source = record["english"]
        if source in first_by_source:
            record["same_source_as_id"] = first_by_source[source]
            record["is_duplicate_string"] = True
            record["content_class"] = "duplicate_string"
        else:
            first_by_source[source] = record["cliloc_id"]

        if source and not HANGUL.search(record["effective_translation"]) and source in reusable_translation_by_source:
            translated_id, translation = reusable_translation_by_source[source]
            if not record["translation_excluded"]:
                record["translation_reused_from_id"] = translated_id
                record["reusable_translation"] = translation
                record["runtime_duplicate_reused"] = True
                record["effective_translation"] = translation
                record["needs_translation"] = False
        elif source and HANGUL.search(record["effective_translation"]) and not record["format_errors"]:
            reusable_translation_by_source.setdefault(source, (record["cliloc_id"], record["effective_translation"]))

        if record["needs_translation"] or record["needs_repair"]:
            if source in pending_by_source:
                record["duplicate_of_id"] = pending_by_source[source]
            else:
                pending_by_source[source] = record["cliloc_id"]
    return raw_records


def write_jsonl(path: Path, records: list[dict]) -> None:
    with path.open("w", encoding="utf-8", newline="\n") as stream:
        for record in records:
            stream.write(json.dumps(record, ensure_ascii=False, sort_keys=True) + "\n")


def inventory_report(records: list[dict], english: dict[int, str], korean: dict[int, str], duplicate_enu: list[int], duplicate_kor: list[int]) -> dict:
    counts = Counter(record["content_class"] for record in records)
    content_counts = Counter(record["content_category"] for record in records)
    exclusion_reasons = Counter(record["exclusion_reason"] for record in records if record["translation_excluded"])
    raw_untranslated = sum(1 for record in records if not HANGUL.search(record["source_effective_translation"]))
    untranslated = sum(1 for record in records if not HANGUL.search(record["effective_translation"]))
    raw_placeholder_errors = sum("placeholder mismatch" in format_errors(record["english"], record["source_effective_translation"])
                                 for record in records if record["source_effective_translation"])
    excluded = sum(record["translation_excluded"] for record in records)
    target_ids = len(records) - excluded
    translated_target_ids = sum(not record["translation_excluded"] and bool(HANGUL.search(record["effective_translation"]))
                                for record in records)
    work_ids = sum(record["needs_translation"] and record["duplicate_of_id"] is None
                   and record["translation_reused_from_id"] is None for record in records)
    repair_work_ids = sum(record["needs_repair"] and record["duplicate_of_id"] is None for record in records)
    all_unique_targets = {record["english"] for record in records if not record["translation_excluded"]}
    completed_unique_targets = {record["english"] for record in records
                                if not record["translation_excluded"] and HANGUL.search(record["effective_translation"])}
    return {
        "english_entries": len(english),
        "korean_source_entries": len(korean),
        "korean_source_hangul_entries": sum(bool(HANGUL.search(value)) for value in korean.values()),
        "english_state_entries": raw_untranslated,
        "effective_english_state_after_duplicate_reuse": untranslated,
        "translation_excluded_entries": excluded,
        "existing_effective_hangul_translation_entries": len(english) - raw_untranslated,
        "runtime_effective_hangul_translation_entries": len(english) - untranslated,
        "existing_korean_translation_ids": sum(record["has_korean_source_translation"] for record in records),
        "new_overlay_korean_translation_ids_on_non_hangul_korean_entries": sum(
            record["has_overlay_translation"] and not record["has_korean_source_translation"] for record in records
        ),
        "new_overlay_translations_for_absent_korean_ids": sum(
            record["has_overlay_translation"] and not record["has_korean_source_id"] for record in records
        ),
        "actual_translation_target_entries": target_ids,
        "translated_target_entries": translated_target_ids,
        "actual_target_untranslated_entries": sum(record["needs_translation"] for record in records),
        "translation_excluded_entries": excluded,
        "verified_preserved_words_of_power": sum(record["content_category"] == "words_of_power" for record in records),
        "verified_preserved_special_phrases": sum(record["content_category"] == "preserved_special_phrase" for record in records),
        "verified_preserved_source_ids": sum(record["content_category"].startswith("preserved_")
                                             and record["content_category"] != "preserved_special_phrase" for record in records),
        "spell_source_words_of_power": len(load_words_of_power()),
        "usage_unconfirmed_target_entries": sum(not record["translation_excluded"] for record in records),
        "exclusions_by_reason": dict(sorted(exclusion_reasons.items())),
        "completed_unique_translation_strings": len(completed_unique_targets),
        "unique_translation_strings": len(all_unique_targets),
        "unique_translation_work_items": work_ids,
        "runtime_duplicate_reuse_target_ids": sum(record["runtime_duplicate_reused"] for record in records),
        "format_repair_work_items": repair_work_ids,
        "format_errors_in_korean_source": sum(len(record["format_errors"]) for record in records),
        "placeholder_errors_in_korean_source": sum("placeholder mismatch" in record["format_errors"] for record in records),
        "raw_placeholder_errors_before_safe_correction": raw_placeholder_errors,
        "automatic_placeholder_corrections": sum(record["automatic_placeholder_correction"] for record in records),
        "html_tag_errors_in_korean_source": sum("HTML tag mismatch" in record["format_errors"] for record in records),
        "html_tag_variation_ids": sum(record["html_tag_variation"] for record in records),
        "line_break_errors_in_korean_source": sum("line break mismatch" in record["format_errors"] for record in records),
        "usage_not_proven_count": len(records),
        "translation_progress_percent": round(100 * len(completed_unique_targets) / len(all_unique_targets), 2)
        if all_unique_targets else 100.0,
        "counts_by_class": dict(sorted(counts.items())),
        "counts_by_content_category": dict(sorted(content_counts.items())),
        "duplicate_english_ids": len(duplicate_enu),
        "duplicate_korean_ids": len(duplicate_kor),
        "duplicate_string_id_count": sum(record["is_duplicate_string"] for record in records),
        "last_completed_id": None,
        "next_work_range": None,
    }


def command_extract(args) -> int:
    english = parse_cliloc(args.cliloc_enu)
    korean = parse_cliloc(args.cliloc_kor)
    overlay = load_translations(args.overlay) if args.overlay.is_file() else {}
    glossary = load_glossary(args.glossary)
    records = build_inventory(english, korean, overlay, glossary)
    args.output_dir.mkdir(parents=True, exist_ok=True)
    write_jsonl(args.output_dir / "inventory.jsonl", records)
    progress_path = args.output_dir / "progress.json"
    previous_progress = json.loads(progress_path.read_text(encoding="utf-8")) if progress_path.is_file() else {}

    eligible = [record for record in records
                if record["duplicate_of_id"] is None and (record["needs_repair"] or record["needs_translation"])]
    priority_order = {"P0": 0, "P1": 1, "P2": 2, "P3": 3}
    eligible.sort(key=lambda record: (priority_order.get(record["priority"], 9), record["cliloc_id"]))
    batch_size = args.batch_size
    existing_numbers = [int(match.group(1)) for path in args.output_dir.glob("batch_*.jsonl")
                        if (match := re.match(r"batch_(\d+)\.jsonl$", path.name))]
    next_number = max(existing_numbers, default=0) + 1
    if existing_numbers:
        existing_ids = set()
        for path in args.output_dir.glob("batch_*.jsonl"):
            for line in path.read_text(encoding="utf-8").splitlines():
                if line.strip():
                    existing_ids.add(json.loads(line)["cliloc_id"])
        eligible = [record for record in eligible if record["cliloc_id"] not in existing_ids]

    for offset in range(0, len(eligible), batch_size):
        number = next_number + offset // batch_size
        batch = eligible[offset:offset + batch_size]
        for record in batch:
            record["translation"] = ""
        write_jsonl(args.output_dir / f"batch_{number:04d}.jsonl", batch)

    report = inventory_report(records, english, korean,
                              duplicate_cliloc_ids(args.cliloc_enu), duplicate_cliloc_ids(args.cliloc_kor))
    inventory_by_id = {record["cliloc_id"]: record for record in records}
    queued_pending_ids = []
    ready_to_merge = 0
    for queued in load_batches(args.output_dir):
        number = queued["cliloc_id"]
        row = inventory_by_id.get(number)
        translation = str(queued.get("translation", "")).strip()
        if translation and overlay.get(number) != translation:
            ready_to_merge += 1
        elif not translation and row and (row["needs_translation"] or row["needs_repair"]):
            queued_pending_ids.append(number)
    report["new_batch_records"] = len(eligible)
    report["queued_untranslated_records"] = len(queued_pending_ids)
    report["completed_batch_records_pending_merge"] = ready_to_merge
    report["batch_size"] = batch_size
    report["output_dir"] = str(args.output_dir)
    report["last_completed_id"] = previous_progress.get("last_completed_id")
    report["next_work_range"] = [min(queued_pending_ids), max(queued_pending_ids)] if queued_pending_ids else None
    (args.output_dir / "progress.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 0


def load_batches(batch_dir: Path):
    for path in sorted(batch_dir.glob("batch_*.jsonl")):
        for line_number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            if line.strip():
                record = json.loads(line)
                record["_batch_file"] = path.name
                record["_line_number"] = line_number
                yield record


def validate_translation(source: str, translation: str, markup_reference: str | None = None) -> list[str]:
    errors = []
    if not translation.strip():
        errors.append("empty translation")
    elif not HANGUL.search(translation):
        errors.append("translation contains no Hangul")
    format_reference = markup_reference or source
    if Counter(placeholder_list(source)) != Counter(placeholder_list(translation)):
        errors.append("placeholder mismatch")
    if Counter(normalized_html_tags(format_reference)) != Counter(normalized_html_tags(translation)):
        errors.append("HTML tag mismatch")
    if format_reference.count("\n") != translation.count("\n"):
        errors.append("line break mismatch")
    return errors


def format_errors(source: str, translation: str, check_html: bool = True) -> list[str]:
    errors = []
    if Counter(placeholder_list(source)) != Counter(placeholder_list(translation)):
        errors.append("placeholder mismatch")
    if check_html and Counter(normalized_html_tags(source)) != Counter(normalized_html_tags(translation)):
        errors.append("HTML tag mismatch")
    if source.count("\n") != translation.count("\n"):
        errors.append("line break mismatch")
    return errors


def command_merge(args) -> int:
    english = parse_cliloc(args.cliloc_enu)
    all_records = list(load_batches(args.batch_dir))
    batch_counts = Counter(record["cliloc_id"] for record in all_records)
    duplicate_batch_ids = {number for number, count in batch_counts.items() if count > 1}
    records_by_id = {record["cliloc_id"]: record for record in all_records if record["cliloc_id"] not in duplicate_batch_ids}
    source_to_ids: dict[str, list[int]] = defaultdict(list)
    for number, source in english.items():
        source_to_ids[source].append(number)

    translations = load_translations(args.overlay) if args.overlay.is_file() else {}
    accepted = {}
    rejected = [{"id": number, "reason": "duplicate ID appears in more than one batch record"}
                for number in sorted(duplicate_batch_ids)]
    for number, record in records_by_id.items():
        translation = str(record.get("translation", "")).strip()
        if not translation:
            continue
        if number not in english or english[number] != record.get("english"):
            rejected.append({"id": number, "reason": "source ID/text no longer matches the English Cliloc"})
            continue
        errors = validate_translation(english[number], translation, record.get("existing_korean") or None)
        if errors:
            rejected.append({"id": number, "reason": "; ".join(errors)})
            continue
        accepted[number] = translation

    for number, translation in list(accepted.items()):
        source = english[number]
        for duplicate_id in source_to_ids[source]:
            accepted.setdefault(duplicate_id, translation)
    translations.update(accepted)
    args.overlay.parent.mkdir(parents=True, exist_ok=True)
    args.overlay.write_text(json.dumps({str(key): translations[key] for key in sorted(translations)},
                                       ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    korean = parse_cliloc(args.cliloc_kor)
    inventory = build_inventory(english, korean, translations, load_glossary(args.glossary))
    report = inventory_report(inventory, english, korean,
                              duplicate_cliloc_ids(args.cliloc_enu), duplicate_cliloc_ids(args.cliloc_kor))
    progress = {
        **report,
        "new_translation_ids_accepted": len(accepted),
        "translated_batch_records": len([record for record in records_by_id.values() if record.get("translation", "").strip()]),
        "rejected_count": len(rejected),
        "duplicate_batch_id_count": len(duplicate_batch_ids),
        "rejected": rejected[:200],
        "last_completed_id": max(accepted, default=None),
        "remaining_unfilled_batch_records": sum(not record.get("translation", "").strip() for record in records_by_id.values()),
    }
    args.progress.write_text(json.dumps(progress, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(progress, ensure_ascii=False, indent=2))
    return 1 if rejected else 0


def command_audit(args) -> int:
    english = parse_cliloc(args.cliloc_enu)
    korean = parse_cliloc(args.cliloc_kor)
    overlay = load_translations(args.overlay) if args.overlay.is_file() else {}
    glossary = load_glossary(args.glossary)
    records = build_inventory(english, korean, overlay, glossary)
    report = inventory_report(records, english, korean,
                              duplicate_cliloc_ids(args.cliloc_enu), duplicate_cliloc_ids(args.cliloc_kor))
    overlay_mismatches = []
    source_mismatches = []
    effective_ids = 0
    for number, source in english.items():
        translation = effective_existing(source, number, korean, overlay, glossary)
        if HANGUL.search(translation):
            effective_ids += 1
        if number in overlay and validate_translation(source, overlay[number]):
            overlay_mismatches.append(number)
        raw_korean = korean.get(number, "")
        if HANGUL.search(raw_korean) and format_errors(source, raw_korean):
            source_mismatches.append(number)
    report.update({
        "source_effective_translated_ids_before_duplicate_reuse": effective_ids,
        "effective_translated_ids": report["runtime_effective_hangul_translation_entries"],
        "effective_translation_rate_percent": round(
            100 * report["runtime_effective_hangul_translation_entries"] / len(english), 2
        ) if english else 0,
        "actual_target_missing": sum(record["needs_translation"] for record in records),
        "overlay_placeholder_or_markup_errors": len(overlay_mismatches),
        "overlay_error_id_sample": overlay_mismatches[:100],
        "korean_source_placeholder_or_markup_error_ids": len(source_mismatches),
        "korean_source_error_id_sample": source_mismatches[:100],
        "effective_format_error_ids": sum(bool(record["format_errors"]) for record in records),
        "format_only_recheck": audit_format_only_exclusions(english),
    })
    args.report_json.parent.mkdir(parents=True, exist_ok=True)
    args.report_json.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 1 if (report["actual_target_missing"] or overlay_mismatches or report["effective_format_error_ids"]
                 or report["format_only_recheck"]["suspicious_count"]
                 or report["duplicate_english_ids"] or report["duplicate_korean_ids"]) else 0


def build_parser():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    common = argparse.ArgumentParser(add_help=False)
    common.add_argument("--cliloc-enu", type=Path, required=True)
    common.add_argument("--cliloc-kor", type=Path, required=True)
    common.add_argument("--overlay", type=Path, default=Path(__file__).resolve().parents[1] / "Assets/Resources/Localization/ko-KR/cliloc-overrides.json")
    common.add_argument("--glossary", type=Path, default=Path(__file__).resolve().parents[1] / "Assets/Resources/Localization/ko-KR/glossary.json")

    extract = sub.add_parser("extract", parents=[common], help="create resumable batches and inventory")
    extract.add_argument("--output-dir", type=Path, required=True)
    extract.add_argument("--batch-size", type=int, choices=range(500, 1001), metavar="500..1000", default=500)
    extract.set_defaults(run=command_extract)

    merge = sub.add_parser("merge", parents=[common], help="validate completed batch translations and merge ID overlay")
    merge.add_argument("--batch-dir", type=Path, required=True)
    merge.add_argument("--progress", type=Path, required=True)
    merge.set_defaults(run=command_merge)

    audit = sub.add_parser("audit", parents=[common], help="report counts and strict overlay validation")
    audit.add_argument("--report-json", type=Path, required=True)
    audit.set_defaults(run=command_audit)
    return parser


def main() -> int:
    args = build_parser().parse_args()
    if args.command == "extract" and not 500 <= args.batch_size <= 1000:
        raise ValueError("batch size must be between 500 and 1000")
    return args.run(args)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, json.JSONDecodeError) as exc:
        print(f"cliloc_workbench: {exc}", file=sys.stderr)
        sys.exit(2)
