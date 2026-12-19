import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
PATCH = (ROOT / "deployment/servuo/heal_reagent_patch.py").read_text(encoding="utf-8")


class NecroReagentPatchTests(unittest.TestCase):
    def test_combined_pool_covers_both_spell_schools(self):
        self.assertIn("this is MagerySpell || this is NecromancerSpell", PATCH)
        for reagent in ("BatWing", "GraveDust", "DaemonBlood", "NoxCrystal", "PigIron"):
            self.assertIn("Reagent." + reagent, PATCH)
        for reagent in ("BlackPearl", "Bloodmoss", "Garlic", "Ginseng", "MandrakeRoot",
                        "Nightshade", "SpidersSilk", "SulfurousAsh"):
            self.assertIn("Reagent." + reagent, PATCH)

    def test_one_reagent_is_consumed_and_old_servers_are_upgraded(self):
        self.assertIn("pack.ConsumeTotal(reagent, 1)", PATCH)
        self.assertIn("Upgraded one-reagent patch: Magery and Necromancy", PATCH)
        self.assertIn("COMBINED_MARKER", PATCH)
        self.assertIn("COMBINED_BLOCK + ANCHOR", PATCH)


if __name__ == "__main__":
    unittest.main()
