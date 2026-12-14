import unittest
from pathlib import Path

CLIENT = Path(__file__).resolve().parents[2] / "MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client"
NET = (CLIENT / "Network/NetClient.cs").read_text(encoding="utf-8-sig")
OUT = (CLIENT / "Network/OutgoingPackets.cs").read_text(encoding="utf-8-sig")
MANAGER = (CLIENT / "Game/Managers/AutoHuntManager.cs").read_text(encoding="utf-8-sig")

class AutoHuntSessionActionTests(unittest.TestCase):
    """Source contract only; not a Unity runtime test."""

    def test_version_and_scope(self):
        self.assertIn("envelope[4] = 0x13", NET)
        self.assertIn("envelope[5] = 2", NET)
        self.assertIn("writer.WriteUInt8(2);\n            writer.WriteUInt8(operation);", OUT)
        self.assertIn("BeginAutoAction(_serverSessionToken)", MANAGER)
        self.assertIn("EndAutoAction(completed)", MANAGER)
        self.assertIn("_autoActionPackets != null && IsAutoActionPacket(message)", NET)

    def test_automatic_item_move_is_one_batch(self):
        self.assertIn("packets[0][0] != 0x07 || packets[1][0] != 0x08", NET)
        self.assertIn("packets.Count > 2", NET)
        self.assertIn("token == 0", NET)

    def test_rejection_and_heartbeat_fail_closed(self):
        self.assertIn("operation == 4", MANAGER)
        self.assertIn("서버 자동사냥 행동 검증 실패", MANAGER)
        self.assertIn("_serverHeartbeatDeadline != 0 && tick >= _serverHeartbeatDeadline", MANAGER)

if __name__ == "__main__":
    unittest.main()
