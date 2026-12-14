import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
BUILDER = ROOT / "Tools" / "create_apk_update_manifest.py"
CERT = "a" * 64


def executable(path, text):
    path.write_text(text, encoding="utf-8")
    path.chmod(0o755)
    return path


class ApkUpdateManifestTests(unittest.TestCase):
    def make_tools(self, directory, version_code="77", cert=CERT):
        aapt = executable(directory / "aapt", "#!/bin/sh\nprintf \"package: name='com.yycrrsh11.ultimastyleonline' versionCode='" + version_code + "' versionName='1.2.3+" + version_code + "'\\n\"\n")
        signer = executable(directory / "apksigner", "#!/bin/sh\nprintf \"Signer #1 certificate SHA-256 digest: " + cert + "\\n\"\n")
        return aapt, signer

    def run_builder(self, root, previous="76", code="77", cert=CERT):
        apk = root / "UltimaStyleOnline.apk"
        apk.write_bytes(b"synthetic test artifact")
        aapt, signer = self.make_tools(root, code, cert)
        output = root / "update.json"
        result = subprocess.run(
            [sys.executable, str(BUILDER), str(apk), "--cert-sha256", CERT,
             "--previous-code", previous, "--aapt", str(aapt),
             "--apksigner", str(signer), "--output", str(output)],
            capture_output=True, text=True,
        )
        return result, apk, output

    def test_manifest_records_package_version_size_and_hash(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            result, apk, output = self.run_builder(root)
            self.assertEqual(result.returncode, 0, result.stderr)
            data = json.loads(output.read_text(encoding="utf-8"))
            self.assertEqual(data["packageName"], "com.yycrrsh11.ultimastyleonline")
            self.assertEqual(data["versionCode"], 77)
            self.assertEqual(data["tag"], "apk-77")
            self.assertEqual(data["sizeBytes"], apk.stat().st_size)
            self.assertEqual(data["sha256"], hashlib.sha256(apk.read_bytes()).hexdigest())

    def test_rejects_nonincreasing_version_and_wrong_signer(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            result, _apk, output = self.run_builder(root, previous="77", code="77")
            self.assertNotEqual(result.returncode, 0)
            self.assertFalse(output.exists())
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            result, _apk, output = self.run_builder(root, previous="76", code="77", cert="b" * 64)
            self.assertNotEqual(result.returncode, 0)
            self.assertFalse(output.exists())


if __name__ == "__main__":
    unittest.main()
