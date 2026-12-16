"""Linux SIGINT (systemd KillSignal=SIGINT): save on the main game thread."""
import argparse
from pathlib import Path

CHANGES = [["        private static bool _Crashed;","        private static bool _Crashed;\n\n        // UltimaStyle: Linux service stop requests are executed on the world thread.\n        private static int _serviceStopRequested;\n\n        private static void RequestServiceStop(object sender, ConsoleCancelEventArgs context)\n        {\n            context.Cancel = true;\n            Interlocked.Exchange(ref _serviceStopRequested, 1);\n            Set();\n        }"],["            EventSink.InvokeServerStarted();","            EventSink.InvokeServerStarted();\n\n            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))\n            {\n                Console.CancelKeyPress += RequestServiceStop;\n            }"],["                    _Signal.WaitOne();","                    _Signal.WaitOne();\n\n                    if (Volatile.Read(ref _serviceStopRequested) != 0)\n                    {\n                        // No further game packets/timers run before the final save.\n                        Console.WriteLine(\"ServiceStop: final world save started\");\n                        World.Save(false, false);\n                        World.WaitForWriteCompletion();\n                        Console.WriteLine(\"ServiceStop: final world save completed\");\n                        HandleClosed();\n                        Environment.Exit(0);\n                        return;\n                    }"]]

def apply(root):
    path = root / "Server/Main.cs"
    raw = path.read_bytes()
    source = raw.decode("utf-8-sig").replace("\r\n", "\n")
    for old, new in CHANGES:
        if source.count(new) == 1:
            continue
        if source.count(old) != 1:
            raise SystemExit("Unexpected Main.cs layout: " + old)
        source = source.replace(old, new, 1)
    newline = "\r\n" if b"\r\n" in raw else "\n"
    path.write_bytes(source.replace("\n", newline).encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    state = root / "Server/Network/NetState.cs"
    raw = state.read_bytes()
    source = raw.decode("utf-8-sig").replace("\r\n", "\n")
    old = "                if (m != null)\n                {\n                    m.CloseAllGumps();\n\n                    m.NetState = null;\n                    ns.Mobile = null;\n                }"
    new = "                // A disposed old connection must not close or detach a replacement session.\n                if (m != null)\n                {\n                    if (m.NetState == ns)\n                    {\n                        m.CloseAllGumps();\n                        m.NetState = null;\n                    }\n                    ns.Mobile = null;\n                }"
    if new not in source:
        if source.count(old) != 1:
            raise SystemExit("Unexpected disposed-session cleanup")
        source = source.replace(old, new, 1)
        state.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    # Guard resurrection replies and recovery of the original death inventory.
    recovery_changes = [["Scripts/Gumps/ResurrectGump.cs","        private readonly Mobile m_Healer;","        private readonly Mobile m_Healer;\n        private readonly Mobile m_Owner;",1],["Scripts/Gumps/ResurrectGump.cs","            m_Healer = healer;","            m_Owner = owner;\n            m_Healer = healer;",2],["Scripts/Gumps/ResurrectGump.cs","            Mobile from = state.Mobile;\n\n            from.CloseGump(typeof(ResurrectGump));","            Mobile from = state == null ? null : state.Mobile;\n            if (from == null || from != m_Owner || from.Deleted || from.Alive ||\n                from.NetState != state || !state.Running || state.IsDisposing || World.Saving || World.Loading || Core.Closing)\n                return;\n\n            from.CloseGump(typeof(ResurrectGump));",1],["Scripts/Items/Corpses/Corpse.cs","if (!items.Contains(item2) && item2.IsChildOf(from.Backpack))","if (item2 != null && !item2.Deleted && from.Backpack != null &&\n                            !items.Contains(item2) && item2.IsChildOf(from.Backpack))",1],["Scripts/Items/Corpses/Corpse.cs","                        Item item = items[i];\n                        Point3D loc = item.Location;","                        Item item = items[i];\n                        if (item == null || item.Deleted ||\n                            (!ReferenceEquals(item.Parent, this) && (pack == null || !item.IsChildOf(pack))))\n                            continue;\n                        Point3D loc = item.Location;",1],["Scripts/Items/Corpses/Corpse.cs","            if (m_Owner == from)\n            {\n                if (from.Corpse != null)\n                    from.NetState.Send(new RemoveWaypoint(from.Corpse.Serial));\n            }","            // Keep the death marker when capacity prevents complete recovery.\n            if (m_Owner == from && from.Alive && from.Corpse == this && from.NetState != null &&\n                !Items.Any(item => !item.Deleted && item.Movable && item.Layer != Layer.Hair && item.Layer != Layer.FacialHair))\n            {\n                from.NetState.Send(new RemoveWaypoint(Serial));\n            }",1]]
    planned = {}
    for rel, old, new, count in recovery_changes:
        path = root / rel
        if path not in planned:
            raw = path.read_bytes()
            planned[path] = (raw, raw.decode("utf-8-sig").replace("\r\n", "\n"))
        raw, source = planned[path]
        if source.count(new) == count:
            continue
        if source.count(new) != 0 or source.count(old) != count:
            raise SystemExit("Unexpected death recovery source: " + rel)
        planned[path] = (raw, source.replace(old, new))
    for path, (raw, source) in planned.items():
        path.write_bytes(source.replace("\n", "\r\n" if b"\r\n" in raw else "\n").encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8"))
    print("Death recovery and resurrection guards installed")
    print("Linux graceful final-save handler installed")

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true", required=True)
    apply(p.parse_args().root)
