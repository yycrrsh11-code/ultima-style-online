#!/usr/bin/env python3
"""Trace player spells and apply a bounded direct PvE spell damage multiplier."""
import argparse
from pathlib import Path
EDITS = [["Scripts/Spells/Base/Spell.cs","public virtual bool Cast()\n\t\t{\n\t\t\tm_StartCastTime = Core.TickCount;","public virtual bool Cast()\n\t\t{\n            Server.SpellTrace.Log(m_Caster, \"cast-request\", GetType().Name);\n\t\t\tm_StartCastTime = Core.TickCount;"],["Scripts/Spells/Base/Spell.cs","                    m_State = SpellState.Casting;\n                    m_Caster.Spell = this;","                    m_State = SpellState.Casting;\n                    m_Caster.Spell = this;\n                    Server.SpellTrace.Log(m_Caster, \"cast-start\", GetType().Name);"],["Scripts/Spells/Base/Spell.cs","                        m_Spell.OnCast();\n                    }","                        Server.SpellTrace.Log(m_Spell.Caster, \"cast-complete\", m_Spell.GetType().Name);\n                        m_Spell.OnCast();\n                    }"],["Scripts/Spells/Base/Spell.cs","public virtual void DoFizzle()\n\t\t{","public virtual void DoFizzle()\n\t\t{\n            Server.SpellTrace.Log(m_Caster, \"fizzle\", GetType().Name, \"마법 발동 실패: 시전 상태 또는 마법 숙련도를 확인하세요.\");"],["Scripts/Spells/Base/Spell.cs","else if (!ConsumeReagents())\n\t\t\t{","else if (!ConsumeReagents())\n\t\t\t{\n                Server.SpellTrace.Log(m_Caster, \"no-reagents\", GetType().Name, \"마법 실패: 시약 부족\");"],["Scripts/Spells/Base/Spell.cs","else if (m_Caster.Mana < mana)\n\t\t\t{","else if (m_Caster.Mana < mana)\n\t\t\t{\n                Server.SpellTrace.Log(m_Caster, \"no-mana\", GetType().Name, \"마법 실패: 마나 부족\");"],["Scripts/Spells/Base/Spell.cs","else if (CheckFizzle())\n\t\t\t{\n\t\t\t\tm_Caster.Mana -= mana;","else if (CheckFizzle())\n\t\t\t{\n\t\t\t\tm_Caster.Mana -= mana;\n                Server.SpellTrace.Log(m_Caster, \"sequence-ok\", GetType().Name + \" manaCost=\" + mana);"],["Scripts/Spells/Base/Spell.cs","public void Disturb(DisturbType type, bool firstCircle, bool resistable)\n\t\t{","public void Disturb(DisturbType type, bool firstCircle, bool resistable)\n\t\t{\n            if (m_State == SpellState.Casting || m_State == SpellState.Sequencing)\n                Server.SpellTrace.Log(m_Caster, \"interrupt-request\", GetType().Name + \" reason=\" + type);"],["Server/Network/PacketHandlers.cs","\t\t\t\t\t\t// Prevent fake target, reported by AssistUO Team!\n\t\t\t\t\t\treturn;","\t\t\t\t\t\t// Prevent fake target, reported by AssistUO Team!\n                        if (from.Spell != null)\n                            Server.SpellTrace.Log(from, \"target-id-mismatch\", \"expected=\" + t.TargetID + \" received=\" + targetID, \"마법 대상 정보가 일치하지 않습니다. 다시 지정해 주세요.\");\n\t\t\t\t\t\treturn;"],["Server/Network/PacketHandlers.cs","\t\t\t\t\t\tt.Invoke(from, toTarget);","                        if (from.Spell != null)\n                            Server.SpellTrace.Log(from, \"target-received\", \"id=\" + targetID + \" target=\" + serial);\n\t\t\t\t\t\tt.Invoke(from, toTarget);"],["Server/Network/PacketHandlers.cs","\t\t}\n\n\t\tpublic static void DisplayGumpResponse(NetState state, PacketReader pvSrc)","            else if (from.Spell != null)\n                Server.SpellTrace.Log(from, \"no-active-target\", \"id=\" + targetID, \"마법 대상 지정이 만료되었습니다. 다시 시전해 주세요.\");\n\t\t}\n\n\t\tpublic static void DisplayGumpResponse(NetState state, PacketReader pvSrc)"],["Server/Targeting/Target.cs","OnTargetOutOfRange(from, targeted);","if (from.Spell != null) Server.SpellTrace.Log(from, \"out-of-range\", \"target validation\", \"마법 실패: 대상이 사거리 밖에 있습니다.\");\n\t\t\t\t\tOnTargetOutOfRange(from, targeted);"],["Server/Targeting/Target.cs","OnCantSeeTarget(from, targeted);","if (from.Spell != null) Server.SpellTrace.Log(from, \"not-visible\", \"target validation\", \"마법 실패: 대상이 보이지 않습니다.\");\n\t\t\t\t\tOnCantSeeTarget(from, targeted);"],["Server/Targeting/Target.cs","OnTargetOutOfLOS(from, targeted);","if (from.Spell != null) Server.SpellTrace.Log(from, \"line-of-sight\", \"target validation\", \"마법 실패: 벽 또는 지형에 시야가 막혔습니다.\");\n\t\t\t\t\tOnTargetOutOfLOS(from, targeted);"],["Server/Targeting/Target.cs","\t\t\t\t\tOnTarget(from, targeted);\n\t\t\t\t}\n\t\t\t}","\t\t\t\t\tif (from.Spell != null) Server.SpellTrace.Log(from, \"target-accepted\", \"target validation passed\");\n\t\t\t\t\tOnTarget(from, targeted);\n\t\t\t\t}\n                else if (from.Spell != null)\n                    Server.SpellTrace.Log(from, \"region-denied\", \"target validation\", \"마법 실패: 지역 규칙이 대상을 차단했습니다.\");\n\t\t\t}"],["Scripts/Spells/Base/SpellHelper.cs","int damageGiven = AOS.Damage(damageable, from, iDamage, phys, fire, cold, pois, nrgy, chaos, direct, dtype);","int damageGiven = AOS.Damage(damageable, from, iDamage, phys, fire, cold, pois, nrgy, chaos, direct, dtype);\n                Server.SpellTrace.Log(from, \"damage\", \"raw=\" + iDamage + \" applied=\" + damageGiven + (target == null ? \"\" : \" target=\" + target.GetType().Name + \" energyResist=\" + target.EnergyResistance + \" fireResist=\" + target.FireResistance));"],["Scripts/Spells/Base/SpellHelper.cs","int damageGiven = AOS.Damage(m_Target, m_From, m_Damage, m_Phys, m_Fire, m_Cold, m_Pois, m_Nrgy, m_Chaos, m_Direct, dtype);","int damageGiven = AOS.Damage(m_Target, m_From, m_Damage, m_Phys, m_Fire, m_Cold, m_Pois, m_Nrgy, m_Chaos, m_Direct, dtype);\n                Server.SpellTrace.Log(m_From, \"damage\", \"raw=\" + m_Damage + \" applied=\" + damageGiven + (target == null ? \"\" : \" target=\" + target.GetType().Name + \" energyResist=\" + target.EnergyResistance + \" fireResist=\" + target.FireResistance));"]]
HELPER = "using System;\nnamespace Server\n{\n    public static class SpellTrace\n    {\n        public static void Log(Mobile m, string stage, string detail, string message = null)\n        {\n            if (m == null || !m.Player || m.NetState == null) return;\n            Console.WriteLine(\"SpellTrace: player={0} stage={1} {2}\", m.Serial, stage, detail);\n            if (message != null) m.SendMessage(38, message);\n        }\n    }\n}\n"

