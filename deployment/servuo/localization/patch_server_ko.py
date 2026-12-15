#!/usr/bin/env python3
"""Korean-only patch for exact verified pub57 server display strings.
Default: read-only anchor verification. --apply: update staging source only.
Replaces reviewed display-only cliloc calls with Unicode text; preserves prices, conditions, rewards and client files.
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
    ],
    [
      "from.SendLocalizedMessage(1155856, amount.ToString(\"N0\", System.Globalization.CultureInfo.GetCultureInfo(\"en-US\")));",
      "from.SendMessage(\"은행에서 {0} 골드가 출금되었습니다.\", amount.ToString(\"N0\", System.Globalization.CultureInfo.GetCultureInfo(\"en-US\")));",
      1
    ],
    [
      "from.SendLocalizedMessage(1155856, requestedAmount.ToString(\"N0\", System.Globalization.CultureInfo.GetCultureInfo(\"en-US\")));",
      "from.SendMessage(\"은행에서 {0} 골드가 출금되었습니다.\", requestedAmount.ToString(\"N0\", System.Globalization.CultureInfo.GetCultureInfo(\"en-US\")));",
      1
    ],
    [
      "from.SendLocalizedMessage(1042763, amount.ToString(\"N0\", System.Globalization.CultureInfo.GetCultureInfo(\"en-US\")));",
      "from.SendMessage(\"계좌에 {0} 골드가 입금되었습니다.\", amount.ToString(\"N0\", System.Globalization.CultureInfo.GetCultureInfo(\"en-US\")));",
      3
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
    ],
    [
      "from.SendLocalizedMessage(500485);",
      "from.SendMessage(\"시체에서 채취할 만한 것이 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500479);",
      "from.SendMessage(\"새의 깃털을 뽑았습니다. 깃털은 시체에 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1114097);",
      "from.SendMessage(\"새의 깃털을 뽑아 가방에 넣었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500483);",
      "from.SendMessage(\"양털을 깎았습니다. 양털은 시체에 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1114099);",
      "from.SendMessage(\"털을 깎아 재료를 가방에 넣었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500467);",
      "from.SendMessage(\"고기를 채취했습니다. 고기는 시체에 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1114101);",
      "from.SendMessage(\"고기를 채취하여 가방에 넣었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500471);",
      "from.SendMessage(\"가죽을 벗겼습니다. 가죽은 시체에 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1073555);",
      "from.SendMessage(\"가죽을 벗겨 잘라낸 가죽을 가방에 넣었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1114098);",
      "from.SendMessage(\"비늘을 떼어 가방에 넣었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1079284);",
      "from.SendMessage(\"비늘을 떼었습니다. 비늘은 시체에 있습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(1094946);",
      "from.SendMessage(\"피가 시체에 남아 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1114100);",
      "from.SendMessage(\"시체에서 피를 채취하여 가방에 넣었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1112765);",
      "from.SendMessage(\"털을 깎았습니다. 털은 시체에 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049666);",
      "from.SendMessage(\"펫과 유대 관계를 맺었습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(501806);",
      "from.SendMessage(\"요청이 취소되었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1115559);",
      "from.SendMessage(\"펫 이름을 변경했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1075246);",
      "from.SendMessage(\"사용할 수 없는 이름입니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(501540);",
      "m.SendMessage(\"기술 숙련도가 상승했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1049607);",
      "m.SendMessage(\"동행 중인 생물이 너무 많아 그 생물을 통제할 수 없습니다.\");",
      1
    ],
    [
      "caster.SendLocalizedMessage(1049645);",
      "caster.SendMessage(\"동행 중인 생물이 너무 많아 그 생물을 소환할 수 없습니다.\");",
      1
    ],
    [
      "patient.SendLocalizedMessage(1010059);",
      "patient.SendMessage(\"모든 중독이 해제되었습니다.\");",
      1
    ],
    [
      "patient.SendLocalizedMessage(1060167);",
      "patient.SendMessage(\"상처가 아물어 출혈이 멈췄습니다!\");",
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
    ],
    [
      "SendLocalizedMessage(1060170);",
      "SendMessage(\"몸이 얼어 이 능력을 사용할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500647);",
      "from.SendMessage(\"일부 장비를 가방으로 옮겼습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(500111);",
      "SendMessage(\"몸이 얼어 움직일 수 없습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1155414);",
      "SendMessage(\"전투 지역 밖으로 인장을 가져갈 수 없습니다!\");",
      1
    ],
    [
      "SendLocalizedMessage(1070771);",
      "SendMessage(\"현재 모습으로는 그 기술을 사용할 수 없습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(500112);",
      "SendMessage(\"마을 경비병의 보호를 받습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(500113);",
      "SendMessage(\"마을 경비병의 보호 구역을 벗어났습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1060868, \"\", 0x23);",
      "SendMessage(0x23, \"보험 상태를 변경할 아이템을 선택하세요. (ESC: 취소)\");",
      2
    ],
    [
      "SendLocalizedMessage(1060868);",
      "SendMessage(\"보험 상태를 변경할 아이템을 선택하세요. (ESC: 취소)\");",
      1
    ],
    [
      "SendLocalizedMessage(1060871, \"\", 0x23);",
      "SendMessage(0x23, \"착용 중이거나 가방에 있는 아이템만 보험에 가입할 수 있습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1060874, \"\", 0x35);",
      "SendMessage(0x35, \"아이템 보험을 해지했습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1060869, \"\", 0x23);",
      "SendMessage(0x23, \"그 아이템은 보험에 가입할 수 없습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1061079, \"\", 0x23);",
      "SendMessage(0x23, \"보험에 가입할 골드가 부족합니다.\");",
      2
    ],
    [
      "SendLocalizedMessage(1060873, \"\", 0x23);",
      "SendMessage(0x23, \"아이템 보험에 가입했습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1060881, \"\", 0x23);",
      "SendMessage(0x23, \"사망 시 보험에 가입한 아이템의 자동 갱신을 설정했습니다.\");",
      1
    ],
    [
      "m_Player.SendLocalizedMessage(1061075, \"\", 0x23);",
      "m_Player.SendMessage(0x23, \"사망 시 아이템 보험 자동 갱신을 해제했습니다.\");",
      1
    ],
    [
      "m_Player.SendLocalizedMessage(1042021);",
      "m_Player.SendMessage(\"취소되었습니다.\");",
      1
    ],
    [
      "m_From.SendLocalizedMessage(1042021);",
      "m_From.SendMessage(\"취소되었습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1114915, \"\", 0x35);",
      "SendMessage(0x35, \"현재 보험에 가입할 수 있는 아이템이 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(501300);",
      "from.SendMessage(\"집의 공동 소유자에서 제외되었습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1113798);",
      "SendMessage(\"PvP 경고 기능이 다시 활성화되었습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1010371);",
      "SendMessage(\"진영 아이템을 장비할 수 없습니다!\");",
      1
    ],
    [
      "SendLocalizedMessage(1010372);",
      "SendMessage(\"적대 진영의 아이템을 장비할 수 없습니다!\");",
      1
    ],
    [
      "SendLocalizedMessage(1094804);",
      "SendMessage(\"이 아이템을 장비하기에는 계급이 부족합니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1010373);",
      "SendMessage(\"진영 아이템을 더 장비하기에는 계급이 부족합니다!\");",
      1
    ],
    [
      "SendLocalizedMessage(1004042);",
      "SendMessage(\"거래 중에는 이미 소지한 장비만 착용할 수 있습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1004041);",
      "SendMessage(\"거래 중에는 그렇게 할 수 없습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1049367);",
      "m.SendMessage(\"정의의 덕목에서 새로운 단계에 도달했습니다!\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1049363);",
      "m.SendMessage(\"정의의 덕목이 상승했습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1063142);",
      "SendMessage(\"가입한 길드가 없습니다!\");",
      1
    ],
    [
      "SendLocalizedMessage(1071020);",
      "SendMessage(\"가입한 연합이 없습니다!\");",
      1
    ],
    [
      "SendLocalizedMessage(500168);",
      "SendMessage(\"채팅이 제한되어 말할 수 없습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1062419, \"\", 0x23);",
      "SendMessage(0x23, \"몬스터 처치 칭호를 숨기도록 설정했습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1062418, \"\", 0x23);",
      "SendMessage(0x23, \"몬스터 처치 칭호를 표시하도록 설정했습니다.\");",
      1
    ],
    [
      "SendLocalizedMessage(1060398, cost.ToString());",
      "SendMessage(\"은행에서 {0} 골드가 출금되었습니다.\", cost.ToString());",
      2
    ]
  ],
  "Scripts/Skills/AnimalTaming.cs": [
    [
      "m.SendLocalizedMessage(502789);",
      "m.SendMessage(\"어떤 동물을 길들이겠습니까?\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049611);",
      "from.SendMessage(\"동행 중인 생물이 너무 많아 길들일 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(502801);",
      "from.SendMessage(\"그 대상은 길들일 수 없습니다!\");",
      1
    ],
    [
      "m_Tamer.SendLocalizedMessage(502797);",
      "m_Tamer.SendMessage(\"길들이기 수련이 될 만큼 어렵지 않은 대상입니다.\");",
      1
    ],
    [
      "creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, 502801, from.NetState);",
      "creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, false, \"그 대상은 길들일 수 없습니다!\", from.NetState);",
      1
    ],
    [
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, 502795, m_Tamer.NetState);",
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, false, \"대상이 너무 멀어 길들이기를 계속할 수 없습니다.\", m_Tamer.NetState);",
      1
    ],
    [
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, 502796, m_Tamer.NetState);",
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, false, \"사망하여 길들이기를 계속할 수 없습니다.\", m_Tamer.NetState);",
      1
    ],
    [
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, 502794, m_Tamer.NetState);",
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, false, \"동물이 너무 화가 나 길들이기를 계속할 수 없습니다.\", m_Tamer.NetState);",
      1
    ],
    [
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, 502799, m_Tamer.NetState);",
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, false, \"동물이 당신을 주인으로 받아들였습니다.\", m_Tamer.NetState);",
      1
    ],
    [
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, 502798, m_Tamer.NetState);",
      "m_Creature.PrivateOverheadMessage(MessageType.Regular, 0x3B2, false, \"동물 길들이기에 실패했습니다.\", m_Tamer.NetState);",
      1
    ]
  ],
  "Scripts/Services/Harvest/Mining.cs": [
    [
      "from.SendLocalizedMessage(1044606);",
      "from.SendMessage(\"광맥에서 가공할 수 있는 돌을 채취했습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1112233);",
      "from.SendMessage(\"광맥에서 반짝이는 보석을 채취했습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(501865);",
      "from.SendMessage(\"변신 중에는 채광할 수 없습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(501864);",
      "from.SendMessage(\"탑승 또는 비행 중에는 채광할 수 없습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(503033);",
      "from.SendMessage(\"어디를 채광하겠습니까?\");",
      1
    ],
    [
      "from.SendLocalizedMessage(501862);",
      "from.SendMessage(\"그곳에서는 채광할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(501863);",
      "from.SendMessage(\"그 대상은 채광할 수 없습니다.\");",
      1
    ],
    [
      "oreAndStone.NoResourcesMessage = 503040;",
      "oreAndStone.NoResourcesMessage = \"이곳에는 채광할 광석이 없습니다.\";",
      1
    ],
    [
      "oreAndStone.DoubleHarvestMessage = 503042;",
      "oreAndStone.DoubleHarvestMessage = \"다른 사람이 먼저 광석을 채취했습니다.\";",
      1
    ],
    [
      "oreAndStone.TimedOutOfRangeMessage = 503041;",
      "oreAndStone.TimedOutOfRangeMessage = \"너무 멀리 이동하여 채광을 계속할 수 없습니다.\";",
      1
    ],
    [
      "sand.TimedOutOfRangeMessage = 503041;",
      "sand.TimedOutOfRangeMessage = \"너무 멀리 이동하여 채광을 계속할 수 없습니다.\";",
      1
    ],
    [
      "oreAndStone.OutOfRangeMessage = 500446;",
      "oreAndStone.OutOfRangeMessage = \"너무 멀리 있습니다.\";",
      1
    ],
    [
      "sand.OutOfRangeMessage = 500446;",
      "sand.OutOfRangeMessage = \"너무 멀리 있습니다.\";",
      1
    ],
    [
      "oreAndStone.FailMessage = 503043;",
      "oreAndStone.FailMessage = \"돌을 파냈지만 쓸 만한 광석을 찾지 못했습니다.\";",
      1
    ],
    [
      "oreAndStone.PackFullMessage = 1010481;",
      "oreAndStone.PackFullMessage = \"가방이 가득 차 채취한 광석을 잃었습니다.\";",
      1
    ],
    [
      "oreAndStone.ToolBrokeMessage = 1044038;",
      "oreAndStone.ToolBrokeMessage = \"도구가 닳아 부서졌습니다!\";",
      1
    ],
    [
      "sand.ToolBrokeMessage = 1044038;",
      "sand.ToolBrokeMessage = \"도구가 닳아 부서졌습니다!\";",
      1
    ],
    [
      "sand.NoResourcesMessage = 1044629;",
      "sand.NoResourcesMessage = \"이곳에는 채취할 모래가 없습니다.\";",
      1
    ],
    [
      "sand.DoubleHarvestMessage = 1044629;",
      "sand.DoubleHarvestMessage = \"이곳에는 채취할 모래가 없습니다.\";",
      1
    ],
    [
      "sand.FailMessage = 1044630;",
      "sand.FailMessage = \"유리 제작에 적합한 모래를 찾지 못했습니다.\";",
      1
    ],
    [
      "sand.PackFullMessage = 1044632;",
      "sand.PackFullMessage = \"가방에 공간이 없어 채취한 모래를 잃었습니다!\";",
      1
    ],
    [
      ", 1007072, typeof(",
      ", \"철 광석을 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1007073, typeof(",
      ", \"덜 코퍼 광석을 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1007074, typeof(",
      ", \"섀도 아이언 광석을 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1007075, typeof(",
      ", \"구리 광석을 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1007076, typeof(",
      ", \"청동 광석을 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1007077, typeof(",
      ", \"금 광석을 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1007078, typeof(",
      ", \"아가파이트 광석을 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1007079, typeof(",
      ", \"베라이트 광석을 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1007080, typeof(",
      ", \"발로라이트 광석을 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1044631, typeof(Sand)",
      ", \"모래를 채취했습니다.\", typeof(Sand)",
      1
    ]
  ],
  "Scripts/Services/Harvest/Lumberjacking.cs": [
    [
      "from.SendLocalizedMessage(1158776);",
      "from.SendMessage(\"도끼의 마법으로 통나무가 판자로 가공되었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1080058);",
      "from.SendMessage(\"사용하려면 가방 안에 있어야 합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500489);",
      "from.SendMessage(\"그 대상에는 도끼를 사용할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1005213);",
      "from.SendMessage(\"그렇게 할 수 없습니다.\");",
      1
    ],
    [
      "lumber.NoResourcesMessage = 500493;",
      "lumber.NoResourcesMessage = \"이곳에는 채취할 목재가 부족합니다.\";",
      1
    ],
    [
      "lumber.FailMessage = 500495;",
      "lumber.FailMessage = \"나무를 베었지만 쓸 만한 목재를 얻지 못했습니다.\";",
      1
    ],
    [
      "lumber.OutOfRangeMessage = 500446;",
      "lumber.OutOfRangeMessage = \"너무 멀리 있습니다.\";",
      1
    ],
    [
      "lumber.PackFullMessage = 500497;",
      "lumber.PackFullMessage = \"가방에 목재를 넣을 공간이 없습니다!\";",
      1
    ],
    [
      "lumber.ToolBrokeMessage = 500499;",
      "lumber.ToolBrokeMessage = \"도끼가 부서졌습니다.\";",
      1
    ],
    [
      ", 1072540, typeof(",
      ", \"일반 목재를 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1072541, typeof(",
      ", \"오크 목재를 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1072542, typeof(",
      ", \"애쉬 목재를 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1072543, typeof(",
      ", \"유 목재를 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1072544, typeof(",
      ", \"하트우드 목재를 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1072545, typeof(",
      ", \"블러드우드 목재를 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 1072546, typeof(",
      ", \"프로스트우드 목재를 채취했습니다.\", typeof(",
      1
    ],
    [
      ", 500498, typeof(Log)",
      ", \"목재를 채취했습니다.\", typeof(Log)",
      1
    ]
  ],
  "Scripts/Services/Harvest/Fishing.cs": [
    [
      "from.SendLocalizedMessage(500972);",
      "from.SendMessage(\"이미 낚시 중입니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(503170);",
      "m.SendMessage(\"이런! 물고기가 아닌 것 같습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1042635);",
      "from.SendMessage(\"큰 물고기를 끌어올리자 낚싯대가 휘어집니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(503175);",
      "from.SendMessage(\"바닷속에서 무거운 상자를 끌어올렸습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500974);",
      "from.SendMessage(\"어느 물가에서 낚시하겠습니까?\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500971);",
      "from.SendMessage(\"탑승 중에는 낚시할 수 없습니다!\");",
      2
    ],
    [
      "from.SendMessage(\"You have pulled out an item : mysterious weapon\");",
      "from.SendMessage(\"수수께끼의 무기를 낚아 올렸습니다.\");",
      1
    ],
    [
      "fish.NoResourcesMessage = 503172;",
      "fish.NoResourcesMessage = \"이곳에서는 물고기가 미끼를 물지 않습니다.\";",
      1
    ],
    [
      "fish.FailMessage = 503171;",
      "fish.FailMessage = \"낚시했지만 아무것도 잡지 못했습니다.\";",
      1
    ],
    [
      "fish.TimedOutOfRangeMessage = 500976;",
      "fish.TimedOutOfRangeMessage = \"낚시하려면 물가에 더 가까이 가야 합니다!\";",
      1
    ],
    [
      "fish.OutOfRangeMessage = 500976;",
      "fish.OutOfRangeMessage = \"낚시하려면 물가에 더 가까이 가야 합니다!\";",
      1
    ],
    [
      "fish.PackFullMessage = 503176;",
      "fish.PackFullMessage = \"가방에 물고기를 넣을 공간이 없습니다.\";",
      1
    ],
    [
      "fish.ToolBrokeMessage = 503174;",
      "fish.ToolBrokeMessage = \"낚싯대가 부러졌습니다.\";",
      1
    ]
  ],
  "Scripts/Services/Harvest/HarvestSystem.cs": [
    [
      "from.SendLocalizedMessage(1044038);",
      "from.SendMessage(\"도구가 닳아 부서졌습니다!\");",
      1
    ]
  ],
  "Scripts/Skills/Peacemaking.cs": [
    [
      "from.SendLocalizedMessage(1049525);",
      "from.SendMessage(\"어떤 대상을 진정시키겠습니까?\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049528);",
      "from.SendMessage(\"그 대상은 진정시킬 수 없습니다!\");",
      2
    ],
    [
      "from.SendLocalizedMessage(1062488);",
      "from.SendMessage(\"연주하려는 악기가 가방 안에 없습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500612);",
      "from.SendMessage(\"연주에 실패하여 아무 효과가 없습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(500613);",
      "from.SendMessage(\"주변 대상을 진정시키는 데 실패했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(500616);",
      "m.SendMessage(\"아름다운 음악을 듣고 전투를 멈춥니다!\");",
      1
    ],
    [
      "targ.SendLocalizedMessage(500616);",
      "targ.SendMessage(\"아름다운 음악을 듣고 전투를 멈춥니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049648);",
      "from.SendMessage(\"연주했지만 범위 안에 진정시킬 대상이 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500615);",
      "from.SendMessage(\"음악으로 전투를 멈추게 했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049526);",
      "from.SendMessage(\"그 생물을 진정시키기에는 기술이 부족합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049527);",
      "from.SendMessage(\"이미 진정 중인 생물입니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049531);",
      "from.SendMessage(\"대상을 진정시키는 데 실패했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049532);",
      "from.SendMessage(\"음악으로 대상을 진정시켰습니다.\");",
      2
    ]
  ],
  "Scripts/Skills/Provocation.cs": [
    [
      "from.SendLocalizedMessage(501587);",
      "from.SendMessage(\"어떤 대상을 도발하겠습니까?\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1062488);",
      "from.SendMessage(\"연주하려는 악기가 가방 안에 없습니다!\");",
      2
    ],
    [
      "from.SendLocalizedMessage(501590);",
      "from.SendMessage(\"주인에 대한 충성심이 너무 높아 도발할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049446);",
      "from.SendMessage(\"그 생물들을 도발하기에는 기술이 부족합니다.\");",
      3
    ],
    [
      "from.SendLocalizedMessage(501589);",
      "from.SendMessage(\"그 대상은 도발할 수 없습니다!\");",
      2
    ],
    [
      "from.SendLocalizedMessage(500612);",
      "from.SendMessage(\"연주에 실패하여 아무 효과가 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(501599);",
      "from.SendMessage(\"음악으로 분노를 유발하는 데 실패했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(501602);",
      "from.SendMessage(\"음악으로 두 대상의 싸움을 유도했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(501593);",
      "from.SendMessage(\"자기 자신을 공격하도록 도발할 수 없습니다!\");",
      1
    ]
  ],
  "Scripts/Skills/Discordance.cs": [
    [
      "from.SendLocalizedMessage(1049541);",
      "from.SendMessage(\"불협화음을 사용할 대상을 선택하세요.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1062488);",
      "from.SendMessage(\"연주하려는 악기가 가방 안에 없습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049535);",
      "from.SendMessage(\"그 대상에게는 불협화음이 통하지 않습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(1049537);",
      "from.SendMessage(\"대상은 이미 불협화음의 영향을 받고 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500612);",
      "from.SendMessage(\"연주에 실패하여 아무 효과가 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049539);",
      "from.SendMessage(\"불협화음으로 대상의 능력을 약화시켰습니다.\");",
      1
    ],
    [
      "targ.SendLocalizedMessage(1072061);",
      "targ.SendMessage(\"불협화음의 영향으로 능력이 약화됩니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049540);",
      "from.SendMessage(\"대상을 약화시키는 데 실패했습니다.\");",
      1
    ],
    [
      "targ.SendLocalizedMessage(1072064);",
      "targ.SendMessage(\"불협화음이 들리지만 영향을 받지 않았습니다.\");",
      1
    ]
  ],
  "Scripts/Spells/Base/Spell.cs": [
    [
      "Caster.SendLocalizedMessage(1113690);",
      "Caster.SendMessage(\"집중력을 회복하여 주문 시전을 계속합니다.\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(500111);",
      "m_Caster.SendMessage(\"몸이 얼어 움직일 수 없습니다.\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(500641);",
      "m_Caster.SendMessage(\"집중력이 흐트러져 주문이 실패했습니다.\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(1049616);",
      "m_Caster.SendMessage(\"지금은 다른 행동을 할 수 없습니다.\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(1072060);",
      "m_Caster.SendMessage(\"진정 상태에서는 주문을 사용할 수 없습니다.\");",
      3
    ],
    [
      "m_Caster.SendLocalizedMessage(502643);",
      "m_Caster.SendMessage(\"몸이 얼어 주문을 사용할 수 없습니다.\");",
      2
    ],
    [
      "m_Caster.SendLocalizedMessage(502642);",
      "m_Caster.SendMessage(\"이미 주문을 시전하고 있습니다.\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(1061091);",
      "m_Caster.SendMessage(\"현재 모습으로는 그 주문을 사용할 수 없습니다.\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(502644);",
      "m_Caster.SendMessage(\"이전 주문의 시전 후 대기 시간이 남아 있습니다.\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(1113750);",
      "m_Caster.SendMessage(\"위험한 지형 위를 비행 중에는 주문을 사용할 수 없습니다.\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(502646);",
      "m_Caster.SendMessage(\"동결 상태에서는 주문 시전이 불가능합니다.\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(1061651);",
      "m_Caster.SendMessage(\"마늘이 몸을 태웁니다!\");",
      1
    ],
    [
      "m_Caster.SendLocalizedMessage(501857);",
      "m_Caster.SendMessage(\"그 대상에게는 주문이 통하지 않습니다!\");",
      2
    ],
    [
      "m_Caster.LocalOverheadMessage(MessageType.Regular, 0x3B2, 502632);",
      "m_Caster.LocalOverheadMessage(MessageType.Regular, 0x3B2, false, \"주문 시전에 실패했습니다.\");",
      1
    ],
    [
      "m_Caster.LocalOverheadMessage(MessageType.Regular, 0x22, 502630);",
      "m_Caster.LocalOverheadMessage(MessageType.Regular, 0x22, false, \"주문에 필요한 시약이 부족합니다.\");",
      1
    ]
  ],
  "Scripts/Skills/Hiding.cs": [
    [
      "m.SendLocalizedMessage(501238);",
      "m.SendMessage(\"다른 행동 중에는 은신할 수 없습니다.\");",
      1
    ],
    [
      "m.LocalOverheadMessage(MessageType.Regular, 0x22, 501237);",
      "m.LocalOverheadMessage(MessageType.Regular, 0x22, false, \"지금은 은신할 수 없습니다.\");",
      1
    ],
    [
      "m.LocalOverheadMessage(MessageType.Regular, 0x1F4, 501240);",
      "m.LocalOverheadMessage(MessageType.Regular, 0x1F4, false, \"은신에 성공했습니다.\");",
      1
    ],
    [
      "m.LocalOverheadMessage(MessageType.Regular, 0x22, 501241);",
      "m.LocalOverheadMessage(MessageType.Regular, 0x22, false, \"이곳에서는 은신할 수 없습니다.\");",
      1
    ]
  ],
  "Scripts/Skills/Stealth.cs": [
    [
      "m.SendLocalizedMessage(502725);",
      "m.SendMessage(\"먼저 은신해야 합니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1113415);",
      "m.SendMessage(\"비행 중에는 이 기술을 사용할 수 없습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(502726);",
      "m.SendMessage(\"은신 기술이 부족합니다. 은신을 더 수련하세요.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1063086);",
      "m.SendMessage(\"지금은 이 기술을 사용할 수 없습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(502727);",
      "m.SendMessage(\"착용한 방어구가 너무 무거워 조용히 이동할 수 없습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(502730);",
      "m.SendMessage(\"조용히 이동하기 시작합니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(502731);",
      "m.SendMessage(\"들키지 않고 이동하는 데 실패했습니다.\");",
      1
    ]
  ],
  "Scripts/Skills/Meditation.cs": [
    [
      "m.SendLocalizedMessage(501845);",
      "m.SendMessage(\"다른 행동 중에는 집중할 수 없습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(501849);",
      "m.SendMessage(\"정신은 강하지만 육체가 약합니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(501846);",
      "m.SendMessage(\"마음이 평온합니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(500135);",
      "m.SendMessage(\"방어구가 마나 회복을 방해합니다!\");",
      1
    ],
    [
      "m.SendLocalizedMessage(502626);",
      "m.SendMessage(\"주문을 사용하거나 명상하려면 손이 비어 있어야 합니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(501851);",
      "m.SendMessage(\"명상 상태에 들어갑니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(501850);",
      "m.SendMessage(\"정신을 집중하는 데 실패했습니다.\");",
      1
    ]
  ],
  "Scripts/Skills/DetectHidden.cs": [
    [
      "src.SendLocalizedMessage(500819);",
      "src.SendMessage(\"어디를 탐지하겠습니까?\");",
      1
    ],
    [
      "trg.SendLocalizedMessage(500814);",
      "trg.SendMessage(\"은신이 해제되었습니다!\");",
      1
    ],
    [
      "m.SendLocalizedMessage(500814);",
      "m.SendMessage(\"은신이 해제되었습니다!\");",
      1
    ],
    [
      "src.SendLocalizedMessage(500817);",
      "src.SendMessage(\"그곳에서 숨은 대상을 찾지 못했습니다.\");",
      1
    ],
    [
      "src.SendLocalizedMessage(1153493);",
      "src.SendMessage(\"예리한 감각으로 주변에 숨은 무언가를 감지했습니다.\");",
      1
    ]
  ],
  "Scripts/Skills/Anatomy.cs": [
    [
      "m.SendLocalizedMessage(500321);",
      "m.SendMessage(\"어떤 대상을 조사하겠습니까?\");",
      1
    ]
  ],
  "Scripts/Skills/AnimalLore.cs": [
    [
      "m.SendLocalizedMessage(500118);",
      "m.SendMessage(\"다른 기술을 사용하려면 잠시 기다려야 합니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(500328);",
      "m.SendMessage(\"어떤 동물을 조사하겠습니까?\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500334);",
      "from.SendMessage(\"동물에 관한 지식을 떠올리지 못했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500331);",
      "from.SendMessage(\"죽은 영혼은 동물학으로 조사할 수 없습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(1049674);",
      "from.SendMessage(\"현재 숙련도로는 길들인 생물만 조사할 수 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1049675);",
      "from.SendMessage(\"현재 숙련도로는 길들였거나 길들일 수 있는 생물만 조사할 수 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500329);",
      "from.SendMessage(\"동물이 아닙니다!\");",
      2
    ]
  ],
  "Scripts/Skills/Poisoning.cs": [
    [
      "m.SendLocalizedMessage(502137);",
      "m.SendMessage(\"사용할 독을 선택하세요.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(502142);",
      "from.SendMessage(\"독을 바를 대상을 선택하세요.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(502139);",
      "from.SendMessage(\"독 물약이 아닙니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1060204);",
      "from.SendMessage(\"그 대상에는 독을 바를 수 없습니다! 독을 주입할 수 있는 무기나 음식, 음료만 가능합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(502145);",
      "from.SendMessage(\"날붙이 또는 찌르는 무기, 음식, 음료에만 독을 바를 수 있습니다.\");",
      1
    ],
    [
      "m_From.SendLocalizedMessage(1010517);",
      "m_From.SendMessage(\"독을 발랐습니다.\");",
      1
    ],
    [
      "m_From.SendLocalizedMessage(502148);",
      "m_From.SendMessage(\"독을 바르다가 큰 실수를 했습니다.\");",
      1
    ],
    [
      "m_From.SendLocalizedMessage(1010516);",
      "m_From.SendMessage(\"무기에 충분한 양의 독을 바르지 못했습니다.\");",
      1
    ],
    [
      "m_From.SendLocalizedMessage(1010518);",
      "m_From.SendMessage(\"충분한 양의 독을 바르지 못했습니다.\");",
      2
    ]
  ],
  "Scripts/Items/Equipment/Weapons/BaseWeapon.cs": [
    [
      "m_Mobile.SendLocalizedMessage(1060168);",
      "m_Mobile.SendMessage(\"혼란 상태가 풀려 다시 무기를 장비할 수 있습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1071936);",
      "from.SendMessage(\"그 장비를 착용할 수 없습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(500213);",
      "from.SendMessage(\"그 장비를 착용하기에는 근력이 부족합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(3000201);",
      "from.SendMessage(\"다른 행동을 하려면 잠시 기다려야 합니다.\");",
      1
    ],
    [
      "attacker.SendLocalizedMessage(1152566);",
      "attacker.SendMessage(\"대상의 생명력을 흡수하지 못했습니다!\");",
      1
    ],
    [
      "attacker.SendLocalizedMessage(1061140);",
      "attacker.SendMessage(\"공격이 상대에게 막혔습니다!\");",
      1
    ],
    [
      "attacker.SendLocalizedMessage(1116778);",
      "attacker.SendMessage(\"오염된 생명력을 흡수하려다가 피해를 입었습니다.\");",
      1
    ],
    [
      "attacker.SendLocalizedMessage(1072794);",
      "attacker.SendMessage(\"빠른 화살이 대상에게 명중했습니다!\");",
      1
    ],
    [
      "attacker.SendLocalizedMessage(1113717);",
      "attacker.SendMessage(\"대상에게 저주 효과를 부여했습니다.\");",
      1
    ],
    [
      "defender.SendLocalizedMessage(1113718);",
      "defender.SendMessage(\"저주 효과에 걸렸습니다.\");",
      1
    ],
    [
      "((Mobile)damageable).SendLocalizedMessage(1072795);",
      "((Mobile)damageable).SendMessage(\"빠른 화살에 맞았습니다!\");",
      1
    ]
  ],
  "Scripts/Items/Corpses/Corpse.cs": [
    [
      "from.SendLocalizedMessage(1005035);",
      "from.SendMessage(\"이 생물의 전리품을 획득할 권한이 없습니다!\");",
      2
    ],
    [
      "from.SendLocalizedMessage(1010049);",
      "from.SendMessage(\"이 시체에서 물건을 가져갈 수 없습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(1005036);",
      "from.SendMessage(\"이 몬스터의 시체를 약탈하면 범죄 행위가 됩니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1005038);",
      "from.SendMessage(\"이 시체를 약탈하면 범죄 행위가 됩니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1062471);",
      "from.SendMessage(\"소지품을 모두 회수했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1062472);",
      "from.SendMessage(\"일부 소지품을 회수했습니다. 나머지는 시체에 남아 있습니다.\");",
      1
    ],
    [
      "player.SendLocalizedMessage(1050023);",
      "player.SendMessage(\"황금 해골을 찾았지만 가방에 공간이 부족합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500446);",
      "from.SendMessage(\"너무 멀리 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500485);",
      "from.SendMessage(\"시체에서 채취할 만한 것이 없습니다.\");",
      1
    ]
  ],
  "Scripts/Services/Craft/Core/CraftItem.cs": [
    [
      "from.SendLocalizedMessage(500119);",
      "from.SendMessage(\"다른 행동을 하려면 잠시 기다려야 합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1070800);",
      "from.SendMessage(\"제작한 지도를 알아볼 수 없게 되었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1044153);",
      "from.SendMessage(\"이 아이템을 제작하기에는 기술이 부족합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(num);",
      "CraftGump.SendKoreanNotice(from, num);",
      2
    ],
    [
      "from.SendMessage(\"Choose the resource you would like to use.\");",
      "from.SendMessage(\"사용할 재료를 선택하세요.\");",
      1
    ]
  ],
  "Scripts/Services/Craft/Core/Repair.cs": [
    [
      "from.SendLocalizedMessage(1044276);",
      "from.SendMessage(\"수리할 아이템을 선택하세요.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(500436);",
      "from.SendMessage(\"수리할 대상을 선택하세요.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1019073);",
      "from.SendMessage(\"이 아이템의 사용 횟수가 모두 소진되었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500426);",
      "from.SendMessage(\"그 대상은 수리할 수 없습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(1157045);",
      "from.SendMessage(\"수리하려면 펫의 주인이 근처에 있어야 합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1001017);",
      "from.SendMessage(\"그 대상에게 이로운 행동을 할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1044037);",
      "from.SendMessage(\"제작에 필요한 금속이 부족합니다.\");",
      2
    ]
  ],
  "Scripts/Services/LootGeneration/Imbuing/Core/Imbuing.cs": [
    [
      "from.SendLocalizedMessage(500949);",
      "from.SendMessage(\"사망 상태에서는 할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1079575);",
      "from.SendMessage(\"임뷰잉할 아이템은 가방에 있어야 합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1080438);",
      "from.SendMessage(\"축복받은 아이템에는 임뷰잉할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1080130);",
      "from.SendMessage(\"현재 마법이 부여된 아이템에는 임뷰잉할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1080444);",
      "from.SendMessage(\"인술 집중 공격 효과가 적용된 아이템에는 임뷰잉할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1079576);",
      "from.SendMessage(\"이 아이템에는 임뷰잉할 수 없습니다.\");",
      3
    ],
    [
      "from.SendLocalizedMessage(1114312);",
      "from.SendMessage(\"진영 아이템에는 임뷰잉할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1079772);",
      "from.SendMessage(\"이 아이템에는 더 이상 속성을 부여할 수 없습니다.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(1080433);",
      "from.SendMessage(\"마법 분해하려면 소울포지 근처에 있어야 합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1080424);",
      "from.SendMessage(\"마법 분해할 아이템은 가방에 있어야 합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1080421);",
      "from.SendMessage(\"축복받은 아이템은 마법 분해할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1080425);",
      "from.SendMessage(\"이 아이템은 마법 분해할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1080427);",
      "from.SendMessage(\"현재 마법이 부여된 아이템은 마법 분해할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1080445);",
      "from.SendMessage(\"인술 집중 공격 효과가 적용된 아이템은 마법 분해할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1112408);",
      "from.SendMessage(\"진영 보상 아이템은 마법 분해할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1079773);",
      "from.SendMessage(\"임뷰잉 재료가 부족합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1079774);",
      "from.SendMessage(\"임뷰잉에 실패했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1079775);",
      "from.SendMessage(\"임뷰잉에 성공했습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1079787);",
      "from.SendMessage(\"임뷰잉하려면 소울포지 근처에 있어야 합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1113736);",
      "from.SendMessage(\"이 소울포지를 사용하려면 가고일 여왕에게 귀족으로 인정받아야 합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1114291);",
      "from.SendMessage(\"이 아이템의 마지막 속성에는 임뷰잉할 수 없습니다.\");",
      1
    ]
  ],
  "Scripts/Services/LootGeneration/Imbuing/Gumps/ImbuingGump.cs": [
    [
      "User.SendLocalizedMessage(1079589);",
      "User.SendMessage(\"임뷰잉할 아이템을 선택하세요.\");",
      1
    ],
    [
      "User.SendLocalizedMessage(1113572);",
      "User.SendMessage(\"아직 임뷰잉한 아이템이 없습니다!\");",
      3
    ],
    [
      "User.SendLocalizedMessage(1080422);",
      "User.SendMessage(\"마법 분해할 아이템을 선택하세요.\");",
      2
    ],
    [
      "m.SendLocalizedMessage(1080425);",
      "m.SendMessage(\"이 아이템은 마법 분해할 수 없습니다.\");",
      1
    ],
    [
      "User.SendLocalizedMessage(1080429);",
      "User.SendMessage(\"아이템을 마법 분해했습니다!\");",
      2
    ],
    [
      "User.SendLocalizedMessage(1072223);",
      "User.SendMessage(\"아이템을 가방에 넣었습니다.\");",
      2
    ],
    [
      "m.SendLocalizedMessage(1062334);",
      "m.SendMessage(\"사용하려면 가방 안에 있어야 합니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1079576);",
      "m.SendMessage(\"이 아이템에는 임뷰잉할 수 없습니다.\");",
      3
    ]
  ],
  "Scripts/Items/Resource/Bandage.cs": [
    [
      "from.SendLocalizedMessage(500948);",
      "from.SendMessage(\"붕대를 사용할 대상을 선택하세요.\");",
      2
    ],
    [
      "from.SendLocalizedMessage(500295);",
      "from.SendMessage(\"대상이 너무 멀리 있습니다.\");",
      3
    ],
    [
      "from.SendLocalizedMessage(500970);",
      "from.SendMessage(\"그 대상에게 붕대를 사용할 수 없습니다.\");",
      1
    ],
    [
      "healer.SendLocalizedMessage(500970);",
      "healer.SendMessage(\"그 대상에게 붕대를 사용할 수 없습니다.\");",
      1
    ],
    [
      "m_Healer.SendLocalizedMessage(500961);",
      "m_Healer.SendMessage(\"손이 미끄러졌습니다!\");",
      1
    ],
    [
      "m_Patient.SendLocalizedMessage(1010059);",
      "m_Patient.SendMessage(\"모든 중독이 해제되었습니다.\");",
      1
    ],
    [
      "m_Patient.SendLocalizedMessage(1060088);",
      "m_Patient.SendMessage(\"상처를 묶어 출혈을 멈췄습니다.\");",
      1
    ],
    [
      "m_Patient.SendLocalizedMessage(1060167);",
      "m_Patient.SendMessage(\"상처가 아물어 출혈이 멈췄습니다!\");",
      1
    ],
    [
      "m_Healer.SendLocalizedMessage(500969);",
      "m_Healer.SendMessage(\"붕대 감기를 마쳤습니다.\");",
      1
    ],
    [
      "m_Patient.SendLocalizedMessage(1151178);",
      "m_Patient.SendMessage(\"지져진 상처 때문에 치유 효과가 일부 감소했습니다.\");",
      1
    ],
    [
      "healer.SendLocalizedMessage(500951);",
      "healer.SendMessage(\"그 대상은 치료할 수 없습니다.\");",
      1
    ],
    [
      "healer.SendLocalizedMessage(500955);",
      "healer.SendMessage(\"대상이 다치지 않았습니다!\");",
      1
    ],
    [
      "healer.SendLocalizedMessage(501042);",
      "healer.SendMessage(\"그 위치에서는 대상을 부활시킬 수 없습니다.\");",
      1
    ],
    [
      "healer.SendLocalizedMessage(500956);",
      "healer.SendMessage(\"붕대를 감기 시작합니다.\");",
      1
    ]
  ],
  "Scripts/Services/Party/Party.cs": [
    [
      "from.SendLocalizedMessage(1008088);",
      "from.SendMessage(\"서로 적대하는 진영의 플레이어는 같은 파티에 가입할 수 없습니다!\");",
      1
    ],
    [
      "target.SendLocalizedMessage(1008093);",
      "target.SendMessage(\"파티에 적대 진영의 구성원을 포함할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1008090);",
      "from.SendMessage(\"파티 초대를 보냈습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1005445);",
      "from.SendMessage(\"파티에 가입했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1008092);",
      "from.SendMessage(\"파티 초대를 거절했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1005451);",
      "m.SendMessage(\"파티에서 제외되었습니다.\");",
      1
    ],
    [
      "m_Mobile.SendLocalizedMessage(1005437);",
      "m_Mobile.SendMessage(\"파티에 다시 가입했습니다.\");",
      1
    ]
  ],
  "Scripts/Services/Party/PartyCommands.cs": [
    [
      "from.SendLocalizedMessage(1005453);",
      "from.SendMessage(\"파티장만 구성원을 초대할 수 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1008095);",
      "from.SendMessage(\"파티는 초대 중인 인원을 포함해 최대 10명입니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(3000211);",
      "from.SendMessage(\"가입한 파티가 없습니다.\");",
      4
    ],
    [
      "from.SendLocalizedMessage(1005455);",
      "from.SendMessage(\"파티에서 제외할 대상을 선택하세요.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1005447);",
      "from.SendMessage(\"파티원이 내 시체에서 물건을 가져가는 것을 허용했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1005448);",
      "from.SendMessage(\"파티원이 내 시체에서 물건을 가져가는 것을 금지했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(3000222);",
      "from.SendMessage(\"받은 파티 초대가 없습니다.\");",
      2
    ]
  ],
  "Scripts/Services/Pet Training/TrainingProfile.cs": [
    [
      "pm.SendLocalizedMessage(1157537);",
      "pm.SendMessage(\"펫의 필요 통제 슬롯이 갱신되었습니다.\");",
      1
    ],
    [
      "master.SendLocalizedMessage(1157569);",
      "master.SendMessage(\"펫 훈련 진행도 증가 효과가 한 시간 동안 적용됩니다!\");",
      1
    ],
    [
      "master.SendLocalizedMessage(1157570);",
      "master.SendMessage(\"펫 훈련 진행도 증가 효과가 종료되었습니다.\");",
      1
    ],
    [
      "Creature.PrivateOverheadMessage(MessageType.Regular, 0x59, cliloc, master.NetState);",
      "Creature.PrivateOverheadMessage(MessageType.Regular, 0x59, false, cliloc == 1157565 ? \"펫의 전투 경험치가 조금 상승했습니다!\" : cliloc == 1157573 ? \"펫의 전투 경험치가 상승했습니다!\" : \"펫의 전투 경험치가 크게 상승했습니다!\", master.NetState);",
      1
    ],
    [
      "Creature.PrivateOverheadMessage(MessageType.Regular, 0x59, 1157543, master.NetState);",
      "Creature.PrivateOverheadMessage(MessageType.Regular, 0x59, false, \"펫의 전투 경험치가 충족되어 훈련할 수 있습니다!\", master.NetState);",
      1
    ]
  ],
  "Scripts/Misc/Titles.cs": [
    [
      "m.SendLocalizedMessage(1019054);",
      "m.SendMessage(\"명성이 크게 상승했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019053);",
      "m.SendMessage(\"명성이 상당히 상승했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019052);",
      "m.SendMessage(\"명성이 상승했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019051);",
      "m.SendMessage(\"명성이 조금 상승했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019058);",
      "m.SendMessage(\"명성이 크게 하락했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019057);",
      "m.SendMessage(\"명성이 상당히 하락했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019056);",
      "m.SendMessage(\"명성이 하락했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019055);",
      "m.SendMessage(\"명성이 조금 하락했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019062);",
      "m.SendMessage(\"카르마가 크게 상승했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019061);",
      "m.SendMessage(\"카르마가 상당히 상승했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019060);",
      "m.SendMessage(\"카르마가 상승했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019059);",
      "m.SendMessage(\"카르마가 조금 상승했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019066);",
      "m.SendMessage(\"카르마가 크게 하락했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019065);",
      "m.SendMessage(\"카르마가 상당히 하락했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019064);",
      "m.SendMessage(\"카르마가 하락했습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1019063);",
      "m.SendMessage(\"카르마가 조금 하락했습니다.\");",
      1
    ]
  ],
  "Scripts/Quests/BaseQuest.cs": [
    [
      "m_Owner.SendLocalizedMessage(1049019);",
      "m_Owner.SendMessage(\"퀘스트를 수락했습니다.\");",
      1
    ]
  ],
  "Scripts/Gumps/PetResurrectGump.cs": [
    [
      "from.SendLocalizedMessage(503256);",
      "from.SendMessage(\"생물의 부활에 실패했습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1010395);",
      "from.SendMessage(\"이 지역에서는 죽음의 기운이 너무 강해 부활시킬 수 없습니다.\");",
      1
    ]
  ],
  "Scripts/Gumps/ResurrectGump.cs": [
    [
      "from.SendLocalizedMessage(502391);",
      "from.SendMessage(\"그곳에서는 부활할 수 없습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1060020);",
      "from.SendMessage(\"은행에 치료비를 지불할 골드가 부족합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1060019);",
      "from.SendMessage(\"치료비 지불을 거절하여 사망 상태를 유지합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1060398, m_Price.ToString());",
      "from.SendMessage(\"은행에서 {0} 골드가 출금되었습니다.\", m_Price.ToString());",
      1
    ],
    [
      "from.SendLocalizedMessage(1060022, Banker.GetBalance(from).ToString());",
      "from.SendMessage(\"은행에 {0} 골드가 남아 있습니다.\", Banker.GetBalance(from).ToString());",
      1
    ]
  ],
  "Scripts/Items/Equipment/Armor/BaseArmor.cs": [
    [
      "m_From.SendLocalizedMessage(1062200);",
      "m_From.SendMessage(\"개인 축복 증서를 가방에 넣었습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(502437);",
      "from.SendMessage(\"자르려는 아이템이 가방에 있어야 합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(502440);",
      "from.SendMessage(\"그 대상에 가위를 사용해 재료를 얻을 수 없습니다.\");",
      2
    ],
    [
      "m.SendLocalizedMessage(1111708);",
      "m.SendMessage(\"가고일은 착용할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1072203);",
      "from.SendMessage(\"엘프만 사용할 수 있습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1111707);",
      "m.SendMessage(\"가고일만 착용할 수 있습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1010388);",
      "m.SendMessage(\"여성만 착용할 수 있습니다.\");",
      1
    ],
    [
      "m.SendLocalizedMessage(1063343);",
      "m.SendMessage(\"남성만 착용할 수 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(501023);",
      "from.SendMessage(\"소유자만 이 아이템을 사용할 수 있습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1071296);",
      "from.SendMessage(\"계정 귀속 아이템입니다. 이 캐릭터로는 사용할 수 없습니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1155496);",
      "from.SendMessage(\"VvV 참가자만 사용할 수 있습니다!\");",
      1
    ],
    [
      "from.SendLocalizedMessage(1071936);",
      "from.SendMessage(\"그 장비를 착용할 수 없습니다.\");",
      3
    ],
    [
      "from.SendLocalizedMessage(1075277);",
      "from.SendMessage(\"다른 플레이어가 축복한 아이템입니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(502077);",
      "from.SendMessage(\"착용하기에는 민첩이 부족합니다.\");",
      1
    ],
    [
      "from.SendLocalizedMessage(500213);",
      "from.SendMessage(\"착용하기에는 근력이 부족합니다.\");",
      1
    ]
  ],
  "Server/SecureTrade.cs": [
    [
      "\"You do not have enough currency to complete this trade.\"",
      "\"거래를 완료할 자금이 부족합니다.\"",
      2
    ],
    [
      "\"You traded {0:#,0} platinum and {1:#,0} gold to {2}.\"",
      "\"{2}에게 백금 {0:#,0}개와 골드 {1:#,0}개를 전달했습니다.\"",
      1
    ],
    [
      "\"You traded {0:#,0} platinum to {1}.\"",
      "\"{1}에게 백금 {0:#,0}개를 전달했습니다.\"",
      1
    ],
    [
      "\"You traded {0:#,0} gold to {1}.\"",
      "\"{1}에게 골드 {0:#,0}개를 전달했습니다.\"",
      1
    ],
    [
      "\"You received {0:#,0} platinum and {1:#,0} gold from {2}.\"",
      "\"{2}에게서 백금 {0:#,0}개와 골드 {1:#,0}개를 받았습니다.\"",
      1
    ],
    [
      "\"You received {0:#,0} platinum from {1}.\"",
      "\"{1}에게서 백금 {0:#,0}개를 받았습니다.\"",
      1
    ],
    [
      "\"You received {0:#,0} gold from {1}.\"",
      "\"{1}에게서 골드 {0:#,0}개를 받았습니다.\"",
      1
    ]
  ],
  "Scripts/Services/Craft/Core/CraftGump.cs": [
    [
      "public class CraftGump : Gump\n    {\n        private readonly Mobile m_From;",
      "public class CraftGump : Gump\n    {\n        internal static object KoreanNotice(object notice)\n        {\n            if (!(notice is int)) return notice;\n            switch ((int)notice)\n            {\n                case 502925: return \"제작에 필요한 재료가 부족합니다.\";\n                case 1044038: return \"도구가 닳아 부서졌습니다!\";\n                case 1044043: return \"제작에 실패하여 일부 재료를 잃었습니다.\";\n                case 1044153: return \"이 아이템을 제작하기에는 기술이 부족합니다.\";\n                case 1044154: return \"아이템을 제작했습니다.\";\n                case 1044155: return \"최고급 품질의 아이템을 제작했습니다.\";\n                case 1044156: return \"최고급 품질의 아이템을 제작하고 제작자 이름을 새겼습니다.\";\n                case 1044157: return \"제작에 실패했지만 재료는 잃지 않았습니다.\";\n                case 1044253: return \"제작에 필요한 부품이 부족합니다.\";\n                case 1044267: return \"대장 기술을 사용하려면 모루와 용광로 근처에 있어야 합니다.\";\n                case 1044487: return \"요리하려면 불 근처에 있어야 합니다.\";\n                case 1044491: return \"제분기 근처에 있어야 합니다.\";\n                case 1044493: return \"굽기 위해서는 오븐 근처에 있어야 합니다.\";\n                case 1048147: return \"가방이 가득 찼습니다.\";\n                case 1155732: return \"증기식 음료 제조기 근처에 있어야 합니다.\";\n                case 1158882: return \"제작하려면 물이 있는 곳 근처에 있어야 합니다.\";\n                default: return notice;\n            }\n        }\n\n        internal static void SendKoreanNotice(Mobile from, int number)\n        {\n            object notice = KoreanNotice(number);\n            if (notice is string) from.SendMessage((string)notice);\n            else from.SendLocalizedMessage(number);\n        }\n\n        private readonly Mobile m_From;",
      1
    ],
    [
      "if (notice is int && (int)notice > 0)\n                AddHtmlLocalized(170, 295, 350, 40, (int)notice, LabelColor, false, false);\n            else if (notice is string)\n                AddHtml(170, 295, 350, 40, String.Format(\"<BASEFONT COLOR=#{0:X6}>{1}</BASEFONT>\", FontColor, notice), false, false);",
      "object localizedNotice = KoreanNotice(notice);\n            if (localizedNotice is int && (int)localizedNotice > 0)\n                AddHtmlLocalized(170, 295, 350, 40, (int)localizedNotice, LabelColor, false, false);\n            else if (localizedNotice is string)\n                AddHtml(170, 295, 350, 40, String.Format(\"<BASEFONT COLOR=#{0:X6}>{1}</BASEFONT>\", FontColor, localizedNotice), false, false);",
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
        source = raw.decode("utf-8").replace("\r\n", "\n")
        try:
            updated = transform(source, edits)
            assert transform(updated, edits) == updated
        except (ValueError, AssertionError) as exc:
            raise ValueError(f"{rel}: {exc}") from exc
        encoded = updated.replace("\n", "\r\n") if b"\r\n" in raw else updated
        plans.append((path, raw, encoded.encode("utf-8")))
        print(rel + ": " + ("already translated" if source == updated else "ready"))
    if args.apply:
        for path, raw, updated in plans:
            if raw != updated:
                path.write_bytes(updated)
    else:
        print("Read-only: no source changes.")

if __name__ == "__main__":
    main()
