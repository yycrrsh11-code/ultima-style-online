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
        self.assertIn("creature.Controlled", self.source)
        self.assertIn("owner.CanBeHarmful(target, false)", self.source)
        self.assertIn("owner.InLOS(target)", self.source)
        self.assertIn("pet.AIObject.EndPickTarget(owner, target, OrderType.Attack)", self.source)

    def test_orders_keep_existing_control_chance_and_order_types(self):
        for order in ("Attack", "Follow", "Stay", "Guard", "Stop"):
            self.assertIn("OrderType." + order, self.source)
        self.assertIn("pet.CheckControlChance(owner)", self.source)
        self.assertIn("owner.Target = new AutoHuntAttackTarget(owner, pet)", self.source)

    def test_pet_and_owner_rates_cannot_be_bypassed_by_changing_order_or_target(self):
        self.assertIn("now - last.Time < TimeSpan.FromMilliseconds(250)", self.source)
        self.assertNotIn("last.Order == order && last.Target == targetSerial", self.source)
        self.assertIn("OwnerOrderWindows", self.source)
        self.assertIn("ownerWindow.Requests >= 20", self.source)
        self.assertIn("TimeSpan.FromMilliseconds(50)", self.source)

    def test_stop_and_retreat_keep_a_bounded_reserved_safety_rate(self):
        self.assertIn("bool safetyOrder = order == 5 || order == 6", self.source)
        self.assertIn("ownerWindow.SafetyRequests >= 8", self.source)
        self.assertIn("TimeSpan.FromMilliseconds(100)", self.source)
        self.assertIn("ownerWindow.SafetyRequests = Math.Max(0, ownerWindow.SafetyRequests - 1)", self.source)

    def test_retreat_is_single_server_control_order_with_existing_control_chance(self):
        self.assertIn("case 6: // Retreat", self.source)
        self.assertIn("pet.ControlTarget = owner", self.source)
        self.assertIn("pet.ControlOrder = OrderType.Follow", self.source)
        self.assertIn("if (!pet.CheckControlChance(owner))", self.source)

    def test_attack_cursor_and_direct_serial_share_server_safety_validation(self):
        self.assertIn("owner.Target = new AutoHuntAttackTarget(owner, pet)", self.source)
        self.assertIn("IsSafeAttackTarget(from, target, _pet)", self.source)
        self.assertIn("creature.IsHumanInTown()", self.source)
        self.assertIn("creature is BaseVendor", self.source)
        self.assertIn("creature is BaseFactionGuard", self.source)
        self.assertIn("creature.IsInvulnerable", self.source)
        self.assertIn("creature.SummonMaster != null", self.source)
        self.assertIn("owner.CanBeHarmful(target, false)", self.source)

    def test_bard_effect_queries_use_servuo_effect_tables(self):
        self.assertIn("Discordance.UnderEffects(target)", self.source)
        self.assertIn("Peacemaking.UnderEffects(target)", self.source)
        self.assertIn("BardStatusRequestSubcommand = 0x7F05", self.source)
        self.assertIn("BardStatusResponseSubcommand = 0x7F06", self.source)

    def test_instrument_selection_is_server_checked_and_uses_real_backpack_item(self):
        self.assertIn("InstrumentSelectRequestSubcommand = 0x7F07", self.source)
        self.assertIn("InstrumentSelectResponseSubcommand = 0x7F08", self.source)
        self.assertIn("instrument.IsChildOf(owner.Backpack)", self.source)
        self.assertIn("instrument.UsesRemaining > 0", self.source)
        self.assertIn("BaseInstrument.SetInstrument(owner, instrument)", self.source)

    def test_disconnect_cleans_request_state(self):
        self.assertIn("EventSink.Disconnected += OnDisconnected", self.source)
        self.assertIn("OwnerOrderWindows.Remove(owner.Serial)", self.source)
        self.assertIn("LastPetOrders.Remove(serial)", self.source)

    def test_attacker_targets_are_server_derived_and_include_owned_pets(self):
        self.assertIn("AggressorRequestSubcommand = 0x7F09", self.source)
        self.assertIn("AggressorResponseSubcommand = 0x7F0A", self.source)
        self.assertIn("mobile.Combatant as Mobile", self.source)
        self.assertIn("ownedPet.ControlMaster == owner", self.source)
        self.assertIn("IsSafeAttackTarget(owner, mobile, null)", self.source)
        self.assertIn("nearby.Free()", self.source)

    def test_mastery_status_uses_real_pub57_skill_and_passive_validation(self):
        self.assertIn("MasteryInfo.GetInfo(unchecked((int)clientSpellID) - 1)", self.source)
        self.assertIn("MasteryInfo.MinSkillRequirement", self.source)
        self.assertIn("MasteryInfo.GetVolume(info.SpellID, info.MasterySkill)", self.source)
        self.assertIn("owner.Skills[info.MasterySkill].Base >= MasteryInfo.MinSkillRequirement", self.source)
        self.assertIn("MasteryInfo.HasLearned(owner, info.MasterySkill, requiredVolume)", self.source)
        self.assertIn("owner.Skills.CurrentMastery == info.MasterySkill", self.source)
        self.assertIn("SkillMasterySpell.GetSpell(owner, info.SpellType)", self.source)
        self.assertIn("MasteryStatusResponseSubcommand = 0x7F0C", self.source)

    def test_slayer_instrument_selection_uses_pub57_slays_and_owned_usable_instruments(self):
        self.assertIn("SlayerInstrumentRequestSubcommand = 0x7F0D", self.source)
        self.assertIn("SlayerInstrumentResponseSubcommand = 0x7F0E", self.source)
        self.assertIn("owner.Backpack.FindItemsByType<BaseInstrument>(true)", self.source)
        self.assertIn("SlayerGroup.GetEntryByName(instrument.Slayer)", self.source)
        self.assertIn("SlayerGroup.GetEntryByName(instrument.Slayer2)", self.source)
        self.assertIn("first.Slays(target)", self.source)
        self.assertIn("BaseInstrument.SetInstrument(owner, selected)", self.source)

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


    def test_server_session_is_versioned_timed_and_bound_to_owner_map_and_radius(self):
        self.assertIn("SessionRequestSubcommand = 0x7F0F", self.source)
        self.assertIn("SessionResponseSubcommand = 0x7F10", self.source)
        self.assertIn("SessionPetOrderRequestSubcommand = 0x7F11", self.source)
        self.assertIn("PacketHandlers.RegisterExtended(SessionRequestSubcommand, true, HandleSessionRequest)", self.source)
        self.assertIn("Sessions[owner.Serial] = new AutoHuntSession", self.source)
        self.assertIn("now.AddSeconds(15)", self.source)
        self.assertIn("sessionForHeartbeat.Token == suppliedToken", self.source)
        self.assertIn("owner.InRange(sessionForHeartbeat.Center, sessionForHeartbeat.Radius)", self.source)
        self.assertIn("target.InRange(session.Center, session.Radius)", self.source)
        self.assertIn("pet.InRange(session.Center, session.Radius)", self.source)

    def test_session_pet_orders_require_live_server_session_before_existing_pet_validation(self):
        handler = self.source.split("private static void HandleSessionPetOrderRequest", 1)[1].split("private static bool IsSessionValidForOrder", 1)[0]
        self.assertIn("IsSessionValidForOrder(owner, token, petSerial, targetSerial)", handler)
        self.assertIn("TryApplyPetOrder(owner, order, petSerial, targetSerial)", handler)
        self.assertIn("TryPassPetOrderRateLimit", self.source)
        self.assertIn("pet.CheckControlChance(owner)", self.source)

    def test_session_stop_is_fail_safe_and_only_removes_the_callers_session(self):
        self.assertIn("operation != 3 && !TryPassTimedRequest", self.source)
        self.assertIn("operation == 3", self.source)
        self.assertIn("(suppliedToken == 0 || sessionForStop.Token == suppliedToken)", self.source)
        self.assertIn("new AutoHuntSessionResultPacket(operation, accepted, responseToken)", self.source)

    def test_necro_mage_hunt_uses_only_guarded_single_target_necromancy(self):
        self.assertIn("private const int PainSpike = 108, Strangle = 110;", self.source)
        self.assertIn("private static bool TryNecroAttack(", self.source)
        self.assertIn("StrangleSpell.UnderEffects(enemy)", self.source)
        self.assertIn("enemy.Hits <= 40", self.source)
        self.assertIn("p.Skills[spell.CastSkill].Value", self.source)
        method = self.source.split("private static bool TryNecroAttack(", 1)[1].split(
            "private static void MageAttack(", 1
        )[0]
        self.assertNotIn("WitherSpell", method)
        self.assertNotIn("PoisonStrikeSpell", method)
        self.assertIn("StartSpell(p,h,enemy,spell,now)", method)

if __name__ == "__main__":
    unittest.main()
