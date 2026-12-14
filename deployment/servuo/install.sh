#!/usr/bin/env bash
set -Eeuo pipefail

# Resumable, non-destructive installer for Ubuntu 26.04 x86_64.
# Each completed phase gets a marker under /var/lib/servuo-install.

if [[ "${EUID}" -ne 0 ]]; then
  echo 'Run with sudo: curl .../install.sh | sudo bash' >&2
  exit 1
fi

source /etc/os-release
[[ "${ID:-}" == ubuntu ]] || { echo 'Ubuntu is required.' >&2; exit 1; }
echo "Operating system: ${PRETTY_NAME:-Ubuntu} $(uname -m)"

RUN_USER="${SUDO_USER:-user}"
SERVUO_DIR=/srv/servuo
CLIENT_DIR=/srv/uo-client
BACKUP_DIR=/srv/backups/servuo
STATE_DIR=/var/lib/servuo-install
RAW_BASE=https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo
DOTNET_DIR=/opt/dotnet

id "$RUN_USER" >/dev/null 2>&1 || { echo "User not found: $RUN_USER" >&2; exit 1; }
install -d -m 0750 "$STATE_DIR"

phase_done() { [[ -f "$STATE_DIR/$1.done" ]]; }
mark_done() { install -m 0640 /dev/null "$STATE_DIR/$1.done"; }
run_phase() {
  local name=$1; shift
  phase_done "$name" && { echo "[skip] $name"; return; }
  echo "[run] $name"
  "$@"
  mark_done "$name"
}

check_resources() {
  local free_mb mem_mb
  free_mb=$(df -Pm /srv 2>/dev/null | awk 'NR==2 {print $4}')
  mem_mb=$(awk '/MemTotal:/ {print int($2/1024)}' /proc/meminfo)
  echo "Resources: free_disk=${free_mb}MB memory=${mem_mb}MB"
  (( free_mb >= 8000 )) || echo 'WARNING: less than 8GB free; client/build may fail.' >&2
  (( mem_mb >= 4096 )) || echo 'WARNING: less than 4GB RAM; build may be slow or OOM.' >&2
  [[ "$(uname -m)" == x86_64 ]] || { echo 'This installer requires x86_64.' >&2; exit 1; }
}

install_packages() {
  export DEBIAN_FRONTEND=noninteractive
  apt-get update
  apt-get install -y ca-certificates curl git python3 tar ufw util-linux libgdiplus zlib1g zlib1g-dev
}

install_dotnet() {
  install -d -m 0755 "$DOTNET_DIR"
  local version=''
  [[ -x "$DOTNET_DIR/dotnet" ]] && version=$("$DOTNET_DIR/dotnet" --version 2>/dev/null || true)
  if [[ ! "$version" =~ ^11[.] ]]; then
    curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
    bash /tmp/dotnet-install.sh --channel 11.0 --install-dir "$DOTNET_DIR" --no-path
  fi
  "$DOTNET_DIR/dotnet" --info | sed -n '1,24p'
  [[ "$("$DOTNET_DIR/dotnet" --version)" =~ ^11[.] ]] || { echo '.NET 11 is required.' >&2; exit 1; }
}

prepare_source() {
  install -d -m 0755 /srv
  if [[ ! -d "$SERVUO_DIR/.git" ]]; then
    [[ ! -e "$SERVUO_DIR" ]] || { echo "$SERVUO_DIR exists but is not a Git checkout; preserving it and stopping." >&2; exit 1; }
    git clone --depth 1 --branch pub57 https://github.com/ServUO/ServUO.git "$SERVUO_DIR"
  fi
  local patcher=/tmp/servuo-apply-linux-patch.sh
  curl -fsSL "$RAW_BASE/apply-linux-patch.sh" -o "$patcher"
  chmod 700 "$patcher"
  "$patcher" "$SERVUO_DIR"
  test -f "$SERVUO_DIR/Scripts/Commands/CreateWorld.cs"
  test -s "$SERVUO_DIR/Scripts/Custom/DungeonTravel.cs"
}

