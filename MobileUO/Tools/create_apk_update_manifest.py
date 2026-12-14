"""Generate release metadata from a real, signed APK. Does not upload anything."""
import argparse
import hashlib
import json
import re
import subprocess
from pathlib import Path

PACKAGE = "com.yycrrsh11.ultimastyleonline"

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("apk", type=Path)
    p.add_argument("--cert-sha256", required=True, help="Trusted UltimaRelease certificate SHA256, not a password")
    p.add_argument("--previous-code", type=int, required=True, help="Highest previously published versionCode (0 for first)")
    p.add_argument("--aapt", default="aapt")
    p.add_argument("--apksigner", default="apksigner")
    p.add_argument("--output", type=Path, default=Path("update.json"))
    args = p.parse_args()
    if args.apk.name != "UltimaStyleOnline.apk":
        p.error("APK must be named UltimaStyleOnline.apk")
    badging = subprocess.check_output([args.aapt, "dump", "badging", str(args.apk)], text=True)
    m = re.search(r"^package: name='([^']+)' versionCode='(\d+)' versionName='([^']+)'", badging, re.M)
    if not m or m[1] != PACKAGE or not args.previous_code < int(m[2]) <= 2100000000:
        p.error("Incorrect package or non-increasing versionCode")
    if not re.fullmatch(r"[A-Za-z0-9.+_-]{1,40}", m[3]):
        p.error("Unsupported versionName")
    signed = subprocess.check_output([args.apksigner, "verify", "--print-certs", str(args.apk)], text=True)
    expected = args.cert_sha256.replace(":", "").strip().lower()
    found = re.findall(r"Signer #\d+ certificate SHA-256 digest:\s*([0-9a-fA-F]{64})", signed)
    if not re.fullmatch(r"[0-9a-f]{64}", expected) or {x.lower() for x in found} != {expected}:
        p.error("APK signing certificate mismatch")
    size = args.apk.stat().st_size
    if not 0 < size <= 1073741824:
        p.error("APK size out of bounds")
    digest = hashlib.sha256()
    with args.apk.open("rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            digest.update(block)
    data = dict(schema=1, packageName=PACKAGE, versionCode=int(m[2]), versionName=m[3],
                tag="apk-" + m[2], sizeBytes=size, sha256=digest.hexdigest())
    args.output.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
    print("Publish both assets to GitHub Release tag:", data["tag"])

if __name__ == "__main__":
    main()
