"""Pool the eight ordinary Magery reagents, preserving each spell\'s native total.
Migrate the old Heal-only patch; preserve NPC, scroll, SpellStone, LRC,
arcane charge fallback and other magic schools. Apply idempotently.
"""
import argparse
from pathlib import Path

OLD_MARKER = "// UltimaStyle: one reagent for Heal and Greater Heal."
MARKER = "// UltimaStyle: pooled eight Magery reagents; native total cost."
ANCHOR = "if (pack.ConsumeTotal(m_Info.Reagents, m_Info.Amounts) == -1)"
OLD_BLOCK = """// UltimaStyle: one reagent for Heal and Greater Heal.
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
BLOCK = """// UltimaStyle: pooled eight Magery reagents; native total cost.
			if (this is MagerySpell)
			{
				int remaining = m_Info.Amounts.Sum();
				if (remaining <= 0)
					return remaining == 0;

				Type[] pool = { Reagent.BlackPearl, Reagent.Bloodmoss, Reagent.Garlic,
					Reagent.Ginseng, Reagent.MandrakeRoot, Reagent.Nightshade,
					Reagent.SpidersSilk, Reagent.SulfurousAsh };
				var types = new List<Type>();
				var amounts = new List<int>();
				foreach (Type reagent in pool.Distinct())
				{
					int take = Math.Min(remaining, pack.GetAmount(reagent));
					if (take <= 0)
						continue;
					types.Add(reagent);
					amounts.Add(take);
					remaining -= take;
					if (remaining == 0)
						break;
				}

				// Native ConsumeTotal prechecks all allocated stacks before consuming.
				return remaining == 0 && pack.ConsumeTotal(types.ToArray(), amounts.ToArray()) == -1;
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
    if normalized.count(OLD_MARKER) > 1 or normalized.count(MARKER) > 1:
        raise SystemExit("Duplicate reagent patch")
    if OLD_MARKER in normalized:
        if OLD_BLOCK + ANCHOR not in normalized or MARKER in normalized:
            raise SystemExit("Unexpected existing legacy heal patch")
        normalized = normalized.replace(OLD_BLOCK + ANCHOR, ANCHOR, 1)
    if MARKER in normalized:
        if BLOCK + ANCHOR not in normalized:
            raise SystemExit("Unexpected existing pooled reagent patch")
        print("Pooled Magery reagent patch already applied")
        return
    start = normalized.index("public virtual bool ConsumeReagents()")
    end = normalized.index("public virtual double GetInscribeSkill", start)
    method = normalized[start:end]
    for guard in ("!m_Caster.Player", "m_Scroll != null", "AosAttribute.LowerRegCost", "pack == null", ANCHOR):
        if guard not in method:
            raise SystemExit("Missing native guard: " + guard)
    normalized = normalized.replace(ANCHOR, BLOCK + ANCHOR, 1)
    path.write_bytes(normalized.replace("\n", newline).encode("utf-8-sig" if bom else "utf-8"))
    print("Magery: pooled eight reagents, native total cost; other schools unchanged")

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true", required=True)
    args = p.parse_args()
    apply(args.root)
