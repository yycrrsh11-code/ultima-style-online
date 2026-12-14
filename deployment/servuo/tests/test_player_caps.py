import unittest
from pathlib import Path


PATCHER = Path(__file__).resolve().parents[1] / "apply-linux-patch.sh"
SOURCE = PATCHER.read_text(encoding="utf-8")


class PlayerCapsPatchChecks(unittest.TestCase):
    def test_config_uses_requested_fixed_point_caps(self):
        for setting in (
            "'SkillCap': '1000'",
            "'TotalSkillCap': '12000'",
            "'TotalStatCap': '225'",
            "'StrCap': '125'",
            "'DexCap': '125'",
            "'IntCap': '125'",
            "'StatCap': '125'",
        ):
            self.assertIn(setting, SOURCE)

    def test_existing_character_migration_changes_caps_not_base_values(self):
        self.assertIn("m_Skills.Cap = Config.Get(\"PlayerCaps.TotalSkillCap\", 12000);", SOURCE)
        self.assertIn("m_StatCap = Config.Get(\"PlayerCaps.TotalStatCap\", 225);", SOURCE)
        self.assertIn("m_StrCap = Config.Get(\"PlayerCaps.StrCap\", 125);", SOURCE)
        self.assertIn("m_DexCap = Config.Get(\"PlayerCaps.DexCap\", 125);", SOURCE)
        self.assertIn("m_IntCap = Config.Get(\"PlayerCaps.IntCap\", 125);", SOURCE)
        self.assertIn("skill.CapFixedPoint > 1200", SOURCE)
        self.assertNotIn("skill.BaseFixedPoint =", SOURCE)

    def test_scrolls_above_120_are_rejected_without_being_consumed(self):
        self.assertIn("if (this.Value > 120.0)", SOURCE)
        self.assertIn("from.SendLocalizedMessage(1049511, this.GetNameLocalized());", SOURCE)
        self.assertIn("return false;", SOURCE)


if __name__ == "__main__":
    unittest.main()
