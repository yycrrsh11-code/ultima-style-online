using System.Collections.Generic;

namespace ClassicUO.Assets
{
    /// <summary>Display labels for built-in game data whose wire IDs and source names stay English.</summary>
    public static class KoreanGameNames
    {
        private static readonly Dictionary<string, string> Skills = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["Alchemy"] = "연금술", ["Anatomy"] = "해부학", ["Animal Lore"] = "동물학",
            ["Item Identification"] = "아이템 감정", ["ItemID"] = "아이템 감정", ["Arms Lore"] = "무기 지식",
            ["Parrying"] = "방어술", ["Begging"] = "구걸", ["Blacksmithy"] = "대장기술",
            ["Bowcraft"] = "활 제작", ["Peacemaking"] = "진정", ["Camping"] = "야영",
            ["Carpentry"] = "목공", ["Cartography"] = "지도 제작", ["Cooking"] = "요리",
            ["Detecting Hidden"] = "은신 감지", ["Discordance"] = "불협화음", ["Evaluating Intelligence"] = "지능 평가",
            ["Healing"] = "치료", ["Fishing"] = "낚시", ["Forensic Evaluation"] = "법의학",
            ["Herding"] = "목축", ["Hiding"] = "숨기", ["Provocation"] = "도발",
            ["Inscription"] = "필경", ["Lockpicking"] = "자물쇠 따기", ["Magery"] = "마법",
            ["Resisting Spells"] = "마법저항", ["Tactics"] = "전술", ["Snooping"] = "염탐",
            ["Musicianship"] = "음악", ["Poisoning"] = "독술", ["Archery"] = "궁술",
            ["Spirit Speak"] = "영혼 대화", ["Stealing"] = "훔치기", ["Tailoring"] = "재봉",
            ["Animal Taming"] = "동물 조련", ["Taste Identification"] = "맛 감별", ["Tinkering"] = "기계 공학",
            ["Tracking"] = "추적", ["Veterinary"] = "수의학", ["Swordsmanship"] = "검술",
            ["Mace Fighting"] = "둔기술", ["Fencing"] = "펜싱", ["Wrestling"] = "격투",
            ["Lumberjacking"] = "벌목", ["Mining"] = "채광", ["Meditation"] = "명상",
            ["Stealth"] = "은신", ["Remove Trap"] = "함정 해제", ["Necromancy"] = "강령술",
            ["Focus"] = "집중", ["Chivalry"] = "기사도", ["Bushido"] = "무사도",
            ["Ninjitsu"] = "인술", ["Spellweaving"] = "주문직조",
            ["Mysticism"] = "신비술", ["Imbuing"] = "임뷰잉", ["Throwing"] = "투척",
            ["Bowcraft/Fletching"] = "활 제작", ["Fletching"] = "활 제작",
            ["Blacksmith"] = "대장기술", ["Detect Hidden"] = "은신 감지",
            ["Evaluate Intelligence"] = "지능 평가", ["Evaluating Int"] = "지능 평가",
            ["Magic Resistance"] = "마법저항", ["Magic Resist"] = "마법저항",
            ["Enticement"] = "불협화음", ["Item ID"] = "아이템 감정"
        };

