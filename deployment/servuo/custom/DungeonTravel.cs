using System;
using System.Collections.Generic;
using System.IO;
using Server.Commands;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Spells;

namespace Server.Custom
{
    // Player-facing paid dungeon travel. Destinations are intentionally data-driven
    // and persisted in Saves/Misc so operators can change them without recompiling.
    public static class DungeonTravel
    {
        private const string FilePath = "Saves/Misc/DungeonTravel.bin";
        private static List<DungeonDestination> _destinations;
        private static readonly object _travelLock = new object();
        private static readonly HashSet<PlayerMobile> _traveling = new HashSet<PlayerMobile>();
        private static readonly Dictionary<PlayerMobile, DateTime> _lastTravel = new Dictionary<PlayerMobile, DateTime>();
        private static readonly TownDestination[] _towns =
        {
            new TownDestination("브리튼", 1496, 1628),
            new TownDestination("젤롬", 1495, 3772),
            new TownDestination("미녹", 2476, 413),
            new TownDestination("문글로우", 4400, 1160),
            new TownDestination("스카라 브레", 568, 2168),
            new TownDestination("트린식", 1822, 2821),
            new TownDestination("베스퍼", 2899, 676),
            new TownDestination("유", 634, 858),
            new TownDestination("누젤름", 3775, 1300),
            new TownDestination("코브", 2233, 1196),
            new TownDestination("마진시아", 3733, 2222)
        };

        public static IList<DungeonDestination> Destinations
        {
            get
            {
                EnsureDefaults();
                return _destinations;
            }
        }

        public static int TownCount { get { return _towns.Length; } }

        public static string GetTownName(int index)
        {
            return index >= 0 && index < _towns.Length ? _towns[index].Name : String.Empty;
        }

        public static void Configure()
        {
            EventSink.WorldLoad += OnWorldLoad;
            EventSink.WorldSave += OnWorldSave;
        }

        public static void Initialize()
        {
            EnsureDefaults();
            CommandSystem.Register("DungeonTravel", AccessLevel.Player, OpenPlayerMenu);
            CommandSystem.Register("DungeonTravelAdmin", AccessLevel.Administrator, OpenAdminMenu);
        }

        private static void EnsureDefaults()
        {
            if (_destinations != null)
                return;

            _destinations = new List<DungeonDestination>
            {
                new DungeonDestination("Wrong 입구", DungeonCost(0), 2043, 238, 10, Map.Felucca, "입문"),
                new DungeonDestination("Despise 입구", DungeonCost(1), 1293, 1080, 0, Map.Felucca, "초급"),
                new DungeonDestination("Deceit 입구", DungeonCost(2), 4111, 432, 5, Map.Felucca, "중급"),
                new DungeonDestination("Covetous 입구", DungeonCost(3), 2499, 919, 0, Map.Felucca, "상급"),
                new DungeonDestination("Shame 입구", DungeonCost(4), 514, 1564, 0, Map.Felucca, "최상급"),
                new DungeonDestination("Destard 입구", DungeonCost(5), 1176, 2639, 0, Map.Felucca, "최고난도")
            };
        }

        private static int DungeonCost(int index)
        {
            int[] costs = { 1000, 2000, 4000, 6000, 8000, 10000 };
            return costs[Math.Max(0, Math.Min(index, costs.Length - 1))];
        }

