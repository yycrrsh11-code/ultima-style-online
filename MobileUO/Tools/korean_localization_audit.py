#!/usr/bin/env python3
"""Audit checked Korean UI catalogs and optional user-owned Cliloc data."""

import argparse
from collections import Counter
import json
from pathlib import Path
import re
import struct
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
RESOURCE_ROOT = ROOT / "ClassicUO.Resources"
CATALOG_ROOT = RESOURCE_ROOT / "Localization" / "ko-KR"
RESOURCE_NAMES = ("ResGeneral", "ResGumps", "ResErrorMessages")
PLACEHOLDER = re.compile(r"\{[^{}~]*\}|%\d+|~[^~]+~")
UNCLOSED_CLILOC_PLACEHOLDER = re.compile(r"~(\d+_[A-Za-z0-9_ ]+)(?=[\"'.,!?:;)\s]|$)")


def placeholder_tokens(text):
    normalized = UNCLOSED_CLILOC_PLACEHOLDER.sub(r"~\1~", text)
    return PLACEHOLDER.findall(normalized)
NAME_ENTRY = re.compile(r'\["([^"]+)"\]\s*=\s*"([^"]+)"')
SPELL_SOURCE = re.compile(r'new SpellDefinition\s*\(\s*"([^"]+)"')


def load_pairs(pairs, duplicates):
    result = {}
    for key, value in pairs:
        if key in result:
            duplicates.append(key)
        result[key] = value
    return result


def resource_coverage():
    report = {"source_entries": 0, "translated_entries": 0, "unchanged_entries": 0,
              "missing_entries": 0, "extra_entries": 0, "placeholder_mismatches": 0,
              "duplicate_keys": 0, "unchanged_keys": []}
    unsupported_text = []
    for name in RESOURCE_NAMES:
        source_root = ET.parse(RESOURCE_ROOT / f"{name}.resx").getroot()
        catalog_path = CATALOG_ROOT / f"{name}.json"
        duplicates = []
        catalog = json.loads(catalog_path.read_text(encoding="utf-8"),
                             object_pairs_hook=lambda pairs: load_pairs(pairs, duplicates))
        source = {}
        for node in source_root.findall("data"):
            if "type" not in node.attrib:
                source[node.attrib["name"]] = node.findtext("value", "")

        report["source_entries"] += len(source)
        report["translated_entries"] += sum(1 for key, value in source.items()
                                            if key in catalog and catalog[key] != value)
        report["unchanged_entries"] += sum(1 for key, value in source.items()
                                           if key in catalog and catalog[key] == value)
        report["unchanged_keys"].extend(
            f"{name}.{key}" for key, value in source.items() if key in catalog and catalog[key] == value
        )
        report["missing_entries"] += len(set(source) - set(catalog))
        report["extra_entries"] += len(set(catalog) - set(source))
        report["duplicate_keys"] += len(duplicates)
        for key in set(source) & set(catalog):
            translation = catalog[key]
            expected = Counter(placeholder_tokens(source[key]))
            actual = Counter(placeholder_tokens(translation))
            if name == "ResGumps" and key == "Upkeep0Mana1MinSkill2":
                expected = Counter(("{0}", "{1}", "{2}"))
            if expected != actual:
                report["placeholder_mismatches"] += 1
            unsupported_text.append(translation)
    total = report["source_entries"]
    report["translation_rate_percent"] = round(report["translated_entries"] * 100 / total, 2) if total else 0
    return report, unsupported_text


def font_coverage(strings, path):
    data = path.read_bytes()
    if len(data) < 0x10000 * 4:
        raise ValueError("Korean Unicode font table has a truncated offset table")
    unsupported = sorted({char for value in strings for char in value
                          if not char.isspace() and ord(char) >= 0x20 and ord(char) != 0x7F
                          and ord(char) <= 0xFFFF
                          and struct.unpack_from("<I", data, ord(char) * 4)[0] == 0})
    unsupported.extend(sorted({char for value in strings for char in value
                               if ord(char) > 0xFFFF}))
    return {"font_file_bytes": len(data), "font_glyph_count": sum(
        1 for code in range(0x10000) if struct.unpack_from("<I", data, code * 4)[0]
    ), "unsupported_character_count": len(set(unsupported)),
            "unsupported_characters": "".join(sorted(set(unsupported)))}


