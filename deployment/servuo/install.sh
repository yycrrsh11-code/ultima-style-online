#!/usr/bin/env bash
set -Eeuo pipefail

if [[ "${EUID}" -ne 0 ]]; then
  echo 'Run with sudo: curl .../install.sh | sudo bash' >&2
  exit 1
fi

RUN_USER="${SUDO_USER:-user}"
SERVUO_DIR=/srv/servuo
CLIENT_DIR=/srv/uo-client
BACKUP_DIR=/srv/backups/servuo
RAW_BASE=https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo
DOTNET_DIR=/opt/dotnet

id "$RUN_USER" >/dev/null 2>&1 || { echo "User not found: $RUN_USER" >&2; exit 1; }
test ! -e "$SERVUO_DIR" || { echo "$SERVUO_DIR already exists; refusing to overwrite" >&2; exit 1; }

export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y ca-certificates curl git python3 tar ufw

if [[ ! -x "$DOTNET_DIR/dotnet" ]]; then
  install -d -m 0755 "$DOTNET_DIR"
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
  bash /tmp/dotnet-install.sh --channel 11.0 --install-dir "$DOTNET_DIR" --no-path
fi
"$DOTNET_DIR/dotnet" --info | sed -n '1,20p'

git clone --depth 1 --branch pub57 https://github.com/ServUO/ServUO.git "$SERVUO_DIR"
curl -fsSL "$RAW_BASE/apply-linux-patch.sh" -o /tmp/servuo-apply-linux-patch.sh
chmod 700 /tmp/servuo-apply-linux-patch.sh
/tmp/servuo-apply-linux-patch.sh "$SERVUO_DIR"

install -d -m 0755 "$CLIENT_DIR" "$BACKUP_DIR"
if [[ ! -f "$CLIENT_DIR/tiledata.mul" || ! -f "$CLIENT_DIR/map0LegacyMUL.uop" ]]; then
  patcher_dir=$(mktemp -d)
  trap 'rm -rf "$patcher_dir" /tmp/dotnet-install.sh /tmp/servuo-apply-linux-patch.sh' EXIT
  git clone --depth 1 https://github.com/andrezaiats/uo-patcher.git "$patcher_dir/uo-patcher"
  python3 "$patcher_dir/uo-patcher/uo_patcher.py" --output "$CLIENT_DIR"
fi
test -f "$CLIENT_DIR/tiledata.mul" && test -f "$CLIENT_DIR/map0LegacyMUL.uop"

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

draw_dir="$HOME/.nuget/packages/system.drawing.common/10.0.0/lib/net10.0"
test -f "$draw_dir/System.Drawing.Common.dll"
cp "$draw_dir/System.Drawing.Common.dll" "$SERVUO_DIR/"
cp "$draw_dir/System.Private.Windows.GdiPlus.dll" "$SERVUO_DIR/"
cp "$draw_dir/System.Private.Windows.Core.dll" "$SERVUO_DIR/"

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
find /srv/backups/servuo -type f -name 'servuo-saves-*.tar.gz' -mtime +14 -delete
BACKUP
chmod 755 /usr/local/sbin/servuo-backup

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
ufw allow OpenSSH
ufw allow 2593/tcp
ufw --force enable
systemctl daemon-reload
systemctl enable servuo-backup.timer
systemctl start servuo-backup.timer

echo
echo 'Installation complete. ServUO is intentionally not started before the owner account is created.'
echo "1) sudo -u $RUN_USER $SERVUO_DIR/admin-bootstrap.sh"
echo "2) sudo systemctl enable --now servuo.service"
echo "3) Connect MobileUO to this VPS on TCP 2593, run CreateWorld, then Save."
