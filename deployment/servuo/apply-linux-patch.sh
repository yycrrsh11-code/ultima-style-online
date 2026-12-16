#!/usr/bin/env bash
set -euo pipefail

SERVUO_DIR="${1:?usage: apply-linux-patch.sh SERVUO_DIR}"
export SERVUO_DIR

python3 - <<'PY'
from pathlib import Path
import os

root = Path(os.environ['SERVUO_DIR'])

def read_text(p):
    with p.open('r', encoding='utf-8', newline='') as stream:
        return stream.read()

def write_text(p, text):
    with p.open('w', encoding='utf-8', newline='') as stream:
        stream.write(text)

def normalize_newlines(value, reference):
    newline = '\r\n' if '\r\n' in reference else '\n'
    return value.replace('\r\n', '\n').replace('\n', newline)

def replace(path, old, new):
    p = root / path
    text = read_text(p)
    old_text = normalize_newlines(old, text)
    new_text = normalize_newlines(new, text)
    if new_text in text:
        return
    if old_text not in text:
        raise SystemExit(f'expected source text not found: {path}: {old!r}')
    write_text(p, text.replace(old_text, new_text, 1))

def replace_all(path, old, new):
    p = root / path
    text = read_text(p)
    old_text = normalize_newlines(old, text)
    new_text = normalize_newlines(new, text)
    if old_text not in text:
        if new_text in text:
            return
        raise SystemExit(f'expected source text not found: {path}: {old!r}')
    write_text(p, text.replace(old_text, new_text))

def set_player_caps():
    p = root / 'Config/PlayerCaps.cfg'
    text = read_text(p)
    values = {
        'SkillCap': '1000',
        'TotalSkillCap': '12000',
        'TotalStatCap': '225',
        'StrCap': '125',
        'DexCap': '125',
        'IntCap': '125',
        'StatCap': '125',
        'PlayerChanceToGainStats': '15',
    }
    lines = text.splitlines()
    for key, value in values.items():
        matches = [i for i, line in enumerate(lines) if line.startswith(key + '=')]
        if len(matches) != 1:
            raise SystemExit(f'expected exactly one active {key} in Config/PlayerCaps.cfg')
        lines[matches[0]] = f'{key}={value}'
    newline = '\r\n' if '\r\n' in text else '\n'
    updated = newline.join(lines) + (newline if text.endswith('\n') else '')
    if updated != text:
        write_text(p, updated)

def set_data_path():
    p = root / 'Config/DataPath.cfg'
    text = read_text(p)
    target = 'CustomPath=/srv/uo-client'
    if target in text:
        return
    lines = text.splitlines()
    for i, line in enumerate(lines):
        if line.startswith('#CustomPath=') or line.startswith('CustomPath='):
            lines[i] = target
            newline = '\r\n' if '\r\n' in text else '\n'
            write_text(p, newline.join(lines) + (newline if text.endswith('\n') else ''))
            return
    raise SystemExit('expected CustomPath setting not found: Config/DataPath.cfg')

def set_public_account_policy():
    p = root / 'Config/Accounts.cfg'
    text = read_text(p)
    values = {
        'AutoCreateAccounts': 'True',
        'AccountsPerIp': '3',
        'ProtectPasswords': 'NewSecureCrypt',
    }
    lines = text.splitlines()
    for key, value in values.items():
        matches = [i for i, line in enumerate(lines) if line.startswith(key + '=')]
        if len(matches) != 1:
            raise SystemExit(f'expected exactly one active {key} in Config/Accounts.cfg')
        lines[matches[0]] = f'{key}={value}'
    newline = '\r\n' if '\r\n' in text else '\n'
    updated = newline.join(lines) + (newline if text.endswith('\n') else '')
    if updated != text:
        write_text(p, updated)

set_public_account_policy()

# Native hooks for hunting progression; no changes to character saves.
replace(
    "Scripts/Services/Pet Training/TrainingProfile.cs",
    "TrainingProgress = Math.Min(TrainingProgressMax, TrainingProgress + toGain);",
    "TrainingProgress = Math.Min(TrainingProgressMax, TrainingProgress + toGain * 1.25);",
)

