"""Guard native taming completion against stale sessions and follower capacity changes."""
import argparse
from pathlib import Path

CHANGES = [["\t\t\t\tprivate bool m_Paralyzed;","\t\t\t\tprivate bool m_Paralyzed;\n                private readonly Server.Network.NetState m_TamingSession;"],["\t\t\t\t\tm_Tamer = tamer;","\t\t\t\t\tm_Tamer = tamer;\n                    m_TamingSession = tamer.NetState;"],["\t\t\t\t\tm_Count++;\n\n\t\t\t\t\tDamageEntry","\t\t\t\t\tm_Count++;\n                    if (m_Tamer.Deleted || m_Creature.Deleted || !m_Creature.Alive ||\n                        m_TamingSession == null || m_Tamer.NetState != m_TamingSession ||\n                        !m_TamingSession.Running || m_TamingSession.IsDisposing ||\n                        m_Tamer.Map != m_Creature.Map)\n                    {\n                        m_BeingTamed.Remove(m_Creature);\n                        m_Tamer.NextSkillTime = Core.TickCount;\n                        Stop();\n                        return;\n                    }\n\n\t\t\t\t\tDamageEntry"],["                            if (m_Creature.Owners.Count == 0) // First tame","                            // Capacity may have changed during the taming timer.\n                            if (m_Tamer.Followers + m_Creature.ControlSlots > m_Tamer.FollowersMax)\n                            {\n                                m_Tamer.SendLocalizedMessage(1049607);\n                                return;\n                            }\n\n                            if (m_Creature.Owners.Count == 0) // First tame"],["\t\t\t\t\t\t\tm_Creature.SetControlMaster(m_Tamer);","\t\t\t\t\t\t\tif (!m_Creature.SetControlMaster(m_Tamer)) return;"]]

