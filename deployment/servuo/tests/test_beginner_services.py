import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
NPC = (ROOT / "custom/BeginnerServices.cs").read_text(encoding="utf-8")
TRAVEL = (ROOT / "custom/DungeonTravel.cs").read_text(encoding="utf-8")
GUIDE = (ROOT / "custom/BeginnerGuide.cs").read_text(encoding="utf-8")
PATCH = (ROOT / "apply-linux-patch.sh").read_text(encoding="utf-8")

class BeginnerServiceSourceTests(unittest.TestCase):
    def test_native_vendor_and_trainer(self):
        for stock in ("SBLeatherArmor", "SBSwordWeapon", "SBRangedWeapon", "SBProvisioner"):
            self.assertIn("new " + stock + "()", NPC)
        self.assertIn("SetSkill(skill, 90.0)", NPC)
        self.assertIn("IsActiveVendor { get { return false; } }", NPC)
    def test_spawn_checks_and_duplicate_guard(self):
        self.assertIn("if (!vendor) Place", NPC)
        self.assertIn("if (!trainer) Place", NPC)
        self.assertIn("map.CanSpawnMobile(x, y, z)", NPC)
    def test_route_uses_existing_travel_safety(self):
        self.assertIn("player.Map != Map.Trammel", NPC)
        self.assertIn("player.InRange(returning ? MineEntry : BritainInn", NPC)
        self.assertIn("BeginnerServices.CanUseRoute(player, returning)", TRAVEL)
        self.assertIn("SpellHelper.CheckTravel", TRAVEL)
        self.assertIn("DateTime.UtcNow > _expires", NPC)
    def test_guide_and_install(self):
        self.assertIn("BeginnerServices.OpenTravel(_owner)", GUIDE)
        self.assertIn('test -s "$SERVUO_DIR/Scripts/Custom/BeginnerServices.cs"', PATCH)
