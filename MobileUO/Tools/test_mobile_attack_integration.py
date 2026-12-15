import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CLIENT = ROOT / "MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client"

def read(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")

def client(path):
    return (CLIENT / path).read_text(encoding="utf-8-sig")

class MobileAttackChecks(unittest.TestCase):
    """Five source-contract checks, not Unity runtime tests."""

    def test_1_fixed_touch_area(self):
        joystick = read("MobileUO/Assets/Scripts/MobileJoystick.cs")
        controller = client("GameController.cs")
        for text in (joystick, controller):
            for obsolete in ("FloatingInstance", "HandleFloatingJoystick", "BeginFloating", "floatingHandled"):
                self.assertNotIn(obsolete, text)
        self.assertIn("RectangleContainsScreenPoint(background", joystick)
        self.assertIn("backgroundImage.raycastTarget = true", joystick)
        self.assertIn("ReleasePointer();", joystick)
        self.assertIn("SimulateMouse(finger.Down, finger.Up", controller)

    def test_2_attack_and_spell_guard(self):
        m = client("Game/Managers/AutoHuntManager.cs")
        manual = m.split("private bool ManualAttackable", 1)[1].split("public void Update()", 1)[0]
        for guard in ("mobile.IsDead", "mobile.IsHuman", "mobile.IsRenamable", "IsOwnedPetSerial", "IsPartyMember", "ClientViewRange"):
            self.assertIn(guard, manual)
        for guard in ("TargetType.Harmful", "CursorTarget.Object", "CanSelectSpell(spellId)", "Mana < spell.ManaCost",
                      "_manualSpellDeadline", "IsRunning || _awaitingServerSession", "PrimaryAbility == Ability.Invalid"):
            self.assertIn(guard, manual)
        self.assertIn("GameActions.CastSpell(spellId)", manual)
        self.assertIn("GameActions.Attack(_world, target.Serial)", manual)
        self.assertIn("SendPetOrderRequest(pet.Serial, AutoHuntPetOrder.Attack, target.Serial, false)", manual)

    def test_3_server_loot_protocol(self):
        m = client("Game/Managers/AutoHuntManager.cs")
        ui = client("Game/UI/Gumps/AutoHuntGump.cs")
        self.assertIn("Send_AutoHuntSessionRequest(5", m)
        self.assertIn("if (operation == 5)", m)
        self.assertIn("if (operation == 4)", m)
        self.assertNotIn("UpdateLoot();", m)
        self.assertNotIn("ButtonLootSettings", ui)
        self.assertNotIn("ButtonLootGold", ui)

    def test_4_hud_and_profile(self):
        scene = client("Game/Scenes/GameScene.cs")
        gump = client("Game/UI/Gumps/AutoHuntSpellPickerGump.cs")
        profile = client("Configuration/Profile.cs")
        manager = client("Configuration/ProfileManager.cs")
        self.assertIn("new MobileAttackGump(_world)", scene)
        self.assertIn("RequireReleaseInside = true", gump)
        self.assertIn("MobileQuickSlotsGump.Slots[slot]", gump)
        self.assertIn("public int MobileAttackMode", profile)
        self.assertIn("profile.MobileAttackMode", manager)
        self.assertIn("SaveAutomationSettingsIfChanged(immediate: true)", gump)

    def test_5_apk_update_and_resume(self):
        apk = read("MobileUO/Assets/Scripts/ApkUpdateGate.cs")
        boot = read("MobileUO/Assets/Scripts/States/BootState.cs")
        for guard in ("latest/download/update.json", "PartialPath", "Content-Range", "SHA256.Create()", "verifyArchive", "requestInstall"):
            self.assertIn(guard, apk)
        self.assertIn("ApkUpdateGate.Begin(ContinueBoot)", boot)

if __name__ == "__main__":
    unittest.main()
