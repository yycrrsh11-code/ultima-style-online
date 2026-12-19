import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
SOURCE = ROOT / "deployment/servuo/custom/AutoHuntPets.cs"


class NecroHuntTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = SOURCE.read_text(encoding="utf-8")

    def test_uses_native_single_target_necromancy_between_magery_casts(self):
        for required in (
            "private const int EvilOmen = 104, PainSpike = 108, Strangle = 110;",
            "private static bool TryNecroAttack(",
            "EvilOmenSpell.UnderEffects(enemy)",
            "StrangleSpell.UnderEffects(enemy)",
            "enemy.Hits <= 40",
            "p.Skills[spell.CastSkill].Value",
            "StartSpell(p,h,enemy,spell,now)",
            "TryNecroAttack(p,h,enemy,now,reserve)",
        ):
            self.assertIn(required, self.source)

    def test_automatic_necromancy_excludes_untargeted_area_spells(self):
        method = self.source.split("private static bool TryNecroAttack(", 1)[1].split(
            "private static void MageAttack(", 1
        )[0]
        self.assertNotIn("WitherSpell", method)
        self.assertNotIn("PoisonStrikeSpell", method)
        self.assertIn("CanSelfHealNow(p)", method)
        self.assertIn("p.Mana - cost < reserve", method)

    def test_hunt_improvements_one_through_six_are_wired(self):
        for required in (
            "OpenNearbyDoor(p)",
            "RecoverStall(p,h,best,now)",
            "candidate.Combatant == p ? 700 : 0",
            "h.Threats.Count >= 4",
            "private static readonly Type[] NecroRegTypes",
            "p.Backpack.GetAmount(NecroRegTypes)",
            "bool oneFront = RolePet(p,h,h.Tank)",
            "private static bool WorthHuntLoot(",
            "candidate >= current + 5",
        ):
            self.assertIn(required, self.source)

    def test_loot_pressure_never_deletes_carried_items(self):
        method = self.source.split("private static bool WorthHuntLoot(", 1)[1].split(
            "private static void TryCollectGold(", 1
        )[0]
        self.assertNotIn(".Delete()", method)
        self.assertIn("EssentialHuntLoot(item)", method)


if __name__ == "__main__":
    unittest.main()
