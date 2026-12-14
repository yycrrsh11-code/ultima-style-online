"""Source-level regressions for build #3; not a Unity compiler test."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "Assets/Scripts"
LOOT = ROOT / "ClassicUO/src/ClassicUO.Client/Game/UI/Gumps/AutoHuntLootGump.cs"

class Build3HotfixTests(unittest.TestCase):
    def test_distinct_names(self):
        s = LOOT.read_text(encoding="utf-8-sig")
        self.assertIn("const int NextPage = 2;", s)
        self.assertIn("static int CycleSetting(", s)
        self.assertNotIn("const int Next =", s)
        self.assertIn("buttonID == NextPage", s)
        self.assertEqual(s.count("= CycleSetting(settings."), 2)

    def test_dedicated_boot_reuses_local_profile(self):
        boot = (ROOT / "States/BootState.cs").read_text(encoding="utf-8-sig")
        model = (ROOT / "ServerConfiguration/ServerConfigurationModel.cs").read_text(encoding="utf-8-sig")
        self.assertIn("GetDedicatedConfiguration()", boot)
        self.assertIn("ActiveConfiguration = dedicated", boot)
        self.assertIn("official.Clone()", model)
        self.assertIn("saved = existing", model)
        self.assertIn("if (!sameFiles)", model)
        self.assertNotIn("DeleteConfiguration(saved)", model)
