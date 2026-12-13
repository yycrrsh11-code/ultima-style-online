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

def replace_all(path, old, new):
    p = root / path
    text = p.read_text()
    if old not in text:
        if new in text:
            return
        raise SystemExit(f'expected source text not found: {path}: {old!r}')
    p.write_text(text.replace(old, new))

def set_data_path():
    p = root / 'Config/DataPath.cfg'
    text = p.read_text()
    target = 'CustomPath=/srv/uo-client'
    if target in text:
        return
    lines = text.splitlines()
    for i, line in enumerate(lines):
        if line.startswith('#CustomPath=') or line.startswith('CustomPath='):
            lines[i] = target
            p.write_text('\n'.join(lines) + ('\n' if text.endswith('\n') else ''))
            return
    raise SystemExit('expected CustomPath setting not found: Config/DataPath.cfg')

replace('Config/Accounts.cfg', 'AutoCreateAccounts=True', 'AutoCreateAccounts=False')
replace('Config/Accounts.cfg', 'ProtectPasswords=NewCrypt', 'ProtectPasswords=NewSecureCrypt')
replace('Config/Compiler.cfg', 'Dynamic=True', 'Dynamic=False')
set_data_path()

def patch_console_commands():
    p = root / 'Scripts/Misc/ConsoleCommands.cs'
    text = p.read_text()
    old = '_Listen.BeginInvoke(r => ProcessInput(_Listen.EndInvoke(r)), null);'
    if 'private static void ListenAsync()' not in text:
        if text.count(old) != 2:
            raise SystemExit('expected two console BeginInvoke calls')
        text = text.replace(old, 'ListenAsync();')
        marker = '\t\tprivate static void ProcessInput(string input)'
        method = '''\t\tprivate static void ListenAsync()\n\t\t{\n\t\t\t// Delegate.BeginInvoke is not implemented by .NET Core/Linux.\n\t\t\tThreadPool.QueueUserWorkItem(_ => ProcessInput(_Listen()));\n\t\t}\n\n'''
        if marker not in text:
            raise SystemExit('console input insertion point not found')
        text = text.replace(marker, method + marker, 1)
    else:
        text = text.replace(old, 'ListenAsync();')
    p.write_text(text)

patch_console_commands()

script_compiler = root / 'Server/ScriptCompiler.cs'
if 'var drawing = Path.Combine(Core.BaseDirectory' not in script_compiler.read_text():
    replace(
        'Server/ScriptCompiler.cs',
        '            try\n            {\n                var assemblies',
        '''            try\n            {\n                var drawing = Path.Combine(Core.BaseDirectory, "System.Drawing.Common.dll");\n                if (File.Exists(drawing))\n                {\n                    _ = Assembly.LoadFrom(drawing);\n                }\n\n                var assemblies''',
    )
replace_all('Server/Network/Compression.cs', '[DllImport("libz")]', '[DllImport("libz.so.1")]')
replace_all('Server/Network/Compression.cs', 'internal static extern string zlibVersion();', 'internal static extern IntPtr zlibVersion();')
replace_all('Server/Network/Compression.cs', 'return SafeNativeMethods.zlibVersion();', 'return Marshal.PtrToStringAnsi(SafeNativeMethods.zlibVersion()) ?? string.Empty;')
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

# Install only project-owned source additions. This fetches code, never game
# data, Saves, credentials, or private configuration.
CUSTOM_URL="${SERVUO_CUSTOM_SOURCE_URL:-https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/custom/DungeonTravel.cs}"
install -d "$SERVUO_DIR/Scripts/Custom"
curl --connect-timeout 15 --max-time 120 -fsSL "$CUSTOM_URL" -o "$SERVUO_DIR/Scripts/Custom/DungeonTravel.cs"
test -s "$SERVUO_DIR/Scripts/Custom/DungeonTravel.cs"

echo "ServUO Linux compatibility patch applied to $SERVUO_DIR"