replace(
    "Scripts/Mobiles/AI/BaseAI.cs",
    "if (iCurrDist > m_Mobile.RangePerception * 5)",
    "if (iCurrDist > (m_Mobile.Controlled && m_Mobile.ControlMaster != null && m_Mobile.ControlTarget == m_Mobile.ControlMaster && m_Mobile.Map == m_Mobile.ControlMaster.Map ? Math.Max(80, m_Mobile.RangePerception * 5) : m_Mobile.RangePerception * 5))",
)

replace(
    "Scripts/Services/TreasureMaps/TreasureMapInfo.cs",
    "var goldAmount = GetGoldCount(level);",
    "var goldAmount = GetGoldCount(level);\n                if (level >= TreasureLevel.Cache) goldAmount += goldAmount / 10;",
)

replace(
    "Scripts/Services/TreasureMaps/TreasureMapInfo.cs",
    "            #region Special Scrolls",
    "            if (level >= TreasureLevel.Cache && Utility.RandomDouble() < 0.30)\n            {\n                Item bonus = Loot.Construct(TreasureMapChest.ImbuingIngreds);\n                if (bonus != null)\n                {\n                    bonus.Amount = (int)level + 1;\n                    chest.DropItem(bonus);\n                }\n            }\n\n            #region Special Scrolls",
)

replace(
    "Scripts/Mobiles/Normal/BaseCreature.cs",
    "            base.OnBeforeSpawn(location, m);",
    "            Server.Custom.HuntingGrowth.OnSpawn(this, location, m);\n            base.OnBeforeSpawn(location, m);",
)

replace(
    "Scripts/Mobiles/Normal/BaseCreature.cs",
    "public virtual double TreasureMapChance { get { return TreasureMap.LootChance; } }",
    "public virtual double TreasureMapChance { get { return Server.Custom.HuntingGrowth.TreasureChance(this, TreasureMap.LootChance); } }",
)

replace(
    "Scripts/Services/ChampionSystem/ChampionSpawn.cs",
    "BeginRestart(m_RestartDelay);",
    "BeginRestart(m_RestartDelay == TimeSpan.FromMinutes(10.0) ? TimeSpan.FromMinutes(8.0) : m_RestartDelay);",
)

replace(
    "Scripts/Services/TreasureMaps/TreasureMapChest.cs",
    "cont.DropItem(new Gold(isSos ? level * 10000 : level * 5000));",
    "cont.DropItem(new Gold(isSos ? level * 10000 : level * (level >= 3 ? 5500 : 5000)));",
)

replace(
    "Scripts/Services/TreasureMaps/TreasureMapChest.cs",
    "                item.Amount = level;\n                cont.DropItem(item);",
    "                item.Amount = level;\n                cont.DropItem(item);\n                if (!isSos && level >= 3 && Utility.RandomDouble() < 0.30)\n                {\n                    Item bonus = Loot.Construct(m_ImbuingIngreds[Utility.Random(m_ImbuingIngreds.Length)]);\n                    if (bonus != null)\n                    {\n                        bonus.Amount = level;\n                        cont.DropItem(bonus);\n                    }\n                }",
)

replace(
    'Scripts/Misc/CharacterCreation.cs',
    'var city = args.City;',
    '''var city = args.City;
			if (!Siege.SiegeShard && !TestCenter.Enabled && Map.Trammel.CanSpawnMobile(1602, 1591, 20))
				city = new CityInfo("Britain", "The Wayfarer's Inn", 1075074, 1602, 1591, 20, Map.Trammel);''',
)
replace(
    'Scripts/Misc/CharacterCreation.cs',
    'new WelcomeTimer(newChar).Start();',
    '''new WelcomeTimer(newChar).Start();
			if (!TestCenter.Enabled && newChar is PlayerMobile beginner && beginner.AccessLevel == AccessLevel.Player)
				Server.Custom.BeginnerGuide.OnCreated(beginner);''',
)
replace('Config/Compiler.cfg', 'Dynamic=True', 'Dynamic=False')
set_data_path()
set_player_caps()

