import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PATCH = (ROOT / "apply-linux-patch.sh").read_text(encoding="utf-8")
GUIDE = (ROOT / "custom/BeginnerGuide.cs").read_text(encoding="utf-8")

class BeginnerSourceTests(unittest.TestCase):
    def test_location(self):
        self.assertIn("Map.Trammel.CanSpawnMobile(1602, 1591, 20)", PATCH)
        self.assertIn("!Siege.SiegeShard && !TestCenter.Enabled", PATCH)
    def test_creation_only(self):
        self.assertIn("Server.Custom.BeginnerGuide.OnCreated(beginner)", PATCH)
        self.assertIn("beginner.AccessLevel == AccessLevel.Player", PATCH)
        self.assertEqual(GUIDE.count("new Bandage(20)"), 1)
        self.assertNotIn("new Gold(", GUIDE)
        self.assertNotIn("DropItem", GUIDE.split("internal static void Open", 1)[1])
    def test_guide(self):
        self.assertIn("sender.Mobile != _owner", GUIDE)
        self.assertIn("AddHtml(", GUIDE)
        self.assertIn("[DungeonTravel", GUIDE)
        self.assertNotIn("MoveToWorld", GUIDE)
        self.assertIn('test -s "$SERVUO_DIR/Scripts/Custom/BeginnerGuide.cs"', PATCH)
