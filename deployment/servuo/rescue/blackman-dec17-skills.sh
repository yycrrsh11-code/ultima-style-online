#!/usr/bin/env bash
set -Eeuo pipefail
cd /srv/servuo
if systemctl is-active --quiet servuo; then
  echo 'Server must be stopped before rescue.' >&2
  exit 1
fi
test -d Saves && test -f Scripts.dll
test ! -e Saves/Misc/BlackmanDec17SkillRescue.done || { echo 'Rescue already completed; refusing repeat.'; systemctl start servuo; exit 0; }
backup="/srv/servuo-rescue-build-$(date +%s)"
mkdir -p "$backup"
cp -a Saves "$backup/Saves"
cp -a Scripts.dll ServUO.exe Ultima.dll "$backup/"
for dll in System.Drawing.Common.dll System.Private.Windows.GdiPlus.dll System.Private.Windows.Core.dll; do
  test -s "$dll"
  cp -a "$dll" "$backup/"
done
file=Scripts/Custom/BlackmanDec17SkillRescue.cs
test ! -e "$file" || { echo "Rescue source already exists; stop and inspect."; exit 1; }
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
    public static class BlackmanDec17SkillRescue
    {
        private const string Done = "Saves/Misc/BlackmanDec17SkillRescue.done";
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
                    Console.WriteLine("BLACKMAN SKILL RESCUE: identity check failed; no changes.");
                    return;
                }

                bool wasAlive = player.Alive;
                Corpse corpse = wasAlive ? null : player.Corpse as Corpse;
                if (!wasAlive && (corpse == null || corpse.Deleted || corpse.Owner != player))
                {
                    corpse = null;
                    foreach (Item item in World.Items.Values)
                    {
                        var candidate = item as Corpse;
                        if (candidate != null && !candidate.Deleted && candidate.Owner == player &&
                            (corpse == null || candidate.TimeOfDeath > corpse.TimeOfDeath))
                            corpse = candidate;
                    }
                }

                Map map = Map.Trammel;
                Point3D safe = Point3D.Zero;
                bool found = false;
                for (int radius = 0; radius <= 5 && !found; radius++)
                    for (int dx = -radius; dx <= radius && !found; dx++)
                        for (int dy = -radius; dy <= radius && !found; dy++)
                        {
                            var loc = new Point3D(1601 + dx, 1568 + dy, 20);
                            if (map.CanSpawnMobile(loc) && Region.Find(loc, map).IsPartOf<Server.Regions.GuardedRegion>())
                            {
                                safe = loc;
                                found = true;
                            }
                        }
                if (!found)
                {
                    Console.WriteLine("BLACKMAN SKILL RESCUE: no safe plaza tile; no changes.");
                    return;
                }

                if (corpse != null) corpse.BeginDecay(TimeSpan.FromHours(2));
                else Console.WriteLine("BLACKMAN SKILL RESCUE: corpse not found; no items will be recreated.");
                player.MoveToWorld(safe, map);
                if (!player.Alive) player.Resurrect();
                if (!player.Alive)
                {
                    Console.WriteLine("BLACKMAN SKILL RESCUE: resurrection refused.");
                    return;
                }
                player.Hits = player.HitsMax;
                player.Stam = player.StamMax;
                player.Mana = player.ManaMax;

                int recovered = 0, remaining = 0;
                if (corpse != null && player.Backpack != null)
                {
                    foreach (Item item in new List<Item>(corpse.Items))
                    {
                        if (item.Deleted || item.Parent != corpse || !item.Movable ||
                            item.Layer == Layer.Hair || item.Layer == Layer.FacialHair) continue;
                        if (corpse.EquipItems != null && corpse.EquipItems.Contains(item) && player.EquipItem(item))
                            recovered++;
                        else if (player.Backpack.CheckHold(player, item, false, true))
                        {
                            player.Backpack.AddItem(item);
                            recovered++;
                        }
                    }
                }
                if (corpse != null)
                {
                    foreach (Item item in corpse.Items)
                        if (!item.Deleted && item.Movable && item.Layer != Layer.Hair && item.Layer != Layer.FacialHair) remaining++;
                    if (remaining > 0)
                    {
                        corpse.MoveToWorld(safe, map);
                        corpse.BeginDecay(TimeSpan.FromHours(2));
                    }
                }

                Skill resist = player.Skills[SkillName.MagicResist];
                Skill taming = player.Skills[SkillName.AnimalTaming];
                int projected = player.Skills.Total - resist.BaseFixedPoint - taming.BaseFixedPoint + 2000;
                if (projected <= player.Skills.Cap && resist.CapFixedPoint >= 1000 && taming.CapFixedPoint >= 1000)
                {
                    resist.Base = 100.0;
                    taming.Base = 100.0;
                    Console.WriteLine("BLACKMAN SKILL RESCUE: MagicResist={0:F1}, AnimalTaming={1:F1}, total={2:F1}/{3:F1}",
                        resist.Base, taming.Base, player.Skills.Total / 10.0, player.Skills.Cap / 10.0);
                }
                else
                {
                    Console.WriteLine("BLACKMAN SKILL RESCUE: skill change skipped; projected={0:F1}, cap={1:F1}, resistCap={2:F1}, tamingCap={3:F1}; existing skills preserved.",
                        projected / 10.0, player.Skills.Cap / 10.0, resist.Cap, taming.Cap);
                }

                player.LogoutLocation = safe;
                player.LogoutMap = map;
                player.Internalize();
                World.Save();
                Directory.CreateDirectory("Saves/Misc");
                File.WriteAllText(Done, DateTime.UtcNow.ToString("O"));
                Console.WriteLine("BLACKMAN SKILL RESCUE: alive={0}, corpseFound={1}, recoveredStacks={2}, remainingStacks={3}, location={4}, STR={5}, INT={6}, DEX={7}",
                    player.Alive, corpse != null, recovered, remaining, safe, player.RawStr, player.RawInt, player.RawDex);
            }
            catch (Exception ex)
            {
                Console.WriteLine("BLACKMAN SKILL RESCUE FAILED: {0}", ex);
            }
        }
    }
}
CS
owner=$(stat -c '%u:%g' /srv/servuo)
chown "$owner" "$file"
if ! /opt/dotnet/dotnet build ServUO.sln -c Release -p:Platform=x64 --no-restore -p:UseSharedCompilation=false -p:BuildInParallel=false -maxcpucount:1 -nodeReuse:false -v:minimal; then
  rm -f "$file"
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
echo "Check: sudo journalctl -u servuo -n 100 --no-pager | grep 'BLACKMAN SKILL RESCUE'"
