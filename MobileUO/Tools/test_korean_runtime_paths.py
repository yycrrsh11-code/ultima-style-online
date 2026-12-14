import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]


class KoreanRuntimePathTests(unittest.TestCase):
    def test_classicuo_uses_bundled_glyph_fallback_for_korean_ui(self):
        source = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Assets/FontsLoader.cs").read_text(encoding="utf-8-sig")
        self.assertIn('"Localization/Fonts/unifont-kor.mul"', source)
        self.assertIn("TryLoadChar(_koreanFallbackFont, index, ref cc)", source)
        self.assertIn("return _koreanFallbackFont != null && (font == 0 || font == 1 || font == 3)", source)
        self.assertIn("Settings.GlobalSettings.UiLanguage", source)
        self.assertIn("Application.persistentDataPath", source)

    def test_korean_ui_locale_applies_glossary_without_changing_cliloc_ids(self):
        source = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Assets/ClilocLoader.cs").read_text(encoding="utf-8-sig")
        self.assertIn('"Localization/ko-KR/glossary"', source)
        self.assertIn("Settings.GlobalSettings.UiLanguage", source)
        self.assertIn("_entries[id] = string.Intern(translation)", source)

    def test_missing_cliloc_ids_reuse_exact_duplicate_korean_strings_in_memory(self):
        source = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Assets/ClilocLoader.cs").read_text(encoding="utf-8-sig")
        self.assertIn("ApplyDuplicateKoreanStrings(englishEntries)", source)
        self.assertIn("Dictionary<string, string> translatedByEnglish", source)
        self.assertIn("translatedByEnglish.Add(entry.Value, translated)", source)
        self.assertIn("_entries[entry.Key] = string.Intern(translated)", source)

    def test_known_placeholder_arguments_are_normalized_using_english_source_tokens(self):
        source = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Assets/ClilocLoader.cs").read_text(encoding="utf-8-sig")
        self.assertIn("ApplyKoreanPlaceholderCorrections(englishEntries)", source)
        self.assertIn("CorrectPlaceholderArguments(entry.Value, translated)", source)
        self.assertIn("GetPlaceholderName(match.Value)", source)
        self.assertIn("StringComparison.OrdinalIgnoreCase", source)

    def test_android_keyboard_text_reaches_existing_unicode_chat_packet(self):
        controller = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/GameController.cs").read_text(encoding="utf-8-sig")
        packets = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Network/OutgoingPackets.cs").read_text(encoding="utf-8-sig")
        actions = (ROOT / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/GameActions.cs").read_text(encoding="utf-8-sig")
        self.assertIn("TouchScreenKeyboard.status == UnityEngine.TouchScreenKeyboard.Status.Done", controller)
        self.assertIn("KeyboardFocusControl?.InvokeTextInput(text)", controller)
        self.assertIn("Encoding.UTF8.GetBytes(text)", packets)
        self.assertIn("Send_UnicodeSpeechRequest(message", actions)


if __name__ == "__main__":
    unittest.main()
