import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
SCRIPT = ROOT / "deployment/servuo/rescue/blackman-dec19-keep-healing-unlimited.sh"


class KeepHealingUnlimitedRescueTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = SCRIPT.read_text(encoding="utf-8")

    def test_identity_and_one_time_marker(self):
        for required in (
            "World.FindMobile((Serial)0x1AE)",
            'player.Name, "blackman"',
            'player.Account.Username, "yycrrsh"',
            "BlackmanDec19KeepHealingUnlimited.done",
        ):
            self.assertIn(required, self.source)

    def test_archer_support_skills_are_zeroed_but_healing_is_preserved(self):
        for skill in ("Archery", "Fletching", "Tactics", "Anatomy"):
            self.assertEqual(self.source.count("SkillName." + skill), 1)
        self.assertIn("double healing = player.Skills[SkillName.Healing].Base;", self.source)
        self.assertIn("player.Skills[name].Base = 0.0;", self.source)
        self.assertNotIn("SkillName.Musicianship", self.source)

    def test_total_skill_cap_is_effectively_unlimited(self):
        self.assertIn("TotalSkillCap=70000", self.source)
        self.assertIn("player.Skills.Cap = 70000;", self.source)
        self.assertIn('Config.Get("PlayerCaps.TotalSkillCap", 70000)', self.source)

    def test_failure_restores_source_config_and_binaries(self):
        for required in (
            'cp -a "$backup/PlayerCaps.cfg" Config/PlayerCaps.cfg',
            'cp -a "$backup/Mobile.cs" Server/Mobile.cs',
            'cp -a "$backup/Scripts.dll"',
            "systemctl start servuo || true",
        ):
            self.assertIn(required, self.source)


if __name__ == "__main__":
    unittest.main()