        private static int DungeonTier(string name, int fallback)
        {
            string[] dungeonNames = { "Wrong", "Despise", "Deceit", "Covetous", "Shame", "Destard" };
            for (int i = 0; i < dungeonNames.Length; ++i)
            {
                if (name.IndexOf(dungeonNames[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return i;
            }

            return Math.Max(0, Math.Min(fallback, dungeonNames.Length - 1));
        }

        private static void OnWorldLoad()
        {
            EnsureDefaults();

            if (!File.Exists(FilePath))
                return;

            try
            {
                Persistence.Deserialize(FilePath, reader =>
                {
                    int version = reader.ReadInt();
                    if (version != 1)
                        throw new InvalidDataException("Unsupported DungeonTravel save version.");

                    int count = Math.Max(0, Math.Min(reader.ReadInt(), 64));
                    var loaded = new List<DungeonDestination>(count);

                    for (int i = 0; i < count; ++i)
                    {
                        string name = reader.ReadString();
                        reader.ReadInt(); // v1 stored editable fees; apply the required fixed tier fee.
                        int x = reader.ReadInt();
                        int y = reader.ReadInt();
                        int z = reader.ReadInt();
                        Map map = reader.ReadInt() == 1 ? Map.Trammel : Map.Felucca;

                        if (!String.IsNullOrWhiteSpace(name))
                        {
                            string[] tiers = { "입문", "초급", "중급", "상급", "최상급", "최고난도" };
                            int tier = DungeonTier(name, i);
                            loaded.Add(new DungeonDestination(name, DungeonCost(tier), x, y, z, map, tiers[tier]));
                        }
                    }

                    if (loaded.Count > 0)
                        _destinations = loaded;
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine("WARNING: Dungeon travel settings could not be loaded: {0}", ex.Message);
            }
        }

        private static void OnWorldSave(WorldSaveEventArgs e)
        {
            Save();
        }

        public static void Save()
        {
            EnsureDefaults();
            Persistence.Serialize(FilePath, writer =>
            {
                writer.Write(1);
                writer.Write(_destinations.Count);

                foreach (DungeonDestination destination in _destinations)
                {
                    writer.Write(destination.Name);
                    writer.Write(destination.Cost);
                    writer.Write(destination.X);
                    writer.Write(destination.Y);
                    writer.Write(destination.Z);
                    writer.Write(destination.Map == Map.Trammel ? 1 : 0);
                }
            });
        }

        private static void OpenPlayerMenu(CommandEventArgs e)
        {
            if (e.Mobile is PlayerMobile player)
            {
                player.CloseGump(typeof(DungeonTravelGump));
                player.CloseGump(typeof(DungeonTravelConfirmGump));
                player.CloseGump(typeof(DungeonTravelInfoGump));
                player.SendGump(new DungeonTravelGump(player));
            }
        }

        private static void OpenAdminMenu(CommandEventArgs e)
        {
            if (e.Mobile is PlayerMobile player)
            {
                player.CloseGump(typeof(DungeonTravelAdminGump));
                player.SendGump(new DungeonTravelAdminGump(player));
            }
        }

        public static void TryTravel(PlayerMobile player, int index)
        {
            EnsureDefaults();
            if (index < 0 || index >= _destinations.Count)
                return;

            DungeonDestination destination = _destinations[index];
            TryTravelTo(player, destination.Name, destination.Cost, destination.X, destination.Y, destination.Z, destination.Map);
        }

        public static void TryTravelTown(PlayerMobile player, int index)
        {
            if (index < 0 || index >= _towns.Length)
                return;

            if (player == null || player.Map == null || player.Map == Map.Internal)
                return;

            TownDestination town = _towns[index];
            Map map = player.Map == Map.Felucca ? Map.Felucca : Map.Trammel;
            int z = map.GetAverageZ(town.X, town.Y);
            TryTravelTo(player, town.Name, 2000, town.X, town.Y, z, map);
        }

        private static void TryTravelTo(PlayerMobile player, string name, int cost, int x, int y, int z, Map map)
        {
            if (player == null || player.Deleted || player.NetState == null)
                return;

            lock (_travelLock)
            {
                if (!_traveling.Add(player))
                    return;
            }

            try
            {
                DateTime now = DateTime.UtcNow;
                lock (_travelLock)
                {
                    if (_lastTravel.Count > 0)
                    {
                        var expired = new List<PlayerMobile>();
                        foreach (KeyValuePair<PlayerMobile, DateTime> entry in _lastTravel)
                        {
                            if (now - entry.Value >= TimeSpan.FromSeconds(2))
                                expired.Add(entry.Key);
                        }
                        foreach (PlayerMobile oldPlayer in expired)
                            _lastTravel.Remove(oldPlayer);
                    }

                    DateTime last;
                    if (_lastTravel.TryGetValue(player, out last) && now - last < TimeSpan.FromSeconds(2))
                        return;
                }

                if (!player.Alive)
                {
                    player.SendMessage(38, "사망 상태에서는 이동할 수 없습니다.");
                    return;
                }

                if (player.Combatant != null || SpellHelper.CheckCombat(player))
                {
                    player.SendMessage(38, "전투 중에는 이동할 수 없습니다.");
                    return;
                }

                if (map == null || map == Map.Internal || x < 0 || y < 0 || x >= map.Width || y >= map.Height)
                {
                    player.SendMessage(38, "안전하지 않은 목적지라 이동할 수 없습니다.");
                    return;
                }

                Point3D location = new Point3D(x, y, z);
                if (player.Map == map && player.InRange(location, 2))
                {
                    player.SendMessage(38, "이미 목적지 근처에 있습니다. 비용은 차감하지 않았습니다.");
                    return;
                }

                if (player.Criminal || player.Spell != null || player.Holding != null || player.Frozen || player.Paralyzed
                    || Server.Factions.Sigil.ExistsOn(player) || Server.Misc.WeightOverloading.IsOverloaded(player)
                    || Server.Engines.CityLoyalty.CityTradeSystem.HasTrade(player))
                {
                    player.SendMessage(38, "현재 상태에서는 순간이동할 수 없습니다.");
                    return;
                }

                if ((map == Map.Felucca && player.Young) || (SpellHelper.RestrictRedTravel && player.Murderer && map.Rules != MapRules.FeluccaRules))
                {
                    player.SendMessage(38, "현재 캐릭터는 해당 지역에 이동할 수 없습니다.");
                    return;
                }

                if (!SpellHelper.CheckTravel(player, TravelCheckType.RecallFrom)
                    || !SpellHelper.CheckTravel(player, map, location, TravelCheckType.RecallTo))
                    return;

                if (!map.CanFit(location, 16, true, false) || !map.CanSpawnMobile(x, y, z) || SpellHelper.CheckMulti(location, map))
                {
                    player.SendMessage(38, "목적지 좌표가 안전하지 않아 이동할 수 없습니다.");
                    return;
                }

                if (cost > 0 && !TryWithdraw(player, cost))
                {
                    player.SendMessage(38, "이동 비용 {0} 골드가 필요합니다.", cost);
                    return;
                }

                // Use the same controlled-pet transport path as ServUO Recall.
                BaseCreature.TeleportPets(player, location, map, true);
                player.MoveToWorld(location, map);
                player.Warmode = false;
                lock (_travelLock)
                    _lastTravel[player] = now;
                player.SendMessage(68, "{0}(으)로 이동했습니다. ({1} 골드)", name, cost);
                Effects.SendLocationEffect(player.Location, player.Map, 0x3728, 10, 10);
                player.PlaySound(0x1FE);
            }
            finally
            {
                lock (_travelLock)
                    _traveling.Remove(player);
            }
        }

        private static bool TryWithdraw(PlayerMobile player, int amount)
        {
            if (player.Backpack != null && player.Backpack.ConsumeTotal(typeof(Gold), amount))
                return true;

            return Banker.Withdraw(player, amount, true);
        }
    }

    internal sealed class TownDestination
    {
        public string Name { get; private set; }
        public int X { get; private set; }
        public int Y { get; private set; }

        public TownDestination(string name, int x, int y)
        {
            Name = name;
            X = x;
            Y = y;
        }
    }

    public sealed class DungeonDestination
    {
        public string Name { get; set; }
        public int Cost { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public Map Map { get; set; }
        public string Difficulty { get; set; }

        public DungeonDestination(string name, int cost, int x, int y, int z, Map map, string difficulty = "중급")
        {
            Name = name;
            Cost = cost;
            X = x;
            Y = y;
            Z = z;
            Map = map;
            Difficulty = difficulty;
        }
    }

    public sealed class DungeonTravelGump : Gump
    {
        private const int PageSize = 6;
        private readonly int _page;
        private readonly int _offset;

        public DungeonTravelGump(PlayerMobile player, int page = 0, int offset = 0) : base(30, 30)
        {
            _page = page == 1 ? 1 : 0;
            int count = _page == 0 ? DungeonTravel.TownCount : DungeonTravel.Destinations.Count;
            _offset = Math.Max(0, Math.Min(offset, Math.Max(0, (count - 1) / PageSize) * PageSize));
            AddPage(0);
            AddBackground(0, 0, 360, 366, 5054);
            AddLabel(20, 12, 1153, "순간이동");
            AddButton(20, 42, 4005, 4007, 1000, GumpButtonType.Reply, 0);
            AddLabel(55, 42, _page == 0 ? 63 : 1153, "마을");
            AddButton(180, 42, 4005, 4007, 1001, GumpButtonType.Reply, 0);
            AddLabel(215, 42, _page == 1 ? 63 : 1153, "던전");
            Map townMap = player.Map == Map.Felucca ? Map.Felucca : Map.Trammel;
            AddLabel(20, 67, 1153, _page == 0 ? "마을: 2,000 골드 / " + FacetName(townMap) : "던전 입구 이동 / 지역 및 비용 확인");
            int y = 94;
            for (int i = _offset; i < Math.Min(count, _offset + PageSize); i++)
            {
                AddButton(20, y, 4005, 4007, i + 1, GumpButtonType.Reply, 0);
                if (_page == 0)
                {
                    AddLabel(55, y, 1153, DungeonTravel.GetTownName(i));
                }
                else
                {
                    DungeonDestination d = DungeonTravel.Destinations[i];
                    AddLabel(55, y, 1153, String.Format("{0} / {1}", KoreanDungeonName(d.Name), d.Difficulty));
                    AddLabel(55, y + 19, 1153, String.Format("{0:N0} 골드 / {1}", d.Cost, FacetName(d.Map)));
                }
                y += 38;
            }
            if (_offset > 0)
            {
                AddButton(20, 331, 4014, 4016, 1002, GumpButtonType.Reply, 0);
                AddLabel(55, 331, 1153, "이전");
            }
            if (_offset + PageSize < count)
            {
                AddButton(234, 331, 4005, 4007, 1003, GumpButtonType.Reply, 0);
                AddLabel(269, 331, 1153, "다음");
            }
        }

        internal static string FacetName(Map map)
        {
            return map == Map.Felucca ? "펠루카 (PvP)" : map == Map.Trammel ? "트라멜" : map == null ? "알 수 없음" : map.Name;
        }

        internal static string KoreanDungeonName(string name)
        {
            return name.Replace("Wrong", "롱").Replace("Despise", "디스파이즈").Replace("Deceit", "디시트")
                .Replace("Covetous", "커비터스").Replace("Shame", "셰임").Replace("Destard", "데스타드");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            PlayerMobile player = sender.Mobile as PlayerMobile;
            if (player == null || player.Deleted)
                return;
            if (info.ButtonID == 1000 || info.ButtonID == 1001)
                player.SendGump(new DungeonTravelGump(player, info.ButtonID == 1001 ? 1 : 0));
            else if (info.ButtonID == 1002 || info.ButtonID == 1003)
                player.SendGump(new DungeonTravelGump(player, _page, _offset + (info.ButtonID == 1002 ? -PageSize : PageSize)));
            else if (info.ButtonID > 0)
            {
                int index = info.ButtonID - 1;
                int count = _page == 0 ? DungeonTravel.TownCount : DungeonTravel.Destinations.Count;
                if (index >= _offset && index < Math.Min(count, _offset + PageSize))
                {
                    player.CloseGump(typeof(DungeonTravelConfirmGump));
                    if (_page == 1)
                    {
                        player.CloseGump(typeof(DungeonTravelInfoGump));
                        player.SendGump(new DungeonTravelInfoGump(player, _offset, index));
                    }
                    else
                        player.SendGump(new DungeonTravelConfirmGump(player, _page, _offset, index));
                }
            }
        }
    }

    // Reference only: upstream pub57 Felucca spawn definitions, not a live-world scan.
    // The fee tier is deliberately independent from this advisory combat rating.
    internal sealed class DungeonReferenceInfo
    {
        internal readonly string Threat, Training, Monsters1, Monsters2, Stats, Taming, Loot1, Loot2, Champion;
        internal DungeonReferenceInfo(string threat, string training, string monsters1, string monsters2,
            string stats, string taming, string loot1, string loot2, string champion)
        {
            Threat = threat; Training = training; Monsters1 = monsters1; Monsters2 = monsters2;
            Stats = stats; Taming = taming; Loot1 = loot1; Loot2 = loot2; Champion = champion;
        }

        // Source revision d76bf4443cf76d081ddaf8f57c87ff33749256af.
        // Recommendations are editorial, not enforced skill requirements.
        internal static DungeonReferenceInfo Find(DungeonDestination d)
        {
            if (d == null || d.Map != Map.Felucca || String.IsNullOrEmpty(d.Name))
                return null;

            // Only match existing known entrance coordinates. A custom destination must not
            // inherit misleading reference data merely because its displayed name is similar.
            if (Matches(d, "Wrong", 2043, 238, 10))
                return new DungeonReferenceInfo("중상급 / 마법 공격 주의", "주 전투 기술 80~100 권장",
                    "주카 전사 · 주카 로드", "주카 마법사 · 골렘",
                    "주카 로드 기본 체력 241~300", "주요 표본 조련 대상 없음",
                    "아케인 보석 · 일반 전리품", "임뷰잉: 분해 가능한 장비 별도 확인",
                    "챔피언 설정 확인되지 않음");
            if (Matches(d, "Despise", 1293, 1080, 0))
                return new DungeonReferenceInfo("초급~중급 / 깊은 층 주의", "주 전투 기술 50~80 권장",
                    "리자드맨 · 에틴 · 트롤", "대지 정령 · 오우거 로드",
                    "리자드맨 58~72 / 에틴 82~99 HP", "주요 표본 조련 대상 없음",
                    "가시 원피(리자드맨) · 광석", "보석 · 일반 전리품",
                    "챔피언: 해충 군단 / 보상 조건부");
            if (Matches(d, "Deceit", 4111, 432, 5))
                return new DungeonReferenceInfo("중급~상급 / 언데드·마법", "주 전투 기술 70~100 권장",
                    "스켈레톤 · 구울 · 좀비", "레이스 · 리치 · 리치 로드",
                    "구울 46~60 / 리치 103~120 HP", "주요 표본 조련 대상 없음",
                    "무기 · 주문 스크롤", "임뷰잉: 분해 가능한 장비 별도 확인",
                    "챔피언: 불경한 공포 / 보상 조건부");
            if (Matches(d, "Covetous", 2499, 919, 0))
                return new DungeonReferenceInfo("중급~상급 / 거미·언데드", "주 전투 기술 70~100 권장",
                    "게이저 · 스켈레톤 · 미라", "거대 거미 · 드레드 스파이더",
                    "게이저 기본 체력 58~75", "조련: 거대 거미 59.1 / 드레드 96.0",
                    "거미줄 · 나이트셰이드 · 물약", "임뷰잉: 분해 가능한 장비 별도 확인",
                    "챔피언 설정 확인되지 않음");
            if (Matches(d, "Shame", 514, 1564, 0))
                return new DungeonReferenceInfo("초급~최상급 / 층별 편차 큼", "입구 60~80 / 심층 100 이상 권장",
                    "대지 · 불 · 물 · 공기 정령", "독·피 정령 · 크라켄 · 전갈",
                    "대지 76~93 / 독 256~309 HP", "조련: 전갈 47.1",
                    "광석 · 보석 · 마법 시약", "임뷰잉: 분해 가능한 장비 별도 확인",
                    "챔피언 설정 확인되지 않음");
            if (Matches(d, "Destard", 1176, 2639, 0))
                return new DungeonReferenceInfo("최상급 / 용의 숨결 주의", "주 전투 기술 100~120 권장",
                    "드레이크 · 와이번 · 드래곤", "그레이터 드래곤 · 에이션트 웜",
                    "드래곤 478~495 / 상급 용 1000~2000",
                    "조련: 드레이크 84.3 / 드래곤 93.9",
                    "드레이크 뿔 원피 / 용 미늘 원피", "상급 용 조련 104.7 / 비늘 · 보석",
                    "챔피언: 냉혈 / 보상 조건부");
            return null;
        }

        private static bool Matches(DungeonDestination d, string name, int x, int y, int z)
        {
            return d.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 &&
                d.X == x && d.Y == y && d.Z == z;
        }
    }

    internal sealed class DungeonTravelInfoGump : Gump
    {
        private readonly PlayerMobile _player;
        private readonly int _offset, _index, _x, _y, _z, _cost;
        private readonly string _name;
        private readonly Map _map, _sourceMap;

        public DungeonTravelInfoGump(PlayerMobile player, int offset, int index) : base(30, 30)
        {
            _player = player; _offset = offset; _index = index; _sourceMap = player.Map;
            DungeonDestination d = DungeonTravel.Destinations[index];
            _name = d.Name; _x = d.X; _y = d.Y; _z = d.Z; _map = d.Map; _cost = d.Cost;
            DungeonReferenceInfo reference = DungeonReferenceInfo.Find(d);
            AddPage(0);
            AddBackground(0, 0, 380, 414, 5054);
            AddLabel(18, 12, 1153, DungeonTravelGump.KoreanDungeonName(d.Name));
            AddLabel(18, 36, 1153, String.Format("요금 등급: {0} / {1:N0} 골드", d.Difficulty, d.Cost));
            AddLabel(18, 59, 1153, DungeonTravelGump.FacetName(d.Map));
            if (reference != null)
            {
                AddLabel(18, 84, 63, "원본 펠루카 기준 (실제 스폰 미검증)");
                AddLabel(18, 107, 1153, "위험도: " + reference.Threat);
                AddLabel(18, 130, 1153, reference.Training);
                AddLabel(18, 153, 1153, reference.Monsters1);
                AddLabel(18, 176, 1153, reference.Monsters2);
                AddLabel(18, 199, 1153, reference.Stats);
                AddLabel(18, 222, 1153, reference.Taming);
                AddLabel(18, 245, 1153, reference.Loot1);
                AddLabel(18, 268, 1153, reference.Loot2);
                AddLabel(18, 291, 1153, reference.Champion);
                AddLabel(18, 314, 1153, reference.Champion.StartsWith("챔피언:") ? "파워스크롤·아티팩트: 챔피언 조건부" : "파워스크롤·아티팩트: 미확인");
            }
            else
            {
                AddLabel(18, 90, 1153, "사용자 지정 목적지 또는 다른 지역입니다.");
                AddLabel(18, 114, 1153, "현재 위치의 몬스터 정보는 미확인입니다.");
            }
            AddLabel(18, 337, 1153, "권장 숙련도는 참고값 / 드랍 보장 없음");
            AddButton(18, 370, 4005, 4007, 1, GumpButtonType.Reply, 0);
            AddLabel(53, 370, 1153, "이동 확인");
            AddButton(220, 370, 4017, 4019, 2, GumpButtonType.Reply, 0);
            AddLabel(255, 370, 1153, "목록");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted)
                return;
            if (info.ButtonID == 2)
            {
                _player.SendGump(new DungeonTravelGump(_player, 1, _offset));
                return;
            }
            if (info.ButtonID != 1 || _index < 0 || _index >= DungeonTravel.Destinations.Count)
                return;
            DungeonDestination d = DungeonTravel.Destinations[_index];
            if (_player.Map != _sourceMap || d.Name != _name || d.X != _x || d.Y != _y ||
                d.Z != _z || d.Map != _map || d.Cost != _cost)
            {
                _player.SendMessage(38, "목적지 정보가 변경되었습니다. 다시 선택해 주세요.");
                _player.SendGump(new DungeonTravelGump(_player, 1, _offset));
                return;
            }
            _player.CloseGump(typeof(DungeonTravelConfirmGump));
            _player.SendGump(new DungeonTravelConfirmGump(_player, 1, _offset, _index));
        }
    }

    internal sealed class DungeonTravelConfirmGump : Gump
    {
        private readonly PlayerMobile _player;
        private readonly int _page, _offset, _index;
        private readonly string _name;
        private readonly int _cost, _x, _y, _z;
        private readonly Map _map;
        private readonly Map _sourceMap;
        private readonly DateTime _expiresAt;

        public DungeonTravelConfirmGump(PlayerMobile player, int page, int offset, int index) : base(40, 45)
        {
            _player = player;
            _page = page;
            _offset = offset;
            _index = index;
            _sourceMap = player.Map;
            _expiresAt = DateTime.UtcNow.AddSeconds(30);
            if (page == 0)
            {
                _name = DungeonTravel.GetTownName(index);
                _cost = 2000;
                _map = player.Map == Map.Felucca ? Map.Felucca : Map.Trammel;
            }
            else
            {
                DungeonDestination d = DungeonTravel.Destinations[index];
                _name = d.Name;
                _cost = d.Cost;
                _x = d.X; _y = d.Y; _z = d.Z; _map = d.Map;
            }

            AddPage(0);
            AddBackground(0, 0, 340, 205, 5054);
            AddLabel(20, 15, 1153, "순간이동 확인");
            AddLabel(20, 45, 1153, DungeonTravelGump.KoreanDungeonName(_name));
            AddLabel(20, 70, 1153, DungeonTravelGump.FacetName(_map));
            AddLabel(20, 95, 1153, String.Format("비용: {0:N0} 골드", _cost));
            if (_map == Map.Felucca)
                AddLabel(20, 120, 38, "다른 플레이어에게 공격받을 수 있습니다.");
            AddButton(20, 155, 4005, 4007, 1, GumpButtonType.Reply, 0);
            AddLabel(55, 155, 1153, "이동");
            AddButton(170, 155, 4017, 4019, 2, GumpButtonType.Reply, 0);
            AddLabel(205, 155, 1153, "취소");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted)
                return;
            if (info.ButtonID == 2)
            {
                _player.SendGump(new DungeonTravelGump(_player, _page, _offset));
                return;
            }
            if (info.ButtonID != 1)
                return;
            if (_player.Map != _sourceMap || DateTime.UtcNow > _expiresAt)
            {
                _player.SendMessage(38, "이동 확인 시간이 지났거나 지역이 바뀌었습니다. 다시 선택해 주세요.");
                _player.SendGump(new DungeonTravelGump(_player, _page, _offset));
                return;
            }
            if (_page == 0)
            {
                DungeonTravel.TryTravelTown(_player, _index);
                return;
            }
            if (_index < 0 || _index >= DungeonTravel.Destinations.Count)
                return;
            DungeonDestination d = DungeonTravel.Destinations[_index];
            if (d.Name != _name || d.Cost != _cost || d.X != _x || d.Y != _y || d.Z != _z || d.Map != _map)
            {
                _player.SendMessage(38, "목적지가 변경되었습니다. 다시 선택해 주세요.");
                _player.SendGump(new DungeonTravelGump(_player, _page, _offset));
                return;
            }
            DungeonTravel.TryTravel(_player, _index);
        }
    }

    public sealed class DungeonTravelAdminGump : Gump
    {
        private const int RowHeight = 34;

        public DungeonTravelAdminGump(PlayerMobile player) : base(20, 20)
        {
            AddPage(0);
            int height = 110 + DungeonTravel.Destinations.Count * RowHeight;
            AddBackground(0, 0, 760, height, 5054);
            AddLabel(20, 15, 1153, "던전 이동 관리자 설정");
            AddLabel(20, 40, 1153, "이름 / 고정 비용·난이도 / X / Y / Z / 맵(0=Felucca, 1=Trammel)");

            int y = 70;
            for (int i = 0; i < DungeonTravel.Destinations.Count; ++i)
            {
                DungeonDestination d = DungeonTravel.Destinations[i];
                AddLabel(10, y + 4, 1153, (i + 1).ToString());
                AddTextEntry(35, y, 180, 24, 0, 100 + i, d.Name);
                AddLabel(225, y + 4, 1153, String.Format("{0:N0} 골드 ({1})", d.Cost, d.Difficulty));
                AddTextEntry(380, y, 60, 24, 0, 300 + i, d.X.ToString());
                AddTextEntry(445, y, 60, 24, 0, 400 + i, d.Y.ToString());
                AddTextEntry(510, y, 60, 24, 0, 500 + i, d.Z.ToString());
                AddTextEntry(575, y, 55, 24, 0, 600 + i, d.Map == Map.Trammel ? "1" : "0");
                y += RowHeight;
            }

            AddButton(20, y + 8, 4005, 4007, 1, GumpButtonType.Reply, 0);
            AddLabel(55, y + 8, 1153, "저장");
            AddButton(130, y + 8, 4017, 4019, 0, GumpButtonType.Reply, 0);
            AddLabel(165, y + 8, 1153, "닫기");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (info.ButtonID != 1 || !(sender.Mobile is PlayerMobile player) || player.AccessLevel < AccessLevel.Administrator)
                return;

            IList<DungeonDestination> destinations = DungeonTravel.Destinations;
            var proposed = new List<DungeonDestination>(destinations.Count);
            for (int i = 0; i < destinations.Count; ++i)
            {
                string name = GetText(info, 100 + i, destinations[i].Name);
                int x = GetInt(info, 300 + i, destinations[i].X);
                int y = GetInt(info, 400 + i, destinations[i].Y);
                int z = GetInt(info, 500 + i, destinations[i].Z);
                int map = GetInt(info, 600 + i, destinations[i].Map == Map.Trammel ? 1 : 0);

                Map targetMap = map == 1 ? Map.Trammel : Map.Felucca;
                if (String.IsNullOrWhiteSpace(name) || map < 0 || map > 1 || x < 0 || y < 0
                    || x >= targetMap.Width || y >= targetMap.Height || z < -128 || z > 127
                    || !targetMap.CanFit(new Point3D(x, y, z), 16, true, false))
                {
                    player.SendMessage(38, "잘못된 던전 설정이 있어 저장하지 않았습니다.");
                    player.SendGump(new DungeonTravelAdminGump(player));
                    return;
                }

                proposed.Add(new DungeonDestination(name.Trim(), destinations[i].Cost, x, y, z, targetMap, destinations[i].Difficulty));
            }

            // Apply only after every destination has passed validation.
            for (int i = 0; i < proposed.Count; i++)
                destinations[i] = proposed[i];

            DungeonTravel.Save();
            player.SendMessage(68, "던전 이동 설정을 저장했습니다.");
            player.SendGump(new DungeonTravelAdminGump(player));
        }

        private static string GetText(RelayInfo info, int id, string fallback)
        {
            TextRelay relay = info.GetTextEntry(id);
            return relay == null || String.IsNullOrWhiteSpace(relay.Text) ? fallback : relay.Text;
        }

        private static int GetInt(RelayInfo info, int id, int fallback)
        {
            int value;
            return Int32.TryParse(GetText(info, id, fallback.ToString()), out value) ? value : Int32.MinValue;
        }
    }
}
