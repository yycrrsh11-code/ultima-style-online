#!/usr/bin/env python3
"""Install skill-based pure-mage bonuses before native spell attribute caps."""
import argparse
from pathlib import Path

def apply(root, write):
    path = root / "Scripts/Spells/Base/Spell.cs"
    raw = path.read_bytes()
    source = raw.decode("utf-8-sig")
    edits = [
        ("int lmc = AosAttributes.GetValue(m_Caster, AosAttribute.LowerManaCost);",
         "int lmc = AosAttributes.GetValue(m_Caster, AosAttribute.LowerManaCost) + MobilePureMage.ManaReduction(m_Caster, CastSkill);"),
        ("int fcr = AosAttributes.GetValue(m_Caster, AosAttribute.CastRecovery);",
         "int fcr = AosAttributes.GetValue(m_Caster, AosAttribute.CastRecovery) + MobilePureMage.CastRecovery(m_Caster, CastSkill);"),
        ("int fc = AosAttributes.GetValue(m_Caster, AosAttribute.CastSpeed);",
         "int fc = AosAttributes.GetValue(m_Caster, AosAttribute.CastSpeed) + MobilePureMage.CastSpeed(m_Caster, CastSkill);"),
    ]
    for before, after in edits:
        if source.count(after) == 1:
            continue
        if source.count(before) != 1:
            raise RuntimeError("Unexpected pure mage source anchor: " + before)
        source = source.replace(before, after, 1)
    encoded = source.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8")
    if write and raw != encoded:
        path.write_bytes(encoded)
    print("Pure mage checked" + (" and applied" if write else ""))

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true")
    a = p.parse_args()
    apply(a.root, a.apply)
