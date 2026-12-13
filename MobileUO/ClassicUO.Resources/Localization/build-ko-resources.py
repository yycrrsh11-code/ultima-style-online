#!/usr/bin/env python3
"""Create checked Korean satellite .resx files from the maintained JSON catalogs."""

from collections import Counter
import json
from pathlib import Path
import re
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]
CATALOG = Path(__file__).resolve().parent / "ko-KR"
RESOURCES = ("ResGeneral", "ResGumps", "ResErrorMessages")
TOKEN = re.compile(r"\{[^{}]*\}|%\d+")


def tokens(value: str) -> Counter:
    return Counter(TOKEN.findall(value))


def main() -> None:
    for name in RESOURCES:
        source_path = ROOT / f"{name}.resx"
        catalog_path = CATALOG / f"{name}.json"
        output_path = ROOT / f"{name}.ko-KR.resx"

        source = ET.parse(source_path)
        catalog = json.loads(catalog_path.read_text(encoding="utf-8"))
        entries = {
            node.attrib["name"]: node
            for node in source.getroot().findall("data")
        }
        source_keys = set(entries)
        catalog_keys = set(catalog)
        if source_keys != catalog_keys:
            missing = sorted(source_keys - catalog_keys)
            extra = sorted(catalog_keys - source_keys)
            raise SystemExit(f"{name}: catalog mismatch; missing={missing}, extra={extra}")

        for key, translation in catalog.items():
            if not isinstance(translation, str) or not translation:
                raise SystemExit(f"{name}.{key}: translation is empty or not text")
            original = entries[key].findtext("value", "")
            expected_tokens = tokens(original)
            actual_tokens = tokens(translation)

            # The upstream template repeated {0}; its call site supplies three values.
            if name == "ResGumps" and key == "Upkeep0Mana1MinSkill2":
                expected_tokens = Counter(("{0}", "{1}", "{2}"))
            if expected_tokens != actual_tokens:
                raise SystemExit(
                    f"{name}.{key}: placeholder mismatch "
                    f"{sorted(expected_tokens.elements())} != {sorted(actual_tokens.elements())}"
                )
            entries[key].find("value").text = translation

        source.write(output_path, encoding="utf-8", xml_declaration=True)
        # Keep generated resource files clean of whitespace from the upstream template.
        output_path.write_text(
            "\n".join(line.rstrip() for line in output_path.read_text(encoding="utf-8").splitlines()) + "\n",
            encoding="utf-8",
        )
        print(f"{name}: {len(catalog)} translated keys -> {output_path.name}")


if __name__ == "__main__":
    main()
