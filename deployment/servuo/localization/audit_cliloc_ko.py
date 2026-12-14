#!/usr/bin/env python3
"""Audit Cliloc.enu / Cliloc.kor and optionally produce a separate candidate.
Binary format verified against ServUO Ultima/StringList.cs at pub57.
Never edits the input files; never overwrites existing Korean translations.
"""
import argparse
import collections
import json
from pathlib import Path
import re
import struct

CANDIDATES = json.loads(r'''{
  "500447": "접근할 수 없습니다.",
  "500949": "사망 상태에서는 할 수 없습니다.",
  "503013": "이 지도는 해독하기에 너무 어렵습니다.",
  "503016": "이 지도를 해독한 사람만 보물을 발굴할 수 있습니다.",
  "503020": "이미 보물을 발굴하고 있습니다.",
  "503028": "이 지도에 표시된 보물은 이미 발견되었습니다.",
  "503030": "보물상자 바로 위에 서 있어 발굴할 수 없습니다.",
  "503031": "이 지도를 해독하지 않아 보물의 위치를 알 수 없습니다.",
  "503032": "아무리 파도 이곳에는 보물이 없는 것 같습니다.",
  "503033": "어디를 발굴하시겠습니까?",
  "503035": "땅을 파 보았지만 보물을 찾지 못했습니다.",
  "503202": "이 아이템은 판매용이 아닙니다.",
  "503209": "상점 주인에게서만 아이템을 받을 수 있습니다.",
  "503210": "상점 운영비로 사용하겠습니다.",
  "503211": "더 이상 물건을 들 수 없습니다.",
  "503212": "이 상점의 주인은 당신입니다. 원하는 물건을 직접 가져가세요.",
  "503215": "보관 중인 골드가 없습니다.",
  "503216": "그 물건은 구매할 수 없습니다.",
  "503223": "아이템을 구매하시려면 말씀해 주세요.",
  "1010479": "장소는 맞지만 다른 세계에 있는 것 같습니다!",
  "1017381": "다른 가방이 들어 있는 가방은 개인상점에 진열할 수 없습니다.",
  "1042763": "계좌에 ~1_AMOUNT~ 골드가 입금되었습니다.",
  "1046446": "이 보물지도는 이제 1단계 보물지도입니다.",
  "1046447": "초보자 상태의 플레이어만 이 보물지도를 사용할 수 있습니다.",
  "1061839": "이 작업을 하면 집의 보안 보관 한도를 초과합니다.",
  "1062493": "상점 운영비가 충분하여 이 골드를 받을 수 없습니다.",
  "1062671": "개인상점 계좌 한도인 100만 골드를 초과합니다.",
  "1062674": "이 집의 출입이 금지되어 상점을 이용할 수 없습니다.",
  "1071949": "지금은 이 아이템을 구매할 수 없습니다. 1분 후 다시 시도하세요.",
  "1079007": "출금할 골드 금액을 입력하세요. (ESC: 취소)",
  "1079008": "제가 보관 중인 ~1_gold~ 골드 중 얼마를 출금하시겠습니까?",
  "1079575": "임뷰잉할 아이템은 가방에 있어야 합니다.",
  "1079576": "이 아이템에는 임뷰잉할 수 없습니다.",
  "1079772": "이 아이템에는 더 이상 속성을 부여할 수 없습니다.",
  "1079773": "임뷰잉에 필요한 재료가 부족합니다.",
  "1079774": "아이템 임뷰잉에 실패했습니다.",
  "1079775": "아이템 임뷰잉에 성공했습니다!",
  "1079787": "임뷰잉하려면 소울포지 근처에 있어야 합니다.",
  "1080130": "현재 마법이 부여된 아이템에는 임뷰잉할 수 없습니다.",
  "1080421": "축복받은 아이템은 마법 분해할 수 없습니다.",
  "1080424": "마법 분해할 아이템은 가방에 있어야 합니다.",
  "1080425": "이 아이템은 마법 분해할 수 없습니다.",
  "1080427": "현재 마법이 부여된 아이템은 마법 분해할 수 없습니다.",
  "1080433": "아이템을 마법 분해하려면 소울포지 근처에 있어야 합니다.",
  "1080438": "축복받은 아이템에는 임뷰잉할 수 없습니다.",
  "1080444": "인술의 집중 공격 효과가 적용된 아이템에는 임뷰잉할 수 없습니다.",
  "1080445": "인술의 집중 공격 효과가 적용된 아이템은 마법 분해할 수 없습니다.",
  "1112408": "진영 보상 아이템은 마법 분해할 수 없습니다.",
  "1113736": "이 소울포지를 사용하려면 가고일 여왕에게 귀족으로 인정받아야 합니다.",
  "1114291": "이 아이템의 마지막 속성에는 임뷰잉할 수 없습니다.",
  "1114312": "진영 아이템에는 임뷰잉할 수 없습니다.",
  "1151612": "숫자 키로 잠긴 아이템은 받을 수 없습니다.",
  "1155856": "은행에서 ~1_AMOUNT~ 골드가 출금되었습니다.",
  "1155867": "입력한 금액이 올바르지 않습니다. 거래에 필요한 자금이 충분한지 확인하세요.",
  "1155884": "이미 ~1_MasterySkill~의 해당 마스터리 단계를 습득했습니다.",
  "1155885": "~1_MasterySkill~ 마스터리 숙련 단계가 상승했습니다!",
  "1156105": "입금할 골드 금액을 입력하세요. (ESC: 취소)",
  "1156209": "마스터리 교본을 획득했습니다!"
}''')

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