def apply(root):
    pending = {}
    for name, old, new in EDITS:
        path = root / name
        if path not in pending:
            raw = path.read_bytes()
            pending[path] = [raw.decode("utf-8-sig").replace("\r\n", "\n"), raw]
        source, raw = pending[path]
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise RuntimeError("Unexpected spell diagnostics source: " + name + " " + old[:60])
        pending[path][0] = source.replace(old, new, 1)
    # Keep original diagnostics edits intact so upgrading existing installs is idempotent.
    spell_helper = root / "Scripts/Spells/Base/SpellHelper.cs"
    source, raw = pending[spell_helper]
    pve_edits = [
        [
            "        public static void Damage(Spell spell, Mobile target, double damage)",
            "        // Direct player spell damage against uncontrolled PvE creatures only.\n        private static int ScalePlayerPveSpellDamage(Spell spell, Mobile from, Mobile target, int damage)\n        {\n            BaseCreature creature = target as BaseCreature;\n            if (spell == null || from == null || !from.Player || spell.Caster != from ||\n                creature == null || creature.Player || creature.Controlled || creature.Summoned ||\n                creature.ControlMaster != null || creature.SummonMaster != null ||\n                creature is BaseVendor || damage <= 0)\n                return damage;\n\n            return damage > int.MaxValue / 2 ? int.MaxValue : damage * 2;\n        }\n\n        public static void Damage(Spell spell, Mobile target, double damage)"
        ],
        [
            "                target.Damage(iDamage, from);",
            "                iDamage = ScalePlayerPveSpellDamage(spell, from, target, iDamage);\n                target.Damage(iDamage, from);"
        ],
        [
            "                m_Target.Damage(m_Damage);",
            "                m_Damage = ScalePlayerPveSpellDamage(m_Spell, m_From, m_Target, m_Damage);\n                m_Target.Damage(m_Damage);"
        ],
        [
            "                int damageGiven = AOS.Damage(damageable, from, iDamage, phys, fire, cold, pois, nrgy, chaos, direct, dtype);",
            "                iDamage = ScalePlayerPveSpellDamage(spell, from, target, iDamage);\n                int damageGiven = AOS.Damage(damageable, from, iDamage, phys, fire, cold, pois, nrgy, chaos, direct, dtype);"
        ],
        [
            "                int damageGiven = AOS.Damage(m_Target, m_From, m_Damage, m_Phys, m_Fire, m_Cold, m_Pois, m_Nrgy, m_Chaos, m_Direct, dtype);",
            "                m_Damage = ScalePlayerPveSpellDamage(m_Spell, m_From, target, m_Damage);\n                int damageGiven = AOS.Damage(m_Target, m_From, m_Damage, m_Phys, m_Fire, m_Cold, m_Pois, m_Nrgy, m_Chaos, m_Direct, dtype);"
        ]
    ]
    for old, new in pve_edits:
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise RuntimeError("Unexpected PvE spell damage source: " + old[:80])
        source = source.replace(old, new, 1)
    pending[spell_helper][0] = source
    helper = root / "Server/SpellTrace.cs"
    if helper.exists() and helper.read_text(encoding="utf-8-sig") != HELPER:
        raise RuntimeError("Existing unrelated SpellTrace.cs; refusing overwrite")
    for path, (source, raw) in pending.items():
        path.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    helper.write_text(HELPER, encoding="utf-8")
    print("Spell trace: cast, target validation, resource checks, interruption and damage")
    print("PvE spell damage: 2x direct player spells; PvP, pets, summons and NPC casters unchanged")

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true", required=True)
    apply(p.parse_args().root)
