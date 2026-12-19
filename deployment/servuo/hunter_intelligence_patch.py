#!/usr/bin/env python3
"""Add read-only outcome observers for the server hunt; idempotent."""
import argparse
from pathlib import Path
import re

EDITS = [["Scripts/Spells/Base/Spell.cs","        public Func<bool> HuntCastGuard { get; set; }","        public Func<bool> HuntCastGuard { get; set; }\n        public Action<Mobile,int> HuntDamageObserver { get; set; }\n        public Action<string> HuntFailureObserver { get; set; }"],["Scripts/Spells/Base/Spell.cs","            Server.SpellTrace.Log(m_Caster, \"fizzle\", GetType().Name, \"마법 발동 실패: 시전 상태 또는 마법 숙련도를 확인하세요.\");","            Server.SpellTrace.Log(m_Caster, \"fizzle\", GetType().Name, \"마법 발동 실패: 시전 상태 또는 마법 숙련도를 확인하세요.\");\n            HuntFailureObserver?.Invoke(\"마법 발동 실패\");"],["Scripts/Spells/Base/Spell.cs","                Server.SpellTrace.Log(m_Caster, \"no-reagents\", GetType().Name, \"마법 실패: 시약 부족\");","                Server.SpellTrace.Log(m_Caster, \"no-reagents\", GetType().Name, \"마법 실패: 시약 부족\");\n                HuntFailureObserver?.Invoke(\"시약 부족\");"],["Scripts/Spells/Base/Spell.cs","                Server.SpellTrace.Log(m_Caster, \"no-mana\", GetType().Name, \"마법 실패: 마나 부족\");","                Server.SpellTrace.Log(m_Caster, \"no-mana\", GetType().Name, \"마법 실패: 마나 부족\");\n                HuntFailureObserver?.Invoke(\"마나 부족\");"],["Scripts/Spells/Base/SpellHelper.cs","                Server.SpellTrace.Log(from, \"damage\", \"raw=\" + iDamage + \" applied=\" + damageGiven + (target == null ? \"\" : \" target=\" + target.GetType().Name + \" energyResist=\" + target.EnergyResistance + \" fireResist=\" + target.FireResistance));","                Server.SpellTrace.Log(from, \"damage\", \"raw=\" + iDamage + \" applied=\" + damageGiven + (target == null ? \"\" : \" target=\" + target.GetType().Name + \" energyResist=\" + target.EnergyResistance + \" fireResist=\" + target.FireResistance));\n                if (target != null) spell?.HuntDamageObserver?.Invoke(target,damageGiven);"],["Scripts/Spells/Base/SpellHelper.cs","                Server.SpellTrace.Log(m_From, \"damage\", \"raw=\" + m_Damage + \" applied=\" + damageGiven + (target == null ? \"\" : \" target=\" + target.GetType().Name + \" energyResist=\" + target.EnergyResistance + \" fireResist=\" + target.FireResistance));","                Server.SpellTrace.Log(m_From, \"damage\", \"raw=\" + m_Damage + \" applied=\" + damageGiven + (target == null ? \"\" : \" target=\" + target.GetType().Name + \" energyResist=\" + target.EnergyResistance + \" fireResist=\" + target.FireResistance));\n                if (target != null) m_Spell?.HuntDamageObserver?.Invoke(target,damageGiven);"]]

def apply(root, write):
    pending = {}
    for path, old, new in EDITS:
        p = root / path
        if p not in pending:
            raw = p.read_bytes()
            pending[p] = (raw, raw.decode("utf-8-sig"))
        raw, src = pending[p]
        normalized = src.replace("\r\n", "\n")
        if normalized.count(new) == 1:
            continue
        if normalized.count(old) != 1:
            raise RuntimeError("Unexpected hunt observer anchor: " + path + " " + old[:100])
        match = re.search(r"\r?\n".join(re.escape(line) for line in old.split("\n")), src)
        nl = "\r\n" if "\r\n" in src else "\n"
        pending[p] = (raw, src[:match.start()] + new.replace("\n", nl) + src[match.end():])
    for p, (raw, src) in pending.items():
        data = src.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8")
        if write and data != raw:
            p.write_bytes(data)
    print("Hunt intelligence observers checked" + (" and applied" if write else ""))

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    apply(args.root, args.apply)