# Existing character saves carry their own caps. Raise saved caps to the new
# baseline without lowering higher saved stat-scroll effects; base skill/stat
# values and stored scroll effects remain untouched.
def set_existing_character_caps():
    path = root / 'Server/Mobile.cs'
    text = read_text(path)
    old_block = '''m_Player = reader.ReadBool();

                        if (m_Player)
                        {
                            m_StatCap = Config.Get("PlayerCaps.TotalStatCap", 225);
                            m_StrCap = Config.Get("PlayerCaps.StrCap", 125);
                            m_DexCap = Config.Get("PlayerCaps.DexCap", 125);
                            m_IntCap = Config.Get("PlayerCaps.IntCap", 125);
                            if (m_Skills != null)
                            {
                                m_Skills.Cap = Config.Get("PlayerCaps.TotalSkillCap", 12000);
                                int basicSkillCap = Config.Get("PlayerCaps.SkillCap", 1000);
                                foreach (Skill skill in m_Skills)
                                {
                                    if (skill.CapFixedPoint < basicSkillCap)
                                        skill.CapFixedPoint = basicSkillCap;
                                    else if (skill.CapFixedPoint > 1200)
                                        skill.CapFixedPoint = 1200;
                                }
                            }
                        }'''
    new_block = '''m_Player = reader.ReadBool();

                        if (m_Player)
                        {
                            m_StatCap = Math.Max(m_StatCap, Config.Get("PlayerCaps.TotalStatCap", 225));
                            m_StrCap = Math.Max(m_StrCap, Config.Get("PlayerCaps.StrCap", 125));
                            m_DexCap = Math.Max(m_DexCap, Config.Get("PlayerCaps.DexCap", 125));
                            m_IntCap = Math.Max(m_IntCap, Config.Get("PlayerCaps.IntCap", 125));
                            if (m_Skills != null)
                            {
                                m_Skills.Cap = Config.Get("PlayerCaps.TotalSkillCap", 12000);
                                int basicSkillCap = Config.Get("PlayerCaps.SkillCap", 1000);
                                foreach (Skill skill in m_Skills)
                                {
                                    if (skill.CapFixedPoint < basicSkillCap)
                                        skill.CapFixedPoint = basicSkillCap;
                                    else if (skill.CapFixedPoint > 1200)
                                        skill.CapFixedPoint = 1200;
                                }
                            }
                        }'''
    old_text = normalize_newlines(old_block, text)
    new_text = normalize_newlines(new_block, text)
    if new_text in text:
        return
    if old_text in text:
        write_text(path, text.replace(old_text, new_text, 1))
        return
    anchor = normalize_newlines('m_Player = reader.ReadBool();', text)
    if anchor not in text:
        raise SystemExit('existing-character cap migration insertion point not found: Server/Mobile.cs')
    write_text(path, text.replace(anchor, new_text, 1))

set_existing_character_caps()

# Normal power scroll generation tops out at 120. Reject malformed or legacy
# scrolls above that limit without consuming them.
replace(
    'Scripts/Items/Consumables/PowerScroll.cs',
    '            if (skill == null)\n                return false;\n',
    '            if (skill == null)\n                return false;\n\n'
    '            if (this.Value > 120.0)\n'
    '            {\n'
    '                from.SendLocalizedMessage(1049511, this.GetNameLocalized());\n'
    '                return false;\n'
    '            }\n',
)

def patch_console_commands():
    p = root / 'Scripts/Misc/ConsoleCommands.cs'
    text = read_text(p)
    old = '_Listen.BeginInvoke(r => ProcessInput(_Listen.EndInvoke(r)), null);'
    if 'private static void ListenAsync()' not in text:
        if text.count(old) != 2:
            raise SystemExit('expected two console BeginInvoke calls')
        text = text.replace(old, 'ListenAsync();')
        marker = '\t\tprivate static void ProcessInput(string input)'
        method = '''\t\tprivate static void ListenAsync()\n\t\t{\n\t\t\t// Delegate.BeginInvoke is not implemented by .NET Core/Linux.\n\t\t\tThreadPool.QueueUserWorkItem(_ => ProcessInput(_Listen()));\n\t\t}\n\n'''
        if marker not in text:
            raise SystemExit('console input insertion point not found')
        text = text.replace(marker, normalize_newlines(method, text) + marker, 1)
    else:
        text = text.replace(old, 'ListenAsync();')
    write_text(p, text)

patch_console_commands()