def apply(root):
    path = root / "Scripts/Skills/AnimalTaming.cs"
    raw = path.read_bytes()
    source = raw.decode("utf-8-sig").replace("\r\n", "\n")
    for old, new in CHANGES:
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise SystemExit("Unexpected AnimalTaming layout: " + old)
        source = source.replace(old, new, 1)
    guard_old = "                            EventSink.InvokeTameCreature(new TameCreatureEventArgs(m_Tamer, m_Creature));"
    guard_new = "                            // A freshly tamed pet follows and protects its owner using native guard AI.\n                            if (!m_Creature.Deleted && m_Creature.Alive && m_Creature.Controlled && m_Creature.ControlMaster == m_Tamer)\n                            {\n                                m_Creature.ControlTarget = null;\n                                m_Creature.ControlOrder = OrderType.Guard;\n                            }\n\n                            EventSink.InvokeTameCreature(new TameCreatureEventArgs(m_Tamer, m_Creature));"
    if source.count(guard_new) != 1:
        if source.count(guard_old) != 1:
            raise SystemExit("Unexpected taming success event layout")
        source = source.replace(guard_old, guard_new, 1)
    path.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    pet_changes = [["Scripts/Services/Pet Training/Gumps.cs","                    else if (PetTrainingHelper.CanControl(User, Creature, profile))\n                    {\n                        BaseGump.SendGump(new PetTrainingConfirmGump(User, 1157502, TrainingPoint.TrainPoint is MagicalAbility ? 1157566 : 1157503, () =>\n                            {\n                                if (PetTrainingHelper.ApplyTrainingPoint(Creature, TrainingPoint, Value))","                    else if (PetTrainingHelper.CanControl(User, Creature, profile))\n                    {\n                        var session = User.NetState;\n                        int approvedValue = Value;\n                        int approvedStart = StartValue;\n                        int approvedPoints = profile.TrainingPoints;\n                        int approvedSlots = Creature.ControlSlots;\n                        BaseGump.SendGump(new PetTrainingConfirmGump(User, 1157502, TrainingPoint.TrainPoint is MagicalAbility ? 1157566 : 1157503, () =>\n                            {\n                                if (session == null || User.NetState != session || !session.Running || session.IsDisposing ||\n                                    User.Deleted || !User.Alive || Creature.Deleted || !Creature.Alive || Creature.IsDeadPet ||\n                                    !Creature.Controlled || Creature.ControlMaster != User || Creature.Map != User.Map ||\n                                    !Creature.InRange(User.Location, 12) || World.Saving || World.Loading || Core.Closing ||\n                                    Server.Spells.SpellHelper.CheckCombat(User) || Server.Spells.SpellHelper.CheckCombat(Creature) ||\n                                    Creature.Aggressed.Count > 0 || Creature.Combatant != null ||\n                                    !ReferenceEquals(profile, PetTrainingHelper.GetTrainingProfile(Creature, true)) ||\n                                    !profile.CanApplyOptions || profile.TrainingPoints != approvedPoints ||\n                                    Creature.ControlSlots != approvedSlots ||\n                                    (!profile.HasIncreasedControlSlot && User.Followers >= User.FollowersMax) ||\n                                    !PetTrainingHelper.CanControl(User, Creature, profile))\n                                {\n                                    User.SendMessage(\"Pet training state changed. Reopen the training window.\");\n                                    return;\n                                }\n                                int current = -1;\n                                PetTrainingHelper.GetStartValue(TrainingPoint, Creature, ref current);\n                                if (current != approvedStart || approvedValue <= current ||\n                                    approvedValue > TrainingPoint.GetMax(Creature) || cost < 0 ||\n                                    cost != PetTrainingHelper.GetTotalCost(TrainingPoint, Creature, approvedValue, current) ||\n                                    cost > profile.TrainingPoints ||\n                                    (TrainingPoint.TrainPoint is SkillName && (scroll == null || scroll.Deleted ||\n                                      User.Backpack == null || scroll.Parent != User.Backpack)))\n                                {\n                                    User.SendMessage(\"Pet training requirements changed. Reopen the training window.\");\n                                    return;\n                                }\n                                if (PetTrainingHelper.ApplyTrainingPoint(Creature, TrainingPoint, approvedValue))"],["Scripts/Services/Pet Training/Gumps.cs","                    var trainProfile2 = PetTrainingHelper.GetTrainingProfile(Creature, true);\n                    trainProfile2.BeginTraining();","                    if (Creature.ControlMaster != User || !Creature.Controlled || !User.Alive ||\n                        Creature.Map != User.Map || !Creature.InRange(User.Location, 12)) return;\n                    var trainProfile2 = PetTrainingHelper.GetTrainingProfile(Creature, true);\n                    if (trainProfile2.HasBegunTraining) return;\n                    trainProfile2.BeginTraining();"],["Scripts/Services/Pet Training/Gumps.cs","                            if (trainProfile1 != null)\n                            {\n                                trainProfile1.EndTraining();","                            if (trainProfile1 != null && !Creature.Deleted && Creature.Controlled &&\n                                Creature.ControlMaster == User && User.Alive && Creature.Map == User.Map &&\n                                Creature.InRange(User.Location, 12))\n                            {\n                                trainProfile1.EndTraining();"],["Scripts/Mobiles/NPCs/AnimalTrainer.cs","return ((from.Followers + pet.ControlSlots) <= from.FollowersMax);","return pet != null && !pet.Deleted && pet.IsStabled && pet.StabledBy == from &&\n                !pet.Controlled && pet.Map == Map.Internal && from.Stabled.Contains(pet) &&\n                ((from.Followers + pet.ControlSlots) <= from.FollowersMax);"],["Scripts/Gumps/PetResurrectGump.cs","        private readonly BaseCreature m_Pet;","        private readonly BaseCreature m_Pet;\n        private readonly Mobile m_Recipient;"],["Scripts/Gumps/PetResurrectGump.cs","            this.m_Pet = pet;","            this.m_Pet = pet;\n            this.m_Recipient = from;"],["Scripts/Gumps/PetResurrectGump.cs","            Mobile from = state.Mobile;\n\n            if (info.ButtonID == 1)","            Mobile from = state == null ? null : state.Mobile;\n            if (from == null || from != m_Recipient || !from.Alive || from.Deleted ||\n                from.NetState != state || !state.Running || state.IsDisposing ||\n                from.Map != m_Pet.Map || !from.InRange(m_Pet, 12) ||\n                World.Saving || World.Loading || Core.Closing) return;\n\n            if (info.ButtonID == 1)"],["Scripts/Gumps/PetResurrectGump.cs","                this.m_Pet.ResurrectPet();\n\n                double decreaseAmount;","                this.m_Pet.ResurrectPet();\n                if (this.m_Pet.IsDeadPet) return;\n\n                double decreaseAmount;"]]
    planned = {}
    for rel, old, new in pet_changes:
        path = root / rel
        if path not in planned:
            raw = path.read_bytes()
            planned[path] = (raw, raw.decode("utf-8-sig").replace("\r\n", "\n"))
        raw, source = planned[path]
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise SystemExit("Unexpected pet training/stable source: " + rel)
        planned[path] = (raw, source.replace(old, new, 1))
    for path, (raw, source) in planned.items():
        path.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    # Keep player-owned, non-summoned pets fed and loyal without changing control skills.
    loyalty_path = root / "Scripts/Mobiles/Normal/BaseCreature.cs"
    raw = loyalty_path.read_bytes()
    source = raw.decode("utf-8-sig").replace("\r\n", "\n")
    for old, new in [["        [CommandProperty(AccessLevel.GameMaster)]\n        public int Loyalty { get { return m_Loyalty; } set { m_Loyalty = Math.Min(Math.Max(value, 0), MaxLoyalty); } }","        private bool PlayerPetNoFeeding { get { return Controlled && ControlMaster != null && ControlMaster.Player && !Summoned; } }\n\n        [CommandProperty(AccessLevel.GameMaster)]\n        public int Loyalty\n        {\n            get { return PlayerPetNoFeeding ? MaxLoyalty : m_Loyalty; }\n            set { m_Loyalty = PlayerPetNoFeeding ? MaxLoyalty : Math.Min(Math.Max(value, 0), MaxLoyalty); }\n        }"],["            chance -= (MaxLoyalty - m_Loyalty) * 10;","            chance -= (MaxLoyalty - Loyalty) * 10;"],["                                c.Loyalty -= (BaseCreature.MaxLoyalty / 10);","                                if (c.ControlMaster != null && c.ControlMaster.Player && !c.Summoned)\n                                {\n                                    c.Loyalty = BaseCreature.MaxLoyalty;\n                                    // No food needed even to start/finish bonding; retain native skill and time requirements.\n                                    Mobile master = c.ControlMaster;\n                                    if (c.IsBondable && !c.IsBonded && !c.IsDeadPet &&\n                                        (c.CurrentTameSkill <= 29.1 || master.Skills[SkillName.AnimalTaming].Base >= c.CurrentTameSkill ||\n                                         c.OverrideBondingReqs() || (Core.ML && master.Skills[SkillName.AnimalTaming].Value >= c.CurrentTameSkill)))\n                                    {\n                                        if (c.BondingBegin == DateTime.MinValue)\n                                            c.BondingBegin = DateTime.UtcNow;\n                                        else if (c.BondingBegin + c.BondingDelay <= DateTime.UtcNow)\n                                        {\n                                            c.IsBonded = true;\n                                            c.BondingBegin = DateTime.MinValue;\n                                            if (master.NetState != null) master.SendLocalizedMessage(1049666);\n                                        }\n                                    }\n                                }\n                                else\n                                    c.Loyalty -= (BaseCreature.MaxLoyalty / 10);"]]:
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise SystemExit("Unexpected pet loyalty layout: " + old[:100])
        source = source.replace(old, new, 1)
    loyalty_path.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    # Ancient Wyrm 100/4; no farm-only anger or subdue gate.
    legacy_wyrm = "            Tamable = true;\n            MinTameSkill = 110.0;\n            CurrentTameSkill = 110.0;\n            ControlSlotsMin = 5;\n            ControlSlotsMax = 5;\n            ControlSlots = 5;\n\n            SetSpecialAbility(SpecialAbility.DragonBreath);"
    legacy_farm_chance = "// Farm-only first-tame chance for Ancient Wyrm is 50% at skill 100.\n                            if (!(m_Creature is AncientWyrm && m_Creature.Owners.Count == 0 && Server.Custom.BritainTamingFarm.IsProtectedWild(m_Creature)))\n                                minSkill += 24.9;"
    for rel, old, new in [["Scripts/Mobiles/Normal/AncientWyrm.cs","            SetSpecialAbility(SpecialAbility.DragonBreath);","            Tamable = true;\n            MinTameSkill = 100.0;\n            CurrentTameSkill = 100.0;\n            ControlSlotsMin = 4;\n            ControlSlotsMax = 4;\n            ControlSlots = 4;\n\n            SetSpecialAbility(SpecialAbility.DragonBreath);"],["Scripts/Skills/AnimalTaming.cs","else if (creature.CanAngerOnTame && 0.95 >= Utility.RandomDouble())","else if (creature.CanAngerOnTame && !Server.Custom.BritainTamingFarm.IsProtectedWild(creature) && 0.95 >= Utility.RandomDouble())"],["Scripts/Skills/AnimalTaming.cs","return bc.SubdueBeforeTame && (bc.Hits > ((double)bc.HitsMax / 10));","return !Server.Custom.BritainTamingFarm.IsProtectedWild(bc) && bc.SubdueBeforeTame && (bc.Hits > ((double)bc.HitsMax / 10));"],["Scripts/Skills/AnimalTaming.cs","minSkill += 24.9;","// Farm-only first-tame chance for Ancient Wyrm and Greater Dragon is 50% at skill 100.\n                            if (!((m_Creature is AncientWyrm || m_Creature is GreaterDragon) && m_Creature.Owners.Count == 0 && Server.Custom.BritainTamingFarm.IsProtectedWild(m_Creature)))\n                                minSkill += 24.9;"],["Scripts/Mobiles/Normal/GreaterDragon.cs","            ControlSlots = 5;\n            MinTameSkill = 104.7;","            ControlSlotsMin = 4;\n            ControlSlotsMax = 4;\n            ControlSlots = 4;\n            MinTameSkill = 100.0;\n            CurrentTameSkill = 100.0;"]]:
        path = root / rel
        raw = path.read_bytes()
        source = raw.decode("utf-8-sig").replace("\r\n", "\n")
        if source.count(new) != 1:
            if rel.endswith("/AncientWyrm.cs") and source.count(legacy_wyrm) == 1:
                source = source.replace(legacy_wyrm, new, 1)
            elif rel.endswith('/AnimalTaming.cs') and old == 'minSkill += 24.9;' and source.count(legacy_farm_chance) == 1:
                source = source.replace(legacy_farm_chance, new, 1)
            elif source.count(old) == 1:
                source = source.replace(old, new, 1)
            else:
                raise SystemExit("Unexpected wyrm/farm taming layout: " + rel)
            path.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    # Mounts keep race, gender, faction, follower, range and native skill-gain checks.
    path = root / "Scripts/Skills/AnimalTaming.cs"
    raw = path.read_bytes()
    source = raw.decode("utf-8-sig").replace("\r\n", "\n")
    mount_changes = [
        ("BaseCreature creature = (BaseCreature)targeted;",
         "BaseCreature creature = (BaseCreature)targeted;\n                        // Cap only wild, tamable mounts, including already spawned animals.\n                        if (creature is BaseMount && creature.Tamable && !creature.Controlled && !creature.Summoned)\n                        {\n                            if (creature.MinTameSkill > 100.0) creature.MinTameSkill = 100.0;\n                            if (creature.CurrentTameSkill > 100.0) creature.CurrentTameSkill = 100.0;\n                        }"),
        ("                                minSkill += 24.9;",
         "                                minSkill += 24.9;\n\n                            // At the required skill, a completed mount taming roll is at least 50%.\n                            // Preserve higher native chances and normal skill gain.\n                            if (m_Creature is BaseMount && m_Tamer.Skills[SkillName.AnimalTaming].Value >= m_Creature.CurrentTameSkill)\n                                minSkill = Math.Min(minSkill, m_Tamer.Skills[SkillName.AnimalTaming].Value);")
    ]
    for old, new in mount_changes:
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise SystemExit("Unexpected mount taming layout: " + old)
        source = source.replace(old, new, 1)
    path.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    print("Mount requirement capped at 100; eligible completed taming rolls have at least 50% chance")
    print("Ancient Wyrm and Greater Dragon tamable at 100, four slots; farm anger/subdue gates disabled")
    print("Player pet feeding disabled; loyalty 100 and native delayed bonding without food")
    print("Pet training, stable and resurrection guards applied")
    print("Taming session and capacity guards applied")

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("--apply", action="store_true", required=True)
    apply(parser.parse_args().root)
