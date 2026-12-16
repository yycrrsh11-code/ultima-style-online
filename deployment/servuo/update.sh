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
RAW_BASE="${SERVUO_PATCH_BASE_URL:-https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo}"
export SERVUO_PATCH_BASE_URL="$RAW_BASE"
export SERVUO_CUSTOM_SOURCE_URL="${SERVUO_CUSTOM_SOURCE_URL:-$RAW_BASE/custom/DungeonTravel.cs}"
export SERVUO_AUTO_HUNT_SOURCE_URL="${SERVUO_AUTO_HUNT_SOURCE_URL:-$RAW_BASE/custom/AutoHuntPets.cs}"
export SERVUO_BEGINNER_SOURCE_URL="${SERVUO_BEGINNER_SOURCE_URL:-$RAW_BASE/custom/BeginnerGuide.cs}"
export SERVUO_BEGINNER_NPCS_URL="${SERVUO_BEGINNER_NPCS_URL:-$RAW_BASE/custom/BeginnerServices.cs}"
export SERVUO_AUTO_TRAINING_URL="${SERVUO_AUTO_TRAINING_URL:-$RAW_BASE/custom/TownAutoTraining.cs}"
STAMP=$(date -u +%Y%m%dT%H%M%SZ)
UPDATE_DIR="$BACKUP_DIR/$STAMP"
PREVIOUS_DIR="$UPDATE_DIR/previous-build"
WORLD_ARCHIVE="$UPDATE_DIR/world-and-accounts.tar.gz"
SOURCE_ARCHIVE="$UPDATE_DIR/source-and-config.tar.gz"
CHECKSUMS="$UPDATE_DIR/SHA256SUMS"
LOCK_FILE=/run/servuo-update.lock
SUCCESS=0
STOPPED=0
BACKUP_READY=0
NEW_START_ATTEMPTED=0

# Keep the descriptor open for the whole process so two updates cannot overlap.
exec 9>"$LOCK_FILE"
if ! flock -n 9; then
  echo 'Another ServUO update is already running; refusing a concurrent update.' >&2
  exit 1
fi

test -d "$SERVUO_DIR" || { echo "Missing $SERVUO_DIR; refusing to reinstall." >&2; exit 1; }
test -x "$DOTNET_DIR/dotnet" || { echo "Missing .NET at $DOTNET_DIR; refusing to alter the server." >&2; exit 1; }
test -f "$SERVUO_DIR/ServUO.exe" && test -f "$SERVUO_DIR/Scripts.dll" || {
  echo 'Existing ServUO build is incomplete; refusing to overwrite it.' >&2
  exit 1
}

OWNER_UID=$(stat -c '%u' "$SERVUO_DIR")
OWNER_GID=$(stat -c '%g' "$SERVUO_DIR")
install -d -m 0750 "$UPDATE_DIR" "$PREVIOUS_DIR"

