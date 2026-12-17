#!/usr/bin/env python3
"""Safe town logout and established player background inactivity grace."""
import argparse
from pathlib import Path

EDITS = [
    ("Scripts/Mobiles/PlayerMobile.cs", "\t\tpublic override TimeSpan GetLogoutDelay()\n\t\t{\n\t\t\tif (Young || BedrollLogout || BlanketOfDarknessLogout || TestCenter.Enabled)", "\t\tpublic override TimeSpan GetLogoutDelay()\n\t\t{\n            // Safe guarded towns permit immediate character switching after disconnect.\n            // Do not shorten combat, criminal, or unguarded wilderness logout.\n            if (Map != null && Map != Map.Internal && !Criminal && !Murderer &&\n                Combatant == null && !SpellHelper.CheckCombat(this) && !Poisoned &&\n                Spell == null && Holding == null && !Frozen && !Paralyzed &&\n                !Server.Factions.Sigil.ExistsOn(this) &&\n                !Server.Engines.CityLoyalty.CityTradeSystem.HasTrade(this))\n            {\n                for (Region region = Region; region != null; region = region.Parent)\n                {\n                    if (region is GuardedRegion guarded)\n                    {\n                        if (!guarded.IsDisabled()) return TimeSpan.Zero;\n                        break;\n                    }\n                }\n            }\n\n\t\t\tif (Young || BedrollLogout || BlanketOfDarknessLogout || TestCenter.Enabled)"),
    ("Server/Network/NetState.cs", "            if (m_NextCheckActivity - curTicks >= 0)", "            // Established players get ten minutes instead of the normal 90-second\n            // activity deadline. Do not extend unauthenticated login sockets.\n            // A real TCP disconnect still follows the normal logout path.\n            if (m_NextCheckActivity - curTicks >= 0 ||\n                (Mobile != null && Mobile.Player && m_NextCheckActivity + 510000L - curTicks >= 0))"),
]

def prepare(root):
    result = []
    for name, old, new in EDITS:
        path = root / name
        raw = path.read_bytes()
        source = raw.decode("utf-8-sig").replace("\r\n", "\n")
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise RuntimeError("Unexpected mobile session source: " + name)
        updated = source.replace(old, new, 1)
        if b"\r\n" in raw:
            updated = updated.replace("\n", "\r\n")
        result.append((path, updated.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8")))
    return result

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("--apply", action="store_true", required=True)
    args = parser.parse_args()
    for path, data in prepare(args.root):
        path.write_bytes(data)
    print("Mobile sessions: guarded town logout and ten-minute player inactivity grace")
