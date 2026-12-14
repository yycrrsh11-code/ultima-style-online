import struct
import json
import sys
import tempfile
import unittest
from contextlib import redirect_stdout
from io import StringIO
from pathlib import Path
from unittest.mock import patch

from cliloc_catalog import audit, load_translations, main, parse_cliloc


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
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "ko-KR.json"
            path.write_text(
                json.dumps({"entries": [{"id": 100, "source": "Hello", "translation": "안녕"}]}),
                encoding="utf-8",
            )
            self.assertEqual(load_translations(path), {100: "안녕"})

    def test_cli_writes_exact_coverage_counts(self):
        with tempfile.TemporaryDirectory() as temp:
            source = Path(temp) / "Cliloc.enu"
            translations = Path(temp) / "translations.json"
            report = Path(temp) / "coverage.json"
            make_cliloc(source, [(100, "Strength"), (200, "Hello")])
            translations.write_text(
                json.dumps({"100": "힘", "200": "Hello"}), encoding="utf-8"
            )
            output = StringIO()
            with patch.object(
                sys,
                "argv",
                ["cliloc_catalog", str(source), "--translations", str(translations), "--report-json", str(report)],
            ), redirect_stdout(output):
                self.assertEqual(main(), 1)
            self.assertIn("Coverage: 1/2 translated", output.getvalue())
            self.assertEqual(
                json.loads(report.read_text(encoding="utf-8")),
                {
                    "source_entries": 2,
                    "translated_entries": 1,
                    "missing_or_untranslated_entries": 1,
                    "placeholder_mismatches": 0,
                    "unknown_translation_ids": 0,
                },
            )


if __name__ == "__main__":
    unittest.main()