prepare_client() {
  install -d -m 0755 "$CLIENT_DIR"
  if [[ ! -f "$CLIENT_DIR/tiledata.mul" || ! -f "$CLIENT_DIR/map0LegacyMUL.uop" ]]; then
    local patcher_dir
    patcher_dir=$(mktemp -d)
    git clone --depth 1 https://github.com/andrezaiats/uo-patcher.git "$patcher_dir/uo-patcher"
    python3 "$patcher_dir/uo-patcher/uo_patcher.py" --output "$CLIENT_DIR"
    rm -rf "$patcher_dir"
  fi
  test -f "$CLIENT_DIR/tiledata.mul" && test -f "$CLIENT_DIR/map0LegacyMUL.uop"
}

build_server() {
  cd "$SERVUO_DIR"
  "$DOTNET_DIR/dotnet" restore ServUO.sln
  "$DOTNET_DIR/dotnet" build ServUO.sln -c Release -p:Platform=x64 \
    --no-restore -p:UseSharedCompilation=false -p:BuildInParallel=false \
    -maxcpucount:1 -nodeReuse:false
  cat > "$SERVUO_DIR/ServUO.runtimeconfig.json" <<'JSON'
{
  "runtimeOptions": {
    "tfm": "net11.0",
    "framework": { "name": "Microsoft.NETCore.App", "version": "11.0.1" }
  }
}
JSON
  local draw_dir="$HOME/.nuget/packages/system.drawing.common/10.0.0/lib/net10.0"
  test -f "$draw_dir/System.Drawing.Common.dll"
  cp "$draw_dir/System.Drawing.Common.dll" "$SERVUO_DIR/"
  cp "$draw_dir/System.Private.Windows.GdiPlus.dll" "$SERVUO_DIR/"
  cp "$draw_dir/System.Private.Windows.Core.dll" "$SERVUO_DIR/"
  test -s "$SERVUO_DIR/System.Drawing.Common.dll"
  ldconfig -p | grep -q 'libz.so.1' || { echo 'libz.so.1 is required for packet compression.' >&2; exit 1; }
}

