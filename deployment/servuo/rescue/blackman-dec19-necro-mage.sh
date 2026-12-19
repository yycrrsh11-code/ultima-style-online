#!/usr/bin/env bash
set -Eeuo pipefail
cd /srv/servuo
if systemctl is-active --quiet servuo; then
  echo 'Server must be stopped before skill conversion.' >&2
  exit 1
fi
test -d Saves && test -f Scripts.dll
marker=Saves/Misc/BlackmanDec19NecroMage.done
test ! -e "$marker" || { echo 'Necro-mage conversion already completed; refusing repeat.'; systemctl start servuo; exit 0; }
backup="/srv/servuo-rescue-necro-mage-$(date +%s)"
mkdir -p "$backup"
cp -a Saves "$backup/Saves"
cp -a Scripts.dll ServUO.exe Ultima.dll "$backup/"
for dll in System.Drawing.Common.dll System.Private.Windows.GdiPlus.dll System.Private.Windows.Core.dll; do
  test -s "$dll"
  cp -a "$dll" "$backup/"
done
file=Scripts/Custom/BlackmanDec19NecroMage.cs
test ! -e "$file" || { echo "Conversion source already exists; stop and inspect."; exit 1; }
mkdir -p Scripts/Custom
cat > "$file" <<'CS'
using System;
using System.IO;
using Server;
using Server.Mobiles;

namespace Server.Custom
{
    public static class BlackmanDec19NecroMage
    {
        private const string Done = "Saves/Misc/BlackmanDec19NecroMage.done";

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
                    player.Account == null ||
                    !string.Equals(player.Account.Username, "yycrrsh", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("BLACKMAN NECRO MAGE: identity check failed; no changes.");
                    return;
                }

                SkillName[] zero = {
                    SkillName.Musicianship, SkillName.Discordance, SkillName.Peacemaking,
                    SkillName.Provocation, SkillName.Archery, SkillName.Tactics,
                    SkillName.Anatomy, SkillName.Healing
                };
                SkillName[] hundred = {
                    SkillName.Magery, SkillName.EvalInt, SkillName.Meditation,
                    SkillName.MagicResist, SkillName.Necromancy, SkillName.SpiritSpeak,
                    SkillName.Inscribe, SkillName.Focus
                };

                int projected = player.Skills.Total;
                foreach (SkillName name in zero)
                    projected -= player.Skills[name].BaseFixedPoint;
                foreach (SkillName name in hundred)
                {
                    Skill skill = player.Skills[name];
                    if (skill.CapFixedPoint < 1000)
                    {
                        Console.WriteLine("BLACKMAN NECRO MAGE: individual cap below 100: {0}; no changes.", name);
                        return;
                    }
                    projected += 1000 - skill.BaseFixedPoint;
                }
                if (projected > player.Skills.Cap)
                {
                    Console.WriteLine("BLACKMAN NECRO MAGE: cap conflict projected={0:F1}, cap={1:F1}; no changes.",
                        projected / 10.0, player.Skills.Cap / 10.0);
                    return;
                }

                foreach (SkillName name in zero)
                    player.Skills[name].Base = 0.0;
                foreach (SkillName name in hundred)
                    player.Skills[name].Base = 100.0;

                World.Save();
                Directory.CreateDirectory("Saves/Misc");
                File.WriteAllText(Done, DateTime.UtcNow.ToString("O"));
                Console.WriteLine("BLACKMAN NECRO MAGE: completed total={0:F1}/{1:F1}",
                    player.Skills.Total / 10.0, player.Skills.Cap / 10.0);
                foreach (SkillName name in zero)
                    Console.WriteLine("BLACKMAN NECRO MAGE: {0}=0.0", name);
                foreach (SkillName name in hundred)
                    Console.WriteLine("BLACKMAN NECRO MAGE: {0}={1:F1}", name, player.Skills[name].Base);
            }
            catch (Exception ex)
            {
                Console.WriteLine("BLACKMAN NECRO MAGE FAILED: {0}", ex);
            }
        }
    }
}
CS
owner=$(stat -c '%u:%g' /srv/servuo)
chown "$owner" "$file"
if ! /opt/dotnet/dotnet build ServUO.sln -c Release -p:Platform=x64 --no-restore     -p:UseSharedCompilation=false -p:BuildInParallel=false -maxcpucount:1 -nodeReuse:false -v:minimal; then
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
echo "Necro-mage conversion installed. Backup: $backup"
echo "Check: sudo journalctl -u servuo -n 120 --no-pager | grep 'BLACKMAN NECRO MAGE'"
