"""Linux SIGINT/SIGTERM: save world on the main game thread before exit."""
import argparse
from pathlib import Path

CHANGES = [["        private static bool _Crashed;","        private static bool _Crashed;\n\n        // UltimaStyle: Linux service stop requests are executed on the world thread.\n        private static int _serviceStopRequested;\n        private static PosixSignalRegistration _serviceSigInt;\n        private static PosixSignalRegistration _serviceSigTerm;\n\n        private static void RequestServiceStop(PosixSignalContext context)\n        {\n            context.Cancel = true;\n            Interlocked.Exchange(ref _serviceStopRequested, 1);\n            Set();\n        }"],["            EventSink.InvokeServerStarted();","            EventSink.InvokeServerStarted();\n\n            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))\n            {\n                _serviceSigInt = PosixSignalRegistration.Create(PosixSignal.SIGINT, RequestServiceStop);\n                _serviceSigTerm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, RequestServiceStop);\n            }"],["                    _Signal.WaitOne();","                    _Signal.WaitOne();\n\n                    if (Volatile.Read(ref _serviceStopRequested) != 0)\n                    {\n                        // No further game packets/timers run before the final save.\n                        Console.WriteLine(\"ServiceStop: final world save started\");\n                        World.Save(false, false);\n                        World.WaitForWriteCompletion();\n                        Console.WriteLine(\"ServiceStop: final world save completed\");\n                        HandleClosed();\n                        Environment.Exit(0);\n                        return;\n                    }"]]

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
    print("Linux graceful final-save handler installed")

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true", required=True)
    apply(p.parse_args().root)