script_compiler = root / 'Server/ScriptCompiler.cs'
if 'var drawing = Path.Combine(Core.BaseDirectory' not in read_text(script_compiler):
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
text = read_text(p)
if 'System.Drawing.Common' not in text:
    addition = '''\t<ItemGroup>\n\t\t<PackageReference Include="System.Drawing.Common" Version="10.0.0" />\n\t</ItemGroup>\n</Project>'''
    text = text.replace('</Project>', normalize_newlines(addition, text))
    write_text(p, text)
PY

# Install only project-owned source additions. This fetches code, never game
# data, Saves, credentials, or private configuration.
CUSTOM_URL="${SERVUO_CUSTOM_SOURCE_URL:-https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/custom/DungeonTravel.cs}"
install -d "$SERVUO_DIR/Scripts/Custom"
curl --connect-timeout 15 --max-time 120 -fsSL "$CUSTOM_URL" -o "$SERVUO_DIR/Scripts/Custom/DungeonTravel.cs"
test -s "$SERVUO_DIR/Scripts/Custom/DungeonTravel.cs"

AUTO_HUNT_CUSTOM_URL="${SERVUO_AUTO_HUNT_SOURCE_URL:-https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/custom/AutoHuntPets.cs}"
curl --connect-timeout 15 --max-time 120 -fsSL "$AUTO_HUNT_CUSTOM_URL" -o "$SERVUO_DIR/Scripts/Custom/AutoHuntPets.cs"
test -s "$SERVUO_DIR/Scripts/Custom/AutoHuntPets.cs"

BEGINNER_URL="${SERVUO_BEGINNER_SOURCE_URL:-https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/custom/BeginnerGuide.cs}"
curl --connect-timeout 15 --max-time 120 -fsSL "$BEGINNER_URL" -o "$SERVUO_DIR/Scripts/Custom/BeginnerGuide.cs"
test -s "$SERVUO_DIR/Scripts/Custom/BeginnerGuide.cs"

BEGINNER_NPCS_URL="${SERVUO_BEGINNER_NPCS_URL:-https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/custom/BeginnerServices.cs}"
curl --connect-timeout 15 --max-time 120 -fsSL "$BEGINNER_NPCS_URL" -o "$SERVUO_DIR/Scripts/Custom/BeginnerServices.cs"
test -s "$SERVUO_DIR/Scripts/Custom/BeginnerServices.cs"

AUTO_TRAINING_URL="${SERVUO_AUTO_TRAINING_URL:-https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/custom/TownAutoTraining.cs}"
curl --connect-timeout 15 --max-time 120 -fsSL "$AUTO_TRAINING_URL" -o "$SERVUO_DIR/Scripts/Custom/TownAutoTraining.cs"
test -s "$SERVUO_DIR/Scripts/Custom/TownAutoTraining.cs"


# Apply source-level economy and Korean localization fixes to this existing checkout.
# update.sh creates and verifies a rollback backup before invoking this script.
PATCH_BASE="${SERVUO_PATCH_BASE_URL:-https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo}"
PATCH_TMP=$(mktemp -d)
trap 'rm -rf "$PATCH_TMP"' EXIT
curl --connect-timeout 15 --max-time 120 -fsSL "$PATCH_BASE/audit/economy_guard_patch.py" -o "$PATCH_TMP/economy_guard_patch.py"
curl --connect-timeout 15 --max-time 120 -fsSL "$PATCH_BASE/localization/patch_server_ko.py" -o "$PATCH_TMP/patch_server_ko.py"
python3 "$PATCH_TMP/economy_guard_patch.py" "$SERVUO_DIR" --apply
python3 "$PATCH_TMP/patch_server_ko.py" "$SERVUO_DIR" --apply

# Account-wide bank storage; keep original client protocol and existing save data.
curl --connect-timeout 15 --max-time 120 -fsSL "$PATCH_BASE/account_shared_bank_patch.py" -o "$PATCH_TMP/account_shared_bank_patch.py"
python3 "$PATCH_TMP/account_shared_bank_patch.py" "$SERVUO_DIR" --apply

# Scoped gold pickup range only; preserve manual lift distance.
curl --connect-timeout 15 --max-time 120 -fsSL "$PATCH_BASE/autoloot_range_patch.py" -o "$PATCH_TMP/autoloot_range_patch.py"
python3 "$PATCH_TMP/autoloot_range_patch.py" "$SERVUO_DIR" --apply

