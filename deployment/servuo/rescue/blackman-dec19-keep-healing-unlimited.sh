#!/usr/bin/env bash
set -Eeuo pipefail

cd /srv/servuo
test "$(id -u)" -eq 0 || { echo 'Run this rescue as root.' >&2; exit 1; }
test -d Saves && test -s Scripts.dll && test -s ServUO.exe && test -s Ultima.dll
test -s Config/PlayerCaps.cfg && test -s Server/Mobile.cs

marker=Saves/Misc/BlackmanDec19KeepHealingUnlimited.done
if test -e "$marker"; then
  echo 'Blackman cleanup and unlimited total skill cap were already applied.'
  systemctl reset-failed servuo
  systemctl start servuo
  exit 0
fi

systemctl stop servuo
if systemctl is-active --quiet servuo; then
  echo 'Could not stop servuo safely.' >&2
  exit 1
fi

backup="/srv/servuo-rescue-blackman-unlimited-$(date +%s)"
mkdir -p "$backup"
cp -a Saves "$backup/Saves"
cp -a Config/PlayerCaps.cfg "$backup/PlayerCaps.cfg"
cp -a Server/Mobile.cs "$backup/Mobile.cs"
cp -a Scripts.dll ServUO.exe Ultima.dll "$backup/"
for dll in System.Drawing.Common.dll System.Private.Windows.GdiPlus.dll System.Private.Windows.Core.dll; do
  test -s "$dll"
  cp -a "$dll" "$backup/"
done

file=Scripts/Custom/BlackmanDec19KeepHealingUnlimited.cs
if test -e "$file"; then
  cp -a "$file" "$backup/previous-rescue.cs"
fi

restore_on_error()
{
  code=$?
  trap - ERR
  if test "$code" -ne 0; then
    echo "Change failed; restoring the original server. Backup: $backup" >&2
    cp -a "$backup/PlayerCaps.cfg" Config/PlayerCaps.cfg
    cp -a "$backup/Mobile.cs" Server/Mobile.cs
    cp -a "$backup/Scripts.dll" "$backup/ServUO.exe" "$backup/Ultima.dll" ./
    cp -a "$backup"/System*.dll ./
    if test -f "$backup/previous-rescue.cs"; then
      cp -a "$backup/previous-rescue.cs" "$file"
    else
      rm -f "$file"
    fi
    systemctl reset-failed servuo || true
    systemctl start servuo || true
  fi
  exit "$code"
}
trap restore_on_error ERR

python3 - <<'PY'
from pathlib import Path

config = Path("Config/PlayerCaps.cfg")
text = config.read_text(encoding="utf-8-sig")
lines = text.splitlines()
matches = [i for i, line in enumerate(lines) if line.startswith("TotalSkillCap=")]
if len(matches) != 1:
    raise SystemExit("expected exactly one active TotalSkillCap setting")
lines[matches[0]] = "TotalSkillCap=70000"
newline = "\r\n" if "\r\n" in text else "\n"
config.write_text(newline.join(lines) + (newline if text.endswith("\n") else ""), encoding="utf-8")

mobile = Path("Server/Mobile.cs")
source = mobile.read_text(encoding="utf-8-sig")
old = 'Config.Get("PlayerCaps.TotalSkillCap", 12000)'
new = 'Config.Get("PlayerCaps.TotalSkillCap", 70000)'
if new not in source:
    if source.count(old) != 1:
        raise SystemExit("existing-character skill-cap migration was not found exactly once")
    source = source.replace(old, new, 1)
    mobile.write_text(source, encoding="utf-8")
PY

mkdir -p Scripts/Custom
cat > "$file" <<'CS'
using System;
using System.IO;
using Server;
using Server.Mobiles;

namespace Server.Custom
{
    public static class BlackmanDec19KeepHealingUnlimited
    {
        private const string Done = "Saves/Misc/BlackmanDec19KeepHealingUnlimited.done";

        public static void Initialize()
        {
            EventSink.ServerStarted += Run;
        }

        private static void Run()
        {
            if (File.Exists(Done))
                return;

            try
            {
                var player = World.FindMobile((Serial)0x1AE) as PlayerMobile;
                if (player == null || player.Deleted || player.NetState != null ||
                    !string.Equals(player.Name, "blackman", StringComparison.OrdinalIgnoreCase) ||
                    player.Account == null ||
                    !string.Equals(player.Account.Username, "yycrrsh", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("BLACKMAN KEEP HEALING: identity check failed; no changes.");
                    return;
                }

                double healing = player.Skills[SkillName.Healing].Base;
                SkillName[] zero =
                {
                    SkillName.Archery,
                    SkillName.Fletching,
                    SkillName.Tactics,
                    SkillName.Anatomy
                };

                foreach (SkillName name in zero)
                    player.Skills[name].Base = 0.0;

                player.Skills.Cap = 70000;

                if (player.Skills[SkillName.Healing].Base != healing)
                    throw new InvalidOperationException("Healing changed unexpectedly");

                World.Save();
                Directory.CreateDirectory("Saves/Misc");
                File.WriteAllText(Done, DateTime.UtcNow.ToString("O"));
                Console.WriteLine(
                    "BLACKMAN KEEP HEALING: completed Healing={0:F1}, total cap={1:F1}",
                    healing, player.Skills.Cap / 10.0);
                foreach (SkillName name in zero)
                    Console.WriteLine("BLACKMAN KEEP HEALING: {0}={1:F1}", name, player.Skills[name].Base);
            }
            catch (Exception ex)
            {
                Console.WriteLine("BLACKMAN KEEP HEALING FAILED: {0}", ex);
            }
        }
    }
}
CS

owner=$(stat -c '%u:%g' /srv/servuo)
chown "$owner" "$file" Config/PlayerCaps.cfg Server/Mobile.cs

/opt/dotnet/dotnet build ServUO.sln -c Release -p:Platform=x64 --no-restore \
  -p:UseSharedCompilation=false -p:BuildInParallel=false -maxcpucount:1 \
  -nodeReuse:false -v:minimal

cp -a "$backup"/System*.dll ./
chown "$owner" Scripts.dll ServUO.exe Ultima.dll
systemctl reset-failed servuo
systemctl start servuo

for _ in $(seq 1 45); do
  if test -e "$marker"; then
    trap - ERR
    echo "Blackman cleanup and unlimited total skill cap completed. Backup: $backup"
    journalctl -u servuo -n 160 --no-pager | grep 'BLACKMAN KEEP HEALING' || true
    exit 0
  fi
  if ! systemctl is-active --quiet servuo; then
    echo 'ServUO stopped before the character update completed.' >&2
    false
  fi
  sleep 2
done

echo 'Server started, but the Blackman update was not confirmed.' >&2
echo "Inspect: journalctl -u servuo -n 160 --no-pager | grep 'BLACKMAN KEEP HEALING'" >&2
exit 1