def game_name_coverage():
    names_path = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Assets/KoreanGameNames.cs"
    names_source = names_path.read_text(encoding="utf-8-sig")
    skill_block = names_source.split("private static readonly Dictionary<string, string> Skills =", 1)[1].split("};", 1)[0]
    spell_block = names_source.split("private static readonly Dictionary<string, string> Spells =", 1)[1].split("};", 1)[0]
    skills = dict(NAME_ENTRY.findall(skill_block))
    spells = dict(NAME_ENTRY.findall(spell_block))

    skill_xml = ROOT / "Assets/Resources/Assistant/skills.xml"
    skill_sources = sorted({node.attrib["name"] for node in ET.parse(skill_xml).findall(".//skill")})
    spell_root = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/Data"
    spell_sources = sorted({name for path in spell_root.glob("Spells*.cs")
                            for name in SPELL_SOURCE.findall(path.read_text(encoding="utf-8-sig"))})
    missing_skills = sorted(name for name in skill_sources if name not in skills)
    missing_spells = sorted(name for name in spell_sources if name not in spells)
    translated = len(skill_sources) - len(missing_skills) + len(spell_sources) - len(missing_spells)
    total = len(skill_sources) + len(spell_sources)
    return {
        "skill_source_entries": len(skill_sources),
        "skill_translated_entries": len(skill_sources) - len(missing_skills),
        "missing_skills": missing_skills,
        "spell_source_entries": len(spell_sources),
        "spell_translated_entries": len(spell_sources) - len(missing_spells),
        "missing_spells": missing_spells,
        "source_entries": total,
        "translated_entries": translated,
        "missing_entries": len(missing_skills) + len(missing_spells),
        "translation_rate_percent": round(translated * 100 / total, 2) if total else 0,
    }


def duplicate_cliloc_ids(path):
    data = path.read_bytes()
    if len(data) > 4 and data[3] == 0x8E:
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        from cliloc_catalog import bwt_decompress
        data = bwt_decompress(data)
    offset = 6
    duplicates = []
    seen = set()
    while offset < len(data):
        if offset + 7 > len(data):
            raise ValueError(f"truncated Cliloc record at offset {offset}")
        number, _flag, length = struct.unpack_from("<IBH", data, offset)
        offset += 7
        if offset + length > len(data):
            raise ValueError(f"truncated Cliloc text for ID {number}")
        if number in seen:
            duplicates.append(number)
        seen.add(number)
        offset += length
    return duplicates


def compare_cliloc_languages(english, korean, id_translations, glossary):
    direct_effective = dict(english)
    direct_effective.update(korean)
    for number, source in list(direct_effective.items()):
        if source in glossary:
            direct_effective[number] = glossary[source]
    direct_effective.update(id_translations)
    effective = dict(direct_effective)

    english_ids = set(english)
    korean_ids = set(korean)
    missing_raw = sorted(english_ids - korean_ids)
    unknown_korean = sorted(korean_ids - english_ids)
    direct_translated_ids = sorted(
        number for number in english_ids
        if direct_effective.get(number) != english[number]
        and re.search(r"[가-힣]", direct_effective.get(number, ""))
    )
    raw_placeholder_errors = []
    placeholder_errors = []
    runtime_correctable_placeholders = []
    for number in english_ids:
        translated = direct_effective.get(number, "")
        if translated == english[number] or Counter(placeholder_tokens(english[number])) == Counter(placeholder_tokens(translated)):
            continue
        raw_placeholder_errors.append(number)
        corrected = canonicalize_cliloc_placeholders(english[number], translated)
        if corrected is not None and Counter(placeholder_tokens(english[number])) == Counter(placeholder_tokens(corrected)):
            runtime_correctable_placeholders.append(number)
            effective[number] = corrected
        else:
            placeholder_errors.append(number)
    raw_placeholder_errors.sort()
    placeholder_errors.sort()
    runtime_correctable_placeholders.sort()

    translated_by_source = {}
    for number, source in english.items():
        translated = effective.get(number, "")
        if source and re.search(r"[가-힣]", translated):
            translated_by_source.setdefault(source, translated)
    runtime_duplicate_ids = []
    for number, source in english.items():
        if source and not re.search(r"[가-힣]", effective.get(number, "")) and source in translated_by_source:
            effective[number] = translated_by_source[source]
            runtime_duplicate_ids.append(number)

    translated_ids = sorted(number for number in english_ids
                            if effective.get(number) != english[number]
                            and re.search(r"[가-힣]", effective.get(number, "")))
    direct_english_remaining = sorted(number for number in english_ids
                                      if not re.search(r"[가-힣]", direct_effective.get(number, "")))
    english_remaining = sorted(number for number in english_ids
                               if not re.search(r"[가-힣]", effective.get(number, "")))
    additional_ids = sorted(
        number for number in missing_raw
        if effective.get(number) != english[number]
        and re.search(r"[가-힣]", effective.get(number, ""))
    )
    additional_override_ids = sorted(
        number for number in id_translations
        if number in english_ids and number not in korean_ids
        and re.search(r"[가-힣]", id_translations[number])
    )
    total = len(english)
    return {
        "english_entries": total,
        "korean_source_entries": len(korean),
        "korean_source_hangul_entries": sum(1 for value in korean.values() if re.search(r"[가-힣]", value)),
        "effective_hangul_translations": len(translated_ids),
        "direct_effective_hangul_translations": len(direct_translated_ids),
        "runtime_duplicate_reused_ids": len(runtime_duplicate_ids),
        "runtime_duplicate_reused_id_sample": runtime_duplicate_ids[:100],
        "direct_english_state_entries": len(direct_english_remaining),
        "english_state_entries": len(english_remaining),
        "missing_korean_ids": len(missing_raw),
        "missing_korean_id_sample": missing_raw[:100],
        "additional_translations": len(additional_ids),
        "additional_translation_id_sample": additional_ids[:100],
        "additional_id_override_translations": len(additional_override_ids),
        "placeholder_mismatches": len(placeholder_errors),
        "placeholder_mismatch_id_sample": placeholder_errors[:100],
        "raw_placeholder_mismatches": len(raw_placeholder_errors),
        "raw_placeholder_mismatch_id_sample": raw_placeholder_errors[:100],
        "runtime_correctable_placeholder_ids": len(runtime_correctable_placeholders),
        "runtime_correctable_placeholder_id_sample": runtime_correctable_placeholders[:100],
        "unknown_korean_ids": len(unknown_korean),
        "unknown_korean_id_sample": unknown_korean[:100],
        "duplicate_english_ids": None,
        "duplicate_korean_ids": None,
        "effective_translation_rate_percent": round(len(translated_ids) * 100 / total, 2) if total else 0,
        "_effective_entries_for_font_check": effective,
    }


