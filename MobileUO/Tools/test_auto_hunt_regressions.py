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
            "GameActions.Say(\"All Kill\")",
            "GameActions.GrabItem(_world, gold.Serial, gold.Amount)",
        ):
            self.assertIn(method, self.manager)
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
        self.assertIn("Settings.UseBandages && petHealth <= Settings.PetHealAtPercent", self.manager)
        self.assertIn("FindSkill(\"Meditation\", \"명상\")", self.manager)
        self.assertIn("Settings.StopAtPercent", self.manager)

    def test_owned_pet_death_connection_weight_and_map_stop_paths(self):
        for guard in (
            "if (!NetClient.Socket.IsConnected)",
            "if (_world.Player.IsDead)",
            "activePet.IsDead",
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


if __name__ == "__main__":
    unittest.main()
