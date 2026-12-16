"""Guard native taming completion against stale sessions and follower capacity changes."""
import argparse
from pathlib import Path

CHANGES = [["\t\t\t\tprivate bool m_Paralyzed;","\t\t\t\tprivate bool m_Paralyzed;\n                private readonly Server.Network.NetState m_TamingSession;"],["\t\t\t\t\tm_Tamer = tamer;","\t\t\t\t\tm_Tamer = tamer;\n                    m_TamingSession = tamer.NetState;"],["\t\t\t\t\tm_Count++;\n\n\t\t\t\t\tDamageEntry","\t\t\t\t\tm_Count++;\n                    if (m_Tamer.Deleted || m_Creature.Deleted || !m_Creature.Alive ||\n                        m_TamingSession == null || m_Tamer.NetState != m_TamingSession ||\n                        !m_TamingSession.Running || m_TamingSession.IsDisposing ||\n                        m_Tamer.Map != m_Creature.Map)\n                    {\n                        m_BeingTamed.Remove(m_Creature);\n                        m_Tamer.NextSkillTime = Core.TickCount;\n                        Stop();\n                        return;\n                    }\n\n\t\t\t\t\tDamageEntry"],["                            if (m_Creature.Owners.Count == 0) // First tame","                            // Capacity may have changed during the taming timer.\n                            if (m_Tamer.Followers + m_Creature.ControlSlots > m_Tamer.FollowersMax)\n                            {\n                                m_Tamer.SendLocalizedMessage(1049607);\n                                return;\n                            }\n\n                            if (m_Creature.Owners.Count == 0) // First tame"],["\t\t\t\t\t\t\tm_Creature.SetControlMaster(m_Tamer);","\t\t\t\t\t\t\tif (!m_Creature.SetControlMaster(m_Tamer)) return;"]]

def apply(root):
    path = root / "Scripts/Skills/AnimalTaming.cs"
    raw = path.read_bytes()
    source = raw.decode("utf-8-sig").replace("\r\n", "\n")
    for old, new in CHANGES:
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise SystemExit("Unexpected AnimalTaming layout: " + old)
        source = source.replace(old, new, 1)
    path.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    print("Taming session and capacity guards applied")

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("--apply", action="store_true", required=True)
    apply(parser.parse_args().root)
