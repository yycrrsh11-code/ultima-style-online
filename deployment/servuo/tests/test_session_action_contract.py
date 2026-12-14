import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[3] / "deployment/servuo/custom/AutoHuntPets.cs").read_text(encoding="utf-8")

class AutoHuntSessionActionTests(unittest.TestCase):
    """Source contract only; not a ServUO runtime test."""

    def test_v2_action_registered_and_bounded(self):
        for s in ("SessionActionRequestSubcommand = 0x7F13", "HandleSessionActionRequest",
                  "reader.ReadByte() != 2", "count < 1 || count > 2",
                  "length < 5 || length > 64", "TryGetActionSession(owner, token",
                  "window.Count >= 12", "LastSessionActions.Remove(owner.Serial)"):
            self.assertIn(s, SOURCE)

    def test_existing_native_validation_is_preserved(self):
        for s in ("state.GetHandler(data[0])", "handler.ThrottleCallback(data[0]",
                  "handler.OnReceive(state, new PacketReader", "owner.Target.TargetID",
                  "owner.Target.Flags == TargetFlags.Harmful", "IsSafeAttackTarget(owner, target, null)"):
            self.assertIn(s, SOURCE)

    def test_loot_is_paired_and_rollback_has_ownership(self):
        for s in ("lift.Length != 7", "drop.Length != 15", "item.Parent as Corpse",
                  "owner.Backpack.Serial", "owner.Holding != null", "held.Bounce(owner)",
                  "bool shouldBounce = !held.Deleted && held.HeldBy == owner"):
            self.assertIn(s, SOURCE)
        self.assertLess(SOURCE.index("bool shouldBounce ="), SOURCE.index("owner.Holding = null;", SOURCE.index("bool shouldBounce =")))

    def test_rejection_response(self):
        self.assertIn("AutoHuntSessionResultPacket(4, accepted, token)", SOURCE)
        self.assertIn("session.Token != token", SOURCE)
        self.assertIn("session.ExpiresAt <= DateTime.UtcNow", SOURCE)

if __name__ == "__main__":
    unittest.main()
