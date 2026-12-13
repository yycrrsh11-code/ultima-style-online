#!/usr/bin/env bash
set -Eeuo pipefail

# In-place ServUO updater. This deliberately ignores install .done markers.
# It never removes /srv/servuo, /srv/uo-client, or existing Saves.

if [[ "${EUID}" -ne 0 ]]; then
  echo 'Run with sudo: curl .../update.sh | sudo bash' >&2
  exit 1
fi

SERVUO_DIR=/srv/servuo
CLIENT_DIR=/srv/uo-client
BACKUP_DIR=/srv/backups/servuo/updates
DOTNET_DIR=/opt/dotnet
RAW_BASE=https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo
STAMP=$(date -u +%Y%m%dT%H%M%SZ)
UPDATE_DIR="$BACKUP_DIR/$STAMP"
PREVIOUS_DIR="$UPDATE_DIR/previous-build"
WORLD_ARCHIVE="$UPDATE_DIR/world-and-accounts.tar.gz"
SUCCESS=0

test -d "$SERVUO_DIR" || { echo "Missing $SERVUO_DIR; refusing to reinstall." >&2; exit 1; }
test -x "$DOTNET_DIR/dotnet" || { echo "Missing .NET at $DOTNET_DIR; refusing to alter the server." >&2; exit 1; }
test -f "$SERVUO_DIR/ServUO.exe" && test -f "$SERVUO_DIR/Scripts.dll" || {
  echo 'Existing ServUO build is incomplete; refusing to overwrite it.' >&2
  exit 1
}

OWNER_UID=$(stat -c '%u' "$SERVUO_DIR")
OWNER_GID=$(stat -c '%g' "$SERVUO_DIR")
install -d -m 0750 "$UPDATE_DIR" "$PREVIOUS_DIR"

echo "Backing up Saves and account data to $WORLD_ARCHIVE"
tar -czf "$WORLD_ARCHIVE" -C "$SERVUO_DIR" Saves Config/Accounts.cfg Config/Compiler.cfg Config/DataPath.cfg
tar -tzf "$WORLD_ARCHIVE" >/dev/null

shopt -s nullglob
for artifact in "$SERVUO_DIR/ServUO.exe" "$SERVUO_DIR/Scripts.dll" "$SERVUO_DIR/Ultima.dll" \
                "$SERVUO_DIR/System"*.dll "$SERVUO_DIR/ServUO.runtimeconfig.json" "$SERVUO_DIR/ServUO.exe.config"; do
  cp -a "$artifact" "$PREVIOUS_DIR/"
done
test -f "$PREVIOUS_DIR/ServUO.exe" && test -f "$PREVIOUS_DIR/Scripts.dll"

rollback() {
  local rc=$?
  if [[ "$SUCCESS" -ne 1 ]]; then
    echo "Update failed; restoring the previous build (exit $rc)." >&2
    for artifact in "$PREVIOUS_DIR"/*; do
      [[ -e "$artifact" ]] && cp -a "$artifact" "$SERVUO_DIR/"
    done
    chown -R "$OWNER_UID:$OWNER_GID" "$SERVUO_DIR"
    systemctl daemon-reload || true
    systemctl start servuo.service || true
    echo "Previous build restored. Backup retained at $UPDATE_DIR" >&2
  fi
  exit "$rc"
}
trap rollback EXIT

echo 'Installing only the zlib runtime dependency; client data is not downloaded.'
export DEBIAN_FRONTEND=noninteractive
apt-get install -y zlib1g zlib1g-dev libgdiplus
ldconfig -p | grep -q 'libz.so.1'

was_active=0
if systemctl is-active --quiet servuo.service; then
  was_active=1
fi
echo 'Stopping ServUO safely.'
systemctl stop servuo.service || true
for _ in {1..30}; do
  systemctl is-active --quiet servuo.service || break
  sleep 1
done
if systemctl is-active --quiet servuo.service; then
  echo 'ServUO did not stop safely; restoring without changing the build.' >&2
  exit 1
fi

PATCHER=/tmp/servuo-apply-linux-patch-update.sh
curl -fsSL "$RAW_BASE/apply-linux-patch.sh" -o "$PATCHER"
chmod 700 "$PATCHER"
"$PATCHER" "$SERVUO_DIR"

cd "$SERVUO_DIR"
if ! "$DOTNET_DIR/dotnet" build ServUO.sln -c Release -p:Platform=x64 \
    --no-restore -p:UseSharedCompilation=false -p:BuildInParallel=false \
    -maxcpucount:1 -nodeReuse:false -v:minimal; then
  echo 'Existing restore assets were insufficient; restoring packages only (not game data).' >&2
  "$DOTNET_DIR/dotnet" restore ServUO.sln --ignore-failed-sources
  "$DOTNET_DIR/dotnet" build ServUO.sln -c Release -p:Platform=x64 \
    --no-restore -p:UseSharedCompilation=false -p:BuildInParallel=false \
    -maxcpucount:1 -nodeReuse:false -v:minimal
fi

cat > "$SERVUO_DIR/ServUO.runtimeconfig.json" <<'JSON'
{
  "runtimeOptions": {
    "tfm": "net11.0",
    "framework": { "name": "Microsoft.NETCore.App", "version": "11.0.1" }
  }
}
JSON

DRAW_DIR=$(find /root/.nuget/packages /home -path '*/system.drawing.common/10.0.0/lib/net10.0/System.Drawing.Common.dll' -printf '%h\n' -quit 2>/dev/null || true)
test -n "$DRAW_DIR" && test -f "$DRAW_DIR/System.Private.Windows.GdiPlus.dll" && test -f "$DRAW_DIR/System.Private.Windows.Core.dll"
cp "$DRAW_DIR/System.Drawing.Common.dll" "$SERVUO_DIR/"
cp "$DRAW_DIR/System.Private.Windows.GdiPlus.dll" "$SERVUO_DIR/"
cp "$DRAW_DIR/System.Private.Windows.Core.dll" "$SERVUO_DIR/"
test -s "$SERVUO_DIR/ServUO.exe" && test -s "$SERVUO_DIR/Scripts.dll"
chown -R "$OWNER_UID:$OWNER_GID" "$SERVUO_DIR"

systemctl daemon-reload
systemctl start servuo.service
for _ in {1..30}; do
  if systemctl is-active --quiet servuo.service && ss -ltnH 2>/dev/null | awk '$4 ~ /:2593$/ {found=1} END{exit !found}'; then
    SUCCESS=1
    echo "ServUO update succeeded; TCP 2593 is listening. Backup: $UPDATE_DIR"
    exit 0
  fi
  sleep 1
done

echo 'ServUO did not become healthy on TCP 2593.' >&2
journalctl -u servuo.service -n 80 --no-pager >&2 || true
exit 1
