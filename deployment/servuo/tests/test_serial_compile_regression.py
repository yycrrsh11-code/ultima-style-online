import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

class SerialCompileSourceRegression(unittest.TestCase):
    def test_instrument_serial_converts_via_supported_int_operator(self):
        source = (ROOT / "custom/AutoHuntPets.cs").read_text(encoding="utf-8")
        self.assertIn("(uint)(int)selected.Serial", source)
        self.assertNotIn("(uint)selected.Serial", source)

    def test_catalog_does_not_hide_gump_entries(self):
        source = (ROOT / "custom/DungeonTravel.cs").read_text(encoding="utf-8")
        self.assertIn("SourceRegionEntry[] CatalogEntries", source)
        self.assertIn("foreach (SourceRegionEntry entry in CatalogEntries)", source)
