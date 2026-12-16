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
        cls.bard_gump = source("Game/UI/Gumps/AutoHuntBardGump.cs")
        cls.priority_gump = source("Game/UI/Gumps/AutoHuntPriorityGump.cs")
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
        cls.topbar = source("Game/UI/Gumps/TopBarGump.cs")
        cls.spell_picker = source("Game/UI/Gumps/AutoHuntSpellPickerGump.cs")
        cls.skill_picker = source("Game/UI/Gumps/AutoHuntSkillPickerGump.cs")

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
        self.assertIn("WalkTo(target.X, target.Y, target.Z, combatRange, true, Settings.CenterX, Settings.CenterY, Settings.Radius)", self.manager)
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
            "GameActions.UseSkill(_pendingBardSkillIndex)",
            "GameActions.DoubleClick(_world, bandage.Serial)",
            "GameActions.GrabItem(_world, loot.Serial, loot.Amount, backpack.Serial)",
        ):
            self.assertIn(method, self.manager)
        self.assertIn("SendAutomaticPetOrder(pet, AutoHuntPetOrder.Attack, target.Serial)", self.manager)
        self.assertIn("Socket.Send_AttackRequest(serial)", self.actions)
        self.assertIn("Socket.Send_CastSpell(index)", self.actions)
        self.assertIn("Socket.Send_UseSkill(index)", self.actions)

    def test_attacks_are_not_sent_once_per_frame(self):
        self.assertIn("_attackRequestedTarget == target.Serial", self.manager)
        self.assertIn("Now < _nextBasicAttackRequest", self.manager)
        self.assertIn("_nextBasicAttackRequest = Now + 3500;", self.manager)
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
        self.assertIn("HasKnownSpell(spellId)", self.manager)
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

    def test_auto_hunt_delegates_loot_to_server_without_client_grab(self):
        self.assertIn("Send_AutoHuntSessionRequest(5", self.manager)
        self.assertIn("if (operation == 5)", self.manager)
        self.assertNotIn("UpdateLoot();", self.manager)
        self.assertNotIn("new AutoHuntLootGump", self.gump)
        self.assertNotIn("ButtonLootGold", self.gump)
        self.assertNotIn("ButtonLootSettings", self.gump)
        self.assertIn("if (State == AutoHuntState.Looting)", self.manager)
        self.assertIn("if (Now < _serverLootUntil)", self.manager)
        self.assertIn("_serverLootUntil = Now + 3000;", self.manager)

    def test_manual_game_actions_pause_but_manager_actions_are_guarded(self):
        self.assertIn("NotifyManualInput()", self.actions)
        self.assertIn("_performingAutomaticAction", self.manager)
        manual = self.manager.split("public void NotifyManualInput()", 1)[1].split("private void EndServerSession()", 1)[0]
        self.assertIn("if (_performingAutomaticAction) return;", manual)
        self.assertIn("if (IsRunning)", manual)
        self.assertIn("Pause(", manual)
        self.assertIn("NotifyManualInput()", self.input)
        self.assertIn("NotifyManualInput()", self.scene)
        self.assertIn("AutoHuntManager?.Pause(\"앱이 백그라운드로 전환되었습니다\")", self.runner)

    def test_menu_opens_real_gump_and_controls_call_manager(self):
        self.assertIn("Buttons.AutoHunt", self.topbar)
        self.assertIn("new AutoHuntGump(World)", self.topbar)
        self.assertIn("public void OpenAutoHunt()", self.runner)
        self.assertIn("UIManager.Add(new AutoHuntGump(world))", self.runner)
        for call in ("World.AutoHuntManager.Start()", "World.AutoHuntManager.Pause", "World.AutoHuntManager.Stop", "new AutoHuntSpellPickerGump(World, null, 0, false)"):
            self.assertIn(call, self.gump)

    def test_running_hunt_switches_to_compact_status_with_stop_control(self):
        self.assertIn("if (active && !_wasActive)", self.gump)
        self.assertIn("_background.Height = Height = _compactMode ? 200 : 340", self.gump)
        self.assertIn("_status.Y = 76", self.gump)
        self.assertIn("_stopButton", self.gump)

    def test_presets_are_configurations_not_skill_locks(self):
        self.assertIn("UsePrimaryAbility = preset == AutoHuntPreset.Warrior || preset == AutoHuntPreset.Archer || preset == AutoHuntPreset.Hybrid", self.settings)
        self.assertIn("UseMagery = preset == AutoHuntPreset.Mage || preset == AutoHuntPreset.Hybrid", self.settings)
        self.assertIn("UsePets = preset == AutoHuntPreset.Tamer || preset == AutoHuntPreset.Hybrid", self.settings)
        self.assertIn("UseDiscordance = preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Hybrid", self.settings)
        self.assertIn("SpellDefinition.FullIndexGetSpell(spellId)", self.manager)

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
        order = self.manager.split("private void SendPetOrderNow", 1)[1].split("public void ReceivePetOrderResult", 1)[0]
        self.assertLess(order.index("NotifyManualInput();"), order.index("_petAttackTargets.Remove(serial);"))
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
        self.assertIn("settings.SelectedPetSerials.AddRange(_petRoster.Where(pet => !pet.IsDead).Select(pet => pet.Serial))", self.manager)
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

    def test_combat_chase_and_retreat_request_run_before_first_step(self):
        pathfinder = source("Game/Pathfinder.cs")
        player = source("Game/GameObjects/PlayerMobile.cs")
        self.assertIn("WalkTo(target.X, target.Y, target.Z, combatRange, true, Settings.CenterX, Settings.CenterY, Settings.Radius)", self.manager)
        self.assertIn("WalkTo(x, y, _world.Player.Z, 0, true, Settings.CenterX, Settings.CenterY, Settings.Radius)", self.manager)
        self.assertIn("return WalkTo(x, y, z, distance, false);", pathfinder)
        method = pathfinder[pathfinder.index("public bool WalkTo(int x, int y, int z, int distance, bool run)"):pathfinder.index("public void ProcessAutoWalk()")]
        self.assertLess(method.index("StopAutoWalk();"), method.index("_run = run;"))
        self.assertLess(method.index("_run = run;"), method.index("ProcessAutoWalk();"))
        self.assertIn("_world.Player.Walk((Direction) p.Direction, _run)", pathfinder)
        self.assertIn("SpeedMode >= CharacterSpeedType.CantRun", player)
        self.assertIn("Stamina <= 1", player)

    def test_patrol_waits_for_healing_or_meditation_recovery(self):
        condition = "if ((State == AutoHuntState.Healing || State == AutoHuntState.Resting) && Now < _nextAction)"
        self.assertIn(condition, self.manager)
        pos = self.manager.index(condition)
        self.assertLess(pos, self.manager.index("if (UpdateHealing())", pos))
        self.assertIn("_world.Player.Pathfinder.StopAutoWalk();", self.manager[pos:pos + 350])
        self.assertIn("_patrolActive = false;", self.manager[pos:pos + 350])

    def test_idle_patrol_stays_centered_and_interrupts_for_combat(self):
        pathfinder = source("Game/Pathfinder.cs")
        self.assertIn("SetCenterToPlayer();", self.manager)
        self.assertIn("if (_patrolActive) _world.Player.Pathfinder.StopAutoWalk();", self.manager)
        self.assertIn("UpdatePatrol();", self.manager)
        self.assertIn("Settings.CenterX + PatrolX[index] * reach", self.manager)
        self.assertIn("Settings.CenterY + PatrolY[index] * reach", self.manager)
        self.assertIn("_patrolIndex = (_patrolIndex + 1) % (PatrolX.Length * 2)", self.manager)
        self.assertIn("Settings.CenterX, Settings.CenterY, radius))", self.manager)
        self.assertIn("now - _patrolProgressAt < 5000", self.manager)
        self.assertIn("Math.Max(Math.Abs(x - _routeCenterX), Math.Abs(y - _routeCenterY)) > _routeRadius", pathfinder)
        self.assertIn("_routeRadius = -1;", pathfinder)

    def test_fleeing_monster_cancels_retreat_and_refreshes_pursuit(self):
        self.assertIn("if (_retreatMoveUntil != 0)", self.manager)
        self.assertIn("_approachPlayerX != _world.Player.X || _approachPlayerY != _world.Player.Y", self.manager)
        self.assertIn("goalChanged || !_world.Player.Pathfinder.AutoWalking", self.manager)
        self.assertIn("_approachPathFailures >= 3", self.manager)
        self.assertIn("_nextPathAttempt = Now + 750", self.manager)
        self.assertIn("if (target == null && (previousTarget != 0 || _approachTarget != 0 || _retreatMoveUntil != 0))", self.manager)
        self.assertIn("UpdatePatrol();", self.manager)
        self.assertIn('Stop("서버 승인 사냥 반경을 벗어났습니다")', self.manager)

    def test_pet_recovery_orders_danger_retreat_cure_then_lowest_health(self):
        healing = self.manager.split("private bool UpdateHealing()", 1)[1].split("private bool TryUsePetSpell", 1)[0]
        self.assertIn("EnsurePetRetreat(snapshot, pet)", healing)
        self.assertIn("AutoHuntPetOrder.Retreat", self.manager)
        self.assertLess(healing.index("KeyValuePair<AutoHuntPetSnapshot, Mobile> poisoned"), healing.index("KeyValuePair<AutoHuntPetSnapshot, Mobile> injured"))
        self.assertIn("OrderBy(pair => Percent(pair.Value.Hits, pair.Value.HitsMax))", healing)
        self.assertIn("Settings.PetResumeAtPercent", healing)

    def test_pet_heal_cure_and_arch_cure_use_only_known_magery_spells(self):
        for spell_id in ("11", "25", "29", "4"):
            self.assertIn(spell_id, self.manager)
        self.assertIn("spell.TargetType != TargetType.Beneficial", self.manager)
        self.assertIn("_world.Player.Mana < spell.ManaCost", self.manager)
        self.assertIn("HasKnownSpell(spellId)", self.manager)
        self.assertIn("book.HasSpell(spellId)", self.manager)
        self.assertIn("spell.Amount == spellSlot", self.manager)

    def test_pet_recovery_bandage_fallback_keeps_normal_target_cursor(self):
        self.assertIn("Settings.UsePetBandages && UseBandage(injured.Value", self.manager)
        self.assertIn("poisoned.Key.Name + \" 독 치료 붕대\"", self.manager)
        self.assertIn("_petBandageCureCooldown[poisoned.Key.Serial] = Now + 15000", self.manager)
        self.assertIn("_expectedTargetType = TargetType.Beneficial", self.manager)
        self.assertIn("serial == _world.Player.Serial || (Settings.UsePets && IsPetSelected(serial))", self.manager)

    def test_pet_gump_exposes_selection_health_orders_and_all_thresholds(self):
        for phrase in ("펫 관리", "재개 −", "재개 +", "본체 회복", "본체 위험", "선택 펫 명령", "선택 펫 복귀", "전체 펫 귀환"):
            self.assertIn(phrase, self.pet_gump)
        for setting in ("PetHealAtPercent", "PetStopAtPercent", "PetResumeAtPercent", "HealAtPercent", "StopAtPercent"):
            self.assertIn(setting, self.pet_gump)
        self.assertIn("manager.TogglePetSelection", self.pet_gump)

    def test_pet_gump_reuses_classic_gump_and_does_not_duplicate_rows_on_refresh(self):
        self.assertIn("new ResizePic(0x0BB8)", self.pet_gump)
        self.assertIn("SetText(_petSelectButtons[row].TextLabel,", self.pet_gump)
        self.assertNotIn("AddButton(manager.IsPetSelected", self.pet_gump)
        self.assertIn("World.AutoHuntManager.RefreshPetRoster()", self.pet_gump)

    def test_pet_recovery_spellbook_check_preserves_magery_book_identity(self):
        self.assertIn("if (_spellBookType == SpellBookType.Magery)", self.spellbook)
        self.assertIn("int index = spellID - offset;", self.spellbook)
        self.assertIn("index > 0 && index <= _spells.Length && _spells[index - 1]", self.spellbook)
        self.assertIn("bookGraphic = 0x0EFA", self.manager)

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

    def test_retreat_waits_for_server_ack_and_actual_position_with_bounded_retries(self):
        self.assertIn("if (order == 6 && IsRunning && _retreatingPets.TryGetValue", self.manager)
        self.assertIn("retreat.CommandAccepted = accepted", self.manager)
        self.assertIn("Distance(pet.X, pet.Y, _world.Player.X, _world.Player.Y) <= 3", self.manager)
        self.assertIn("progress.Attempts < 3", self.manager)
        self.assertIn("복귀가 확인되지 않아 자동사냥을 안전 중단했습니다", self.manager)

    def test_danger_retreat_pet_keeps_healing_until_resume_threshold(self):
        healing = self.manager.split("private bool UpdateHealing()", 1)[1].split("private bool TryUsePetSpell", 1)[0]
        self.assertIn("Percent(pair.Value.Hits, pair.Value.HitsMax) < Settings.PetResumeAtPercent", healing)
        self.assertIn("progress.CommandAccepted && progress.Arrived && petHealth >= Settings.PetResumeAtPercent", healing)
        self.assertIn("!entry.Value.IsPoisoned && !entry.Key.IsPoisoned", healing)

    def test_pet_attack_target_is_committed_only_after_server_accepts(self):
        send_method = self.manager.split("private bool SendPetOrderRequest", 1)[1].split("public void SendSelectedPetOrder", 1)[0]
        result_method = self.manager.split("public void ReceivePetOrderResult", 1)[1].split("private bool SendPetOrderRequest", 1)[0]
        self.assertNotIn("_petAttackTargets[serial] = targetSerial", send_method)
        self.assertIn("_petAttackTargets[serial] = targetSerial", result_method)

    def test_bard_and_instrument_server_protocol_handlers_are_connected(self):
        for text in ("0x7F05", "0x7F07", "Send_AutoHuntBardStatusRequest", "Send_AutoHuntInstrumentSelectRequest"):
            self.assertIn(text, self.outgoing)
        for text in ("0x7F06", "0x7F08", "ReadAutoHuntBardStatus", "ReadAutoHuntInstrumentResult"):
            self.assertIn(text, self.packet_handlers)
        self.assertIn("ReceiveBardStatus(serial", self.packet_handlers)
        self.assertIn("ReceiveInstrumentSelectionResult(serial, accepted)", self.packet_handlers)

    def test_server_qualified_mastery_and_attacker_target_protocols_are_connected(self):
        for text in ("0x7F09", "0x7F0B", "Send_AutoHuntAggressorRequest", "Send_AutoHuntMasteryStatusRequest"):
            self.assertIn(text, self.outgoing)
        for text in ("0x7F0A", "0x7F0C", "ReadAutoHuntAggressors", "ReadAutoHuntMasteryStatus"):
            self.assertIn(text, self.packet_handlers)
        self.assertIn("ReceiveIncomingAttackers(serials)", self.packet_handlers)
        self.assertIn("ReceiveMasteryStatus(spellID", self.packet_handlers)
        self.assertIn("_incomingAttackerSerials", self.manager)

    def test_monster_slayer_instrument_uses_server_slayers_and_real_selected_item(self):
        self.assertIn("UseSlayerInstrumentByTarget", self.settings)
        self.assertIn("몬스터별 슬레이어 악기", self.bard_gump)
        self.assertIn("Send_AutoHuntSlayerInstrumentRequest", self.manager)
        self.assertIn("ReceiveSlayerInstrumentSelectionResult", self.packet_handlers)

    def test_failed_instrument_selection_fallback_excludes_the_rejected_item(self):
        self.assertIn("TrySendBackupInstrument(_pendingInstrumentSerial)", self.manager)
        self.assertIn("GetAvailableInstruments().FirstOrDefault(item => item.Serial != excludedInstrumentSerial)", self.manager)
        self.assertIn("0x7F0D", self.outgoing)
        self.assertIn("0x7F0E", self.packet_handlers)

    def test_priority_actions_can_be_added_removed_and_select_valid_targets_and_spells(self):
        for text in ("AddNextAction", "RestoreDefaultActionPriority", "TargetSelection", "SpellID"):
            self.assertIn(text, self.settings)
        for text in ("행동 추가", "삭제", "대상 유형 변경", "주문 선택 변경"):
            self.assertIn(text, self.priority_gump)
        for text in ("CycleActionTarget", "CycleActionSpell", "ResolveActionTarget", "IncomingAttacker", "LowestHealthPet", "PoisonedPet"):
            self.assertIn(text, self.manager)

    def test_meditation_runs_only_when_safe_and_is_ordered_after_combat_actions(self):
        self.assertNotIn('"명상으로 마나 회복"', self.manager)
        self.assertIn("TryUseMeditationPriority()", self.manager)
        self.assertIn("CountNearbyAttackers() > 0", self.manager)
        self.assertIn("_incomingAttackerSerials.Any", self.manager)

    def test_mastery_candidates_include_active_neutral_spells_but_exclude_passive_page(self):
        self.assertIn("spell.TargetType == TargetType.Neutral", self.manager)
        self.assertIn("SpellsMastery.SpellbookIndices[5]", self.manager)
        self.assertIn("RequireFreshMasteryStatus((uint)masterySpellId)", self.manager)
        self.assertIn("masteryStatus.Active", self.manager)

    def test_bard_skills_wait_for_server_target_stages_and_results(self):
        for skill in ("Discordance", "Peacemaking", "Provocation"):
            self.assertIn('FindSkill("' + skill + '"', self.manager)
        for phase in ("ProvocationFirst", "ProvocationSecond", "ProvocationResult"):
            self.assertIn("AutoHuntBardAction." + phase, self.manager)
        for cliloc in ("1049539", "1049532", "500615", "501602"):
            self.assertIn("cliloc == " + cliloc, self.manager)
        self.assertIn("world.AutoHuntManager?.ReceiveCliloc(serial, (int)cliloc)", self.packet_handlers)

    def test_bard_gump_exposes_enabled_skills_and_real_instrument_selection(self):
        for phrase in ("불협화음", "진정", "도발", "마스터리 선택", "기본 악기 선택", "예비 악기 선택"):
            self.assertIn(phrase, self.bard_gump)
        self.assertIn("Send_AutoHuntInstrumentSelectRequest", self.manager)
        self.assertIn("item.RootContainer == backpack.Serial", self.manager)

    def test_mastery_cast_requires_a_learned_mastery_book_entry(self):
        self.assertIn("HasMasterySpell(masterySpellId)", self.manager)
        self.assertIn("item.Graphic != 0x225A && item.Graphic != 0x225B", self.manager)
        self.assertIn("GameActions.CastSpell(spell.ID)", self.manager)
        self.assertIn("if (_spellBookType == SpellBookType.Mastery)", self.spellbook)

    def test_action_priority_list_is_saved_edited_and_drives_supported_actions(self):
        self.assertIn("List<AutoHuntActionPriority> ActionPriority", self.settings)
        self.assertIn("foreach (AutoHuntActionPriority rule in Settings.ActionPriority)", self.manager)
        self.assertIn("settings.ActionPriority.RemoveAt(index)", self.priority_gump)
        self.assertIn("SkipIfEffectActive", self.priority_gump)
        self.assertIn("RetryOnFailure", self.priority_gump)
        for action in ("Discordance", "PeacemakingSingle", "PeacemakingArea", "Provocation", "Mastery", "PetAttack", "AttackSpell", "WeaponAbility"):
            self.assertIn("AutoHuntActionId." + action, self.manager)

    def test_localized_skill_results_reach_automatic_action_state(self):
        self.assertIn("ReceiveCliloc(serial, (int)cliloc)", self.packet_handlers)
        self.assertIn("status.DiscordanceActive", self.manager)
        self.assertIn("status.Pacified", self.manager)
        self.assertIn("cliloc == 1049539", self.manager)
        self.assertIn("cliloc == 1049532", self.manager)


    def test_automatic_pet_orders_wait_for_server_session_and_use_session_token(self):
        self.assertIn("Send_AutoHuntSessionRequest(5", self.manager)
        self.assertIn("ReceiveServerSessionResult", self.manager)
        self.assertIn("_serverSessionDeadline", self.manager)
        self.assertIn("Send_AutoHuntSessionRequest(2", self.manager)
        self.assertIn("Send_AutoHuntSessionRequest(3", self.manager)
        auto_order = self.manager.split("private bool SendAutomaticPetOrder", 1)[1].split("private bool EnsurePetRetreat", 1)[0]
        self.assertIn("SendPetOrderRequest(snapshot.Serial, order, targetSerial, true)", auto_order)
        self.assertIn("Send_AutoHuntSessionPetOrderRequest(_serverSessionToken", self.manager)
        self.assertIn("ReadAutoHuntSessionResult", self.packet_handlers)
        self.assertIn("0x7F0F", self.outgoing)
        self.assertIn("0x7F11", self.outgoing)

    def test_spell_picker_lists_real_book_icons_and_all_registerable_known_spells(self):
        self.assertIn("spell.GumpIconID", self.spell_picker)
        self.assertIn("CanSelectSpell(spellId)", self.spell_picker)
        self.assertIn("settings.AddSpellAction(spell.ID, target)", self.spell_picker)
        self.assertIn("ActionPriority.Count >= MaxActionPriorityCount", self.settings)

    def test_trained_clickable_skills_register_and_use_native_server_skill_action(self):
        self.assertIn("skill.IsClickable && skill.BaseFixed > 0", self.skill_picker)
        self.assertIn("settings.AddRegisteredSkillAction(skillId)", self.skill_picker)
        self.assertIn("settings.SetRegisteredSkillAction(_ruleId, skillId)", self.skill_picker)
        self.assertIn("GameActions.UseSkill(skill.Index)", self.manager)
        self.assertIn("AutoHuntActionId.RegisteredSkill", self.manager)
        self.assertIn('return rule.Action + ":skill:" + rule.SkillIndex;', self.manager)
        self.assertIn("CancelPendingRegisteredSkillTarget()", self.manager)
        self.assertIn("아이템·지면 대상은 안전상 자동 지정하지 않습니다", self.skill_picker)

if __name__ == "__main__":
    unittest.main()
