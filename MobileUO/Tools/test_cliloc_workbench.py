import json
from hashlib import sha256
from pathlib import Path
import struct
import tempfile
import unittest
from types import SimpleNamespace

from cliloc_workbench import (
    build_inventory,
    canonicalize_placeholders,
    command_extract,
    command_merge,
    content_class,
    load_words_of_power,
    inventory_report,
    validate_translation,
    verified_protected_source_ids,
    audit_format_only_exclusions,
)
from korean_localization_audit import duplicate_cliloc_ids
from cliloc_catalog import parse_cliloc


class ClilocWorkbenchTests(unittest.TestCase):
    @staticmethod
    def write_cliloc(path, rows):
        data = bytearray(struct.pack("<IH", 0, 0))
        for number, value in rows:
            encoded = value.encode("utf-8")
            data += struct.pack("<IBH", number, 0, len(encoded)) + encoded
        path.write_bytes(data)

    def test_inventory_categorizes_exclusions_placeholders_and_duplicates(self):
        english = {1: "You hit the monster.", 2: "You hit the monster.",
                   3: "123!", 4: "Name: ~1_NAME~", 5: "Animal Taming"}
        korean = {5: "동물 조련"}
        rows = build_inventory(english, korean, {}, {"Animal Taming": "동물 조련"})
        self.assertTrue(rows[0]["needs_translation"])
        self.assertEqual(rows[1]["duplicate_of_id"], 1)
        self.assertTrue(rows[2]["translation_excluded"])
        self.assertEqual(rows[2]["exclusion_reason"], "numbers and punctuation only")
        self.assertEqual(rows[3]["placeholders"], ["~1_NAME~"])
        self.assertFalse(rows[4]["needs_translation"])
        report = inventory_report(rows, english, korean, [], [])
        self.assertEqual(report["actual_translation_target_entries"], 4)
        self.assertEqual(report["translation_excluded_entries"], 1)
        self.assertEqual(report["unique_translation_work_items"], 2)

    def test_format_only_recheck_catches_hidden_attribute_text(self):
        report = audit_format_only_exclusions({
            1: "", 2: " ", 3: "~1_NAME~", 4: "<center>~1_NAME~</center>",
            5: '<div title="Readable English"></div>',
            6: "{Readable English}",
        })
        self.assertEqual(report["inspected"], 6)
        self.assertEqual(report["suspicious_ids"], [5, 6])
        self.assertEqual(report["by_kind"], {
            "empty": 1, "mixed": 1, "placeholder_only": 2, "tag_only": 1, "whitespace": 1,
        })

    def test_translation_validation_preserves_variables_markup_and_newlines(self):
        source = "<basefont color=#fff>Name: ~1_NAME~\n%2d</basefont>"
        valid = "<basefont color=#fff>이름: ~1_NAME~\n%2d</basefont>"
        invalid = "<basefont color=#fff>이름: ~2_NAME~\n%2d</basefont>"
        self.assertEqual(validate_translation(source, valid), [])
        self.assertIn("placeholder mismatch", validate_translation(source, invalid))
        self.assertIn("HTML tag mismatch", validate_translation(source, "<basefont color=#fff>이름: ~1_NAME~\n%2d"))

    def test_safe_placeholder_name_case_and_index_correction_preserves_korean_order(self):
        source = "~1_NAME~ / ~2_COUNT~"
        korean = "~2_count~개 / ~1_name~"
        corrected, changed = canonicalize_placeholders(source, korean)
        self.assertTrue(changed)
        self.assertEqual(corrected, "~2_COUNT~개 / ~1_NAME~")
        self.assertEqual(validate_translation(source, corrected), [])

    def test_placeholder_correction_refuses_ambiguous_duplicate_names(self):
        source = "~1_VAL~ ~2_VAL~"
        korean = "~2_val~ ~1_val~"
        corrected, changed = canonicalize_placeholders(source, korean)
        self.assertFalse(changed)
        self.assertEqual(corrected, korean)

    def test_valid_language_specific_html_tag_placement_is_reported_as_variant_not_corruption(self):
        source = "<center>Enter the world</center>"
        translation = "<center><b>세계에 입장합니다</b><br></center>"
        row = build_inventory({1: source}, {1: translation}, {}, {})[0]
        self.assertTrue(row["html_tag_variation"])
        self.assertEqual(row["format_errors"], [])
        self.assertIn("HTML tag mismatch", validate_translation(source, translation))

    def test_inventory_separates_format_repairs_from_missing_translations(self):
        rows = build_inventory({30: "Value: ~1_VAL~", 31: "Fresh item"},
                               {30: "값"}, {}, {})
        self.assertFalse(rows[0]["needs_translation"])
        self.assertTrue(rows[0]["needs_repair"])
        self.assertTrue(rows[1]["needs_translation"])
        self.assertFalse(rows[1]["needs_repair"])

    def test_string_shape_alone_never_excludes_short_names_identifiers_or_placeholders(self):
        names = ", ".join("Proper Name" for _number in range(40))
        rows = build_inventory({1: "NPC 1 Dialog Placeholder 1165694", 2: names,
                                3: "LOP", 4: "CALLBACK_TRAP_STOP_ANIM", 5: "dynfix.txt"}, {}, {}, {})
        for row in rows:
            self.assertTrue(row["needs_translation"])
            self.assertFalse(row["translation_excluded"])
            self.assertEqual(row["usage_status"], "unknown_without_reference_index_or_runtime_trace")

    def test_words_of_power_are_exactly_extracted_and_preserved(self):
        words = load_words_of_power()
        self.assertEqual(len(words), 137)
        for value in ("In Mani", "In Vas Mani", "Kal Vas Flam", "An Ex Por", "Corp Por",
                      "Vas Ort Flam", "Kal Ort Por", "In Por Ylem"):
            self.assertIn(value, words)
            self.assertEqual(content_class(value)[0], "words_of_power")
            self.assertIsNotNone(content_class(value)[1])
        self.assertEqual(content_class("REL WIS")[0], "words_of_power")
        self.assertEqual(content_class("Corp Por!")[0], "words_of_power")

    def test_only_verified_nontext_and_words_of_power_are_excluded(self):
        for source in ("", "<br>~1_NAME~", "123!", "♫", "In Mani"):
            _category, exclusion = content_class(source)
            self.assertIsNotNone(exclusion)
        for source in ("NPC", "Dragon", "A", "inside file.txt", "CALLBACK_TRAP_STOP_ANIM", "<reserved>"):
            _category, exclusion = content_class(source)
            self.assertIsNone(exclusion)

    def test_reviewed_source_ids_require_matching_text_and_context(self):
        english = {1: "Alice, Bob", 2: "Seer credits", 3: "<BASEFONT FACE=UO_Runic_20pt>abc</BASEFONT>"}
        digest = lambda value: sha256(value.encode("utf-8")).hexdigest()
        manifest = {"groups": [
            {"category": "credit_aliases", "reason": "reviewed credit aliases",
             "anchor": {"id": 2, "sha256": digest(english[2])},
             "ids": {"1": digest(english[1])}},
            {"category": "gargish_runic_samples", "reason": "reviewed font specimen",
             "ids": {"3": digest(english[3])}},
        ]}
        reviewed = verified_protected_source_ids(english, manifest)
        rows = build_inventory(english, {}, {}, {}, reviewed)
        self.assertTrue(rows[0]["translation_excluded"])
        self.assertEqual(rows[0]["usage_status"], "verified_source_preservation")
        self.assertTrue(rows[2]["translation_excluded"])
        changed = {**english, 2: "Different context", 3: "Different specimen"}
        self.assertEqual(verified_protected_source_ids(changed, manifest), {})

    def test_empty_cliloc_strings_never_reuse_duplicate_korean_translations(self):
        rows = build_inventory({1: "", 2: ""}, {1: "빈 원문 번역"}, {}, {})
        self.assertFalse(rows[1]["runtime_duplicate_reused"])
        self.assertEqual(rows[1]["effective_translation"], "")
        self.assertEqual(rows[1]["usage_status"], "verified_nontextual")

    def test_extract_writes_id_preserving_batches_and_inventory(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            enu = root / "Cliloc.enu"
            kor = root / "Cliloc.kor"
            output = root / "work"
            self.write_cliloc(enu, [(10, "Attack the monster."), (11, "Animal Taming"), (12, "Door"), (13, "Door")])
            self.write_cliloc(kor, [(11, "동물 조련")])
            args = SimpleNamespace(cliloc_enu=enu, cliloc_kor=kor, overlay=root / "none.json",
                                   glossary=root / "glossary.json", output_dir=output, batch_size=500)
            args.glossary.write_text('{"Animal Taming":"동물 조련"}', encoding="utf-8")
            self.assertEqual(command_extract(args), 0)
            batch = json.loads((output / "batch_0001.jsonl").read_text(encoding="utf-8").splitlines()[0])
            self.assertEqual(batch["cliloc_id"], 10)
            self.assertIn("existing_korean", batch)
            inventory = (output / "inventory.jsonl").read_text(encoding="utf-8").splitlines()
            self.assertEqual(len(inventory), 4)
            self.assertTrue((output / "progress.json").is_file())

    def test_extract_resumes_without_overwriting_partial_translation_or_checkpoint(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            enu, kor = root / "Cliloc.enu", root / "Cliloc.kor"
            output = root / "work"
            self.write_cliloc(enu, [(50, "First item"), (51, "Second item")])
            self.write_cliloc(kor, [])
            glossary = root / "glossary.json"
            glossary.write_text("{}", encoding="utf-8")
            args = SimpleNamespace(cliloc_enu=enu, cliloc_kor=kor, overlay=root / "overlay.json",
                                   glossary=glossary, output_dir=output, batch_size=500)
            command_extract(args)
            batch_path = output / "batch_0001.jsonl"
            rows = [json.loads(line) for line in batch_path.read_text(encoding="utf-8").splitlines()]
            rows[0]["translation"] = "첫 번째 아이템"
            batch_path.write_text("\n".join(json.dumps(row, ensure_ascii=False) for row in rows) + "\n", encoding="utf-8")
            progress = json.loads((output / "progress.json").read_text(encoding="utf-8"))
            progress["last_completed_id"] = 49
            (output / "progress.json").write_text(json.dumps(progress), encoding="utf-8")
            command_extract(args)
            resumed = [json.loads(line) for line in batch_path.read_text(encoding="utf-8").splitlines()]
            self.assertEqual(resumed[0]["translation"], "첫 번째 아이템")
            status = json.loads((output / "progress.json").read_text(encoding="utf-8"))
            self.assertEqual(status["last_completed_id"], 49)
            self.assertEqual(status["next_work_range"], [51, 51])
            self.assertEqual(status["completed_batch_records_pending_merge"], 1)
            self.assertEqual(len(list(output.glob("batch_*.jsonl"))), 1)

    def test_existing_korean_duplicate_is_reused_without_creating_id_copy(self):
        rows = build_inventory({60: "Animal Taming", 61: "Animal Taming"},
                               {60: "동물 조련"}, {}, {})
        self.assertEqual(rows[1]["effective_translation"], "동물 조련")
        self.assertTrue(rows[1]["runtime_duplicate_reused"])
        self.assertFalse(rows[1]["needs_translation"])
        self.assertEqual(rows[1]["translation_reused_from_id"], 60)

    def test_merge_rejects_bad_translation_and_reuses_exact_duplicate_source(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            enu = root / "Cliloc.enu"
            kor = root / "Cliloc.kor"
            self.write_cliloc(enu, [(20, "Name: ~1_NAME~"), (21, "Name: ~1_NAME~"), (22, "Value: ~1_VAL~")])
            self.write_cliloc(kor, [])
            batches = root / "batches"
            batches.mkdir()
            rows = [
                {"cliloc_id": 20, "english": "Name: ~1_NAME~", "translation": "이름: ~1_NAME~"},
                {"cliloc_id": 22, "english": "Value: ~1_VAL~", "translation": "값: ~2_VAL~"},
            ]
            (batches / "batch_0001.jsonl").write_text("\n".join(json.dumps(row, ensure_ascii=False) for row in rows), encoding="utf-8")
            overlay = root / "overlay.json"
            glossary = root / "glossary.json"
            glossary.write_text("{}", encoding="utf-8")
            args = SimpleNamespace(cliloc_enu=enu, cliloc_kor=kor, batch_dir=batches, overlay=overlay,
                                   glossary=glossary, progress=root / "progress.json")
            self.assertEqual(command_merge(args), 1)
            merged = json.loads(overlay.read_text(encoding="utf-8"))
            self.assertEqual(merged, {"20": "이름: ~1_NAME~", "21": "이름: ~1_NAME~"})
            progress = json.loads(args.progress.read_text(encoding="utf-8"))
            self.assertEqual(progress["rejected_count"], 1)
            self.assertEqual(progress["last_completed_id"], 21)

    def test_merge_rejects_duplicate_batch_ids(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            enu, kor = root / "Cliloc.enu", root / "Cliloc.kor"
            self.write_cliloc(enu, [(40, "Name")])
            self.write_cliloc(kor, [])
            batches = root / "batches"
            batches.mkdir()
            row = {"cliloc_id": 40, "english": "Name", "translation": "이름"}
            serialized = json.dumps(row, ensure_ascii=False)
            (batches / "batch_0001.jsonl").write_text(serialized + "\n" + serialized, encoding="utf-8")
            overlay, glossary = root / "overlay.json", root / "glossary.json"
            glossary.write_text("{}", encoding="utf-8")
            args = SimpleNamespace(cliloc_enu=enu, cliloc_kor=kor, batch_dir=batches,
                                   overlay=overlay, glossary=glossary, progress=root / "progress.json")
            self.assertEqual(command_merge(args), 1)
            self.assertEqual(json.loads(args.progress.read_text(encoding="utf-8"))["duplicate_batch_id_count"], 1)


if __name__ == "__main__":
    unittest.main()
