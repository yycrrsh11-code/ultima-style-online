import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
SCRIPT = ROOT / "deployment/servuo/rescue/blackman-dec19-zero-ranged-bard-stats.sh"


class ZeroRangedBardStatsRescueTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = SCRIPT.read_text(encoding="utf-8")

    def test_is_one_time_and_bound_to_blackman(self):
        for required in (
            "World.FindMobile((Serial)0x1AE)",
            'player.Name, "blackman"',
            'player.Account.Username, "yycrrsh"',
            "player.NetState != null",
            "BlackmanDec19ZeroRangedBardStats.done",
        ):
            self.assertIn(required, self.source)

    def test_only_requested_skills_are_reset(self):
        expected = (
            "Archery", "Fletching", "Tactics", "Musicianship",
            "Discordance", "Peacemaking", "Provocation",
        )
        for skill in expected:
            self.assertEqual(self.source.count("SkillName." + skill), 1)
        self.assertIn("player.Skills[name].Base = 0.0;", self.source)
        self.assertNotIn("SkillName.Anatomy", self.source)
        self.assertNotIn("SkillName.Healing", self.source)
        self.assertNotIn("Base = 100.0", self.source)

    def test_requested_stats_are_applied(self):
        self.assertIn("player.RawStr = 90;", self.source)
        self.assertIn("player.RawDex = 35;", self.source)
        self.assertIn("player.RawInt = 100;", self.source)
        self.assertIn("player.StatCap < 225", self.source)

    def test_failure_restores_binaries_and_starts_server(self):
        self.assertIn("restore_on_error", self.source)
        self.assertIn('cp -a "$backup/Scripts.dll"', self.source)
        self.assertIn("systemctl start servuo || true", self.source)


if __name__ == "__main__":
    unittest.main()
