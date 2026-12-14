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

    def test_travel_reuses_existing_restrictions_and_pet_transport(self):
        method = CODE.split("private static void TryTravelTo", 1)[1].split("private static bool TryWithdraw", 1)[0]
        debit = method.index("TryWithdraw(player, cost)")
        for check in ("SpellHelper.CheckCombat(player)", "player.Criminal", "player.Holding != null",
                      "player.Young", "TravelCheckType.RecallFrom", "TravelCheckType.RecallTo",
                      "map.CanSpawnMobile", "SpellHelper.CheckMulti", "player.InRange(location, 2)"):
            self.assertLess(method.index(check), debit)
        self.assertIn("BaseCreature.TeleportPets(player, location, map, true)", method)

    def test_confirmation_rechecks_destination_and_sender(self):
        confirm = CODE.split("internal sealed class DungeonTravelConfirmGump", 1)[1].split("public sealed class DungeonTravelAdminGump", 1)[0]
        self.assertIn("sender.Mobile != _player", confirm)
        self.assertIn("_player.Map != _sourceMap", confirm)
        self.assertIn("d.Cost != _cost", confirm)
        self.assertIn("d.Map != _map", confirm)
        self.assertIn("info.ButtonID != 1", confirm)
        self.assertIn("DateTime.UtcNow > _expiresAt", confirm)

    def test_admin_validates_all_rows_before_mutating(self):
        admin = CODE.split("public sealed class DungeonTravelAdminGump", 1)[1]
        self.assertLess(admin.index("!targetMap.CanFit"), admin.index("destinations[i] = proposed[i]"))
        self.assertLess(admin.index("destinations[i] = proposed[i]"), admin.index("DungeonTravel.Save()"))

    def test_reused_menu_exposes_town_and_dungeon_tabs(self):
        self.assertIn("DungeonTravel.TryTravelTown(_player, _index)", CODE)
        self.assertIn("DungeonTravel.TryTravel(_player, _index)", CODE)
        self.assertIn("_lastTravel.TryGetValue(player", CODE)


    def test_source_region_catalog_is_browsable_without_unverified_travel(self):
        catalog = CODE.split("internal sealed class SourceRegionCatalogGump", 1)[1].split("internal sealed class DungeonTravelConfirmGump", 1)[0]
        self.assertIn("전체 지역 정보", CODE)
        self.assertEqual(CODE.count("new SourceRegionEntry("), 389)
        self.assertIn("원본 스폰 정의", catalog)
        self.assertIn("운영 서버 미검증", catalog)
        self.assertNotIn("TryTravel(", catalog)
        self.assertNotIn("MoveToWorld(", catalog)
        self.assertNotIn("TryWithdraw(", catalog)
        self.assertIn("DungeonReferenceInfo.Find(d) != null", catalog)
        self.assertIn("순간이동: 미등록 / 비용 미정", catalog)

    def test_creature_examples_are_source_only(self):
        detail = CODE.split("internal sealed class SourceRegionDetailGump", 1)[1].split("internal sealed class DungeonTravelConfirmGump", 1)[0]
        self.assertEqual(len(re.findall(r'case "[a-z]+": return', detail)), 18)
        self.assertIn("조련 85.5", detail)
        self.assertIn("드랍 보장 없음", detail)
        self.assertIn("지급 조건 미검증", detail)


if __name__ == "__main__":
    unittest.main()
