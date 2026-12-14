import struct
import tempfile
import unittest
from pathlib import Path
import json
import re

from korean_localization_audit import (
    duplicate_cliloc_ids,
    font_coverage,
    game_name_coverage,
    resource_coverage,
)


ROOT = Path(__file__).resolve().parents[1]


class KoreanLocalizationAuditTests(unittest.TestCase):
    def test_resource_catalogs_have_no_missing_keys_or_placeholder_errors(self):
        report, _ = resource_coverage()
        self.assertEqual(report["source_entries"], 660)
        self.assertEqual(report["translated_entries"], 651)
        self.assertEqual(report["unchanged_entries"], 9)
        self.assertEqual(report["missing_entries"], 0)
        self.assertEqual(report["placeholder_mismatches"], 0)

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


if __name__ == "__main__":
    unittest.main()
