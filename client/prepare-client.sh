#!/usr/bin/env bash
set -Eeuo pipefail

CLIENT_DIR="${1:?usage: prepare-client.sh MOBILEUO_DIR}"
MOBILEUO_COMMIT="${MOBILEUO_COMMIT:?MOBILEUO_COMMIT is required}"
SERVER_NAME="${SERVER_NAME:-Ultima Style Online}"
SERVER_ADDRESS="${SERVER_ADDRESS:-210.204.157.145}"
SERVER_PORT="${SERVER_PORT:-2593}"
FILE_SERVER_ADDRESS="${FILE_SERVER_ADDRESS:-210.204.157.145}"
FILE_SERVER_PORT="${FILE_SERVER_PORT:-8080}"
CLIENT_VERSION="${CLIENT_VERSION:-7.0.118.46}"

test -d "$CLIENT_DIR/.git"
git -C "$CLIENT_DIR" fetch --depth 1 origin "$MOBILEUO_COMMIT"
git -C "$CLIENT_DIR" checkout --detach "$MOBILEUO_COMMIT"

install -d "$CLIENT_DIR/Assets/Editor"
cp client/ServerBuild.cs "$CLIENT_DIR/Assets/Editor/ServerBuild.cs"

python3 - "$CLIENT_DIR/Assets/appsettings.Production.json" <<'PY'
import json, pathlib, sys, os
p = pathlib.Path(sys.argv[1])
data = {
    "AndroidPackageName": os.environ["CLIENT_PACKAGE_ID"],
    "ProductName": os.environ["CLIENT_PRODUCT_NAME"],
    "AndroidUseCustomKeystore": True,
}
p.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
PY

python3 - "$CLIENT_DIR/Assets/Resources/SupportedServerConfigurations.asset" <<'PY'
import pathlib, sys, os
p = pathlib.Path(sys.argv[1])
text = p.read_text(encoding="utf-8")
name = os.environ["SERVER_NAME"]
if f"    Name: {name}" not in text:
    block = f'''  - Name: {name}
    UoServerUrl: {os.environ["SERVER_ADDRESS"]}
    UoServerPort: {os.environ["SERVER_PORT"]}
    FileDownloadServerUrl: {os.environ["FILE_SERVER_ADDRESS"]}
    FileDownloadServerPort: {os.environ["FILE_SERVER_PORT"]}
    ClientVersion: {os.environ["CLIENT_VERSION"]}
    UseEncryption: 0
    ClientPathForUnityEditor: 
    AllFilesDownloaded: 0
    PreferExternalStorage: 0
    SupportedServer: 1
'''
    marker = "  ServerConfigurations:\n"
    if marker not in text:
        raise SystemExit("SupportedServerConfigurations.asset format changed")
    text = text.replace(marker, marker + block, 1)
    p.write_text(text, encoding="utf-8")
PY

echo "Prepared MobileUO $MOBILEUO_COMMIT for $SERVER_ADDRESS:$SERVER_PORT"
