import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CLIENT = ROOT / "MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client"


def read(relative):
    return (CLIENT / relative).read_text(encoding="utf-8-sig")


class AutoHunt44SourceChecks(unittest.TestCase):
    """Static source checks only; these do not emulate Unity, the client, or ServUO."""

    @classmethod
    def setUpClass(cls):
        cls.manager = read("Game/Managers/AutoHuntManager.cs")
        cls.settings = read("Configuration/AutoHuntSettings.cs")
        cls.main_gump = read("Game/UI/Gumps/AutoHuntGump.cs")
        cls.loot_gump = read("Game/UI/Gumps/AutoHuntLootGump.cs")
        cls.opl = read("Game/Managers/ObjectPropertiesListManager.cs")
        cls.packets = read("Network/PacketHandlers.cs")
        cls.actions = read("Game/GameActions.cs")

    def test_melee_and_ranged_are_independent_and_bad_knife_ids_are_not_ranged(self):
        self.assertIn("UseMeleeAttack", self.settings)
        self.assertIn("UseRangedAttack", self.settings)
        self.assertIn("ButtonMeleeAttack", self.main_gump)
        self.assertIn("ButtonRangedAttack", self.main_gump)
        ranged = self.manager.split("private static bool IsRangedWeaponGraphic", 1)[1].split("private bool TryRetreatFromTarget", 1)[0]
        self.assertIn("0x13FC", ranged)
        self.assertIn("0x13FD", ranged)
        self.assertNotIn("0x0F51", ranged)
        self.assertNotIn("0x0F52", ranged)

    def test_existing_saved_preset_and_action_enum_numbers_are_preserved(self):
        for value in ("Warrior = 0", "Mage = 1", "Tamer = 2", "Bard = 3", "Hybrid = 4", "Archer = 5"):
            self.assertIn(value, self.settings)
        for value in ("WeaponAbility = 7", "Meditation = 8", "WeaponSecondaryAbility = 9"):
            self.assertIn(value, self.settings)

    def test_basic_attack_is_optional_and_follows_configured_actions(self):
        start = self.manager.index("if (TryUseCombatAction(target))")
        combat = self.manager[start:].split("private bool CanUseBasicAttack", 1)[0]
        self.assertIn("if (!CanUseBasicAttack())", combat)
        self.assertIn('"일반 공격 사용 안 함"', combat)
        self.assertIn("GameActions.Attack(_world, target.Serial)", combat)
        self.assertLess(self.manager.index("if (TryUseCombatAction(target))"), self.manager.index("GameActions.Attack(_world, target.Serial)"))
        self.assertIn("AutoHuntPreset.Tamer", self.settings)
        self.assertIn("AutoHuntPreset.Bard", self.settings)

    def test_attack_spell_priority_uses_school_aware_spellbook_ownership(self):
        for book in ("0x0EFA", "0x2253", "0x2252", "0x238C", "0x23A0", "0x2D50", "0x2D9D", "0x225A"):
            self.assertIn(book, self.manager)
        self.assertIn("HasKnownSpell(spellId)", self.manager)
        self.assertIn("SpellDefinition.FullIndexGetSpell(candidate)", self.manager)
        self.assertIn("rule.Action + \":spell:\" + spellId", self.manager)

    def test_duplicate_spell_rules_share_the_spell_cooldown_key(self):
        self.assertIn("rule.Action + \":spell:\" + spellId", self.manager)
        self.assertIn("SetActionCooldown(rule)", self.manager)

    def test_loot_requests_use_native_lift_and_wait_for_container_change(self):
        loot = self.manager.split("private void UpdateLoot()", 1)[1].split("private bool IsLootEnabled()", 1)[0]
        self.assertIn("corpse.Opened", loot)
        self.assertIn("GameActions.DoubleClick(_world, corpse.Serial)", loot)
        self.assertIn("GameActions.GrabItem(_world, loot.Serial, loot.Amount)", loot)
        self.assertIn("ProcessPendingLoot(now)", loot)
        self.assertIn("item.RootContainer == _world.Player.Serial", self.manager)
        self.assertNotIn("new Item(", self.manager)

    def test_pending_loot_is_retried_once_and_then_suppressed(self):
        pending = self.manager.split("private void ProcessPendingLoot", 1)[1].split("private bool ShouldLootItem", 1)[0]
        self.assertIn("entry.Value.Attempts >= 2", pending)
        self.assertIn("_failedLoot.Add(entry.Key)", pending)

    def test_categories_and_properties_are_identified_by_graphic_and_cliloc(self):
        self.assertIn("        Artifacts,", self.settings)  # retained as a reserved value, not guessed from names
        for category in ("PowerScrolls", "MasteryBooks", "MagicWeapons", "MagicArmor", "ImbuingMaterials", "Leather", "OreAndIngots"):
            self.assertIn("AutoHuntLootCategory." + category, self.settings + self.manager)
        self.assertIn("AddRaw(serial, rawProperties)", self.packets)
        self.assertIn("TryGetRaw", self.opl)
        self.assertIn("EnsureRawItemProperties(item)", self.manager)
        self.assertIn("_nextAnyPropertyRequest", self.manager)
        self.assertIn("graphic >= 0x2DB1 && graphic <= 0x2DB3", self.manager)
        self.assertIn("AlwaysLootGraphics", self.settings)
        self.assertIn("NeverLootGraphics", self.settings)

    def test_attribute_filters_support_any_all_and_at_least(self):
        self.assertIn("        Any,\n        All,\n        AtLeast", self.settings)
        self.assertIn("MinimumMagicPropertyCount", self.manager)
        self.assertIn("AttributeCliloc", self.manager)
        self.assertIn("행운", self.loot_gump)

    def test_corpse_tools_use_server_targeting_and_wait_for_world_change(self):
        self.assertIn("GameActions.DoubleClick(_world, tool.Serial)", self.manager)
        self.assertIn("_world.TargetManager.Target(targetSerial)", self.manager)
        self.assertIn("HandleToolTargetCursor", self.manager)
        self.assertIn("ProcessPendingToolResult(now)", self.manager)
        self.assertIn("_awaitingToolResult", self.manager)
        self.assertIn("IsRawHides(hides.Graphic)", self.manager)
        self.assertIn("ClearPendingToolAction()", self.manager)

    def test_loot_gump_exposes_categories_thresholds_and_safety_limits(self):
        for label in ("골드", "파워스크롤", "마스터리 교본", "임뷰잉 재료", "시체 채집", "원피 가공", "무게 기준", "가방 수량", "획득 기록"):
            self.assertIn(label, self.loot_gump + self.main_gump)
        self.assertIn("category != AutoHuntLootCategory.Artifacts", self.loot_gump)
        self.assertIn("아티팩트는 아래 그래픽 ID로 직접 지정하세요", self.loot_gump)
        self.assertIn("MaximumLootWeightPercent", self.settings)
        self.assertIn("MaximumLootItemCount", self.settings)
        self.assertIn("LootConditionMode", self.settings)
        self.assertIn("GetLastTargetLootGraphicText", self.manager)

    def test_status_contains_only_server_confirmed_loot_counts(self):
        status = self.manager.split("public string GetStatusText()", 1)[1].split("public void Update()", 1)[0]
        for value in ("_itemsCollected", "_goldCollected", "_leatherCollected", "_imbuingMaterialsCollected", "weight", "_lastReason"):
            self.assertIn(value, status)
        self.assertIn("_lootHistory.Insert(0", self.manager)
        self.assertIn("item.RootContainer == _world.Player.Serial", self.manager)

    def test_server_result_counters_only_advance_after_item_changes(self):
        pending = self.manager.split("private void ProcessPendingLoot", 1)[1].split("private bool ShouldLootItem", 1)[0]
        self.assertIn("_itemsCollected++", pending)
        self.assertIn("item.RootContainer == _world.Player.Serial", pending)
        self.assertIn("_leatherCollected", pending)
        self.assertIn("_imbuingMaterialsCollected", pending)

    def test_loot_enumeration_is_limited_to_corpse_and_player_containers(self):
        self.assertIn("GetDirectContents(corpse).FirstOrDefault", self.manager)
        self.assertIn("GetContainerItemAmount(backpack", self.manager)
        self.assertNotIn("_world.Items.Values.FirstOrDefault(item => item.Container == corpse.Serial", self.manager)

    def test_gold_total_counts_only_confirmed_loot_not_unrelated_wallet_changes(self):
        self.assertNotIn("_lastGoldAmount", self.manager)
        pending = self.manager.split("private void ProcessPendingLoot", 1)[1].split("private bool ShouldLootItem", 1)[0]
        self.assertIn("if (entry.Value.Graphic == 0x0EED) _goldCollected += movedAmount", pending)

    def test_corpse_open_retries_reset_when_switching_corpse(self):
        loot = self.manager.split("private void UpdateLoot()", 1)[1].split("private bool IsLootEnabled()", 1)[0]
        self.assertIn("if (_openedCorpseSerial != corpse.Serial)", loot)
        self.assertIn("_corpseOpenAttempts = 0", loot)

    def test_tool_result_accepts_confirmed_stack_amount_increase(self):
        pending = self.manager.split("private void ProcessPendingToolResult", 1)[1].split("private void RegisterToolAttemptFailure", 1)[0]
        self.assertIn("HasToolOutputChanged", pending)
        self.assertIn("item.Amount > previousAmount", self.manager)

    def test_tool_actions_stop_on_manual_pause_and_do_not_run_unbounded(self):
        self.assertIn("CancelPendingAutomaticTarget();\n            ClearPendingTarget();\n            ClearPendingToolAction();", self.manager)
        self.assertIn("attempts >= 2", self.manager)
        self.assertIn("_toolResultDeadline", self.manager)

    def test_property_packet_preserves_original_cliloc_ids_and_arguments(self):
        self.assertIn("new RawItemProperty(cliloc, argument)", self.packets)
        self.assertIn("public int ClilocId", self.opl)
        self.assertIn("public string Arguments", self.opl)


if __name__ == "__main__":
    unittest.main()
