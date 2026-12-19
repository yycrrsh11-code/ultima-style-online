#!/usr/bin/env bash
set -Eeuo pipefail

cd /srv/servuo
test "$(id -u)" -eq 0 || { echo 'Run this rescue as root.' >&2; exit 1; }
test -d Saves && test -s Scripts.dll && test -s ServUO.exe && test -s Ultima.dll

marker=Saves/Misc/BlackmanDec19ZeroRangedBardStats.done
if test -e "$marker"; then
  echo 'Blackman ranged/bard reset and stats were already applied.'
  systemctl reset-failed servuo
  systemctl start servuo
  exit 0
fi

systemctl stop servuo
if systemctl is-active --quiet servuo; then
  echo 'Could not stop servuo safely.' >&2
  exit 1
fi

backup="/srv/servuo-rescue-blackman-zero-$(date +%s)"
mkdir -p "$backup"
cp -a Saves "$backup/Saves"
cp -a Scripts.dll ServUO.exe Ultima.dll "$backup/"
for dll in System.Drawing.Common.dll System.Private.Windows.GdiPlus.dll System.Private.Windows.Core.dll; do
  test -s "$dll"
  cp -a "$dll" "$backup/"
done

file=Scripts/Custom/BlackmanDec19ZeroRangedBardStats.cs
if test -e "$file"; then
  cp -a "$file" "$backup/previous-rescue.cs"
fi

restore_on_error()
{
  code=$?
  trap - ERR
  if test "$code" -ne 0; then
    echo "Rescue failed; restoring original server binaries. Backup: $backup" >&2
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

mkdir -p Scripts/Custom
cat > "$file" <<'CS'
using System;
using System.IO;
using Server;
using Server.Mobiles;

namespace Server.Custom
{
    public static class BlackmanDec19ZeroRangedBardStats
    {
        private const string Done = "Saves/Misc/BlackmanDec19ZeroRangedBardStats.done";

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
                    Console.WriteLine("BLACKMAN ZERO RANGED BARD: identity check failed; no changes.");
                    return;
                }

                if (player.StatCap < 225)
                {
                    Console.WriteLine("BLACKMAN ZERO RANGED BARD: stat cap below 225; no changes.");
                    return;
                }

                SkillName[] zero =
                {
                    SkillName.Archery,
                    SkillName.Fletching,
                    SkillName.Tactics,
                    SkillName.Musicianship,
                    SkillName.Discordance,
                    SkillName.Peacemaking,
                    SkillName.Provocation
                };

                foreach (SkillName name in zero)
                    player.Skills[name].Base = 0.0;

                player.RawStr = 90;
                player.RawDex = 35;
                player.RawInt = 100;

                World.Save();
                Directory.CreateDirectory("Saves/Misc");
                File.WriteAllText(Done, DateTime.UtcNow.ToString("O"));

                Console.WriteLine(
                    "BLACKMAN ZERO RANGED BARD: completed STR={0}, DEX={1}, INT={2}",
                    player.RawStr, player.RawDex, player.RawInt);

                foreach (SkillName name in zero)
                    Console.WriteLine("BLACKMAN ZERO RANGED BARD: {0}={1:F1}", name, player.Skills[name].Base);
            }
            catch (Exception ex)
            {
                Console.WriteLine("BLACKMAN ZERO RANGED BARD FAILED: {0}", ex);
            }
        }
    }
}
CS

owner=$(stat -c '%u:%g' /srv/servuo)
chown "$owner" "$file"

/opt/dotnet/dotnet build ServUO.sln -c Release -p:Platform=x64 --no-restore \
  -p:UseSharedCompilation=false -p:BuildInParallel=false -maxcpucount:1 \
  -nodeReuse:false -v:minimal

# The native DLLs are runtime dependencies and must not be lost during build output replacement.
cp -a "$backup"/System*.dll ./
chown "$owner" Scripts.dll ServUO.exe Ultima.dll
systemctl reset-failed servuo
systemctl start servuo

for _ in $(seq 1 45); do
  if test -e "$marker"; then
    trap - ERR
    echo "Blackman reset completed. Backup: $backup"
    journalctl -u servuo -n 160 --no-pager | grep 'BLACKMAN ZERO RANGED BARD' || true
    exit 0
  fi
  if ! systemctl is-active --quiet servuo; then
    echo 'ServUO stopped before the character update completed.' >&2
    false
  fi
  sleep 2
done

echo 'Server started, but the Blackman identity check did not complete. No character change was confirmed.' >&2
echo "Inspect: journalctl -u servuo -n 160 --no-pager | grep 'BLACKMAN ZERO RANGED BARD'" >&2
exit 1
