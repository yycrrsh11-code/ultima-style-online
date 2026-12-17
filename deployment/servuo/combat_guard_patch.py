"""Keep supplied spellbooks subject to the same ownership rules as native lookup."""
import argparse
from pathlib import Path
CHANGES = [["\t\t\tSpellbook book = e.Spellbook as Spellbook;\n\t\t\tint spellID = e.SpellID;\n\n\t\t\tif (book == null || !book.HasSpell(spellID))","\t\t\tSpellbook book = e.Spellbook as Spellbook;\n\t\t\tint spellID = e.SpellID;\n\n\t\t\t// Match native FindSpellbookInList ownership rules for supplied books.\n\t\t\tif (book == null || book.Deleted ||\n\t\t\t\t(book.Parent != from && (from.Backpack == null || book.Parent != from.Backpack)) ||\n\t\t\t\t!book.HasSpell(spellID))"],["                        Spell spell = SpellRegistry.NewSpell(spellID, from, null);\n\n                        if (to != null)","                        Spell spell = SpellRegistry.NewSpell(spellID, from, null);\n\n                        if (spell == null)\n                        {\n                            if (!Server.Spells.SkillMasteries.MasteryInfo.IsPassiveMastery(spellID))\n                                from.SendLocalizedMessage(502345);\n                            return;\n                        }\n\n                        if (to != null)"]]
def apply(root):
    path = root / "Scripts/Items/Equipment/Spellbooks/Spellbook.cs"
    raw = path.read_bytes()
    source = raw.decode("utf-8-sig").replace("\r\n", "\n")
    for old, new in CHANGES:
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise SystemExit("Unexpected spellbook source: " + old)
        source = source.replace(old, new, 1)
    path.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    # Manual skill shortcuts may toggle server automation without consuming skill cooldowns.
    packet_path = root / "Server/Network/PacketHandlers.cs"
    packet_raw = packet_path.read_bytes()
    packet_source = packet_raw.decode("utf-8-sig").replace("\r\n", "\n")
    for old, new in [["\tpublic static class PacketHandlers\n\t{","\tpublic static class PacketHandlers\n\t{\n\t\tpublic static Func<Mobile, int, bool> ManualSkillOverride;"],["\t\t\t\t\t\tSkills.UseSkill(m, skillIndex);","\t\t\t\t\t\tif (ManualSkillOverride == null || !ManualSkillOverride(m, skillIndex))\n\t\t\t\t\t\t\tSkills.UseSkill(m, skillIndex);"]]:
        if packet_source.count(new) == 1:
            continue
        if packet_source.count(old) != 1:
            raise SystemExit("Unexpected skill shortcut packet layout: " + old)
        packet_source = packet_source.replace(old, new, 1)
    packet_path.write_bytes(packet_source.replace("\n", "\r\n" if b"\r\n" in packet_raw else "\n").encode("utf-8-sig" if packet_raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    print("Spellbook ownership and null spell guards applied")
if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true", required=True)
    apply(p.parse_args().root)
