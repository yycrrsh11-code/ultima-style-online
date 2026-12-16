#!/usr/bin/env bash
set -u
ROOT=/srv/servuo
echo '=== Service ==='
systemctl show servuo.service -p ActiveState -p SubState -p MainPID -p Result -p NRestarts -p MemoryCurrent -p TimeoutStopUSec
pid=$(systemctl show servuo.service -p MainPID --value)
if [[ "$pid" =~ ^[1-9][0-9]*$ ]]; then ps -p "$pid" -o pid,etime,pcpu,pmem,rss,nlwp; fi
free -m
df -h "$ROOT"
echo '=== Save configuration ==='
grep -E '^(Enabled|Frequency|WarningTime)=' "$ROOT/Config/AutoSave.cfg" || true
echo '=== Save file timestamps (no contents) ==='
for f in Saves/Accounts/accounts.xml Saves/Mobiles/Mobiles.bin Saves/Items/Items.bin; do
  if [[ -s "$ROOT/$f" ]]; then stat -c '%y %s bytes %n' "$ROOT/$f"; else echo "missing/empty: $f"; fi
done
echo '=== Recent save and network status ==='
journalctl -u servuo.service -n 800 --no-pager | grep -Ei 'World: Saving|Save finished|disk write|ServiceStop:|Automatic backup FAILED|NetworkSend:|Account bank migration failed|AutoLoot: paused' | tail -25 || true
