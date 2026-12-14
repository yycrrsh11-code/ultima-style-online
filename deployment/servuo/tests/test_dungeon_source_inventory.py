import importlib.util
import pathlib
import tempfile
import unittest
import xml.etree.ElementTree as ET

PATH = pathlib.Path(__file__).resolve().parents[1] / "tools" / "dungeon_source_inventory.py"
SPEC = importlib.util.spec_from_file_location("dungeon_source_inventory", PATH)
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)


class DungeonSourceInventoryTests(unittest.TestCase):
    def test_region_matching_keeps_facet_and_precedence(self):
        regions = MODULE.regions_from(ET.fromstring("""<ServerRegions>
          <Facet name="Felucca"><region name="Outer" priority="1">
            <rect x="0" y="0" width="100" height="100"/>
            <region name="Inner" priority="2"><rect x="10" y="10" width="5" height="5"/></region>
          </region></Facet>
          <Facet name="Trammel"><region name="Other" priority="1">
            <rect x="0" y="0" width="100" height="100"/>
          </region></Facet></ServerRegions>"""))
        self.assertEqual(MODULE.locate(regions, "Felucca", 12, 12), "Inner")
        self.assertEqual(MODULE.locate(regions, "Trammel", 12, 12), "Other")
        self.assertEqual(MODULE.locate(regions, "Felucca", 15, 15), "Outer")
        self.assertIsNone(MODULE.locate(regions, "Felucca", 101, 101))

    def test_object_candidates_keep_raw_and_exclude_complex_syntax(self):
        record = ET.fromstring("<Points><Objects2>Dragon:MX=2:OBJ=Drake:MX=3:OBJ=SET/foo/bar</Objects2></Points>")
        names, raw = MODULE.object_names(record)
        self.assertEqual(names, ["Dragon", "Drake"])
        self.assertIn("SET/foo/bar", raw)

    def test_inventory_marks_source_only_and_preserves_unknown(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = pathlib.Path(tmp)
            for folder in ("Data", "Spawns", "Config"):
                (root / folder).mkdir()
            (root / "Data/Regions.xml").write_text("<ServerRegions/>", encoding="utf-8")
            (root / "Spawns/sample.xml").write_text("""<Spawns><Points><Name>Sample</Name>
              <Map>TerMur</Map><CentreX>12</CentreX><CentreY>34</CentreY><CentreZ>0</CentreZ>
              <Objects2>LavaSnake:MX=3</Objects2><MaxCount>3</MaxCount>
              </Points></Spawns>""", encoding="utf-8")
            (root / "Config/ChampionSpawns.xml").write_text(
                '<championSystem><spawn name="Test" group="Random"><location x="1" y="2" map="Felucca"/></spawn></championSystem>', encoding="utf-8")
            result = MODULE.inventory(root)
            self.assertTrue(result["source_only"])
            self.assertFalse(result["live_verified"])
            self.assertEqual(result["unassigned_records"], 1)
            self.assertIsNone(result["areas"][0]["region"])
            self.assertEqual(result["areas"][0]["object_type_candidates"], ["LavaSnake"])
            self.assertIsNone(result["champion_definitions"][0]["type"])


if __name__ == "__main__":
    unittest.main()
