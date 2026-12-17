#!/usr/bin/env bash
set -Eeuo pipefail
cd /srv/servuo
if systemctl is-active --quiet servuo; then
  echo 'Server must be stopped before rescue.' >&2
  exit 1
fi
test -d Saves && test -f Scripts.dll
test ! -e Saves/Misc/BlackmanDec18ArcherBuild.done || { echo 'Rescue already completed; refusing repeat.'; systemctl start servuo; exit 0; }
backup="/srv/servuo-rescue-build-$(date +%s)"
mkdir -p "$backup"
cp -a Saves "$backup/Saves"
cp -a Scripts.dll ServUO.exe Ultima.dll "$backup/"
for dll in System.Drawing.Common.dll System.Private.Windows.GdiPlus.dll System.Private.Windows.Core.dll; do
  test -s "$dll"
  cp -a "$dll" "$backup/"
done
file=Scripts/Custom/BlackmanDec18ArcherBuild.cs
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
    public static class BlackmanDec18ArcherBuild
    {
        private const string Done = "Saves/Misc/BlackmanDec18ArcherBuild.done";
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
                    Console.WriteLine("BLACKMAN ARCHER BUILD: identity check failed; no changes.");
                    return;
                }

                SkillName[] lower = { SkillName.Magery, SkillName.EvalInt, SkillName.Meditation,
                    SkillName.Necromancy, SkillName.SpiritSpeak, SkillName.Mysticism,
                    SkillName.Spellweaving, SkillName.Chivalry };
                SkillName[] archer = { SkillName.Archery, SkillName.Tactics, SkillName.Anatomy,
                    SkillName.Healing, SkillName.MagicResist };
                int projected = player.Skills.Total;
                foreach (SkillName name in lower) projected -= player.Skills[name].BaseFixedPoint;
                foreach (SkillName name in archer)
                {
                    Skill skill = player.Skills[name];
                    if (skill.CapFixedPoint < 1000)
                    {
                        Console.WriteLine("BLACKMAN ARCHER BUILD: individual cap too low: {0}; no changes.", name);
                        return;
                    }
                    projected += 1000 - skill.BaseFixedPoint;
                }
                Skill focus = player.Skills[SkillName.Focus];
                bool raiseFocus = focus.CapFixedPoint >= 1000 &&
                    projected + Math.Max(0, 1000 - focus.BaseFixedPoint) <= player.Skills.Cap;
                if (raiseFocus) projected += 1000 - focus.BaseFixedPoint;
                if (projected > player.Skills.Cap || player.StatCap < 225)
                {
                    Console.WriteLine("BLACKMAN ARCHER BUILD: cap conflict; projected={0:F1}, cap={1:F1}; no changes.",
                        projected / 10.0, player.Skills.Cap / 10.0);
                    return;
                }
                foreach (SkillName name in lower) player.Skills[name].Base = 0;
                foreach (SkillName name in archer) player.Skills[name].Base = 100.0;
                if (raiseFocus) focus.Base = 100.0;
                player.RawInt = 25;
                player.RawStr = 90;
                player.RawDex = 110;
                World.Save();
                Directory.CreateDirectory("Saves/Misc");
                File.WriteAllText(Done, DateTime.UtcNow.ToString("O"));
                Console.WriteLine("BLACKMAN ARCHER BUILD: STR={0}, DEX={1}, INT={2}, totalSkills={3:F1}/{4:F1}, Focus={5:F1}, focusAdjusted={6}",
                    player.RawStr, player.RawDex, player.RawInt, player.Skills.Total / 10.0,
                    player.Skills.Cap / 10.0, focus.Base, raiseFocus);
                foreach (SkillName name in archer)
                    Console.WriteLine("BLACKMAN ARCHER BUILD: {0}={1:F1}", name, player.Skills[name].Base);

            }
            catch (Exception ex)
            {
                Console.WriteLine("BLACKMAN ARCHER BUILD FAILED: {0}", ex);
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
echo "Check: sudo journalctl -u servuo -n 100 --no-pager | grep 'BLACKMAN ARCHER BUILD'"
