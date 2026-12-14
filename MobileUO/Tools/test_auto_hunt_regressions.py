import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CLIENT = ROOT / "MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client"


def source(relative):
    return (CLIENT / relative).read_text(encoding="utf-8-sig")


class AutoHuntSourceRegressionTests(unittest.TestCase):
    """Source-contract checks; they do not execute Unity or ServUO runtime code."""

    @classmethod
    def setUpClass(cls):
        cls.manager = source("Game/Managers/AutoHuntManager.cs")
        cls.settings = source("Configuration/AutoHuntSettings.cs")
        cls.gump = source("Game/UI/Gumps/AutoHuntGump.cs")
        cls.pet_gump = source("Game/UI/Gumps/AutoHuntPetGump.cs")
        cls.pet_snapshot = source("Game/Managers/AutoHuntPetSnapshot.cs")
        cls.spellbook = source("Game/UI/Gumps/SpellbookGump.cs")
        cls.packet_handlers = source("Network/PacketHandlers.cs")
        cls.outgoing = source("Network/OutgoingPackets.cs")
        cls.world = source("Game/World.cs")
        cls.targets = source("Game/Managers/TargetManager.cs")
        cls.actions = source("Game/GameActions.cs")
        cls.scene = source("Game/Scenes/GameScene.cs")
        cls.input = source("Game/Scenes/GameSceneInputHandler.cs")
        cls.runner = (ROOT / "MobileUO/Assets/Scripts/ClientRunner.cs").read_text(encoding="utf-8-sig")
        cls.menu = (ROOT / "MobileUO/Assets/Scripts/MenuPresenter.cs").read_text(encoding="utf-8-sig")
        cls.profile = source("Configuration/Profile.cs")

    def test_character_profile_serializes_auto_hunt_settings(self):
        self.assertIn("AutoHuntSettings AutoHunt", self.profile)
        self.assertIn("JsonSerializable(typeof(AutoHuntSettings)", self.profile)

    def test_default_radius_and_safety_thresholds(self):
        for setting in (
            "Radius { get; set; } = 10",
            "HealAtPercent { get; set; } = 50",
            "StopAtPercent { get; set; } = 30",
            "PetHealAtPercent { get; set; } = 60",
            "PetStopAtPercent { get; set; } = 25",
            "PetResumeAtPercent { get; set; } = 80",
            "ManaRestAtPercent { get; set; } = 20",
        ):
            self.assertIn(setting, self.settings)

    def test_shared_coordinator_prevents_automation_modes_colliding(self):
        coordinator = source("Game/Managers/AutomationCoordinator.cs")
        self.assertIn("AutoTraining", coordinator)
        self.assertIn("AutoGathering", coordinator)
        self.assertIn("ActiveMode != AutomationMode.None && ActiveMode != mode", coordinator)
        self.assertIn("_coordinator.TryAcquire(AutomationMode.AutoHunt)", self.manager)

    def test_state_machine_has_bounded_scan_and_pathfinding(self):
        for state in ("Searching", "Moving", "Combat", "Casting", "PetCommand", "Healing", "Resting", "Looting", "Returning", "Paused", "Stopped"):
            self.assertIn("AutoHuntState." + state, self.manager)
        self.assertIn("ScanIntervalMs = 750", self.manager)
        self.assertIn("Now + 1500", self.manager)
        self.assertIn("WalkTo(target.X, target.Y, target.Z, 1)", self.manager)
        self.assertIn("Distance(mobile.X, mobile.Y, settings.CenterX, settings.CenterY) <= settings.Radius", self.manager)

    def test_target_scan_excludes_players_followers_party_and_nonhostile(self):
        for guard in ("mobile == _world.Player", "mobile.IsHuman", "mobile.IsRenamable", "IsPartyMember(mobile.Serial)"):
            self.assertIn(guard, self.manager)
        for hostile in ("NotorietyFlag.Gray", "NotorietyFlag.Criminal", "NotorietyFlag.Murderer", "NotorietyFlag.Enemy"):
            self.assertIn(hostile, self.manager)
        self.assertNotIn("NotorietyFlag.Innocent\n", self.manager)

    def test_harmful_target_cursor_only_answers_matching_automatic_request(self):
        self.assertIn("type != _expectedTargetType", self.manager)
        self.assertIn("_awaitingTargetCursor", self.manager)
        self.assertIn("OnTargetCursorReceived(cursorType)", self.targets)
        self.assertIn("_world.TargetManager.Target(serial)", self.manager)
        self.assertIn("CanUseCursorTarget(serial, type)", self.manager)

    def test_pending_target_cursor_is_cancelled_and_blocks_duplicate_requests(self):
        self.assertIn("CancelPendingAutomaticTarget();", self.manager)
        self.assertIn("_world.TargetManager.CancelTarget();", self.manager)
        self.assertIn("if (_awaitingTargetCursor)\n            {\n                return;\n            }", self.manager)

    def test_standard_server_authoritative_actions_are_reused(self):
        for method in (
            "GameActions.Attack(_world, target.Serial)",
            "GameActions.CastSpell(spell.ID)",
            "GameActions.UseSkill(discordance)",
            "GameActions.DoubleClick(_world, bandage.Serial)",
            "GameActions.GrabItem(_world, gold.Serial, gold.Amount)",
        ):
            self.assertIn(method, self.manager)
        self.assertIn("SendAutomaticPetOrder(pet, AutoHuntPetOrder.Attack, target.Serial)", self.manager)
        self.assertIn("Socket.Send_AttackRequest(serial)", self.actions)
        self.assertIn("Socket.Send_CastSpell(index)", self.actions)
        self.assertIn("Socket.Send_UseSkill(index)", self.actions)

    def test_attacks_are_not_sent_once_per_frame(self):
        self.assertIn("_attackRequestedTarget != target.Serial", self.manager)
        self.assertIn("_attackRequestedTarget = target.Serial", self.manager)
        self.assertIn("_nextTick = tick + 200", self.manager)
        self.assertIn("_nextScan = Now + ScanIntervalMs", self.manager)

    def test_dead_current_target_is_kept_for_kill_and_corpse_processing(self):
        current_target = self.manager.split("private Mobile GetCurrentTarget()", 1)[1].split("private bool IsAttackable", 1)[0]
        self.assertIn("if (target.IsDead)", current_target)
        self.assertLess(current_target.index("if (target.IsDead)"), current_target.index("if (!IsAttackable(target))"))
        self.assertIn("_killedTargets[target.Serial]", self.manager)

    def test_healing_and_mana_paths_use_existing_inventory_and_skill_checks(self):
        self.assertIn("FindBandage()", self.manager)
        self.assertIn("Settings.UseBandages && health <= Settings.HealAtPercent", self.manager)
        self.assertIn("Settings.UsePetBandages", self.manager)
        self.assertIn("Settings.UsePetHealingSpells", self.manager)
        self.assertIn("Settings.UsePetCureSpells", self.manager)
        self.assertIn("HasMagerySpell(spellId)", self.manager)
        self.assertIn("FindSkill(\"Meditation\", \"명상\")", self.manager)
        self.assertIn("Settings.StopAtPercent", self.manager)

    def test_owned_pet_death_connection_weight_and_map_stop_paths(self):
        for guard in (
            "if (!NetClient.Socket.IsConnected)",
            "if (_world.Player.IsDead)",
            "pet.IsDead",
            "StopOnPetDeath",
            "Settings.CenterMap != _world.MapIndex",
            "_world.Player.Weight >= _world.Player.WeightMax",
        ):
            self.assertIn(guard, self.manager)

    def test_loot_requests_use_corpse_mapping_and_existing_grab_packet(self):
        self.assertIn("CorpseManager.GetCorpseObject(killedSerial)", self.manager)
        self.assertIn("item.Container == corpse.Serial && item.Graphic == 0x0EED", self.manager)
        self.assertIn("_lootRequests.Contains(item.Serial)", self.manager)
        self.assertIn("GameActions.GrabItem", self.manager)
        self.assertIn("_world.Player.AutoOpenedCorpses.Add(corpse.Serial)", self.manager)

    def test_manual_game_actions_pause_but_manager_actions_are_guarded(self):
        self.assertIn("NotifyManualInput()", self.actions)
        self.assertIn("_performingAutomaticAction", self.manager)
        self.assertIn("if (IsRunning && !_performingAutomaticAction)", self.manager)
        self.assertIn("NotifyManualInput()", self.input)
        self.assertIn("NotifyManualInput()", self.scene)
        self.assertIn("AutoHuntManager?.Pause(\"앱이 백그라운드로 전환되었습니다\")", self.runner)

    def test_menu_opens_real_gump_and_controls_call_manager(self):
        self.assertIn('autoHuntMenuEntry.text = "자동사냥"', self.menu)
        self.assertIn("button.onClick.AddListener(clientRunner.OpenAutoHunt)", self.menu)
        self.assertIn("UIManager.Add(new AutoHuntGump(world))", self.runner)
        for call in ("World.AutoHuntManager.Start()", "World.AutoHuntManager.Pause", "World.AutoHuntManager.Stop", "CycleSpell(settings)"):
            self.assertIn(call, self.gump)

    def test_running_hunt_switches_to_compact_status_with_stop_control(self):
        self.assertIn("if (active && !_wasActive)", self.gump)
        self.assertIn("_background.Height = _compactMode ? 170 : 500", self.gump)
        self.assertIn("_status.Y = 78", self.gump)
        self.assertIn("_stopButton", self.gump)

    def test_presets_are_configurations_not_skill_locks(self):
        self.assertIn("UsePrimaryAbility = preset == AutoHuntPreset.Warrior || preset == AutoHuntPreset.Hybrid", self.settings)
        self.assertIn("UseMagery = preset == AutoHuntPreset.Mage || preset == AutoHuntPreset.Hybrid", self.settings)
        self.assertIn("UsePets = preset == AutoHuntPreset.Tamer || preset == AutoHuntPreset.Hybrid", self.settings)
        self.assertIn("UseDiscordance = preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Hybrid", self.settings)
        self.assertIn("SpellDefinition.FullIndexGetSpell(Settings.SpellID)", self.manager)

    def test_target_selection_allow_list_is_persisted_and_enforced(self):
        self.assertIn("AllowedGraphics", self.settings)
        self.assertIn("AddCurrentTargetType()", self.manager)
        self.assertIn("Settings.UseAllowedGraphics && !Settings.AllowedGraphics.Contains(mobile.Graphic)", self.manager)
        self.assertIn("ButtonAllowTargetType", self.gump)
        self.assertIn("ButtonTargetFilter", self.gump)

    def test_auto_training_and_gathering_are_not_implemented_in_this_phase(self):
        self.assertFalse((CLIENT / "Game/Managers/AutoTrainingManager.cs").exists())
        self.assertFalse((CLIENT / "Game/Managers/AutoGatheringManager.cs").exists())

    def test_pet_roster_uses_a_versioned_private_extended_command(self):
        self.assertIn("SUBCOMMAND = 0x7F01", self.outgoing)
        self.assertIn("case 0x7F02", self.packet_handlers)
        self.assertIn("p.ReadUTF8(nameLength, true)", self.packet_handlers)

    def test_pet_orders_use_serial_target_requests_and_server_results(self):
        self.assertIn("SUBCOMMAND = 0x7F03", self.outgoing)
        self.assertIn("WriteUInt32BE(petSerial)", self.outgoing)
        self.assertIn("WriteUInt32BE(targetSerial)", self.outgoing)
        self.assertIn("case 0x7F04", self.packet_handlers)
        self.assertIn("ReceivePetOrderResult(petSerial, order, targetSerial, accepted)", self.packet_handlers)
        self.assertIn("Send_AutoHuntPetOrderRequest(orderCode, serial, targetSerial)", self.manager)

    def test_manual_pet_order_pauses_automation_and_requires_one_attack_target(self):
        self.assertIn("NotifyManualInput();\n            _petAttackTargets.Remove(serial);", self.manager)
        self.assertIn("if (order == AutoHuntPetOrder.Attack && selected.Length != 1)", self.manager)

    def test_pet_order_server_result_clears_rejected_attack_target_for_retry(self):
        result = self.manager.split("public void ReceivePetOrderResult", 1)[1].split("private bool SendPetOrderRequest", 1)[0]
        self.assertIn("if (!accepted)", result)
        self.assertIn("_petAttackTargets.Remove(serial)", result)
        self.assertIn("_petAttackTargets[serial] = targetSerial", result)
        self.assertIn("p.Remaining < 18", self.packet_handlers)
        self.assertIn("count > 32", self.packet_handlers)

    def test_pet_owner_is_never_guessed_from_renamable_or_notoriety(self):
        self.assertNotIn("FindOwnedPet", self.manager)
        ownership = self.manager.split("public bool IsOwnedPetSerial", 1)[1].split("public bool IsPetSelected", 1)[0]
        self.assertIn("_petRoster.Any", ownership)
        self.assertIn("pet.IsCommandable", ownership)
        self.assertNotIn("IsRenamable", ownership)

    def test_server_roster_selection_is_saved_per_character(self):
        self.assertIn("SelectedPetSerials", self.settings)
        self.assertIn("PetSelectionConfigured", self.settings)
        self.assertIn("settings.SelectedPetSerials.AddRange(_petRoster.Select(pet => pet.Serial))", self.manager)
        self.assertIn("Settings.SelectedPetSerials.Remove(serial)", self.manager)
        self.assertNotIn("AutoHuntState State", self.settings)

    def test_pet_commands_use_serial_scoped_validated_orders(self):
        self.assertIn("SendPetOrderRequest(serial, order, targetSerial)", self.manager)
        for order in ("Attack", "Follow", "Stay", "Guard", "Stop"):
            self.assertIn("AutoHuntPetOrder." + order, self.manager)
        self.assertIn('GameActions.Say("All Follow Me")', self.manager)
        self.assertIn("selected.Length != 1", self.manager)

    def test_multiple_selected_pets_receive_attack_orders_sequentially(self):
        combat = self.manager.split("private bool TryUseCombatAction", 1)[1].split("private void BeginTargetedAction", 1)[0]
        self.assertIn("foreach (KeyValuePair<AutoHuntPetSnapshot, Mobile> entry in GetSelectedPetMobiles())", combat)
        self.assertIn("SendAutomaticPetOrder(pet, AutoHuntPetOrder.Attack, target.Serial)", combat)
        self.assertNotIn('GameActions.Say("All Kill")', combat)
        self.assertIn("_petAttackTargets[serial] = targetSerial", self.manager)

    def test_server_ownership_loss_and_pet_death_stop_are_safe(self):
        self.assertIn('Stop("선택한 펫이 서버 소유 목록에서 사라졌습니다")', self.manager)
        self.assertIn("settings.SelectedPetSerials.Any(serial => previouslyKnown.Contains(serial) && !IsOwnedPetSerial(serial))", self.manager)
        self.assertIn("deadPet != null && Settings.StopOnPetDeath", self.manager)

    def test_pet_recovery_orders_danger_retreat_cure_then_lowest_health(self):
        healing = self.manager.split("private bool UpdateHealing()", 1)[1].split("private bool TryUsePetSpell", 1)[0]
        self.assertLess(healing.index("SendAutomaticPetOrder(snapshot, AutoHuntPetOrder.Stop"), healing.index("SendAutomaticPetOrder(snapshot, AutoHuntPetOrder.Follow"))
        self.assertLess(healing.index("KeyValuePair<AutoHuntPetSnapshot, Mobile> poisoned"), healing.index("KeyValuePair<AutoHuntPetSnapshot, Mobile> injured"))
        self.assertIn("OrderBy(pair => Percent(pair.Value.Hits, pair.Value.HitsMax))", healing)
        self.assertIn("Settings.PetResumeAtPercent", healing)

    def test_pet_heal_cure_and_arch_cure_use_only_known_magery_spells(self):
        for spell_id in ("11", "25", "29", "4"):
            self.assertIn(spell_id, self.manager)
        self.assertIn("spell.TargetType != TargetType.Beneficial", self.manager)
        self.assertIn("_world.Player.Mana < spell.ManaCost", self.manager)
        self.assertIn("HasMagerySpell(spellId)", self.manager)
        self.assertIn("book.HasSpell(spellId)", self.manager)
        self.assertIn("spell.Amount == spellId", self.manager)

    def test_pet_recovery_bandage_fallback_keeps_normal_target_cursor(self):
        self.assertIn("Settings.UsePetBandages && UseBandage(injured.Value", self.manager)
        self.assertIn("poisoned.Key.Name + \" 독 치료 붕대\"", self.manager)
        self.assertIn("_petBandageCureCooldown[poisoned.Key.Serial] = Now + 15000", self.manager)
        self.assertIn("_expectedTargetType = TargetType.Beneficial", self.manager)
        self.assertIn("serial == _world.Player.Serial || (Settings.UsePets && IsPetSelected(serial))", self.manager)

    def test_pet_gump_exposes_selection_health_orders_and_all_thresholds(self):
        for phrase in ("펫 관리", "공격 재개", "본체 회복", "위험 중단", "선택 펫 명령", "선택 펫 복귀", "전체 펫 귀환"):
            self.assertIn(phrase, self.pet_gump)
        for setting in ("PetHealAtPercent", "PetStopAtPercent", "PetResumeAtPercent", "HealAtPercent", "StopAtPercent"):
            self.assertIn(setting, self.pet_gump)
        self.assertIn("manager.TogglePetSelection", self.pet_gump)

    def test_pet_gump_reuses_classic_gump_and_does_not_duplicate_rows_on_refresh(self):
        self.assertIn("new ResizePic(0x0BB8)", self.pet_gump)
        self.assertIn("_petSelectButtons[row].TextLabel.Text", self.pet_gump)
        self.assertNotIn("AddButton(manager.IsPetSelected", self.pet_gump)
        self.assertIn("World.AutoHuntManager.RefreshPetRoster()", self.pet_gump)

    def test_pet_recovery_spellbook_check_preserves_magery_book_identity(self):
        self.assertIn("SpellBookType.Magery && spellID > 0", self.spellbook)
        self.assertIn("_spells[spellID - 1]", self.spellbook)
        self.assertIn("item.Graphic != 0x0EFA", self.manager)

    def test_pet_roster_caches_owner_snapshots_and_throttles_refreshes(self):
        self.assertIn("List<AutoHuntPetSnapshot> _petRoster", self.manager)
        self.assertIn("_nextPetRosterRequest = Now + 2500", self.manager)
        self.assertIn("pet.IsCommandable", self.manager)
        self.assertIn("_petRoster.Any(known => known.Serial == pet.Serial)", self.manager)
        self.assertIn("string displayName", self.manager)
        self.assertNotIn("CommandName", self.pet_snapshot)

    def test_pending_cursor_and_disconnect_clear_pet_actions(self):
        self.assertIn("_petAttackTargets.Clear()", self.manager)
        self.assertIn("_retreatingPets.Clear()", self.manager)
        self.assertIn("Pause(\"다른 대상 지정 요청이 있어 자동사냥을 일시정지했습니다\")", self.manager)

    def test_pet_spell_casts_keep_normal_spell_action_and_original_spell_resources(self):
        self.assertIn("BeginTargetedAction(TargetType.Beneficial, pet.Serial, () => GameActions.CastSpell(spell.ID))", self.manager)
        self.assertIn("GameActions.DoubleClick(_world, bandage.Serial)", self.manager)
        self.assertIn("spell.ManaCost", self.manager)


if __name__ == "__main__":
    unittest.main()
