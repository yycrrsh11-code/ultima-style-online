"""Consume one pooled reagent for Magery and Necromancy casts.
Migrate both the Heal-only and native-total pooled patches; preserve NPC, scroll, SpellStone, LRC,
arcane charge fallback and other magic schools. Apply idempotently.
"""
import argparse
from pathlib import Path

OLD_MARKER = "// UltimaStyle: one reagent for Heal and Greater Heal."
POOLED_MARKER = "// UltimaStyle: pooled eight Magery reagents; native total cost."
MARKER = "// UltimaStyle: one of eight Magery reagents per cast."
COMBINED_MARKER = "// UltimaStyle: one pooled reagent for Magery and Necromancy."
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
POOLED_BLOCK = """// UltimaStyle: pooled eight Magery reagents; native total cost.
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

BLOCK = """// UltimaStyle: one of eight Magery reagents per cast.
			if (this is MagerySpell)
			{
				if (m_Info.Amounts.Sum() <= 0)
					return m_Info.Amounts.Sum() == 0;

				Type[] pool = { Reagent.BlackPearl, Reagent.Bloodmoss, Reagent.Garlic,
					Reagent.Ginseng, Reagent.MandrakeRoot, Reagent.Nightshade,
					Reagent.SpidersSilk, Reagent.SulfurousAsh };
				foreach (Type reagent in pool)
				{
					if (pack.ConsumeTotal(reagent, 1))
						return true;
				}
				return false;
			}

			"""

COMBINED_BLOCK = """// UltimaStyle: one pooled reagent for Magery and Necromancy.
			if (this is MagerySpell || this is NecromancerSpell)
			{
				if (m_Info.Amounts.Sum() <= 0)
					return m_Info.Amounts.Sum() == 0;

				Type[] pool = this is NecromancerSpell
					? new Type[] { Reagent.BatWing, Reagent.GraveDust, Reagent.DaemonBlood,
						Reagent.NoxCrystal, Reagent.PigIron }
					: new Type[] { Reagent.BlackPearl, Reagent.Bloodmoss, Reagent.Garlic,
						Reagent.Ginseng, Reagent.MandrakeRoot, Reagent.Nightshade,
						Reagent.SpidersSilk, Reagent.SulfurousAsh };
				foreach (Type reagent in pool)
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
    present = [marker for marker in (OLD_MARKER, POOLED_MARKER, MARKER) if marker in normalized]
    if len(present) > 1 or any(normalized.count(marker) != 1 for marker in present):
        raise SystemExit("Duplicate or mixed reagent patches")
    for marker, previous in ((OLD_MARKER, OLD_BLOCK), (POOLED_MARKER, POOLED_BLOCK)):
        if marker in normalized:
            if previous + ANCHOR not in normalized:
                raise SystemExit("Unexpected existing reagent patch: " + marker)
            normalized = normalized.replace(previous + ANCHOR, ANCHOR, 1)
    if COMBINED_MARKER in normalized:
        if COMBINED_BLOCK + ANCHOR not in normalized:
            raise SystemExit("Unexpected existing combined reagent patch")
        print("Magery and Necromancy: one pooled reagent per cast already applied")
        return
    if MARKER in normalized:
        if BLOCK + ANCHOR not in normalized:
            raise SystemExit("Unexpected existing one-reagent patch")
        normalized = normalized.replace(BLOCK + ANCHOR, COMBINED_BLOCK + ANCHOR, 1)
        path.write_bytes(normalized.replace("\n", newline).encode("utf-8-sig" if bom else "utf-8"))
        print("Upgraded one-reagent patch: Magery and Necromancy")
        return
    start = normalized.index("public virtual bool ConsumeReagents()")
    end = normalized.index("public virtual double GetInscribeSkill", start)
    method = normalized[start:end]
    for guard in ("!m_Caster.Player", "m_Scroll != null", "AosAttribute.LowerRegCost", "pack == null", ANCHOR):
        if guard not in method:
            raise SystemExit("Missing native guard: " + guard)
    normalized = normalized.replace(ANCHOR, COMBINED_BLOCK + ANCHOR, 1)
    path.write_bytes(normalized.replace("\n", newline).encode("utf-8-sig" if bom else "utf-8"))
    print("Magery and Necromancy: one pooled reagent per cast; other schools unchanged")

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true", required=True)
    args = p.parse_args()
    apply(args.root)
