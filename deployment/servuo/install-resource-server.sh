#!/usr/bin/env bash
set -euo pipefail
[[ $EUID == 0 ]] || { echo "Run with sudo" >&2; exit 1; }
BASE="${SERVUO_PATCH_BASE_URL:-https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo}"
ROOT=/srv/uo-client
APP=/usr/local/lib/ultima-resource-server.py
DROP=/etc/systemd/system/uo-files.service.d/90-resumable-resources.conf
TMP=$(mktemp -d)
changed=0
rollback() {
  rc=$?
  if [[ $rc != 0 && $changed == 1 ]]; then
    if [[ -f "$TMP/old-app" ]]; then install -m 0644 "$TMP/old-app" "$APP"; else rm -f "$APP"; fi
    if [[ -f "$TMP/old-drop" ]]; then install -m 0644 "$TMP/old-drop" "$DROP"; else rm -f "$DROP"; fi
    systemctl daemon-reload || true
    systemctl restart uo-files.service || true
  fi
  rm -rf "$TMP"
}
trap rollback EXIT
test -s "$ROOT/tiledata.mul"
systemctl cat uo-files.service >/dev/null
curl --connect-timeout 15 --max-time 120 -fsSL "$BASE/resource-server.py" -o "$TMP/server.py"
python3 -m py_compile "$TMP/server.py"
python3 - "$TMP/server.py" <<'PY'
import hashlib, importlib.util, json, pathlib, tempfile, threading, urllib.request, urllib.error, sys
spec = importlib.util.spec_from_file_location("resource_server", sys.argv[1])
m = importlib.util.module_from_spec(spec)
spec.loader.exec_module(m)
with tempfile.TemporaryDirectory() as d:
    m.ROOT = pathlib.Path(d)
    data = b"0123456789" * 100
    (m.ROOT / "test.mul").write_bytes(data)
    (m.ROOT / "hidden.xml").write_text("private")
    srv = m.ThreadingHTTPServer(("127.0.0.1", 0), m.Handler)
    thread = threading.Thread(target=srv.serve_forever, daemon=True)
    thread.start()
    try:
        base = "http://127.0.0.1:" + str(srv.server_port)
        entries = json.load(urllib.request.urlopen(base + "/manifest.json", timeout=5))
        assert entries == [{"name": "test.mul", "size": len(data), "sha256": hashlib.sha256(data).hexdigest()}]
        tag = '"' + entries[0]["sha256"] + '"'
        pieces = []
        for start, end in ((0, 399), (400, 999)):
            req = urllib.request.Request(base + "/test.mul", headers={"Range": f"bytes={start}-{end}", "If-Match": tag})
            with urllib.request.urlopen(req, timeout=5) as res:
                assert res.status == 206 and res.headers["Content-Range"] == f"bytes {start}-{end}/1000"
                assert res.headers["ETag"] == tag
                pieces.append(res.read())
        assert b"".join(pieces) == data
        for name, headers, expected in (("test.mul", {"Range": "bytes=1000-"}, 416), ("test.mul", {"If-Match": '"obsolete"'}, 412), ("hidden.xml", {}, 404)):
            try:
                urllib.request.urlopen(urllib.request.Request(base + "/" + name, headers=headers), timeout=5)
            except urllib.error.HTTPError as error:
                assert error.code == expected
            else:
                raise AssertionError(name)
    finally:
        srv.shutdown()
        srv.server_close()
print("Range/manifest self-test passed")
PY
if [[ -f "$APP" ]]; then cp -a "$APP" "$TMP/old-app"; fi
if [[ -f "$DROP" ]]; then cp -a "$DROP" "$TMP/old-drop"; fi
changed=1
install -d -m 0755 "$(dirname "$APP")" "$(dirname "$DROP")"
install -m 0644 "$TMP/server.py" "$APP"
cat > "$DROP" <<'EOF'
[Service]
ExecStart=
ExecStart=/usr/bin/python3 -u /usr/local/lib/ultima-resource-server.py --directory /srv/uo-client --port 8080 --bind 0.0.0.0
EOF
systemctl daemon-reload
systemctl restart uo-files.service
for i in $(seq 1 20); do
  if curl --max-time 5 -fsS http://127.0.0.1:8080/ -o "$TMP/list.json"; then break; fi
  sleep 1
done
test -s "$TMP/list.json"
curl --max-time 120 -fsS -D "$TMP/headers" -H 'Range: bytes=0-15' http://127.0.0.1:8080/tiledata.mul -o "$TMP/range"
grep -Eq '^HTTP/[^ ]+ 206 ' "$TMP/headers"
test "$(wc -c < "$TMP/range")" -eq 16
echo 'Resource server ready: HTTP 206 / resume supported. Game server untouched.'