def load(path):
    data = path.read_bytes()
    if len(data) > 4 and data[3] == 0x8E:
        data = bwt_decompress(data)
    if len(data) < 6:
        raise ValueError("Truncated header: " + str(path))
    header, pos, records, duplicates, invalid_utf8 = data[:6], 6, {}, set(), 0
    while pos < len(data):
        if pos + 7 > len(data):
            raise ValueError("Truncated record header at " + str(pos))
        number, flag, size = struct.unpack_from("<iBh", data, pos)
        pos += 7
        if size < 0 or pos + size > len(data):
            raise ValueError("Invalid record size at " + str(pos))
        if number in records:
            duplicates.add(number)
        payload = data[pos:pos+size]
        try:
            text = payload.decode("utf-8")
        except UnicodeDecodeError:
            # ServUO uses Encoding.UTF8's replacement fallback for malformed input.
            # Count the record and continue without modifying the original bytes.
            invalid_utf8 += 1
            text = payload.decode("utf-8", errors="replace")
        records[number] = (flag, text)
        pos += size
    return header, records, sorted(duplicates), invalid_utf8

def tokens(text):
    return collections.Counter(re.findall(r"~[^~\n]+~|\{\d+(?:[^{}]*)\}|%[sdif]|#[0-9]{6,7}|</?[^>]+>|&[A-Za-z0-9#]+;", text))

def has_hangul(text):
    return bool(re.search(r"[가-힣ㄱ-ㅎㅏ-ㅣ]", text))

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("english", type=Path)
    parser.add_argument("korean", type=Path)
    parser.add_argument("--output", type=Path, help="New file only; never overwrite inputs")
    args = parser.parse_args()
    _, en, english_duplicates, english_invalid = load(args.english)
    _, ko, korean_duplicates, korean_invalid = load(args.korean)
    result = dict(ko)
    report = {"english_ids": len(en), "korean_ids": len(ko),
              "missing_ids": sorted(en.keys() - ko.keys()),
              "unchanged_english_ids": sorted(i for i in en.keys() & ko.keys() if en[i][1] == ko[i][1] and re.search(r"[A-Za-z]", en[i][1])),
              "placeholder_or_markup_mismatch_ids": sorted(i for i in en.keys() & ko.keys() if tokens(en[i][1]) != tokens(ko[i][1])),
              "patched": [], "preserved": [], "needs_review": [],
              "duplicate_english_ids": english_duplicates,
              "duplicate_korean_ids": korean_duplicates,
              "invalid_utf8_records": english_invalid + korean_invalid}
    for key, translated in CANDIDATES.items():
        i = int(key)
        if i not in en:
            report["needs_review"].append([i, "No English ID in installed data"])
            continue
        flag, original = en[i]
        old = ko.get(i)
        if old and old[1].strip() and old[1] != original:
            report["preserved"].append(i)
            continue
        if not has_hangul(translated) or tokens(original) != tokens(translated):
            report["needs_review"].append([i, "Placeholder/markup mismatch"])
            continue
        result[i] = (old[0] if old else flag, translated)
        report["patched"].append(i)
    if args.output:
        if args.output.resolve() in (args.english.resolve(), args.korean.resolve()):
            parser.error("Output must be separate")
        overlay = {
            "schema": 1,
            "source": "Cliloc.kor candidate overlay",
            "translations": {str(i): result[i][1] for i in report["patched"]},
        }
        with args.output.open("x", encoding="utf-8", newline="\n") as f:
            json.dump(overlay, f, ensure_ascii=False, indent=2)
            f.write("\n")
    print(json.dumps(report, ensure_ascii=False, indent=2))

if __name__ == "__main__":
    main()
