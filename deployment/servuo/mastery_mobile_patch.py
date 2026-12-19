#!/usr/bin/env python3
"""Install mobile mastery integration, retaining native spell and save behavior."""
import argparse
import re
from pathlib import Path

def apply(root, write):
    pending = {}
    def edit(path, old, new):
        p = root / path
        if p not in pending:
            raw = p.read_bytes()
            pending[p] = (raw, raw.decode("utf-8-sig"))
        raw, src = pending[p]
        normalized = src.replace("\r\n", "\n")
        if normalized.count(new) == 1:
            return
        if normalized.count(old) != 1:
            raise RuntimeError("Unexpected mastery source anchor: " + path + " : " + old[:80])
        match = re.search(r"\r?\n".join(re.escape(line) for line in old.split("\n")), src)
        newline = "\r\n" if "\r\n" in match.group() else "\n"
        pending[p] = (raw, src[:match.start()] + new.replace("\n", newline) + src[match.end():])

    core = "Scripts/Spells/Skill Masteries/Core/"
    info = core + "MasteryInfo.cs"
    edit(info, "return m.Skills[skill].HasLearnedMastery();", "return GetMasteryLevel(m, skill) > 0;")
    edit(info, "return m.Skills[skill].HasLearnedVolume(volume);", "return GetMasteryLevel(m, skill) >= Math.Max(1, volume);")
    edit(info, "return info != null && m.Skills[info.MasterySkill].HasLearnedMastery();", "return info != null && HasLearned(m, info.MasterySkill);")
    edit(info, "return m.Skills[name].VolumeLearned;", """if (m == null || m.Skills == null || !Skills.Contains(name))
                return 0;
            Skill skill = m.Skills[name];
            if (!(m is PlayerMobile))
                return skill.VolumeLearned;
            if (skill.Base < MinSkillRequirement)
                return 0;
            int earned = skill.Base >= 120 ? 3 : skill.Base >= 100 ? 2 : 1;
            // Do not overwrite saved primer progress or count equipment bonuses.
            return Math.Min(3, Math.Max(earned, skill.VolumeLearned));""")
    edit(info, "if (GetMasteryLevel(m, skill) < volume)", "if (m.Skills[skill].VolumeLearned < volume && GetMasteryLevel(m, skill) < volume)")
    edit(info, "                ColUtility.Free(list);\n                RemovePassiveBuffs(m);", "                RemovePassiveBuffs(m);")
    edit(info, "            SkillName mastery = m.Skills.CurrentMastery;\n\n            MasteryInfo info = Infos.FirstOrDefault", """            SkillName mastery = m.Skills.CurrentMastery;
            if (!HasLearned(m, mastery))
                return PassiveSpell.None;

            MasteryInfo info = Infos.FirstOrDefault""")
    edit(info, "return m.Skills.CurrentMastery == SkillName.Bushido;", "return m.Skills.CurrentMastery == SkillName.Bushido && HasLearned(m, SkillName.Bushido);")
    edit(info, "spellID == 715 || spellID == 716 || spellID == 732", "spellID == 715 || spellID == 717 || spellID == 732")
    select = core + "SelectMasteryGump.cs"
    edit(select, "sk.IsMastery && sk.VolumeLearned > 0", "sk.IsMastery && MasteryInfo.HasLearned(User, skName)")
    edit(select, """            SkillName n = (SkillName)info.ButtonID - 1;
            SkillName current = User.Skills.CurrentMastery;

            if (n == current)
            {
                User.Skills.CurrentMastery = SkillName.Alchemy;
                MasteryInfo.OnMasteryChanged(User, current);
            }
            else if (User.Skills[n].Base >= MasteryInfo.MinSkillRequirement)
            {
                User.SendLocalizedMessage(1155886, User.Skills[n].Info.Name); // Your active skill mastery is now set to ~1_MasterySkill~!
                User.Skills.CurrentMastery = n;

                MasteryInfo.OnMasteryChanged(User, current);

                BookOfMasteries.AddToCooldown(User);
            }
            else
                User.SendLocalizedMessage(1156236, String.Format("{0}\\t{1}", MasteryInfo.MinSkillRequirement.ToString(), User.Skills[n].Info.Name)); // You need at least ~1_SKILL_REQUIREMENT~ ~2_SKILL_NAME~ skill to use that mastery.""".replace("\\\\t","\\t"), """            SkillName n = (SkillName)(info.ButtonID - 1);
            if (!MasteryInfo.Skills.Contains(n))
                return;
            MobileMastery.Select(User, n == User.Skills.CurrentMastery ? SkillName.Alchemy : n);""")
    move = core + "SkillMasteryMove.cs"
    edit(move, "if (from.Player && from.Skills.CurrentMastery != MoveSkill)", "if (from.Player && (from.Skills.CurrentMastery != MoveSkill || !MasteryInfo.HasLearned(from, MoveSkill)))")
    spell = core + "SkillMasterySpell.cs"
    edit(spell, "        public UpkeepTimer Timer { get; set; }", """        // Only automatic hunt casts set these; ordinary casting is unchanged.
        public bool MobileAuto { get; set; }
        public Func<bool> MobileAutoGuard { get; set; }
        public Mobile MobileAutoTarget { get; set; }
        public UpkeepTimer Timer { get; set; }""")
    edit(spell, "else if (Target != null && !Caster.InRange(Target.Location, PartyRange))", "else if (Target != null && (Target.Map != Caster.Map || !Caster.InRange(Target.Location, PartyRange)))")
    edit(spell, "else if (Caster.Player && Caster.Skills[CastSkill].Value < RequiredSkill)\n            {\n                Expire();", """else if (Caster.Player && (Caster.Skills[CastSkill].Value < RequiredSkill ||
                !MasteryInfo.HasLearned(Caster, CastSkill) || Caster.Skills.CurrentMastery != CastSkill))
            {
                Expire();""")
    edit(spell, "else if (Caster.Mana < upkeep)", """else if (Caster.Mana < upkeep || (MobileAuto && Caster is PlayerMobile autoOwner &&
                (!MobileMastery.Enabled(autoOwner) || (upkeep > 0 && Caster.Mana - upkeep < MobileMastery.Reserve(Caster)))))""")
    player = "Scripts/Mobiles/PlayerMobile.cs"
    edit(player, "Skills.CurrentMastery == skill && Skills[skill].Value < MasteryInfo.MinSkillRequirement",
        "Skills.CurrentMastery == skill && Skills[skill].Base < MasteryInfo.MinSkillRequirement")
    edit(info, "            if ((int)m.Skills.CurrentMastery > 0)\n                OnMasteryChanged(m, m.Skills.CurrentMastery);", """            if ((int)m.Skills.CurrentMastery > 0)
            {
                SkillName old = m.Skills.CurrentMastery;
                if (!HasLearned(m, old))
                    m.Skills.CurrentMastery = SkillName.Alchemy;
                OnMasteryChanged(m, old);
            }""")
    # Native cast timer rechecks the exact hunt and target immediately before effect execution.
    base = "Scripts/Spells/Base/Spell.cs"
    edit(base, "                    if (m_Spell.InstantTarget == null || !m_Spell.OnCastInstantTarget())", """                    if (m_Spell is SkillMasteries.SkillMasterySpell mobileMastery && mobileMastery.MobileAuto)
                    {
                        var guard = mobileMastery.MobileAutoGuard;
                        mobileMastery.MobileAutoGuard = null;
                        if (guard == null || !guard())
                            m_Spell.FinishSequence();
                        else
                            m_Spell.OnCast();
                    }
                    else if (m_Spell.InstantTarget == null || !m_Spell.OnCastInstantTarget())""")
    for bard in ("Tribulation.cs", "Despair.cs"):
        path = "Scripts/Spells/Skill Masteries/BardSpells/" + bard
        edit(path, "\t\t\t\tCaster.Target = new InternalTarget(this);", """                if (MobileAuto && MobileAutoTarget != null)
                {
                    Mobile enemy = MobileAutoTarget;
                    MobileAutoTarget = null;
                    new InternalTarget(this).Invoke(Caster, enemy);
                }
                else
                    Caster.Target = new InternalTarget(this);""")

    hunt = "Scripts/Custom/AutoHuntPets.cs"
    edit(hunt, '                AddLabel(18,448,63,"현재 상태  " + AutoHuntPets.HuntStatus(p));', '''                AddLabel(18,448,63,"현재 상태  " + AutoHuntPets.HuntStatus(p));
                Button(180, 410, 27, "마스터리");''')
    edit(hunt, "                    case 26: MobilePetTraining.Open(owner); return;\n                    case 28: f.LootMode = (f.LootMode + 1) % 4; break;\n                    default: return;", """                    case 26: MobilePetTraining.Open(owner); return;
                    case 27: MobileMastery.Open(owner); return;
                    case 28: f.LootMode = (f.LootMode + 1) % 4; break;
                    default: return;""")
    edit(hunt, "                        int requiredVolume = MasteryInfo.GetVolume(info.SpellID, info.MasterySkill);\n", "                        // Mastery volume is effectiveness, not an individual spell unlock.\n")
    edit(hunt, "MasteryInfo.HasLearned(owner, info.MasterySkill, requiredVolume)", "MasteryInfo.HasLearned(owner, info.MasterySkill)")
    edit(hunt, "                MasteryInfo info = MasteryInfo.GetInfo(unchecked((int)clientSpellID) - 1);", "                MasteryInfo info = MasteryInfo.GetInfo(unchecked((int)clientSpellID) - 1, owner.Skills.CurrentMastery);")
    edit(hunt, "            if (now >= h.NextPetStep && AutoDiscordance.ApproachPet(p, h.Center, h.Radius))", """            if (p.Spell is SkillMasterySpell masteryCast && masteryCast.MobileAuto) return;
            if (now >= h.NextPetStep && AutoDiscordance.ApproachPet(p, h.Center, h.Radius))""")
    edit(hunt, "            if (h.Mage) MageAttack(p,h,best,now);", """            if (!treating && h.ServerMode && !h.Emergency && !h.Trip.InTown &&
                h.Trip.GatherUntil == 0 && !p.Poisoned && p.Hits * 100L > p.HitsMax *
                (long)AutoDiscordance.Profile(p).Self && now >= h.NextCast &&
                StillMasteryTarget(p,h,best) && MobileMastery.TryAuto(p,best,now,() => StillMasteryTarget(p,h,best)))
            {
                h.NextCast = now + 1200;
                return;
            }
            if (h.Mage) MageAttack(p,h,best,now);""")
    edit(hunt, "        private static void SendHuntOrder(PlayerMobile owner, AutoHuntSession hunt, BaseCreature pet, BaseCreature enemy)", """        private static bool StillMasteryTarget(PlayerMobile owner, AutoHuntSession hunt, BaseCreature enemy)
        {
            lock (RateLimitLock)
                if (!Sessions.TryGetValue(owner.Serial, out var active) || active != hunt) return false;
            return ActiveOwner(owner.NetState,owner) && owner.Alive && owner.Warmode && !owner.Hidden &&
                owner.Map == hunt.Map && hunt.Contains(owner.Location) && hunt.Focus == enemy &&
                hunt.ServerMode && !hunt.Emergency && !hunt.Trip.InTown && hunt.Trip.GatherUntil == 0 &&
                !owner.Poisoned && owner.Hits * 100L > owner.HitsMax * (long)AutoDiscordance.Profile(owner).Self &&
                (owner.Combatant == null || owner.Combatant is BaseCreature fighting && !fighting.Controlled && !fighting.Summoned) &&
                enemy != null && !enemy.Deleted && enemy.Alive && NextEnemy(owner,enemy,hunt) &&
                owner.CanSee(enemy) && owner.InLOS(enemy);
        }

        private static void SendHuntOrder(PlayerMobile owner, AutoHuntSession hunt, BaseCreature pet, BaseCreature enemy)""")
    for p, (raw, src) in pending.items():
        encoded = src.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8")
        if write and encoded != raw:
            p.write_bytes(encoded)
    print("Mobile mastery checked" + (" and applied" if write else ""))

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    apply(args.root, args.apply)
