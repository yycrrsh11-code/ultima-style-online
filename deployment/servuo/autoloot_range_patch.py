#!/usr/bin/env python3
"""Guarded, idempotent server-only automatic gold lift range patch."""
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
    if s.count(hook + marker) == 1 and s.count(new_range) == 1:
        print("Automatic gold lift patch already applied")
        return
    if s.count(marker) != 1 or s.count(old_range) != 1 or "m_AutoLootGoldLift" in s:
        raise RuntimeError("Unexpected native lift source layout; refusing partial patch")
    s = s.replace(marker, hook + marker, 1).replace(old_range, new_range, 1)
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