configure_files() {
  local public_ip
  public_ip=$(curl -4fsS --max-time 8 https://api.ipify.org || true)
  sed -i -E 's/^Listen=.*/Listen=0.0.0.0/; s/^Port=.*/Port=2593/' "$SERVUO_DIR/Config/Server.cfg"
  if [[ "$public_ip" =~ ^[0-9.]+$ ]]; then
    sed -i -E "s/^Address=.*/Address=$public_ip/" "$SERVUO_DIR/Config/Server.cfg"
    echo "Configured public server address: $public_ip"
  else
    echo 'WARNING: public IPv4 discovery failed; set Config/Server.cfg Address manually.' >&2
  fi
  grep -q '^CustomPath=/srv/uo-client$' "$SERVUO_DIR/Config/DataPath.cfg"
  grep -q '^AutoCreateAccounts=True
  grep -q '^ProtectPasswords=NewSecureCrypt$' "$SERVUO_DIR/Config/Accounts.cfg"
}

install_service_and_backup() {
  install -d -o "$RUN_USER" -g "$RUN_USER" -m 0750 "$BACKUP_DIR"
  cat > "$SERVUO_DIR/admin-bootstrap.sh" <<'BOOT'
#!/usr/bin/env bash
set -euo pipefail
cd /srv/servuo
export PATH=/opt/dotnet:${PATH}
echo 'Create the owner account interactively. Do not put the password in a command or log.'
exec /usr/bin/script -q -c '/opt/dotnet/dotnet /srv/servuo/ServUO.exe' /dev/null
BOOT
  chmod 700 "$SERVUO_DIR/admin-bootstrap.sh"
  cat > /etc/systemd/system/servuo.service <<SERVICE
[Unit]
Description=ServUO pub57 Ultima Online server
After=network-online.target
Wants=network-online.target
[Service]
Type=simple
User=$RUN_USER
WorkingDirectory=$SERVUO_DIR
Environment=PATH=$DOTNET_DIR:/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
ExecStart=$DOTNET_DIR/dotnet $SERVUO_DIR/ServUO.exe
Restart=always
RestartSec=5
KillSignal=SIGINT
TimeoutStopSec=30
NoNewPrivileges=true
PrivateTmp=true
ReadWritePaths=$SERVUO_DIR $CLIENT_DIR $BACKUP_DIR
[Install]
WantedBy=multi-user.target
SERVICE
  cat > /usr/local/sbin/servuo-backup <<'BACKUP'
#!/usr/bin/env bash
set -euo pipefail
install -d -o user -g user -m 0750 /srv/backups/servuo
stamp=$(date -u +%Y%m%dT%H%M%SZ)
flock -n /run/servuo-backup.lock tar -czf "/srv/backups/servuo/servuo-saves-$stamp.tar.gz" -C /srv/servuo Saves Config/Accounts.cfg Config/Compiler.cfg
tar -tzf "/srv/backups/servuo/servuo-saves-$stamp.tar.gz" >/dev/null
find /srv/backups/servuo -type f -name 'servuo-saves-*.tar.gz' -mtime +14 -delete
BACKUP
  chmod 755 /usr/local/sbin/servuo-backup
  cat > /usr/local/sbin/servuo-restore-latest <<'RESTORE'
#!/usr/bin/env bash
set -euo pipefail
systemctl is-active --quiet servuo.service && { echo 'Stop servuo.service before restoring.' >&2; exit 1; }
archive=$(find /srv/backups/servuo -type f -name 'servuo-saves-*.tar.gz' -printf '%T@ %p\n' | sort -nr | awk 'NR==1 {print $2}')
test -n "$archive" && test -f "$archive"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
tar -xzf "$archive" -C "$tmp"
test -d "$tmp/Saves"
if [[ -d /srv/servuo/Saves ]]; then
  mv /srv/servuo/Saves "/srv/servuo/Saves.before-restore-$(date -u +%Y%m%dT%H%M%SZ)"
fi
mv "$tmp/Saves" /srv/servuo/Saves
chown -R user:user /srv/servuo/Saves
echo "Restored: $archive"
RESTORE
  chmod 755 /usr/local/sbin/servuo-restore-latest
  cat > /etc/systemd/system/servuo-backup.service <<'SERVICE'
[Unit]
Description=Backup ServUO world saves
[Service]
Type=oneshot
ExecStart=/usr/local/sbin/servuo-backup
SERVICE
  cat > /etc/systemd/system/servuo-backup.timer <<'TIMER'
[Unit]
Description=Daily ServUO world backup
[Timer]
OnCalendar=*-*-* 04:15:00 UTC
Persistent=true
[Install]
WantedBy=timers.target
TIMER
  chown -R "$RUN_USER:$RUN_USER" "$SERVUO_DIR" "$CLIENT_DIR" "$BACKUP_DIR"
  systemctl daemon-reload
  systemctl enable servuo-backup.timer
  systemctl start servuo-backup.timer
}

configure_firewall() {
  ufw allow OpenSSH
  ufw allow 22/tcp
  ufw allow 2593/tcp
  ufw --force enable
  ufw status verbose
}

check_resources
run_phase packages install_packages
run_phase dotnet install_dotnet
run_phase source prepare_source
run_phase client prepare_client
run_phase build build_server
run_phase config configure_files
run_phase service install_service_and_backup
run_phase firewall configure_firewall

echo
echo 'Installation is complete and resumable.'
echo "Create the private administrator account: sudo -u $RUN_USER $SERVUO_DIR/admin-bootstrap.sh"
echo 'Then enable the shard: sudo systemctl enable --now servuo.service'
echo 'After MobileUO login, run CreateWorld and Save, then test Imbuing, salvage, and Runic Reforging.'
 "$SERVUO_DIR/Config/Accounts.cfg"
  grep -q '^AccountsPerIp=3
  grep -q '^ProtectPasswords=NewSecureCrypt$' "$SERVUO_DIR/Config/Accounts.cfg"
}

