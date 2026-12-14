import re
import unittest
from pathlib import Path


SOURCE = Path(__file__).resolve().parents[1] / "custom" / "DungeonTravel.cs"
CODE = SOURCE.read_text(encoding="utf-8")


class DungeonTravelSourceChecks(unittest.TestCase):
    def test_fixed_fee_schedule_and_town_fee_are_present(self):
        self.assertIn("int[] costs = { 1000, 2000, 4000, 6000, 8000, 10000 }", CODE)
        self.assertRegex(CODE, r"TryTravelTo\(player, town\.Name, 2000,")

    def test_safety_and_player_state_checks_precede_gold_withdrawal(self):
        method = CODE.split("private static void TryTravelTo", 1)[1].split("private static bool TryWithdraw", 1)[0]
        checks = ["!player.Alive", "player.Combatant != null", "map.CanFit(location, 16, true, false)", "TryWithdraw(player, cost)"]
        positions = [method.index(fragment) for fragment in checks]
        self.assertEqual(positions, sorted(positions))
        self.assertLess(method.index("TryWithdraw(player, cost)"), method.index("player.MoveToWorld(location, map)"))

    def test_reused_menu_exposes_town_and_dungeon_tabs(self):
        self.assertIn("TryTravelTown(player, info.ButtonID - 1)", CODE)
        self.assertIn("TryTravel(player, info.ButtonID - 1)", CODE)
        self.assertIn("_lastTravel.TryGetValue(player", CODE)


if __name__ == "__main__":
    unittest.main()
