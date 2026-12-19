import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
SPAWNS = (ROOT / "deployment/servuo/custom/BeginnerServices.cs").read_text(encoding="utf-8")
HUNT = (ROOT / "deployment/servuo/custom/AutoHuntPets.cs").read_text(encoding="utf-8")


class SpawnAndNecroHuntTests(unittest.TestCase):
    def test_all_ordinary_dungeon_respawns_are_fixed_to_one_minute(self):
        self.assertIn("TimeSpan min = TimeSpan.FromMinutes(1), max = TimeSpan.FromMinutes(1);", SPAWNS)
        self.assertIn('row["MinDelay"].InnerText = "1";', SPAWNS)
        self.assertIn('row["MaxDelay"].InnerText = "1";', SPAWNS)

    def test_auto_hunt_owns_summoned_necro_companions(self):
        self.assertIn("creature.Summoned && creature.SummonMaster == owner", HUNT)
        self.assertIn("bool summon = pet != null && pet.Summoned && pet.SummonMaster == p", HUNT)
        self.assertIn("TrySummonNecroFamiliar", HUNT)
        self.assertIn("SummonFamiliarSpell.Entries", HUNT)
        self.assertIn("BaseCreature.Summon(familiar, p", HUNT)


if __name__ == "__main__":
    unittest.main()
