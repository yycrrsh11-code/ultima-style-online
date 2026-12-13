using System;
using System.Collections.Generic;
using System.IO;
using Server.Commands;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;

namespace Server.Custom
{
    // Player-facing paid dungeon travel. Destinations are intentionally data-driven
    // and persisted in Saves/Misc so operators can change them without recompiling.
    public static class DungeonTravel
    {
        private const string FilePath = "Saves/Misc/DungeonTravel.bin";
        private static List<DungeonDestination> _destinations;

        public static IList<DungeonDestination> Destinations
        {
            get
            {
                EnsureDefaults();
                return _destinations;
            }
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
                new DungeonDestination("Despise 입구", 500, 1293, 1080, 0, Map.Felucca),
                new DungeonDestination("Destard 입구", 500, 1176, 2639, 0, Map.Felucca),
                new DungeonDestination("Deceit 입구", 500, 4111, 432, 5, Map.Felucca),
                new DungeonDestination("Covetous 입구", 500, 2499, 919, 0, Map.Felucca),
                new DungeonDestination("Shame 입구", 500, 514, 1564, 0, Map.Felucca),
                new DungeonDestination("Wrong 입구", 500, 2043, 238, 10, Map.Felucca)
            };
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
                        int cost = reader.ReadInt();
                        int x = reader.ReadInt();
                        int y = reader.ReadInt();
                        int z = reader.ReadInt();
                        Map map = reader.ReadInt() == 1 ? Map.Trammel : Map.Felucca;

                        if (!String.IsNullOrWhiteSpace(name) && cost >= 0)
                            loaded.Add(new DungeonDestination(name, cost, x, y, z, map));
                    }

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
            if (player == null || player.Deleted || player.NetState == null)
                return;

            EnsureDefaults();
            if (index < 0 || index >= _destinations.Count)
                return;

            DungeonDestination destination = _destinations[index];
            if (destination.Cost > 0 && !TryWithdraw(player, destination.Cost))
            {
                player.SendMessage(38, "던전 이동 비용 {0} 골드가 필요합니다.", destination.Cost);
                return;
            }

            Map map = destination.Map == null || destination.Map == Map.Internal ? Map.Felucca : destination.Map;
            player.MoveToWorld(new Point3D(destination.X, destination.Y, destination.Z), map);
            player.SendMessage(68, "{0}(으)로 이동했습니다.", destination.Name);
            Effects.SendLocationEffect(player.Location, player.Map, 0x3728, 10, 10);
            player.PlaySound(0x1FE);
        }

        private static bool TryWithdraw(PlayerMobile player, int amount)
        {
            if (player.Backpack != null && player.Backpack.ConsumeTotal(typeof(Gold), amount))
                return true;

            return Banker.Withdraw(player, amount, true);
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

        public DungeonDestination(string name, int cost, int x, int y, int z, Map map)
        {
            Name = name;
            Cost = cost;
            X = x;
            Y = y;
            Z = z;
            Map = map;
        }
    }

    public sealed class DungeonTravelGump : Gump
    {
        public DungeonTravelGump(PlayerMobile player) : base(60, 50)
        {
            AddPage(0);
            AddBackground(0, 0, 420, 90 + DungeonTravel.Destinations.Count * 28, 5054);
            AddLabel(25, 18, 1153, "사냥터·던전 이동");
            AddLabel(25, 42, 1153, "버튼을 누르면 골드를 지불하고 입구로 이동합니다.");

            int y = 72;
            for (int i = 0; i < DungeonTravel.Destinations.Count; ++i)
            {
                DungeonDestination destination = DungeonTravel.Destinations[i];
                AddButton(25, y, 4005, 4007, i + 1, GumpButtonType.Reply, 0);
                AddLabel(60, y, 1153, String.Format("{0} - {1} 골드", destination.Name, destination.Cost));
                y += 28;
            }
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (info.ButtonID >= 1 && info.ButtonID <= DungeonTravel.Destinations.Count)
                DungeonTravel.TryTravel(sender.Mobile as PlayerMobile, info.ButtonID - 1);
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
            AddLabel(20, 40, 1153, "이름 / 비용 / X / Y / Z / 맵(0=Felucca, 1=Trammel)");

            int y = 70;
            for (int i = 0; i < DungeonTravel.Destinations.Count; ++i)
            {
                DungeonDestination d = DungeonTravel.Destinations[i];
                AddLabel(10, y + 4, 1153, (i + 1).ToString());
                AddTextEntry(35, y, 220, 24, 0, 100 + i, d.Name);
                AddTextEntry(260, y, 70, 24, 0, 200 + i, d.Cost.ToString());
                AddTextEntry(340, y, 70, 24, 0, 300 + i, d.X.ToString());
                AddTextEntry(420, y, 70, 24, 0, 400 + i, d.Y.ToString());
                AddTextEntry(500, y, 70, 24, 0, 500 + i, d.Z.ToString());
                AddTextEntry(580, y, 70, 24, 0, 600 + i, d.Map == Map.Trammel ? "1" : "0");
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
            for (int i = 0; i < destinations.Count; ++i)
            {
                string name = GetText(info, 100 + i, destinations[i].Name);
                int cost = GetInt(info, 200 + i, destinations[i].Cost);
                int x = GetInt(info, 300 + i, destinations[i].X);
                int y = GetInt(info, 400 + i, destinations[i].Y);
                int z = GetInt(info, 500 + i, destinations[i].Z);
                int map = GetInt(info, 600 + i, destinations[i].Map == Map.Trammel ? 1 : 0);

                if (String.IsNullOrWhiteSpace(name) || cost < 0 || map < 0 || map > 1)
                {
                    player.SendMessage(38, "잘못된 던전 설정이 있어 저장하지 않았습니다.");
                    player.SendGump(new DungeonTravelAdminGump(player));
                    return;
                }

                destinations[i].Name = name.Trim();
                destinations[i].Cost = cost;
                destinations[i].X = x;
                destinations[i].Y = y;
                destinations[i].Z = z;
                destinations[i].Map = map == 1 ? Map.Trammel : Map.Felucca;
            }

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