install_service_and_backup() {
  install -d -o "$RUN_USER" -g "$RUN_USER" -m 0750 "$BACKUP_DIR"
  cat > "$SERVUO_DIR/admin-bootstrap.sh" <<'BOOT'
#!/usr/bin/env bash
set -euo pipefail
cd /srv/servuo
export PATH=/opt/dotnet:${PATH}
echo 'Create the owner account interactively. Do not put the password in a command or log.'
exec /usr/bin/script -q -c '/opt/dotnet/dotnet /srv/servuo/ServUO.exe' /dev/null
BOOT
  chmod 700 "$SERVUO_DIR/admin-bootstrap.sh"
  cat > /etc/systemd/system/servuo.service <<SERVICE
[Unit]
Description=ServUO pub57 Ultima Online server
After=network-online.target
Wants=network-online.target
[Service]
Type=simple
User=$RUN_USER
WorkingDirectory=$SERVUO_DIR
Environment=PATH=$DOTNET_DIR:/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
ExecStart=$DOTNET_DIR/dotnet $SERVUO_DIR/ServUO.exe
Restart=always
RestartSec=5
KillSignal=SIGINT
TimeoutStopSec=30
NoNewPrivileges=true
PrivateTmp=true
ReadWritePaths=$SERVUO_DIR $CLIENT_DIR $BACKUP_DIR
[Install]
WantedBy=multi-user.target
SERVICE
  cat > /usr/local/sbin/servuo-backup <<'BACKUP'
#!/usr/bin/env bash
set -euo pipefail
install -d -o user -g user -m 0750 /srv/backups/servuo
stamp=$(date -u +%Y%m%dT%H%M%SZ)
flock -n /run/servuo-backup.lock tar -czf "/srv/backups/servuo/servuo-saves-$stamp.tar.gz" -C /srv/servuo Saves Config/Accounts.cfg Config/Compiler.cfg
tar -tzf "/srv/backups/servuo/servuo-saves-$stamp.tar.gz" >/dev/null
find /srv/backups/servuo -type f -name 'servuo-saves-*.tar.gz' -mtime +14 -delete
BACKUP
  chmod 755 /usr/local/sbin/servuo-backup
  cat > /usr/local/sbin/servuo-restore-latest <<'RESTORE'
#!/usr/bin/env bash
set -euo pipefail
systemctl is-active --quiet servuo.service && { echo 'Stop servuo.service before restoring.' >&2; exit 1; }
archive=$(find /srv/backups/servuo -type f -name 'servuo-saves-*.tar.gz' -printf '%T@ %p\n' | sort -nr | awk 'NR==1 {print $2}')
test -n "$archive" && test -f "$archive"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
tar -xzf "$archive" -C "$tmp"
test -d "$tmp/Saves"
if [[ -d /srv/servuo/Saves ]]; then
  mv /srv/servuo/Saves "/srv/servuo/Saves.before-restore-$(date -u +%Y%m%dT%H%M%SZ)"
fi
mv "$tmp/Saves" /srv/servuo/Saves
chown -R user:user /srv/servuo/Saves
echo "Restored: $archive"
RESTORE
  chmod 755 /usr/local/sbin/servuo-restore-latest
  cat > /etc/systemd/system/servuo-backup.service <<'SERVICE'
[Unit]
Description=Backup ServUO world saves
[Service]
Type=oneshot
ExecStart=/usr/local/sbin/servuo-backup
SERVICE
  cat > /etc/systemd/system/servuo-backup.timer <<'TIMER'
[Unit]
Description=Daily ServUO world backup
[Timer]
OnCalendar=*-*-* 04:15:00 UTC
Persistent=true
[Install]
WantedBy=timers.target
TIMER
  chown -R "$RUN_USER:$RUN_USER" "$SERVUO_DIR" "$CLIENT_DIR" "$BACKUP_DIR"
  systemctl daemon-reload
  systemctl enable servuo-backup.timer
  systemctl start servuo-backup.timer
}

configure_firewall() {
  ufw allow OpenSSH
  ufw allow 22/tcp
  ufw allow 2593/tcp
  ufw --force enable
  ufw status verbose
}

check_resources
run_phase packages install_packages
run_phase dotnet install_dotnet
run_phase source prepare_source
run_phase client prepare_client
run_phase build build_server
run_phase config configure_files
run_phase service install_service_and_backup
run_phase firewall configure_firewall

echo
echo 'Installation is complete and resumable.'
echo "Create the private administrator account: sudo -u $RUN_USER $SERVUO_DIR/admin-bootstrap.sh"
echo 'Then enable the shard: sudo systemctl enable --now servuo.service'
echo 'After MobileUO login, run CreateWorld and Save, then test Imbuing, salvage, and Runic Reforging.'
 "$SERVUO_DIR/Config/Accounts.cfg"
  grep -q '^ProtectPasswords=NewSecureCrypt$' "$SERVUO_DIR/Config/Accounts.cfg"
}

