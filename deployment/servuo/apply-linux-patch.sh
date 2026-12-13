#!/usr/bin/env bash
set -euo pipefail

SERVUO_DIR="${1:?usage: apply-linux-patch.sh SERVUO_DIR}"
export SERVUO_DIR

python3 - <<'PY'
from pathlib import Path
import os

root = Path(os.environ['SERVUO_DIR'])

def replace(path, old, new):
    p = root / path
    text = p.read_text()
    if old not in text:
        if new in text:
            return
        raise SystemExit(f'expected source text not found: {path}: {old!r}')
    p.write_text(text.replace(old, new, 1))

replace('Config/Accounts.cfg', 'AutoCreateAccounts=True', 'AutoCreateAccounts=False')
replace('Config/Accounts.cfg', 'ProtectPasswords=NewCrypt', 'ProtectPasswords=NewSecureCrypt')
replace('Config/Compiler.cfg', 'Dynamic=True', 'Dynamic=False')
replace('Config/DataPath.cfg', '#CustomPath=C:\\Program Files (x86)\\Electronic Arts\\Ultima Online Classic', 'CustomPath=/srv/uo-client')

replace(
    'Scripts/Misc/ConsoleCommands.cs',
    '_Listen.BeginInvoke(r => ProcessInput(_Listen.EndInvoke(r)), null);',
    'ListenAsync();',
)
replace(
    'Scripts/Misc/ConsoleCommands.cs',
    '_Listen.BeginInvoke(r => ProcessInput(_Listen.EndInvoke(r)), null);',
    'ListenAsync();',
)
replace(
    'Scripts/Misc/ConsoleCommands.cs',
    '\t\tprivate static void ProcessInput(string input)',
    '''\t\tprivate static void ListenAsync()\n\t\t{\n\t\t\t// Delegate.BeginInvoke is not implemented by .NET Core/Linux.\n\t\t\tThreadPool.QueueUserWorkItem(_ => ProcessInput(_Listen()));\n\t\t}\n\n\t\tprivate static void ProcessInput(string input)''',
)

replace(
    'Server/ScriptCompiler.cs',
    '            try\n            {\n                var assemblies',
    '''            try\n            {\n                var drawing = Path.Combine(Core.BaseDirectory, "System.Drawing.Common.dll");\n                if (File.Exists(drawing))\n                {\n                    _ = Assembly.LoadFrom(drawing);\n                }\n\n                var assemblies''',
)
replace(
    'Server/ScriptCompiler.cs',
    'Arguments = $"build \\"{proj}\\" -c {(debug ? "Debug" : "Release")}",',
    'Arguments = $"build \\"{proj}\\" -c {(debug ? "Debug" : "Release")} -p:Platform=x64 --no-restore -p:UseSharedCompilation=false -p:BuildInParallel=false -maxcpucount:1 -nodeReuse:false",',
)

p = root / 'Server/Server.csproj'
text = p.read_text()
if 'System.Drawing.Common' not in text:
    text = text.replace('</Project>', '''\t<ItemGroup>\n\t\t<PackageReference Include="System.Drawing.Common" Version="10.0.0" />\n\t</ItemGroup>\n</Project>''')
    p.write_text(text)
PY

echo "ServUO Linux compatibility patch applied to $SERVUO_DIR"