rollback() {
  local rc=$?
  if [[ "$SUCCESS" -ne 1 ]]; then
    echo "Update failed; restoring the previous source, configuration, and build (exit $rc)." >&2

    if [[ "$NEW_START_ATTEMPTED" -eq 1 ]]; then
      # Never replace binaries or source under a running/restarting process.
      if ! systemctl stop servuo.service || [[ "$(systemctl show -p MainPID --value servuo.service)" != 0 ]]; then
        echo "Cannot verify failed build is stopped; automatic rollback aborted. Backup: $UPDATE_DIR" >&2
        exit "$rc"
      fi
    fi

    if [[ "$BACKUP_READY" -eq 1 ]] && tar -tzf "$SOURCE_ARCHIVE" >/dev/null 2>&1; then
      tar -xzf "$SOURCE_ARCHIVE" -C "$SERVUO_DIR"
    fi
    for artifact in "$PREVIOUS_DIR"/*; do
      [[ -e "$artifact" ]] && cp -a "$artifact" "$SERVUO_DIR/"
    done
    if [[ "$BACKUP_READY" -eq 1 ]]; then
      chown -R "$OWNER_UID:$OWNER_GID" "$SERVUO_DIR"
    fi
    systemctl daemon-reload || true
    if [[ "$STOPPED" -eq 1 ]]; then
      systemctl start servuo.service || true
    fi
    echo "Previous state restored. Backup retained at $UPDATE_DIR" >&2
  fi
  # Release the flock explicitly even if a descendant inherited descriptor 9.
  flock -u 9 || true
  exec 9>&-
  exit "$rc"
}
trap rollback EXIT

echo 'Installing only the zlib runtime dependency; client data is not downloaded.'
export DEBIAN_FRONTEND=noninteractive
apt-get install -y zlib1g zlib1g-dev libgdiplus
ldconfig -p | grep -q 'libz.so.1'

echo 'Requesting a graceful ServUO shutdown; this is the world-save point.'
if ! systemctl stop servuo.service; then
  echo 'Graceful stop failed; refusing to patch or back up a potentially incomplete save.' >&2
  exit 1
fi
for _ in {1..30}; do
  if ! systemctl is-active --quiet servuo.service; then
    STOPPED=1
    break
  fi
  sleep 1
done
if [[ "$STOPPED" -ne 1 ]] || [[ "$(systemctl show -p MainPID --value servuo.service)" != 0 ]]; then
  echo 'ServUO did not stop safely; no backup or update was attempted.' >&2
  exit 1
fi

if [[ "$(systemctl show -p Result --value servuo.service)" != success ]]; then
  echo 'Service reported an unsuccessful exit; refusing to update from an uncertain save.' >&2
  STOPPED=0
  exit 1
fi

echo "Confirmed ServUO is stopped; backing up Saves and account data to $WORLD_ARCHIVE"
tar -czf "$WORLD_ARCHIVE" -C "$SERVUO_DIR" Saves Config/Accounts.cfg Config/Compiler.cfg Config/DataPath.cfg
tar -tzf "$WORLD_ARCHIVE" >/dev/null

SOURCE_ITEMS=(Config Server Scripts Ultima ServUO.sln)
[[ -f "$SERVUO_DIR/ServUO.exe.config" ]] && SOURCE_ITEMS+=(ServUO.exe.config)
[[ -f "$SERVUO_DIR/ServUO.runtimeconfig.json" ]] && SOURCE_ITEMS+=(ServUO.runtimeconfig.json)
echo "Backing up source and configuration to $SOURCE_ARCHIVE"
tar --exclude='Server/bin' --exclude='Server/obj' \
    --exclude='Scripts/bin' --exclude='Scripts/obj' \
    --exclude='Ultima/bin' --exclude='Ultima/obj' \
    -czf "$SOURCE_ARCHIVE" -C "$SERVUO_DIR" "${SOURCE_ITEMS[@]}"
tar -tzf "$SOURCE_ARCHIVE" >/dev/null

shopt -s nullglob
for artifact in "$SERVUO_DIR/ServUO.exe" "$SERVUO_DIR/Scripts.dll" "$SERVUO_DIR/Ultima.dll" \
                "$SERVUO_DIR/System"*.dll "$SERVUO_DIR/ServUO.runtimeconfig.json" "$SERVUO_DIR/ServUO.exe.config"; do
  cp -a "$artifact" "$PREVIOUS_DIR/"
done
test -f "$PREVIOUS_DIR/ServUO.exe" && test -f "$PREVIOUS_DIR/Scripts.dll"

sha256sum "$WORLD_ARCHIVE" "$SOURCE_ARCHIVE" > "$CHECKSUMS"
sha256sum -c "$CHECKSUMS"
BACKUP_READY=1

PATCHER=/tmp/servuo-apply-linux-patch-update.sh
curl --connect-timeout 15 --max-time 120 -fsSL "$RAW_BASE/apply-linux-patch.sh" -o "$PATCHER"
chmod 700 "$PATCHER"
"$PATCHER" "$SERVUO_DIR" 9>&-

cd "$SERVUO_DIR"
if ! "$DOTNET_DIR/dotnet" build ServUO.sln -c Release -p:Platform=x64 \
    --no-restore -p:UseSharedCompilation=false -p:BuildInParallel=false \
    -maxcpucount:1 -nodeReuse:false -v:minimal 9>&-; then
  echo 'Existing restore assets were insufficient; restoring packages only (not game data).' >&2
  "$DOTNET_DIR/dotnet" restore ServUO.sln --ignore-failed-sources 9>&-
  "$DOTNET_DIR/dotnet" build ServUO.sln -c Release -p:Platform=x64 \
    --no-restore -p:UseSharedCompilation=false -p:BuildInParallel=false \
    -maxcpucount:1 -nodeReuse:false -v:minimal 9>&-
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
NEW_START_ATTEMPTED=1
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
