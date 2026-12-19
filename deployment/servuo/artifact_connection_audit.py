#!/usr/bin/env python3
"""Fail when a constructable pub57 combat artifact has no acquisition reference."""

from __future__ import annotations

import collections
import re
import sys
from pathlib import Path


def main() -> int:
    if len(sys.argv) != 2:
        raise SystemExit("usage: artifact_connection_audit.py SERVUO_ROOT")

    root = Path(sys.argv[1]).resolve() / "Scripts"
    custom = Path(__file__).resolve().parent / "custom" / "DungeonTravel.cs"
    if not root.is_dir() or not custom.is_file():
        raise SystemExit("ServUO source or custom artifact pool is missing")

    sources = {path: path.read_text(encoding="utf-8-sig", errors="ignore") for path in root.rglob("*.cs")}
    words: collections.Counter[str] = collections.Counter()
    for source in sources.values():
        words.update(re.findall(r"\b[A-Za-z_]\w*\b", source))

    # A normal standalone item has three self references: declaration,
    # constructable constructor and deserialize constructor. With no fourth
    # source reference it has no native reward/craft/drop/alter connection.
    disconnected: list[str] = []
    for path, source in sources.items():
        normalized = path.as_posix()
        if "/Items/Artifacts/" not in normalized or "/Decorative/" in normalized:
            continue
        for match in re.finditer(r"\bclass\s+(\w+)\s*:\s*([^\n{]+)", source):
            name, base = match.group(1), match.group(2).strip()
            if name.startswith("Base") or "Timer" in base or words[name] > 3:
                continue
            if "[Constructable]" not in source:
                continue
            disconnected.append(name)

    pool = custom.read_text(encoding="utf-8")
    required_books = {
        "ConjurersGrimoire", "OssianGrimoire", "ScrappersCompendium",
        "TomeOfLostKnowledge", "TomeOfEnlightenment", "ClaininsSpellbook",
        "HallowedSpellbook", "FallenMysticsSpellbook",
    }
    missing = sorted(name for name in set(disconnected) | required_books if f"typeof({name})" not in pool)
    if missing:
        print("Unconnected artifacts: " + ", ".join(missing), file=sys.stderr)
        return 1

    print(
        "Artifact connection audit passed: "
        f"{len(set(disconnected))} source-orphan candidates and {len(required_books)} spellbooks connected"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
