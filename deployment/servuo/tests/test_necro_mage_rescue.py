import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
SCRIPT = ROOT / "deployment/servuo/rescue/blackman-dec19-necro-mage.sh"


class NecroMageRescueTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = SCRIPT.read_text(encoding="utf-8")

    def test_conversion_is_one_time_and_identity_bound(self):
        for required in (
            'World.FindMobile((Serial)0x1AE)',
            'player.Name, "blackman"',
            'player.Account.Username, "yycrrsh"',
            "player.NetState != null",
            "BlackmanDec19NecroMage.done",
        ):
            self.assertIn(required, self.source)

    def test_bard_and_archer_build_skills_are_zeroed(self):
        for skill in (
            "Musicianship", "Discordance", "Peacemaking", "Provocation",
            "Archery", "Tactics", "Anatomy", "Healing",
        ):
            self.assertIn("SkillName." + skill, self.source)
        self.assertIn("player.Skills[name].Base = 0.0;", self.source)

    def test_necro_mage_skills_are_set_to_one_hundred_atomically(self):
        for skill in (
            "Magery", "EvalInt", "Meditation", "MagicResist",
            "Necromancy", "SpiritSpeak", "Inscribe", "Focus",
        ):
            self.assertIn("SkillName." + skill, self.source)
        self.assertIn("projected > player.Skills.Cap", self.source)
        self.assertIn("skill.CapFixedPoint < 1000", self.source)
        self.assertIn("player.Skills[name].Base = 100.0;", self.source)
        self.assertLess(
            self.source.index("if (projected > player.Skills.Cap)"),
            self.source.index("player.Skills[name].Base = 0.0;"),
        )

    def test_stats_are_not_changed(self):
        self.assertNotIn("RawStr =", self.source)
        self.assertNotIn("RawDex =", self.source)
        self.assertNotIn("RawInt =", self.source)


if __name__ == "__main__":
    unittest.main()