# Pool ordinary Magery reagents while preserving native total costs.
curl --connect-timeout 15 --max-time 120 -fsSL "$PATCH_BASE/heal_reagent_patch.py" -o "$PATCH_TMP/heal_reagent_patch.py"
python3 "$PATCH_TMP/heal_reagent_patch.py" "$SERVUO_DIR" --apply

# Preserve the entire TCP send stream across partial writes.
curl --connect-timeout 15 --max-time 120 -fsSL "$PATCH_BASE/reliable_tcp_send_patch.py" -o "$PATCH_TMP/reliable_tcp_send_patch.py"
python3 "$PATCH_TMP/reliable_tcp_send_patch.py" "$SERVUO_DIR" --apply

# Save on Linux service stop, on the main world thread.
curl --connect-timeout 15 --max-time 120 -fsSL "$PATCH_BASE/graceful_save_patch.py" -o "$PATCH_TMP/graceful_save_patch.py"
python3 "$PATCH_TMP/graceful_save_patch.py" "$SERVUO_DIR" --apply

curl --connect-timeout 15 --max-time 120 -fsSL "$PATCH_BASE/taming_guard_patch.py" -o "$PATCH_TMP/taming_guard_patch.py"
python3 "$PATCH_TMP/taming_guard_patch.py" "$SERVUO_DIR" --apply

curl --connect-timeout 15 --max-time 120 -fsSL "$PATCH_BASE/combat_guard_patch.py" -o "$PATCH_TMP/combat_guard_patch.py"
python3 "$PATCH_TMP/combat_guard_patch.py" "$SERVUO_DIR" --apply


# Extend general merchant sell tables using existing native prices.
python3 - "$SERVUO_DIR" <<'PY'
from pathlib import Path
import re
import sys
root = Path(sys.argv[1]) / "Scripts/VendorInfo"
sources = ("SBBlacksmith", "SBPlateArmor", "SBChainmailArmor", "SBRingmailArmor", "SBStuddedArmor", "SBLeatherArmor", "SBHelmetArmor", "SBMetalShields", "SBWoodenShields", "SBWeaponSmith", "SBSwordWeapon", "SBAxeWeapon", "SBMaceWeapon", "SBKnifeWeapon", "SBPoleArmWeapon", "SBSpearForkWeapon", "SBStavesWeapon", "SBRangedWeapon", "SBCarpenter", "SBMiner", "SBTanner", "SBLeatherWorker", "SBTailor", "SBWeaver", "SBFisherman", "SBButcher", "SBFurtrader", "SBJewel", "SBMage", "SBScribe", "SBVarietyDealer")
marker = "                // Unified native sell tables"
for target in ("SBProvisioner", "SBVarietyDealer"):
    p = root / (target + ".cs")
    text = p.read_text(encoding="utf-8-sig")
    if marker in text:
        continue
    start = text.index("{", text.index("public InternalSellInfo()")) + 1
    # Native sell info objects retain expansion conditions and original prices.
    # Copy only types with explicit native price entries; do not instantiate items.
    existing = set(re.findall(r'Add\(typeof\((\w+)\),\s*\d+\);', text[start:]))
    additions = {}
    for name in sources:
        if name == target:
            continue
        source = (root / (name + ".cs")).read_text(encoding="utf-8-sig")
        if "public InternalSellInfo()" not in source:
            continue
        sell = source[source.index("public InternalSellInfo()"):]
        for item, price in re.findall(r'Add\(typeof\((\w+)\),\s*(\d+)\);', sell):
            if item not in existing and not any(s in item.lower() for s in ("deed", "contract", "key", "rune", "bag", "box")):
                additions[item] = min(int(price), additions.get(item, int(price)))
    if not additions:
        raise SystemExit("No native merchant prices found")
    lines = "\n" + marker + "\n" + "\n".join("                Add(typeof(%s), %d);" % (k,v) for k,v in sorted(additions.items())) + "\n"
    p.write_text(text[:start] + lines + text[start:], encoding="utf-8")
PY

echo "ServUO Linux compatibility patch applied to $SERVUO_DIR"
