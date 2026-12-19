import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
CONTROL_SOURCE = (
    ROOT
    / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Controls/Control.cs"
)
PACKET_SOURCE = (
    ROOT
    / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Network/PacketHandlers.cs"
)
MENU_SOURCE = ROOT / "Assets/Scripts/MenuPresenter.cs"
CLIENT_RUNNER_SOURCE = ROOT / "Assets/Scripts/ClientRunner.cs"
GAME_CONTROLLER_SOURCE = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/GameController.cs"
LOGIN_SCENE_SOURCE = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/Scenes/LoginScene.cs"
UI_MANAGER_SOURCE = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/Managers/UIManager.cs"
PACKET_HANDLER_SOURCE = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Network/PacketHandlers.cs"
TCP_SOCKET_SOURCE = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Network/Socket/TcpSocketWrapper.cs"


class MobileControlRegressionTests(unittest.TestCase):
    def test_floating_spell_shortcut_has_visible_mobile_close_button(self):
        source = (
            ROOT
            / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps/UseSpellButtonGump.cs"
        ).read_text(encoding="utf-8-sig")
        self.assertIn("protected override bool HasExplicitCloseButton => false;", source)
        self.assertIn("CanCloseWithRightClick = true;", source)
        self.assertIn("internal void DeleteMobileShortcut()", source)

    def test_clear_preserves_mobile_close_button_child(self):
        source = CONTROL_SOURCE.read_text(encoding="utf-8")
        start = source.index("public virtual void Clear()")
        end = source.index("public T[] GetControls", start)
        clear_method = source[start:end]

        self.assertIn("foreach (Control c in Children)", clear_method)
        self.assertIn("if (c.IsMobileCloseButton())", clear_method)
        self.assertNotIn("if (IsMobileCloseButton())", clear_method)

    def test_reopening_a_map_closes_the_old_gump_for_that_item(self):
        source = PACKET_SOURCE.read_text(encoding="utf-8")
        start = source.index("private static void DisplayMap(")
        end = source.index("private static void OpenBook(", start)
        display_map = source[start:end]

        self.assertIn("UIManager.GetGump<MapGump>(serial)?.Dispose();", display_map)
        self.assertLess(
            display_map.index("UIManager.GetGump<MapGump>(serial)?.Dispose();"),
            display_map.index("MapGump gump = new MapGump"),
        )

    def test_mobile_travel_menu_sends_server_command_only_in_game(self):
        menu = MENU_SOURCE.read_text(encoding="utf-8")
        runner = CLIENT_RUNNER_SOURCE.read_text(encoding="utf-8")

        topbar = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps/TopBarGump.cs").read_text(encoding="utf-8-sig")
        self.assertIn('"마을·던전",', topbar)
        self.assertIn('ToggleServerMenu(Buttons.Travel, "[DungeonTravel"', topbar)
        self.assertIn("if (!World.InGame || !ClassicUO.Network.NetClient.Socket.IsConnected) return;", topbar)
        self.assertIn("GameActions.Say(command);", topbar)
        self.assertIn('private const string DungeonTravelCommand = "[DungeonTravel";', runner)
        self.assertIn("Client.Game?.Scene is GameScene && NetClient.Socket.IsConnected", runner)
        self.assertIn("GameActions.Say(DungeonTravelCommand);", runner)

    def test_tcp_idle_read_detects_remote_eof_without_repeated_disconnects(self):
        source = TCP_SOCKET_SOURCE.read_text(encoding="utf-8")
        self.assertIn("client.Poll(0, SelectMode.SelectRead) && client.Available == 0", source)
        self.assertIn("private void NotifyDisconnected()", source)
        self.assertIn("if (_disconnectNotified)", source)
        self.assertIn("return done;", source)
        self.assertIn("NetClient.Socket.Disconnect();", LOGIN_SCENE_SOURCE.read_text(encoding="utf-8-sig"))

    def test_character_entry_has_bounded_wait_and_retry_message(self):
        source = LOGIN_SCENE_SOURCE.read_text(encoding="utf-8-sig")
        self.assertIn("CHARACTER_ENTRY_TIMEOUT_MS = 45000", source)
        self.assertIn("CurrentLoginStep == LoginSteps.EnteringBritania", source)
        self.assertIn("PopupMessage = ResGeneral.CheckYourConnectionAndTryAgain", source)
        self.assertIn("Login step changed to {CurrentLoginStep}", source)

    def test_server_gump_reuses_live_instance_even_without_cached_position(self):
        source = PACKET_HANDLER_SOURCE.read_text(encoding="utf-8-sig")
        start = source.index("private static Gump CreateGump(")
        end = source.index("private static void", start + 32)
        create_gump = source[start:end]
        self.assertIn("bool hasCachedPosition = UIManager.GetGumpCachePosition", create_gump)
        self.assertIn("control.LocalSerial == sender && control.ServerSerial == gumpID", create_gump)
        self.assertIn("else if (gump != null)", create_gump)
        self.assertIn("gump.Clear();", create_gump)

    def test_clearing_ui_resets_pointer_capture_and_duplicate_adds_are_idempotent(self):
        source = UI_MANAGER_SOURCE.read_text(encoding="utf-8-sig")
        add = source[source.index("public static void Add(Gump gump"):source.index("public static void Clear()")]
        clear = source[source.index("public static void Clear()"):source.index("public static void Dispose()")]
        self.assertIn("Gumps.Contains(gump)", add)
        self.assertIn("KeyboardFocusControl = null", clear)
        self.assertIn("DraggingControl = null", clear)
        self.assertIn("_mouseDownControls[i] = null", clear)

    def test_mobile_touch_tracks_one_world_started_finger_and_releases_on_pause(self):
        source = GAME_CONTROLLER_SOURCE.read_text(encoding="utf-8-sig")
        self.assertIn("_activeMobileFingerIndex", source)
        self.assertIn("finger.Down && !finger.StartedOverGui", source)
        self.assertIn("if (finger.Up)", source)
        self.assertIn("public void ResetMobileInputAfterPause()", source)
        self.assertIn("TouchScreenKeyboard.active = false", source)
        self.assertIn("TouchScreenKeyboard.Status.Canceled", source)
        self.assertIn("if (firstControlUnderFinger != null && firstControlUnderFinger == secondControlUnderFinger &&", source)
        self.assertIn("!(firstControlUnderFinger is UseSpellButtonGump)", source)
        runner = CLIENT_RUNNER_SOURCE.read_text(encoding="utf-8-sig")
        self.assertIn("private void OnApplicationPause(bool paused)", runner)
        self.assertIn("Client.Game?.ResetMobileInputAfterPause()", runner)

    def test_spell_icon_long_press_requires_explicit_delete_confirmation(self):
        native = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps/UseSpellButtonGump.cs").read_text(encoding="utf-8-sig")
        self.assertIn("DeleteHoldMilliseconds = 1000", native)
        self.assertIn("_mobilePressed && !_mobileDragged", native)
        self.assertIn("PressClock.ElapsedMilliseconds - _mobilePressStarted >= DeleteHoldMilliseconds", native)
        self.assertIn("UIManager.Add(new MobileSpellDeleteGump(World, this));", native)
        self.assertIn("if (id == 2) _icon.DeleteMobileShortcut();", native)
        self.assertIn('ButtonAction.Activate, "취소"', native)
        self.assertIn('ButtonAction.Activate, "삭제"', native)
        self.assertLess(native.index("if (PressClock.ElapsedMilliseconds - _mobilePressStarted"), native.index("if (TryRegisterMobileAttack()) return;"))

    def test_mobile_native_spell_icons_cast_and_register_without_covering_icon(self):
        gumps = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps"
        native = (gumps / "UseSpellButtonGump.cs").read_text(encoding="utf-8-sig")
        topbar = (gumps / "TopBarGump.cs").read_text(encoding="utf-8-sig")
        book = (gumps / "SpellbookGump.cs").read_text(encoding="utf-8-sig")
        self.assertIn("HasExplicitCloseButton => false", native)
        self.assertIn("CanCloseWithRightClick = true;", native)
        self.assertIn("_mobilePressed && !_mobileDragged", native)
        self.assertIn("if (TryRegisterMobileAttack()) return;", native)
        self.assertIn("if (UnityEngine.Application.isMobilePlatform && button == MouseButtonType.Left)\n                return false;", native)
        self.assertIn("GameActions.CastSpell(_spell.ID);", native)
        self.assertIn("profile.MobileAttackMode = slot + 1;", native)
        self.assertIn("UseSpellButtonGump.ToggleMobileRegistration(World);", topbar)
        self.assertIn("!g.IsDisposed && g.SpellID == id", book)

    def test_automation_windows_keep_drag_position_and_release_joystick(self):
        gumps = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps"
        picker = (gumps / "AutoHuntSpellPickerGump.cs").read_text(encoding="utf-8-sig")
        self.assertIn("ConditionalWeakTable<Profile,", picker)
        self.assertIn("Positions.GetOrCreateValue(_positionProfile)[GetType()] = Location", picker)
        self.assertIn("Location = position;", picker)
        self.assertIn("if (!IsDisposed) RememberWindowPosition();", picker)
        for filename, classes in [
            ("AutoHuntSpellPickerGump.cs", ["AutoHuntSpellPickerGump", "MobileQuickPickerGump"]),
            ("AutoHuntPriorityGump.cs", ["AutoHuntPriorityGump", "AutoHuntActionConditionsGump"]),
            ("AutoHuntSkillPickerGump.cs", ["AutoHuntSkillPickerGump"]),
            ("AutoHuntGump.cs", ["AutoHuntGump"]),
            ("AutoHuntPetGump.cs", ["AutoHuntPetGump"]),
            ("AutoHuntBardGump.cs", ["AutoHuntBardGump"]),
        ]:
            source = (gumps / filename).read_text(encoding="utf-8-sig")
            for name in classes:
                self.assertIn("class " + name + " : RememberedAutomationGump", source)
            self.assertGreaterEqual(source.count("RestoreWindowPosition();"), len(classes))
        runner = CLIENT_RUNNER_SOURCE.read_text(encoding="utf-8-sig")
        self.assertIn("&& !editingAutomation", runner)
        self.assertIn("movementJoystick.gameObject.activeSelf != visible", runner)
        self.assertIn("UIManager.GetGump<MobileQuickPickerGump>() != null", runner)

    def test_mobile_context_menu_taming_is_touch_selectable(self):
        client = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client"
        actions = (client / "Game/GameActions.cs").read_text(encoding="utf-8-sig")
        popup = (client / "Game/UI/Gumps/PopupMenuGump.cs").read_text(encoding="utf-8-sig")
        self.assertIn("HoldShiftForContext && !shift && !UnityEngine.Application.isMobilePlatform", actions)
        self.assertIn('item.Cliloc == 3006130 ? "길들이기"', popup)
        self.assertIn("Math.Max(36, label.Height + 10)", popup)
        self.assertIn("_pressedItem = ItemAt(x, y)", popup)
        self.assertIn("selected >= 0 && selected == _pressedItem", popup)
        self.assertIn("(item.Flags & 0x01) == 0", popup)
        self.assertNotIn("box.MouseEnter +=", popup)

    def test_login_keyboard_preserves_original_field_and_handles_dismissal(self):
        controller = GAME_CONTROLLER_SOURCE.read_text(encoding="utf-8-sig")
        client = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client"
        textbox = (client / "Game/UI/Controls/StbTextBox.cs").read_text(encoding="utf-8-sig")
        login = (client / "Game/UI/Gumps/Login/LoginGump.cs").read_text(encoding="utf-8-sig")
        self.assertIn("RootParent is LoginGump", textbox)
        self.assertIn("GameController.OpenLoginKeyboard(this, this is LoginGump.PasswordStbTextBox)", textbox)
        self.assertIn("_loginKeyboardOwner = field", controller)
        self.assertIn("TouchScreenKeyboard.characterLimit = 16", controller)
        self.assertIn("TouchScreenKeyboard != null && _loginKeyboardOwner == null", controller)
        finish = controller.split("internal static void FinishLoginKeyboard()", 1)[1].split("public GameController(", 1)[0]
        self.assertIn("field.SetText(keyboard.text", finish)
        self.assertIn("Status.Canceled", finish)
        self.assertNotIn("InvokeTextInput", finish)
        self.assertEqual(login.count("GameController.FinishLoginKeyboard();"), 2)

    def test_ui_touch_and_canceled_gesture_do_not_trigger_combat(self):
        client = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client"
        controller = (client / "GameController.cs").read_text(encoding="utf-8-sig")
        ui = (client / "Game/Managers/UIManager.cs").read_text(encoding="utf-8-sig")
        scene = (client / "Game/Scenes/GameSceneInputHandler.cs").read_text(encoding="utf-8-sig")
        cancel = ui[ui.index("internal static void CancelMobilePointerCapture()"):ui.index("public static void Clear()")]
        self.assertIn("Array.Clear(_mouseDownControls", cancel)
        self.assertNotIn(".InvokeMouseUp(", cancel)
        self.assertIn("UIManager.CancelMobilePointerCapture();", controller)
        self.assertIn("gameScene.CancelMobilePointerGesture();", controller)
        for start, end in [("private bool OnLeftMouseDown()", "private bool OnLeftMouseUp()"),
                           ("private bool OnRightMouseDown()", "private bool OnRightMouseUp()")]:
            body = scene[scene.index(start):scene.index(end)]
            self.assertLess(body.index("if (!UIManager.IsMouseOverWorld)"), body.index("NotifyManualInput();"))
        self.assertIn("SelectedObject.LastLeftDownObject = null;", scene)

    def test_mobile_combat_ui_compact_and_keyboard_startup_grace(self):
        gumps = ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps"
        hunt = (gumps / "AutoHuntGump.cs").read_text(encoding="utf-8-sig")
        pets = (gumps / "AutoHuntPetGump.cs").read_text(encoding="utf-8-sig")
        icons = (gumps / "UseSpellButtonGump.cs").read_text(encoding="utf-8-sig")
        popup = (gumps / "PopupMenuGump.cs").read_text(encoding="utf-8-sig")
        controller = (gumps.parents[2] / "GameController.cs").read_text(encoding="utf-8-sig")
        self.assertIn("MobileCompact ? 244 : 360", hunt)
        self.assertIn("MobileCompact ? 94", hunt)
        self.assertIn("_compactStatus.IsVisible = MobileCompact", hunt)
        self.assertIn("ConfigureMobilePages();", pets)
        self.assertIn("_mobileSettings ? 252 : 354", pets)
        self.assertIn("foreach (Control control in _mobileRoster) control.IsVisible = false;", pets)
        self.assertIn("_registrationExpiresAt = cancel ? 0 : PressClock.ElapsedMilliseconds + 60000", icons)
        self.assertIn("HasExplicitCloseButton => UnityEngine.Application.isMobilePlatform", popup)
        self.assertIn("_loginKeyboardWasVisible", controller)
        self.assertIn("UnityEngine.Time.realtimeSinceStartup - _loginKeyboardOpenedAt >= 1.5f", controller)
        runner = CLIENT_RUNNER_SOURCE.read_text(encoding="utf-8-sig")
        self.assertIn("UIManager.GetGump<MobileSpellDeleteGump>() != null", runner)

    def test_mobile_windows_are_clamped_after_viewport_size_changes(self):
        gump = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps/Gump.cs").read_text(encoding="utf-8-sig")
        runner = CLIENT_RUNNER_SOURCE.read_text(encoding="utf-8-sig")
        self.assertIn("if (UnityEngine.Application.isMobilePlatform)", gump)
        self.assertIn("windowBounds.Width - Width", gump)
        self.assertIn("windowBounds.Height - Height", gump)
        self.assertIn("gump.SetInScreen();", runner)


if __name__ == "__main__":
    unittest.main()
