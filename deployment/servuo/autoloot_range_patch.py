#!/usr/bin/env python3
"""Guarded, idempotent server-only automatic corpse loot lift range patch."""
import argparse
from pathlib import Path

def patch(root, apply=False):
    path = Path(root) / "Server/Mobile.cs"
    raw = path.read_bytes()
    newline = "\r\n" if b"\r\n" in raw else "\n"
    s = raw.decode("utf-8-sig").replace("\r\n", "\n")
    marker = "\t\tpublic virtual void Lift(Item item, int amount, out bool rejected, out LRReason reject)"
    old_range = "else if (from.AccessLevel < AccessLevel.GameMaster && !from.InRange(item.GetWorldLocation(), 2))"
    new_range = "else if (from.AccessLevel < AccessLevel.GameMaster && !from.InRange(item.GetWorldLocation(), ReferenceEquals(item, m_AutoLootGoldLift) ? 4 : 2))"
    hook = """\t\tprivate Item m_AutoLootGoldLift;

\t\t// Called only by trusted server-side automatic loot, never by packet handlers.
\t\tpublic void LiftNearbyAutoLootGold(Item item, int amount, out bool rejected, out LRReason reject)
\t\t{
\t\t\trejected = true;
\t\t\treject = LRReason.Inspecific;
\t\t\tif (!Player || item == null || item.Deleted || Holding != null ||
\t\t\t\tm_AutoLootGoldLift != null || item.GetType().FullName != "Server.Items.Gold" ||
\t\t\t\t!(item.Parent is Container) || item.Map != Map ||
\t\t\t\t!InRange(item.GetWorldLocation(), 4))
\t\t\t\treturn;
\t\t\tm_AutoLootGoldLift = item;
\t\t\ttry { Lift(item, amount, out rejected, out reject); }
\t\t\tfinally { m_AutoLootGoldLift = null; }
\t\t}

"""
    # Accept pristine upstream and the exact previously installed gold-only patch.
    legacy_hook, legacy_range = hook, new_range
    hook = hook.replace("LiftNearbyAutoLootGold", "LiftNearbyAutoLootItem")
    hook = hook.replace('m_AutoLootGoldLift != null || item.GetType().FullName != "Server.Items.Gold" ||', 'm_AutoLootGoldLift != null || !item.Movable || item.Nontransferable ||')
    hook = hook.replace('!(item.Parent is Container) || item.Map != Map ||', '!(item.Parent is Container) || item.Parent.GetType().FullName != "Server.Items.Corpse" || item.Map != Map ||')
    hook = hook.replace("!InRange(item.GetWorldLocation(), 4)", "!InRange(item.GetWorldLocation(), 10)")
    new_range = new_range.replace("? 4 : 2", "? 10 : 2")
    if s.count(hook + marker) == 1 and s.count(new_range) == 1:
        print("Automatic corpse loot lift patch already applied")
        return
    if s.count(legacy_hook + marker) == 1 and s.count(legacy_range) == 1:
        s = s.replace(legacy_hook + marker, hook + marker, 1).replace(legacy_range, new_range, 1)
    elif s.count(marker) == 1 and s.count(old_range) == 1 and "m_AutoLootGoldLift" not in s:
        s = s.replace(marker, hook + marker, 1).replace(old_range, new_range, 1)
    else:
        raise RuntimeError("Unexpected native lift source layout; refusing partial patch")
    if apply:
        bom = b"\xef\xbb\xbf" if raw.startswith(b"\xef\xbb\xbf") else b""
        path.write_bytes(bom + s.replace("\n", newline).encode("utf-8"))
    print("Automatic gold lift layout verified" + (" and patched" if apply else ""))

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root")
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    patch(args.root, args.apply)
