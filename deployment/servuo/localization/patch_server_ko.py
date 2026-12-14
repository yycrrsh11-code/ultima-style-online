#!/usr/bin/env python3
"""Korean-only patch for exact verified pub57 server display strings.
Default: read-only anchor verification. --apply: update staging source only.
Does not change cliloc IDs, prices, conditions, rewards or client files.
"""
import argparse
import json
from pathlib import Path

CHANGES = json.loads(r'''{
  "Scripts/Mobiles/NPCs/PlayerVendor.cs": [
    [
      "m.SendMessage(\"Imbued items may not be sold here.\");",
      "m.SendMessage(\"임뷰잉한 아이템은 이곳에서 판매할 수 없습니다.\");",
      1
    ]
  ],
  "Scripts/Mobiles/NPCs/Banker.cs": [
    [
      "vendor.Say(\"We no longer offer a checking service.\");",
      "vendor.Say(\"더 이상 은행 수표 발행 서비스를 제공하지 않습니다.\");",
      1
    ]
  ],
  "Scripts/Mobiles/NPCs/BaseVendor.cs": [
    [
      "Say(\"Restocked!\");",
      "Say(\"상품을 다시 채웠습니다!\");",
      1
    ],
    [
      "Say(true, \"You have nothing I would be interested in.\");",
      "Say(false, \"매입할 만한 물건이 없습니다.\");",
      1
    ],
    [
      "PrivateOverheadMessage(MessageType.Regular, 0x3B2, true, String.Format(\"Thou art giving me {0}.\", name), from.NetState);",
      "PrivateOverheadMessage(MessageType.Regular, 0x3B2, false, String.Format(\"{0}을(를) 주시는군요.\", name), from.NetState);",
      1
    ],
    [
      "SayTo(buyer, String.Format(\"The total of thy purchase is {0} gold.  My thanks for the patronage.\", totalCost), 0x3B2, true);",
      "SayTo(buyer, String.Format(\"총 구매 금액은 {0} 골드입니다. 이용해 주셔서 감사합니다.\", totalCost), 0x3B2, false);",
      1
    ],
    [
      "SayTo(seller, \"You may only sell {0} items at a time!\", MaxSell, 0x3B2, true);",
      "SayTo(seller, \"한 번에 최대 {0}개의 아이템만 판매할 수 있습니다!\", MaxSell, 0x3B2, false);",
      1
    ]
  ],
  "Scripts/Services/TreasureMaps/TreasureMap.cs": [
    [
      "from.SendMessage(\"You must have a digging tool to dig for treasure.\");",
      "from.SendMessage(\"보물을 발굴하려면 삽 등의 발굴 도구가 필요합니다.\");",
      2
    ]
  ],
  "Scripts/Gumps/HouseGump.cs": [
    [
      "String.Format(\"Account of {0}\", name)",
      "String.Format(\"{0}의 계정\", name)",
      2
    ],
    [
      "from.SendMessage(\"Sign changed.\");",
      "from.SendMessage(\"집 간판을 변경했습니다.\");",
      1
    ]
  ],
  "Scripts/Multis/BaseHouse.cs": [
    [
      "m.SendMessage(\"You already own {0} houses, you may not place any more!\", BaseHouse.AccountHouseLimit.ToString());",
      "m.SendMessage(\"이미 집을 {0}채 소유하고 있어 더 이상 설치할 수 없습니다!\", BaseHouse.AccountHouseLimit.ToString());",
      1
    ]
  ],
  "Scripts/Mobiles/Normal/BaseCreature.cs": [
    [
      "SayTo(from, \"Thou art giving me gold?\");",
      "SayTo(from, \"저에게 골드를 주시는 건가요?\");",
      1
    ],
    [
      "SayTo(from, \"Money is always welcome.\");",
      "SayTo(from, \"골드는 언제든 환영합니다.\");",
      1
    ],
    [
      "from.SendMessage(gainedPath ? \"You have gained a path in Honesty!\" : \"You have gained in Honesty.\");",
      "from.SendMessage(gainedPath ? \"정직의 덕목에서 새로운 단계에 도달했습니다!\" : \"정직의 덕목이 상승했습니다.\");",
      1
    ]
  ],
  "Scripts/Mobiles/PlayerMobile.cs": [
    [
      "SendMessage(\"That cannot be harmed.\");",
      "SendMessage(\"그 대상은 공격할 수 없습니다.\");",
      1
    ],
    [
      "SendMessage(\"Ouch!\");",
      "SendMessage(\"아야!\");",
      1
    ],
    [
      "SendMessage(\"You can not say anything, you have been squelched.\");",
      "SendMessage(\"채팅이 제한되어 말을 할 수 없습니다.\");",
      1
    ]
  ]
}''')

def transform(text, edits):
    for old, new, expected in edits:
        before, after = text.count(old), text.count(new)
        if before == 0 and after == expected:
            continue
        if before != expected or after:
            raise ValueError("Unexpected source anchor count: " + old)
        text = text.replace(old, new)
    return text

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    plans = []
    for rel, edits in CHANGES.items():
        path = args.root / rel
        raw = path.read_bytes()
        source = raw.decode("utf-8")
        updated = transform(source, edits)
        assert transform(updated, edits) == updated
        plans.append((path, raw, updated.encode("utf-8")))
        print(rel + ": " + ("already translated" if source == updated else "ready"))
    if args.apply:
        for path, raw, updated in plans:
            if raw != updated:
                path.write_bytes(updated)
    else:
        print("Read-only: no source changes.")

if __name__ == "__main__":
    main()
