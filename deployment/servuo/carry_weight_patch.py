#!/usr/bin/env python3
"""Raise player carrying capacity and make gold weightless, including saved stacks."""
import argparse
from pathlib import Path

EDITS = [["Scripts/Mobiles/PlayerMobile.cs","public override int MaxWeight { get { return (((Core.ML && Race == Race.Human) ? 100 : 40) + (int)(3.5 * Str)); } }","public override int MaxWeight { get { return (((Core.ML && Race == Race.Human) ? 100 : 40) + (7 * Str)); } }"],["Scripts/Items/Containers/Container.cs","                if (Core.ML)\n                {\n                    Mobile m = ParentEntity as Mobile;\n                    if (m != null && m.Player && m.Backpack == this)\n                    {\n                        return 550;\n                    }\n                    else\n                    {\n                        return base.DefaultMaxWeight;\n                    }\n                }\n                else\n                {\n                    return base.DefaultMaxWeight;\n                }","                Mobile m = ParentEntity as Mobile;\n                if (m != null && m.Player && m.Backpack == this)\n                {\n                    // Preserve native capacity floor; allow stronger players to\n                    // use the increased carrying limit without a 550-stone cap.\n                    return Math.Max(Core.ML ? 550 : base.DefaultMaxWeight, m.MaxWeight);\n                }\n                return base.DefaultMaxWeight;"]]

GOLD = "Scripts/Items/Consumables/Gold.cs"
EDITS.extend([
    (GOLD, "return (Core.ML ? (0.02 / 3) : 0.02);", "return 0.0; // Weightless gold"),
    (GOLD, "int version = reader.ReadInt();",
     "int version = reader.ReadInt();\n            this.Weight = 0.0; // Clear saved gold weight overrides"),
])

def apply(root):
    pending = {}
    for name, old, new in EDITS:
        path = root / name
        raw = pending[path] if path in pending else path.read_bytes()
        src = raw.decode("utf-8-sig").replace("\r\n", "\n")
        if src.count(new) == 1:
            continue
        if src.count(old) != 1:
            raise RuntimeError("Unexpected weight source: " + name)
        src = src.replace(old, new, 1)
        if b"\r\n" in raw:
            src = src.replace("\n", "\r\n")
        pending[path] = src.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8")
    for path, data in pending.items():
        path.write_bytes(data)
    print("Player weight: 7 stones per strength; personal backpack capacity follows player limit. Gold weight: 0.")

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true", required=True)
    apply(p.parse_args().root)
