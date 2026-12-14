import struct
import tempfile
import unittest
from pathlib import Path

from cliloc_catalog import audit, load_translations, parse_cliloc


def make_cliloc(path: Path, entries):
    data = bytearray(struct.pack("<IH", 0, 0))
    for number, text in entries:
        encoded = text.encode("utf-8")
        data += struct.pack("<IBH", number, 0, len(encoded))
        data += encoded
    path.write_bytes(data)


class ClilocCatalogTests(unittest.TestCase):
    def test_extracts_ids_and_utf8_text(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "Cliloc.enu"
            make_cliloc(path, [(100, "Strength"), (200, "Hello ~1_NAME~")])
            self.assertEqual(parse_cliloc(path), {100: "Strength", 200: "Hello ~1_NAME~"})

    def test_audit_reports_missing_extra_and_placeholder_mismatch(self):
        entries = {100: "Strength", 200: "Hello ~1_NAME~"}
        translated = {100: "힘", 200: "안녕하세요", 300: "unused"}
        self.assertEqual(audit(entries, translated), ([], [200], [300]))

    def test_source_backed_template_loads_translation_field_without_losing_ids(self):
        import json

        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "ko-KR.json"
            path.write_text(
                json.dumps({"entries": [{"id": 100, "source": "Hello", "translation": "안녕"}]}),
                encoding="utf-8",
            )
            self.assertEqual(load_translations(path), {100: "안녕"})


if __name__ == "__main__":
    unittest.main()
