import json
import pathlib
import struct
import subprocess
import sys
import tempfile
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[1]
AUDIT = ROOT / "localization" / "audit_cliloc_ko.py"


def encode(entries):
    data = bytearray(struct.pack("<ih", 0, 0))
    for number, flag, payload in entries:
        data.extend(struct.pack("<iBh", number, flag, len(payload)))
        data.extend(payload)
    return bytes(data)


class ClilocKoreanAuditTests(unittest.TestCase):
    def test_candidate_overlay_is_json_and_inputs_are_preserved(self):
        with tempfile.TemporaryDirectory() as temp:
            root = pathlib.Path(temp)
            english = root / "Cliloc.enu"
            korean = root / "Cliloc.kor"
            output = root / "candidates.json"
            english.write_bytes(encode([
                (500447, 3, b"Cannot reach it."),
                (500447, 3, b"Cannot reach that."),
                (500949, 3, bytes([255])),
            ]))
            korean.write_bytes(encode([(500949, 3, "기존 번역".encode("utf-8"))]))
            before = (english.read_bytes(), korean.read_bytes())

            result = subprocess.run(
                [sys.executable, str(AUDIT), str(english), str(korean), "--output", str(output)],
                check=True, capture_output=True, text=True,
            )
            report = json.loads(result.stdout)
            overlay = json.loads(output.read_text(encoding="utf-8"))

            self.assertEqual(report["english_ids"], 2)
            self.assertEqual(report["korean_ids"], 1)
            self.assertEqual(report["duplicate_english_ids"], [500447])
            self.assertEqual(report["duplicate_korean_ids"], [])
            self.assertEqual(report["invalid_utf8_records"], 1)
            self.assertEqual(report["patched"], [500447])
            self.assertEqual(report["preserved"], [500949])
            self.assertEqual(overlay["translations"], {"500447": "접근할 수 없습니다."})
            self.assertEqual((english.read_bytes(), korean.read_bytes()), before)

    def test_compressed_cliloc_bwt_header_is_detected(self):
        source = AUDIT.read_text(encoding="utf-8")
        self.assertIn("if len(data) > 4 and data[3] == 0x8E:", source)
        self.assertIn("data = bwt_decompress(data)", source)


if __name__ == "__main__":
    unittest.main()
