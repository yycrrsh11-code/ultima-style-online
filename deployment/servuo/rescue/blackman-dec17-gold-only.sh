#!/usr/bin/env bash
set -Eeuo pipefail
cd /srv/servuo
if systemctl is-active --quiet servuo; then
  echo 'Server must be stopped before rescue.' >&2
  exit 1
fi
test -d Saves && test -f Scripts.dll
test ! -e Saves/Misc/BlackmanDec17EveningRescue.done || { echo 'Grant already marked complete; refusing repeat.'; systemctl start servuo; exit 0; }
backup="/srv/servuo-rescue-build-$(date +%s)"
mkdir -p "$backup"
cp -a Saves "$backup/Saves"
cp -a Scripts.dll ServUO.exe Ultima.dll "$backup/"
for dll in System.Drawing.Common.dll System.Private.Windows.GdiPlus.dll System.Private.Windows.Core.dll; do
  test -s "$dll"
  cp -a "$dll" "$backup/"
done
file=Scripts/Custom/BlackmanDec17EveningRescue.cs
if test -f "$file"; then cp -a "$file" "$backup/previous-rescue.cs"; fi
mkdir -p Scripts/Custom
cat > "$file" <<'CS'
using System;
using System.Collections.Generic;
using System.IO;
using Server;
using Server.Items;
using Server.Mobiles;

namespace Server.Custom
{
    public static class BlackmanDec17EveningRescue
    {
        private const string Done = "Saves/Misc/BlackmanDec17EveningRescue.done";
        public static void Initialize()
        {
            EventSink.ServerStarted += Run;
        }

        private static void Run()
        {
            if (File.Exists(Done)) return;
            try
            {
                var player = World.FindMobile((Serial)0x1AE) as PlayerMobile;
                if (player == null || player.Deleted || player.NetState != null ||
                    !string.Equals(player.Name, "blackman", StringComparison.OrdinalIgnoreCase) ||
                    player.Account == null || !string.Equals(player.Account.Username, "yycrrsh", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("BLACKMAN EVENING RESCUE: identity check failed; no changes.");
                    return;
                }

                var allowance = new Gold(20000);
                string destination = "backpack";
                bool deposited = player.Backpack != null && player.Backpack.TryDropItem(player, allowance, false);
                if (!deposited)
                {
                    allowance.Delete();
                    destination = "bank";
                    deposited = Banker.Deposit(player, 20000);
                }
                if (!deposited)
                {
                    Console.WriteLine("BLACKMAN EVENING RESCUE: goldGranted=0; storage unavailable.");
                    return;
                }

                World.Save();
                Directory.CreateDirectory("Saves/Misc");
                File.WriteAllText(Done, DateTime.UtcNow.ToString("O"));
                Console.WriteLine("BLACKMAN EVENING RESCUE: goldGranted=20000 destination={0}", destination);
            }
            catch (Exception ex)
            {
                Console.WriteLine("BLACKMAN EVENING RESCUE FAILED: {0}", ex);
            }
        }
    }
}
CS
owner=$(stat -c '%u:%g' /srv/servuo)
chown "$owner" "$file"
if ! /opt/dotnet/dotnet build ServUO.sln -c Release -p:Platform=x64 --no-restore -p:UseSharedCompilation=false -p:BuildInParallel=false -maxcpucount:1 -nodeReuse:false -v:minimal; then
  rm -f "$file"
  if test -f "$backup/previous-rescue.cs"; then cp -a "$backup/previous-rescue.cs" "$file"; fi
  cp -a "$backup/Scripts.dll" "$backup/ServUO.exe" "$backup/Ultima.dll" ./
  cp -a "$backup"/System*.dll ./
  echo "Build failed. Server remains stopped; backup: $backup" >&2
  exit 1
fi
cp -a "$backup"/System*.dll ./
chown "$owner" Scripts.dll ServUO.exe Ultima.dll
systemctl reset-failed servuo
systemctl start servuo
echo "Rescue build applied. Backup: $backup"
echo "Check: sudo journalctl -u servuo -n 100 --no-pager | grep 'BLACKMAN EVENING RESCUE'"