def canonicalize_cliloc_placeholders(source, translation):
    source_tokens = placeholder_tokens(source)
    target_tokens = placeholder_tokens(translation)
    if not source_tokens or len(source_tokens) != len(target_tokens):
        return None

    def variable_name(token):
        content = token[1:-1].strip()
        if "_" in content:
            return content.split("_", 1)[1].strip().casefold()
        return content.casefold()

    source_names = Counter(variable_name(token) for token in source_tokens)
    target_names = Counter(variable_name(token) for token in target_tokens)
    if source_names != target_names or any(count != 1 for count in source_names.values()):
        return None

    tokens_by_name = {variable_name(token): token for token in source_tokens}
    iterator = iter([tokens_by_name[variable_name(token)] for token in target_tokens])
    return PLACEHOLDER.sub(lambda _match: next(iterator), translation)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cliloc-source", type=Path,
                        help="optional user-owned Cliloc.enu or Cliloc.kor; never copied into this repo")
    parser.add_argument("--cliloc-enu", type=Path, help="user-owned English Cliloc file")
    parser.add_argument("--cliloc-kor", type=Path, help="user-owned Korean Cliloc file")
    parser.add_argument("--unicode-font-dir", type=Path,
                        help="optional directory containing user-owned unifont.mul and numbered variants")
    parser.add_argument("--cliloc-translations", type=Path,
                        default=ROOT / "Assets/Resources/Localization/ko-KR/cliloc-overrides.json")
    parser.add_argument("--report-json", type=Path, help="write the full machine-readable report")
    args = parser.parse_args()

    report, text = resource_coverage()
    report["game_names"] = game_name_coverage()
    glossary_catalog = json.loads(
        (ROOT / "Assets/Resources/Localization/ko-KR/glossary.json").read_text(encoding="utf-8")
    )
    text.extend(glossary_catalog.values())
    report["cliloc"] = {"source_entries": None, "translated_entries": None,
                        "missing_or_untranslated_entries": None, "duplicate_source_ids": None,
                        "duplicate_translation_ids": None, "placeholder_mismatches": None,
                        "unknown_translation_ids": None}
    if args.cliloc_source and (args.cliloc_enu or args.cliloc_kor):
        parser.error("use --cliloc-source or the --cliloc-enu/--cliloc-kor pair, not both")
    if bool(args.cliloc_enu) != bool(args.cliloc_kor):
        parser.error("--cliloc-enu and --cliloc-kor must be supplied together")

    if args.cliloc_enu and args.cliloc_kor:
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        from cliloc_catalog import parse_cliloc, load_translations

        english = parse_cliloc(args.cliloc_enu)
        korean = parse_cliloc(args.cliloc_kor)
        translations = load_translations(args.cliloc_translations)
        cliloc_report = compare_cliloc_languages(english, korean, translations, glossary_catalog)
        cliloc_report["duplicate_english_ids"] = len(duplicate_cliloc_ids(args.cliloc_enu))
        cliloc_report["duplicate_korean_ids"] = len(duplicate_cliloc_ids(args.cliloc_kor))
        effective_entries = cliloc_report.pop("_effective_entries_for_font_check")
        report["cliloc"] = cliloc_report
        print(
            "Cliloc: {effective_hangul_translations}/{english_entries} effective Korean; "
            "{english_state_entries} English-state, {missing_korean_ids} Korean source IDs absent, "
            "{additional_translations} added glossary/overlay translations, {placeholder_mismatches} placeholder errors".format(
                **cliloc_report
            )
        )
        # `effective_entries` already contains KOR, glossary, and ID overrides.
        # Inspect what the client will render, not superseded source strings.
        text.extend(effective_entries.values())
    elif args.cliloc_source:
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        from cliloc_catalog import audit, parse_cliloc, load_translations

        sources = parse_cliloc(args.cliloc_source)
        translations = load_translations(args.cliloc_translations)
        glossary = json.loads((ROOT / "Assets/Resources/Localization/ko-KR/glossary.json").read_text(encoding="utf-8"))
        effective = {number: glossary[text] for number, text in sources.items() if text in glossary}
        effective.update(translations)
        missing, placeholders, extra = audit(sources, effective)
        duplicate_catalog_keys = []
        catalog_raw = json.loads(args.cliloc_translations.read_text(encoding="utf-8"),
                                 object_pairs_hook=lambda pairs: load_pairs(pairs, duplicate_catalog_keys))
        if isinstance(catalog_raw, dict) and isinstance(catalog_raw.get("entries"), list):
            ids = [int(entry["id"]) for entry in catalog_raw["entries"]]
            duplicate_catalog_keys.extend(str(value) for value, count in Counter(ids).items() if count > 1)
        report["cliloc"] = {
            "source_entries": len(sources),
            "translated_entries": len(sources) - len(missing),
            "missing_or_untranslated_entries": len(missing),
            "duplicate_source_ids": len(duplicate_cliloc_ids(args.cliloc_source)),
            "duplicate_translation_ids": len(duplicate_catalog_keys),
            "placeholder_mismatches": len(placeholders),
            "unknown_translation_ids": len(extra),
        }
        print("Cliloc: {translated_entries}/{source_entries} translated; {missing_or_untranslated_entries} missing; "
              "{duplicate_source_ids} duplicate source IDs".format(**report["cliloc"]))
        text.extend(effective.values())

    report["font"] = font_coverage(
        text, ROOT / "Assets/Resources/Localization/Fonts/unifont-kor.mul.bytes")
    report["original_unicode_fonts"] = []
    if args.unicode_font_dir:
        original_fonts = [args.unicode_font_dir / ("unifont" + ("" if index == 0 else str(index)) + ".mul")
                          for index in range(20)]
        for font_path in original_fonts:
            if font_path.is_file():
                coverage = font_coverage(text, font_path)
                report["original_unicode_fonts"].append({
                    "file": font_path.name,
                    "font_glyph_count": coverage["font_glyph_count"],
                    "unsupported_character_count": coverage["unsupported_character_count"],
                    "unsupported_characters": coverage["unsupported_characters"],
                })
    ui = report
    print("UI resources: {translated_entries}/{source_entries} translated ({translation_rate_percent}%); "
          "{unchanged_entries} intentionally unchanged, {missing_entries} missing, "
          "{placeholder_mismatches} placeholder errors".format(**ui))
    print("Skill and spell names: {translated_entries}/{source_entries} translated ({translation_rate_percent}%); "
          "{missing_entries} missing".format(**report["game_names"]))
    print("ClassicUO Korean font: {font_glyph_count} glyphs; "
          "{unsupported_character_count} unsupported characters in audited translations".format(**report["font"]))
    if args.unicode_font_dir:
        print("Original Unicode fonts: {}/20 files found; per-file coverage recorded".format(
            len(report["original_unicode_fonts"])))
        for font in report["original_unicode_fonts"]:
            print("  {}: {} glyphs; {} audited characters missing".format(
                font["file"], font["font_glyph_count"], font["unsupported_character_count"]))
    if report["font"]["unsupported_characters"]:
        print("Unsupported: " + report["font"]["unsupported_characters"])
    if args.report_json:
        args.report_json.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    errors = (ui["missing_entries"] or ui["extra_entries"] or ui["placeholder_mismatches"]
              or ui["duplicate_keys"] or report["game_names"]["missing_entries"]
              or report["font"]["unsupported_character_count"])
    if args.cliloc_source:
        errors = errors or any(value for key, value in report["cliloc"].items()
                               if key not in ("source_entries", "translated_entries"))
    if args.cliloc_enu and args.cliloc_kor:
        errors = errors or any(report["cliloc"][key] for key in (
            "english_state_entries", "missing_korean_ids", "placeholder_mismatches",
            "unknown_korean_ids", "duplicate_english_ids", "duplicate_korean_ids",
        )) or report["font"]["unsupported_character_count"]
    return 1 if errors else 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (OSError, ValueError, json.JSONDecodeError, ET.ParseError) as exc:
        print(f"korean_localization_audit: {exc}", file=sys.stderr)
        raise SystemExit(2)
