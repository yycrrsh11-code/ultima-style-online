import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
PATCH = ROOT / "deployment/servuo/custom/AutoHuntPets.cs"
INSTALLER = ROOT / "deployment/servuo/apply-linux-patch.sh"


class AutoHuntPetPatchTests(unittest.TestCase):
    """Static source checks; these do not compile or execute ServUO."""

    @classmethod
    def setUpClass(cls):
        cls.source = PATCH.read_text(encoding="utf-8")
        cls.installer = INSTALLER.read_text(encoding="utf-8")

    def test_private_extended_roster_commands_are_versioned_and_paired(self):
        self.assertIn("RequestSubcommand = 0x7F01", self.source)
        self.assertIn("ResponseSubcommand = 0x7F02", self.source)
        self.assertIn("payload version", self.source)
        self.assertIn("PacketHandlers.RegisterExtended(RequestSubcommand, true, HandleRosterRequest)", self.source)

    def test_serial_pet_orders_are_registered_with_versioned_result(self):
        self.assertIn("PetOrderRequestSubcommand = 0x7F03", self.source)
        self.assertIn("PetOrderResponseSubcommand = 0x7F04", self.source)
        self.assertIn("RegisterExtended(PetOrderRequestSubcommand, true, HandlePetOrderRequest)", self.source)
        self.assertIn("m_Stream.Write(PetOrderResponseSubcommand)", self.source)
        self.assertIn("m_Stream.Write((byte)(accepted ? 1 : 0))", self.source)

    def test_order_requests_are_owner_checked_and_bounded(self):
        self.assertIn("pet.ControlMaster != owner", self.source)
        self.assertIn("!pet.Controlled", self.source)
        self.assertIn("!pet.Commandable", self.source)
        self.assertIn("!owner.InRange(pet, 14)", self.source)
        self.assertIn("owner == null", self.source)

    def test_attack_order_rejects_players_and_controlled_creatures(self):
        self.assertIn("target is PlayerMobile", self.source)
        self.assertIn("targetCreature.Controlled", self.source)
        self.assertIn("!owner.CanBeHarmful(target, false)", self.source)
        self.assertIn("!owner.InLOS(target)", self.source)
        self.assertIn("pet.AIObject.EndPickTarget(owner, target, OrderType.Attack)", self.source)

    def test_orders_keep_existing_control_chance_and_order_types(self):
        for order in ("Attack", "Follow", "Stay", "Guard", "Stop"):
            self.assertIn("OrderType." + order, self.source)
        self.assertIn("pet.CheckControlChance(owner)", self.source)
        self.assertIn("pet.AIObject.BeginPickTarget(owner, OrderType.Attack)", self.source)

    def test_duplicate_same_order_requests_are_throttled(self):
        self.assertIn("last.Order == order && last.Target == targetSerial", self.source)
        self.assertIn("TimeSpan.FromMilliseconds(250)", self.source)

    def test_roster_requires_actual_servuo_control_ownership(self):
        self.assertIn("pet.Controlled", self.source)
        self.assertIn("pet.ControlMaster != owner", self.source)
        self.assertIn("pet.Commandable", self.source)
        self.assertNotIn("IsRenamable", self.source)

    def test_roster_query_is_spatially_bounded_and_rate_limited(self):
        self.assertIn("owner.Map.GetMobilesInRange(owner.Location, QueryRange)", self.source)
        self.assertIn("QueryRange = 18", self.source)
        self.assertIn("MaximumPets = 32", self.source)
        self.assertIn("TimeSpan.FromSeconds(2)", self.source)

    def test_pooled_map_enumerator_is_released_even_when_query_fails(self):
        self.assertIn("try\n            {\n                foreach (Mobile mobile in nearby)", self.source)
        self.assertIn("finally\n            {\n                nearby.Free();", self.source)

    def test_response_fields_match_client_record_shape(self):
        for field in ("pet.Serial", "pet.Body", "pet.X", "pet.Y", "pet.Z", "pet.Map.MapID", "pet.Hits", "pet.HitsMax", "pet.Poisoned", "names[i].Length"):
            self.assertIn(field, self.source)
        self.assertIn("m_Stream.Write((byte)1)", self.source)
        self.assertIn("m_Stream.Write((ushort)pets.Count)", self.source)

    def test_utf8_names_are_bounded_without_splitting_a_codepoint(self):
        self.assertIn("MaximumNameBytes = 64", self.source)
        self.assertIn("Encoding.UTF8.GetBytes", self.source)
        self.assertIn("(bytes[length] & 0xC0) == 0x80", self.source)

    def test_existing_linux_patch_downloads_only_the_owned_custom_source(self):
        self.assertIn("SERVUO_AUTO_HUNT_SOURCE_URL", self.installer)
        self.assertIn("deployment/servuo/custom/AutoHuntPets.cs", self.installer)
        self.assertIn("$SERVUO_DIR/Scripts/Custom/AutoHuntPets.cs", self.installer)
        self.assertIn("test -s \"$SERVUO_DIR/Scripts/Custom/AutoHuntPets.cs\"", self.installer)
        self.assertNotIn("Saves/", self.source)
        self.assertNotIn("Accounts/", self.source)


if __name__ == "__main__":
    unittest.main()