        private static readonly Dictionary<string, string> Spells = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["Clumsy"] = "서투름", ["Create Food"] = "음식 생성", ["Feeblemind"] = "어리석음",
            ["Heal"] = "치유", ["Magic Arrow"] = "마법 화살", ["Night Sight"] = "야간 시야",
            ["Reactive Armor"] = "반응 방어", ["Weaken"] = "약화", ["Agility"] = "민첩",
            ["Cunning"] = "지혜", ["Cure"] = "해독", ["Harm"] = "상처",
            ["Magic Trap"] = "마법 덫", ["Magic Untrap"] = "덫 해제", ["Protection"] = "보호",
            ["Strength"] = "힘", ["Bless"] = "축복", ["Fireball"] = "화염구",
            ["Magic Lock"] = "마법 잠금", ["Poison"] = "독", ["Telekinesis"] = "염동력",
            ["Teleport"] = "순간이동", ["Unlock"] = "잠금 해제", ["Wall of Stone"] = "돌벽",
            ["Arch Cure"] = "대규모 해독", ["Arch Protection"] = "대규모 보호", ["Curse"] = "저주",
            ["Fire Field"] = "화염 장벽", ["Greater Heal"] = "강력 치유", ["Lightning"] = "번개",
            ["Mana Drain"] = "마나 흡수", ["Recall"] = "리콜", ["Blade Spirits"] = "칼날 영혼",
            ["Dispel Field"] = "장벽 해제", ["Incognito"] = "변장", ["Magic Reflection"] = "마법 반사",
            ["Mind Blast"] = "정신 폭발", ["Paralyze"] = "마비", ["Poison Field"] = "독 장벽",
            ["Summon Creature"] = "생물 소환", ["Dispel"] = "추방", ["Energy Bolt"] = "에너지 화살",
            ["Explosion"] = "폭발", ["Invisibility"] = "투명화", ["Mark"] = "표식",
            ["Mass Curse"] = "광역 저주", ["Paralyze Field"] = "마비 장벽", ["Reveal"] = "탐지",
            ["Chain Lightning"] = "연쇄 번개", ["Energy Field"] = "에너지 장벽", ["Flame Strike"] = "화염 일격",
            ["Gate Travel"] = "문 열기", ["Mana Vampire"] = "마나 흡혈", ["Mass Dispel"] = "광역 추방",
            ["Meteor Swarm"] = "운석 폭풍", ["Polymorph"] = "변신", ["Earthquake"] = "지진",
            ["Energy Vortex"] = "에너지 소용돌이", ["Resurrection"] = "부활",
            ["Summon Air Elemental"] = "공기 정령 소환", ["Summon Daemon"] = "악마 소환",
            ["Summon Earth Elemental"] = "대지 정령 소환", ["Summon Fire Elemental"] = "불 정령 소환",
            ["Summon Water Elemental"] = "물 정령 소환", ["Cleanse by Fire"] = "화염 정화",
            ["Close Wounds"] = "상처 봉합", ["Consecrate Weapon"] = "무기 신성화",
            ["Dispel Evil"] = "악령 퇴치", ["Divine Fury"] = "신성한 격노", ["Enemy of One"] = "단일 적 집중",
            ["Holy Light"] = "신성한 빛", ["Noble Sacrifice"] = "고결한 희생", ["Remove Curse"] = "저주 해제",
            ["Sacred Journey"] = "성스러운 여정", ["Animate Dead"] = "망자 소생", ["Blood Oath"] = "피의 맹약",
            ["Corpse Skin"] = "시체 피부", ["Curse Weapon"] = "저주 무기", ["Evil Omen"] = "불길한 징조",
            ["Horrific Beast"] = "공포의 야수", ["Lich Form"] = "리치 변신", ["Mind Rot"] = "정신 부패",
            ["Pain Spike"] = "고통의 쐐기", ["Poison Strike"] = "독격", ["Strangle"] = "목조르기",
            ["Summon Familiar"] = "사역마 소환", ["Vampiric Embrace"] = "흡혈의 포옹",
            ["Vengeful Spirit"] = "복수령 소환", ["Wither"] = "쇠퇴", ["Wraith Form"] = "망령 변신",
            ["Exorcism"] = "악령 추방", ["Honorable Execution"] = "명예로운 처형", ["Confidence"] = "자신감",
            ["Evasion"] = "회피", ["Counter Attack"] = "반격", ["Lightning Strike"] = "번개 일격",
            ["Momentum Strike"] = "연속 공격", ["Focus Attack"] = "집중 공격", ["Death Strike"] = "죽음의 일격",
            ["Animal Form"] = "동물 변신", ["Ki Attack"] = "기공격", ["Surprise Attack"] = "기습",
            ["Backstab"] = "배후 공격", ["Shadowjump"] = "그림자 도약", ["Mirror Image"] = "거울 분신",
            ["Nether Bolt"] = "지하세계 화살", ["Healing Stone"] = "치유석", ["Purge Magic"] = "마법 정화",
            ["Enchant"] = "강화", ["Sleep"] = "수면", ["Eagle Strike"] = "독수리 일격",
            ["Animated Weapon"] = "무기 소생", ["Stone Form"] = "돌의 형상", ["Spell Trigger"] = "주문 발동",
            ["Mass Sleep"] = "광역 수면", ["Cleansing Winds"] = "정화의 바람", ["Bombard"] = "폭격",
            ["Spell Plague"] = "주문 역병", ["Hail Storm"] = "우박 폭풍", ["Nether Cyclone"] = "지하 소용돌이",
            ["Rising Colossus"] = "거상 소환", ["Arcane Circle"] = "비전진", ["Gift of Renewal"] = "재생의 선물",
            ["Immolating Weapon"] = "희생 무기", ["Attunement"] = "조율", ["Thunderstorm"] = "뇌우",
            ["Nature's Fury"] = "자연의 분노", ["Summon Fey"] = "페이 소환", ["Summon Fiend"] = "마귀 소환",
            ["Reaper Form"] = "사신 변신", ["Wildfire"] = "들불", ["Essence of Wind"] = "바람의 정수",
            ["Dryad Allure"] = "드라이어드 유혹", ["Ethereal Voyage"] = "영혼 여행",
            ["Word of Death"] = "죽음의 언령", ["Gift of Life"] = "생명의 선물",
            ["Arcane Empowerment"] = "비전 강화",
            ["Air Elemental"] = "공기 정령", ["Anticipate Hit"] = "선제 반격",
            ["Boarding"] = "승선", ["Bodyguard"] = "몸 지키기", ["Called Shot"] = "집중 사격",
            ["Combat Training"] = "전투 훈련", ["Command Undead"] = "언데드 지휘", ["Conduit"] = "도관",
            ["Death Ray"] = "죽음의 광선", ["Despair"] = "절망", ["Earth Elemental"] = "대지 정령",
            ["Elemental Fury"] = "정령의 격노", ["Enchanted Summoning"] = "마법 소환 강화",
            ["Ethereal Burst"] = "영체 폭발", ["Fire Elemental"] = "화염 정령", ["Fists of Fury"] = "분노의 주먹",
            ["Flamestrike"] = "화염 강타", ["Flaming Shot"] = "화염 사격", ["Focused Eye"] = "집중 시야",
            ["Heighten Senses"] = "감각 고양", ["Holy Fist"] = "신성한 주먹", ["Injected Strike"] = "독 주입 일격",
            ["Inspire"] = "고무", ["Intuition"] = "직감", ["Invigorate"] = "활력", ["Knockout"] = "기절",
            ["Mana Shield"] = "마나 보호막", ["Mystic Weapon"] = "신비 무기", ["Nether Blast"] = "지하 폭발",
            ["Onslaught"] = "맹공", ["Perseverance"] = "인내", ["Pierce"] = "관통",
            ["Playing The Odds"] = "승부수", ["Potency"] = "잠재력", ["Rampage"] = "광란",
            ["Rejuvenate"] = "소생", ["Resilience"] = "회복력", ["Shadow"] = "그림자",
            ["Shield Bash"] = "방패 강타", ["Stagger"] = "비틀기", ["Summon Reaper"] = "사신 소환",
            ["Thrust"] = "찌르기", ["Tolerance"] = "인내", ["Toughness"] = "강인함",
            ["Tribulation"] = "시련", ["Warcry"] = "전투 함성", ["Warrior's Gifts"] = "전사의 선물",
            ["Water Elemental"] = "물 정령", ["Whispering"] = "속삭임", ["White Tiger Form"] = "백호 변신"
        };

        // The small spellbook summary row is only 80 pixels wide. Keep a concise
        // display variant there while retaining full names in wider labels.
        private static readonly Dictionary<string, string> CompactSpells = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["Energy Vortex"] = "에너지풍",
            ["Summon Air Elemental"] = "공기정령",
            ["Summon Earth Elemental"] = "대지정령",
            ["Sacred Journey"] = "성역 이동",
            ["Honorable Execution"] = "명예 처형",
            ["Nether Bolt"] = "지옥 화살",
            ["Nether Cyclone"] = "심연풍",
            ["Dryad Allure"] = "요정 유혹",
            ["Enchanted Summoning"] = "강화 소환"
        };

        public static string Skill(string sourceName)
        {
            return Skills.TryGetValue(sourceName ?? string.Empty, out string translated)
                ? translated
                : sourceName;
        }

        public static string Spell(string sourceName)
        {
            return Spells.TryGetValue(sourceName ?? string.Empty, out string translated)
                ? translated
                : sourceName;
        }

        public static string CompactSpell(string sourceName)
        {
            return CompactSpells.TryGetValue(sourceName ?? string.Empty, out string translated)
                ? translated
                : Spell(sourceName);
        }
    }
}