install_service_and_backup() {
  install -d -o "$RUN_USER" -g "$RUN_USER" -m 0750 "$BACKUP_DIR"
  cat > "$SERVUO_DIR/admin-bootstrap.sh" <<'BOOT'
#!/usr/bin/env bash
set -euo pipefail
cd /srv/servuo
export PATH=/opt/dotnet:${PATH}
echo 'Create the owner account interactively. Do not put the password in a command or log.'
exec /usr/bin/script -q -c '/opt/dotnet/dotnet /srv/servuo/ServUO.exe' /dev/null
BOOT
  chmod 700 "$SERVUO_DIR/admin-bootstrap.sh"
  cat > /etc/systemd/system/servuo.service <<SERVICE
[Unit]
Description=ServUO pub57 Ultima Online server
After=network-online.target
Wants=network-online.target
[Service]
Type=simple
User=$RUN_USER
WorkingDirectory=$SERVUO_DIR
Environment=PATH=$DOTNET_DIR:/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
ExecStart=$DOTNET_DIR/dotnet $SERVUO_DIR/ServUO.exe
Restart=always
RestartSec=5
KillSignal=SIGINT
TimeoutStopSec=30
NoNewPrivileges=true
PrivateTmp=true
ReadWritePaths=$SERVUO_DIR $CLIENT_DIR $BACKUP_DIR
[Install]
WantedBy=multi-user.target
SERVICE
  cat > /usr/local/sbin/servuo-backup <<'BACKUP'
#!/usr/bin/env bash
set -euo pipefail
install -d -o user -g user -m 0750 /srv/backups/servuo
stamp=$(date -u +%Y%m%dT%H%M%SZ)
flock -n /run/servuo-backup.lock tar -czf "/srv/backups/servuo/servuo-saves-$stamp.tar.gz" -C /srv/servuo Saves Config/Accounts.cfg Config/Compiler.cfg
tar -tzf "/srv/backups/servuo/servuo-saves-$stamp.tar.gz" >/dev/null
find /srv/backups/servuo -type f -name 'servuo-saves-*.tar.gz' -mtime +14 -delete
BACKUP
  chmod 755 /usr/local/sbin/servuo-backup
  cat > /usr/local/sbin/servuo-restore-latest <<'RESTORE'
#!/usr/bin/env bash
set -euo pipefail
systemctl is-active --quiet servuo.service && { echo 'Stop servuo.service before restoring.' >&2; exit 1; }
archive=$(find /srv/backups/servuo -type f -name 'servuo-saves-*.tar.gz' -printf '%T@ %p\n' | sort -nr | awk 'NR==1 {print $2}')
test -n "$archive" && test -f "$archive"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
tar -xzf "$archive" -C "$tmp"
test -d "$tmp/Saves"
if [[ -d /srv/servuo/Saves ]]; then
  mv /srv/servuo/Saves "/srv/servuo/Saves.before-restore-$(date -u +%Y%m%dT%H%M%SZ)"
fi
mv "$tmp/Saves" /srv/servuo/Saves
chown -R user:user /srv/servuo/Saves
echo "Restored: $archive"
RESTORE
  chmod 755 /usr/local/sbin/servuo-restore-latest
  cat > /etc/systemd/system/servuo-backup.service <<'SERVICE'
[Unit]
Description=Backup ServUO world saves
[Service]
Type=oneshot
ExecStart=/usr/local/sbin/servuo-backup
SERVICE
  cat > /etc/systemd/system/servuo-backup.timer <<'TIMER'
[Unit]
Description=Daily ServUO world backup
[Timer]
OnCalendar=*-*-* 04:15:00 UTC
Persistent=true
[Install]
WantedBy=timers.target
TIMER
  chown -R "$RUN_USER:$RUN_USER" "$SERVUO_DIR" "$CLIENT_DIR" "$BACKUP_DIR"
  systemctl daemon-reload
  systemctl enable servuo-backup.timer
  systemctl start servuo-backup.timer
}

configure_firewall() {
  ufw allow OpenSSH
  ufw allow 22/tcp
  ufw allow 2593/tcp
  ufw --force enable
  ufw status verbose
}

check_resources
run_phase packages install_packages
run_phase dotnet install_dotnet
run_phase source prepare_source
run_phase client prepare_client
run_phase build build_server
run_phase config configure_files
run_phase service install_service_and_backup
run_phase firewall configure_firewall

echo
echo 'Installation is complete and resumable.'
echo "Create the private administrator account: sudo -u $RUN_USER $SERVUO_DIR/admin-bootstrap.sh"
echo 'Then enable the shard: sudo systemctl enable --now servuo.service'
echo 'After MobileUO login, run CreateWorld and Save, then test Imbuing, salvage, and Runic Reforging.'
