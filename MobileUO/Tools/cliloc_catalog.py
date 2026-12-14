#!/usr/bin/env python3
"""Extract and audit Ultima Online Cliloc strings without copying game data."""

import argparse
import json
import re
import struct
import sys
from collections import Counter
from pathlib import Path

PLACEHOLDER = re.compile(r"~[^~]+~")


def bwt_decompress(data: bytes) -> bytes:
    if len(data) < 1030:
        raise ValueError("compressed Cliloc is truncated")

    # Reverse the move-to-front transform used by ClassicUO's BWT decoder.
    table = list(range(65536))
    first = data[4]
    transformed = bytearray(len(data) - 4)
    pos = 0
    for next_value in data[5:]:
        value = table[first]
        if first:
            table[1:first + 1] = table[:first]
        table[0] = value
        transformed[pos] = value & 0xFF
        pos += 1
        first = next_value

    # The payload starts with 256 little endian byte frequencies.
    counts = list(struct.unpack_from("<256I", transformed, 0))
    output_length = sum(counts)
    if output_length <= 0 or output_length > 64 * 1024 * 1024:
        raise ValueError(f"invalid decompressed length: {output_length}")

    order = sorted((i for i, count in enumerate(counts) if count), key=lambda i: (-counts[i], i))
    symbols = list(range(256))
    starts = [0] * 256
    ends = [0] * 256
    cursor = 0
    for frequency in order:
        symbol = transformed[cursor + 1024]
        symbols[symbol] = frequency
        starts[frequency] = cursor + 1
        cursor += counts[frequency]
        ends[frequency] = cursor

    output = bytearray(output_length)
    position = starts.copy()
    remaining = len(order)
    value = symbols[0]
    payload = transformed[1024:]
    for index in range(output_length):
        output[index] = value
        if position[value] >= ends[value]:
            remaining -= 1
            if remaining > 0:
                symbols[:remaining] = symbols[1:remaining + 1]
                value = symbols[0]
        else:
            next_index = payload[position[value]]
            position[value] += 1
            if next_index:
                symbols[:next_index] = symbols[1:next_index + 1]
                symbols[next_index] = value
                value = symbols[0]
    return bytes(output)


def parse_cliloc(path: Path) -> dict[int, str]:
    data = path.read_bytes()
    if len(data) > 4 and data[3] == 0x8E:
        data = bwt_decompress(data)

    if len(data) < 6:
        raise ValueError("Cliloc header is truncated")
    offset = 6
    entries: dict[int, str] = {}
    while offset < len(data):
        if offset + 7 > len(data):
            raise ValueError(f"truncated record at offset {offset}")
        number, _flag, length = struct.unpack_from("<IBH", data, offset)
        offset += 7
        if offset + length > len(data):
            raise ValueError(f"truncated text for cliloc {number}")
        entries[number] = data[offset:offset + length].decode("utf-8", errors="replace")
        offset += length
    return entries


def load_translations(path: Path) -> dict[int, str]:
    raw = json.loads(path.read_text(encoding="utf-8"))
    if isinstance(raw, dict) and isinstance(raw.get("entries"), list):
        return {
            int(entry["id"]): str(entry.get("translation", ""))
            for entry in raw["entries"]
        }
    return {int(number): str(value) for number, value in raw.items()}


def audit(entries: dict[int, str], translations: dict[int, str]):
    missing = []
    placeholder_errors = []
    for number, source in entries.items():
        translated = translations.get(number, "").strip()
        if not translated or translated == source:
            missing.append(number)
        elif Counter(PLACEHOLDER.findall(source)) != Counter(PLACEHOLDER.findall(translated)):
            placeholder_errors.append(number)
    extra = sorted(set(translations) - set(entries))
    return sorted(missing), sorted(placeholder_errors), extra


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path, help="user-owned Cliloc.enu or Cliloc.kor file")
    parser.add_argument("--template", type=Path, help="write a blank ID-preserving translation catalog")
    parser.add_argument("--translations", type=Path, help="translation JSON to audit")
    parser.add_argument("--report-json", type=Path, help="write machine-readable coverage counts")
    args = parser.parse_args()

    entries = parse_cliloc(args.source)
    print(f"Read {len(entries)} cliloc entries from {args.source.name}")
    if args.template:
        args.template.write_text(
            json.dumps(
                {
                    "source_language": "en",
                    "target_language": "ko-KR",
                    "entries": [
                        {"id": key, "source": entries[key], "translation": ""}
                        for key in sorted(entries)
                    ],
                },
                ensure_ascii=False,
                indent=2,
            ) + "\n",
            encoding="utf-8",
        )
        print(f"Wrote source-backed ID-preserving template: {args.template}")
    if args.translations:
        translations = load_translations(args.translations)
        missing, placeholder_errors, extra = audit(entries, translations)
        translated_count = len(entries) - len(missing)
        report = {
            "source_entries": len(entries),
            "translated_entries": translated_count,
            "missing_or_untranslated_entries": len(missing),
            "placeholder_mismatches": len(placeholder_errors),
            "unknown_translation_ids": len(extra),
        }
        print(
            "Coverage: "
            f"{translated_count}/{len(entries)} translated; "
            f"{len(missing)} missing or unchanged"
        )
        print(f"Missing or untranslated: {len(missing)}")
        print(f"Placeholder mismatches: {len(placeholder_errors)}")
        print(f"Unknown IDs: {len(extra)}")
        if missing:
            print("First missing IDs: " + ", ".join(map(str, sorted(missing)[:50])))
        if extra:
            print("First unknown IDs: " + ", ".join(map(str, extra[:50])))
        if placeholder_errors:
            print("First placeholder errors: " + ", ".join(map(str, placeholder_errors[:50])))
        if args.report_json:
            args.report_json.write_text(
                json.dumps(report, ensure_ascii=False, indent=2) + "\n",
                encoding="utf-8",
            )
            print(f"Wrote coverage report: {args.report_json}")
        return 1 if missing or placeholder_errors or extra else 0
    if args.report_json:
        parser.error("--report-json requires --translations")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, json.JSONDecodeError) as exc:
        print(f"cliloc_catalog: {exc}", file=sys.stderr)
        sys.exit(2)
