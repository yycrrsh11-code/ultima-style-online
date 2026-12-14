import struct
import tempfile
import unittest
from pathlib import Path
import json
import re
import sys
from contextlib import redirect_stdout
from io import StringIO
from unittest.mock import patch

from korean_localization_audit import (
    duplicate_cliloc_ids,
    font_coverage,
    game_name_coverage,
    resource_coverage,
    compare_cliloc_languages,
    main,
)


ROOT = Path(__file__).resolve().parents[1]


class KoreanLocalizationAuditTests(unittest.TestCase):
    def test_resource_catalogs_have_no_missing_keys_or_placeholder_errors(self):
        report, _ = resource_coverage()
        self.assertEqual(report["source_entries"], 661)
        self.assertEqual(report["translated_entries"], 652)
        self.assertEqual(report["unchanged_entries"], 9)
        self.assertEqual(report["missing_entries"], 0)
        self.assertEqual(report["placeholder_mismatches"], 0)

    def test_location_examples_show_korean_label_without_missing_dll_member(self):
        source = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps/LocationGoGump.cs").read_text(encoding="utf-8")
        catalog = json.loads((ROOT / "ClassicUO.Resources/Localization/ko-KR/ResGumps.json").read_text(encoding="utf-8"))
        self.assertIn('new Label("좌표 예시"', source)
        self.assertNotIn("ResGumps.LocationExamples", source)
        self.assertEqual(catalog["LocationExamples"], "예시:")

    def test_font_audit_ignores_nonprinting_control_characters(self):
        with tempfile.TemporaryDirectory() as temp:
            font = bytearray(0x10000 * 4 + 8)
            path = Path(temp) / "unifont.mul"
            path.write_bytes(font)
            report = font_coverage(["\x08"], path)
        self.assertEqual(report["unsupported_characters"], "")

    def test_legacy_music_and_heart_symbols_have_real_fallback_glyph_bitmaps(self):
        font = ROOT / "Assets/Resources/Localization/Fonts/unifont-kor.mul.bytes"
        data = font.read_bytes()
        for symbol in "♪♫❤":
            offset = struct.unpack_from("<I", data, ord(symbol) * 4)[0]
            self.assertGreater(offset, 0)
            x, y, width, height = struct.unpack_from("<bbbb", data, offset)
            self.assertEqual((x, y, width, height), (-1, 0, 16, 16))
            self.assertTrue(any(data[offset + 4:offset + 36]))
        self.assertEqual(font_coverage(["♪♫❤"], font)["unsupported_character_count"], 0)

    def test_bundled_classicuo_font_contains_korean_ui_glyphs(self):
        font = ROOT / "Assets/Resources/Localization/Fonts/unifont-kor.mul.bytes"
        coverage = font_coverage(["한글 테스트 123"], font)
        self.assertGreater(coverage["font_glyph_count"], 10000)
        self.assertEqual(coverage["unsupported_character_count"], 0)

    def test_core_skill_labels_match_the_shared_glossary(self):
        glossary_path = ROOT / "Assets/Resources/Localization/ko-KR/glossary.json"
        glossary = json.loads(glossary_path.read_text(encoding="utf-8"))
        source_path = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Assets/KoreanGameNames.cs"
        names = dict(re.findall(r'\["([^"]+)"\]\s*=\s*"([^"]+)"', source_path.read_text(encoding="utf-8")))
        for skill in ("Animal Taming", "Animal Lore", "Veterinary", "Magery", "Meditation",
                      "Focus", "Musicianship", "Discordance", "Peacemaking", "Provocation",
                      "Imbuing", "Bushido", "Chivalry", "Necromancy", "Mysticism", "Spellweaving",
                      "Swordsmanship", "Tactics", "Anatomy", "Parrying", "Resisting Spells",
                      "Blacksmithy", "Mining", "Lumberjacking", "Fishing"):
            self.assertEqual(names[skill], glossary[skill])

    def test_character_status_labels_keep_health_mana_and_stamina_meanings(self):
        overrides_path = ROOT / "Assets/Resources/Localization/ko-KR/cliloc-overrides.json"
        overrides = json.loads(overrides_path.read_text(encoding="utf-8"))
        self.assertEqual(overrides["3000138"], "생명력")
        self.assertEqual(overrides["3000139"], "마나")
        self.assertEqual(overrides["3000140"], "기력")

    def test_bundled_skills_and_spell_names_are_all_covered(self):
        coverage = game_name_coverage()
        self.assertEqual(coverage["source_entries"], 240)
        self.assertEqual(coverage["translated_entries"], 240)
        self.assertEqual(coverage["missing_entries"], 0)

    def test_duplicate_cliloc_ids_are_reported(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "Cliloc.enu"
            path.write_bytes(
                struct.pack("<IH", 0, 0)
                + struct.pack("<IBH", 100, 0, 1) + b"a"
                + struct.pack("<IBH", 100, 0, 1) + b"b"
            )
            self.assertEqual(duplicate_cliloc_ids(path), [100])

    def test_cliloc_pair_audit_counts_native_and_overlay_translations(self):
        english = {
            100: "Hello",
            200: "Name: ~1_NAME~",
            300: "Animal Taming",
            400: "Welcome",
        }
        korean = {100: "안녕하세요"}
        report = compare_cliloc_languages(
            english,
            korean,
            {200: "이름: ~1_NAME~"},
            {"Animal Taming": "동물 조련"},
        )
        self.assertEqual(report["english_entries"], 4)
        self.assertEqual(report["korean_source_entries"], 1)
        self.assertEqual(report["effective_hangul_translations"], 3)
        self.assertEqual(report["english_state_entries"], 1)
        self.assertEqual(report["missing_korean_ids"], 3)
        self.assertEqual(report["additional_translations"], 2)
        self.assertEqual(report["additional_id_override_translations"], 1)
        self.assertEqual(report["placeholder_mismatches"], 0)
        self.assertEqual(report["effective_translation_rate_percent"], 75.0)

    def test_cliloc_audit_models_runtime_reuse_for_duplicate_english_strings(self):
        report = compare_cliloc_languages(
            {100: "Same message", 200: "Same message", 300: "Different", 400: "", 500: ""},
            {100: "같은 문구", 400: "빈 원문 번역"}, {}, {}
        )
        self.assertEqual(report["direct_effective_hangul_translations"], 2)
        self.assertEqual(report["runtime_duplicate_reused_ids"], 1)
        self.assertEqual(report["effective_hangul_translations"], 3)
        self.assertEqual(report["direct_english_state_entries"], 3)
        self.assertEqual(report["english_state_entries"], 2)

    def test_cliloc_audit_separates_safe_variable_case_fix_from_real_missing_variable(self):
        report = compare_cliloc_languages(
            {1: "~1_NAME~ joins", 2: "~1_VALUE~ and ~2_COUNT~"},
            {1: "~1_name~ 합류", 2: "~1_VALUE~ 값"},
            {},
            {},
        )
        self.assertEqual(report["raw_placeholder_mismatches"], 2)
        self.assertEqual(report["runtime_correctable_placeholder_ids"], 1)
        self.assertEqual(report["placeholder_mismatches"], 1)

    def test_cli_writes_paired_cliloc_counts_without_source_strings(self):
        with tempfile.TemporaryDirectory() as temp:
            temp_path = Path(temp)
            enu = temp_path / "Cliloc.enu"
            kor = temp_path / "Cliloc.kor"
            report_path = temp_path / "coverage.json"
            self._write_cliloc(enu, [(100, "Animal Taming"), (200, "Name: ~1_NAME~")])
            self._write_cliloc(kor, [])
            output = StringIO()
            args = ["korean_localization_audit", "--cliloc-enu", str(enu), "--cliloc-kor", str(kor),
                    "--report-json", str(report_path)]
            with patch.object(sys, "argv", args), redirect_stdout(output):
                self.assertEqual(main(), 1)

            report = json.loads(report_path.read_text(encoding="utf-8"))
            self.assertEqual(report["cliloc"]["english_entries"], 2)
            self.assertEqual(report["cliloc"]["effective_hangul_translations"], 1)
            self.assertEqual(report["cliloc"]["english_state_entries"], 1)
            self.assertEqual(report["cliloc"]["additional_translations"], 1)
            self.assertNotIn("effective_entries", report["cliloc"])
            self.assertIn("1/2 effective Korean", output.getvalue())

    def test_optional_original_unicode_fonts_are_counted_separately(self):
        with tempfile.TemporaryDirectory() as temp:
            temp_path = Path(temp)
            font = bytearray(0x10000 * 4 + 8)
            struct.pack_into("<I", font, ord("A") * 4, 0x10000 * 4)
            (temp_path / "unifont.mul").write_bytes(font)
            report_path = temp_path / "coverage.json"
            args = ["korean_localization_audit", "--unicode-font-dir", str(temp_path),
                    "--report-json", str(report_path)]
            with patch.object(sys, "argv", args), redirect_stdout(StringIO()):
                self.assertEqual(main(), 0)
            report = json.loads(report_path.read_text(encoding="utf-8"))
            self.assertEqual(report["original_unicode_fonts"][0]["file"], "unifont.mul")
            self.assertEqual(report["original_unicode_fonts"][0]["font_glyph_count"], 1)

    @staticmethod
    def _write_cliloc(path, entries):
        data = bytearray(struct.pack("<IH", 0, 0))
        for number, value in entries:
            encoded = value.encode("utf-8")
            data += struct.pack("<IBH", number, 0, len(encoded)) + encoded
        path.write_bytes(data)


if __name__ == "__main__":
    unittest.main()
