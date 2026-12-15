"""Limit normal player Heal and Greater Heal to one available native reagent.

Preserve original NPC, scroll, SpellStone, LRC and other spell behavior.
Apply twice safely; refuse unexpected upstream code instead of guessing.
"""
import argparse
from pathlib import Path

MARKER = "// UltimaStyle: one reagent for Heal and Greater Heal."
ANCHOR = "if (pack.ConsumeTotal(m_Info.Reagents, m_Info.Amounts) == -1)"
BLOCK = """// UltimaStyle: one reagent for Heal and Greater Heal.
			if (this is Server.Spells.First.HealSpell || this is Server.Spells.Fourth.GreaterHealSpell)
			{
				foreach (Type reagent in m_Info.Reagents)
				{
					if (pack.ConsumeTotal(reagent, 1))
						return true;
				}
				return false;
			}

			"""

def apply(root):
    path = root / "Scripts/Spells/Base/Spell.cs"
    raw = path.read_bytes()
    bom = raw.startswith(b"\xef\xbb\xbf")
    source = raw.decode("utf-8-sig")
    newline = "\r\n" if "\r\n" in source else "\n"
    normalized = source.replace("\r\n", "\n")
    if normalized.count(ANCHOR) != 1:
        raise SystemExit("Unexpected native reagent consumption anchor")
    if normalized.count(MARKER) > 1:
        raise SystemExit("Duplicate heal patch")
    if MARKER in normalized:
        if BLOCK + ANCHOR not in normalized:
            raise SystemExit("Unexpected existing heal patch")
        print("Heal reagent patch already applied")
        return
    start = normalized.index("public virtual bool ConsumeReagents()")
    end = normalized.index("public virtual double GetInscribeSkill", start)
    method = normalized[start:end]
    for guard in ("!m_Caster.Player", "m_Scroll != null", "AosAttribute.LowerRegCost", "pack == null", ANCHOR):
        if guard not in method:
            raise SystemExit("Missing native guard: " + guard)
    normalized = normalized.replace(ANCHOR, BLOCK + ANCHOR, 1)
    path.write_bytes(normalized.replace("\n", newline).encode("utf-8-sig" if bom else "utf-8"))
    print("Heal and Greater Heal: consume exactly one available reagent; other spells unchanged")

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true", required=True)
    args = p.parse_args()
    apply(args.root)
