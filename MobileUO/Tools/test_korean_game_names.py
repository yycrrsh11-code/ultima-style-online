import re
import unittest
from pathlib import Path
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]
CATALOG = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Assets/KoreanGameNames.cs"
SKILLS = ROOT / "Assets/Resources/Assistant/skills.xml"
SPELLS = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/Data"


class KoreanGameNameTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = CATALOG.read_text(encoding="utf-8")
        cls.names = dict(re.findall(r'\["([^"]+)"\]\s*=\s*"([^"]+)"', cls.source))

    def test_every_bundled_skill_name_has_a_korean_display_name(self):
        names = [node.attrib["name"] for node in ET.parse(SKILLS).findall(".//skill")]
        missing = sorted(set(names) - set(self.names))
        self.assertEqual(missing, [])

    def test_every_bundled_spell_name_has_a_korean_display_name(self):
        names = []
        for path in SPELLS.glob("Spells*.cs"):
            source = path.read_text(encoding="utf-8-sig")
            names.extend(re.findall(r'new SpellDefinition\s*\(\s*"([^"]+)"', source))
        missing = sorted(set(names) - set(self.names))
        self.assertEqual(missing, [])

    def test_compact_spellbook_names_fit_five_unicode_cells(self):
        compact = self.source.split("CompactSpells =", 1)[1].split("};", 1)[0]
        labels = re.findall(r'\["([^"]+)"\]\s*=\s*"([^"]+)"', compact)
        self.assertTrue(labels)
        too_wide = [(source, value) for source, value in labels if len(value) > 5]
        self.assertEqual(too_wide, [])

    def test_all_translated_names_contain_hangul(self):
        missing = sorted(name for name, value in self.names.items() if not re.search(r"[가-힣]", value))
        self.assertEqual(missing, [])


if __name__ == "__main__":
    unittest.main()
