using System;
using System.Collections.Generic;
using Server.Commands;
using Server.Gumps;
using Server.Items;
using Server.Multis;
using Server.Mobiles;
using Server.Network;

namespace Server.Custom
{
    public static class BeginnerServices
    {
        internal static readonly Point3D BritainInn = new Point3D(1602, 1591, 20);
        // Original pub57 Data/teleporters.csv:
        // 3508,2777,26,Trammel,5912,355,0,Trammel,True
        internal static readonly Point3D MineEntry = new Point3D(5912, 355, 0);

        public static void Initialize()
        {
            CommandSystem.Register("BeginnerMine", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile player) OpenTravel(player);
            });
            Timer.DelayCall(TimeSpan.FromSeconds(10), EnsureNpcs);
            Timer.DelayCall(TimeSpan.FromSeconds(20), BritainOutskirtsSpawns.Ensure);
        }

        private static void EnsureNpcs()
        {
            bool vendor = false, trainer = false;
            foreach (Mobile m in World.Mobiles.Values)
            {
                if (m.Deleted) continue;
                if (m is BeginnerEquipmentVendor) vendor = true;
                if (m is BeginnerSkillTrainer) trainer = true;
            }
            // Use validated nearby tiles rather than placing NPCs in walls.
            // No duplicate spawn on restart; NPCs are saved by normal world persistence.
            if (!vendor) Place(new BeginnerEquipmentVendor(), 1);
            if (!trainer) Place(new BeginnerSkillTrainer(), -1);

            // Native NPCs retain their normal buying, selling, training, stable,
            // banking and resurrection rules. Do not move existing world NPCs.
            EnsureService<Banker>("은행원", () => new Banker());
            EnsureService<Mage>("마법·시약 상인", () => new Mage());
            EnsureService<Healer>("치료사", () => new Healer());
            EnsureService<AnimalTrainer>("동물 조련·마구간", () => new AnimalTrainer());
            EnsureService<Alchemist>("연금술·물약 상인", () => new Alchemist());
            EnsureService<Bard>("악기 상인", () => new Bard());
            EnsureService<Blacksmith>("대장장이", () => new Blacksmith());
            EnsureService<Provisioner>("잡화 상인", () => new Provisioner());
            EnsureService<Tinker>("공구 상인", () => new Tinker());
            EnsureSoulForge();
        }

        // A real native one-tile soulforge (item 17607), recognized by the
        // original Imbuing.CheckSoulForge. No private-house or royal bonus.
        private static void EnsureSoulForge()
        {
            Map map = Map.Trammel;
            foreach (Item item in World.Items.Values)
            {
                if (item.Deleted || item.Parent != null || item.Map != map
                    || InnDistance(item.X, item.Y) > 16 || Math.Abs(item.Z - BritainInn.Z) > 5)
                    continue;
                int id = item.ItemID;
                if ((id >= 0x4263 && id <= 0x4272) || (id >= 0x4277 && id <= 0x4286)
                    || (id >= 17607 && id <= 17610))
                {
                    Console.WriteLine("BeginnerServices: existing soulforge at {0}.", item.Location);
                    return;
                }
            }

            // A public fixed station must not block the inn entrance or occupy
            // private housing. Check doors, surface, mobiles and adjacent access.
            for (int radius = 4; radius <= 16; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                        int x = BritainInn.X + dx, y = BritainInn.Y + dy;
                        int ground = map.GetAverageZ(x, y);
                        foreach (int z in new[] { BritainInn.Z, ground })
                        {
                            if (Math.Abs(z - BritainInn.Z) > 5) continue;
                            var loc = new Point3D(x, y, z);
                            if (!map.CanFit(loc, 20, true, true)
                                || !Region.Find(loc, map).IsPartOf<Server.Regions.GuardedRegion>()
                                || BaseHouse.FindHouseAt(loc, map, 20) != null
                                || !map.LineOfSight(BritainInn, loc)) continue;
                            bool doorNearby = false;
                            var nearby = map.GetItemsInRange(loc, 2);
                            try
                            {
                                foreach (Item item in nearby)
                                    if (item is BaseDoor && Math.Abs(item.Z - z) <= 20)
                                    {
                                        doorNearby = true;
                                        break;
                                    }
                            }
                            finally { nearby.Free(); }
                            if (doorNearby) continue;
                            int clear = 0;
                            if (map.CanSpawnMobile(x - 1, y, z)) clear++;
                            if (map.CanSpawnMobile(x + 1, y, z)) clear++;
                            if (map.CanSpawnMobile(x, y - 1, z)) clear++;
                            if (map.CanSpawnMobile(x, y + 1, z)) clear++;
                            if (clear < 3) continue;

                            MiniSoulForge forge = null;
                            try
                            {
                                forge = new MiniSoulForge();
                                forge.Name = "브리튼 공용 소울포지";
                                forge.Movable = false;
                                foreach (AddonComponent component in forge.Components)
                                {
                                    component.Name = "공용 소울포지";
                                    component.Movable = false;
                                }
                                forge.MoveToWorld(loc, map);
                                Console.WriteLine("BeginnerServices: public soulforge placed at {0}.", loc);
                                return;
                            }
                            catch (Exception ex)
                            {
                                if (forge != null && !forge.Deleted) forge.Delete();
                                Console.WriteLine("BeginnerServices: soulforge placement failed: {0}", ex.Message);
                                return;
                            }
                        }
                    }
                }
            }
            Console.WriteLine("BeginnerServices: no safe nearby tile for public soulforge; skipped.");
        }

        private static int InnDistance(int x, int y)
        {
            return Math.Max(Math.Abs(x - BritainInn.X), Math.Abs(y - BritainInn.Y));
        }

        private static void EnsureService<T>(string label, Func<T> factory) where T : BaseCreature
        {
            Map map = Map.Trammel;
            var occupied = new List<Point3D>();
            foreach (Mobile mobile in World.Mobiles.Values)
            {
                if (mobile.Deleted) continue;
                if (mobile is T service && !service.Controlled && !service.Summoned
                    && mobile.Map == map && (InnDistance(mobile.X, mobile.Y) <= 12
                        || (mobile.Name == label && InnDistance(service.Home.X, service.Home.Y) <= 12)))
                    return;
                if (mobile.Map == map && InnDistance(mobile.X, mobile.Y) <= 15)
                    occupied.Add(mobile.Location);
            }

            // Prefer a nearby walkable guarded tile with clear surrounding space.
            // Keep the actual starting tile and its immediate exits clear.
            for (int radius = 4; radius <= 12; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                        int x = BritainInn.X + dx, y = BritainInn.Y + dy;
                        // Land height may differ from the inn's static floor.
                        // Test the actual starting floor first, then nearby land.
                        int z = BritainInn.Z;
                        var loc = new Point3D(x, y, z);
                        if (!map.CanSpawnMobile(loc) || !map.CanFit(loc, 16, true, true))
                        {
                            z = map.GetAverageZ(x, y);
                            if (Math.Abs(z - BritainInn.Z) > 5) continue;
                            loc = new Point3D(x, y, z);
                            if (!map.CanSpawnMobile(loc) || !map.CanFit(loc, 16, true, true)) continue;
                        }
                        if (!Region.Find(loc, map).IsPartOf<Server.Regions.GuardedRegion>()) continue;
                        if (!map.LineOfSight(BritainInn, loc)) continue;
                        bool near = false;
                        foreach (Point3D other in occupied)
                        {
                            if (Math.Max(Math.Abs(x - other.X), Math.Abs(y - other.Y)) < 3)
                            {
                                near = true;
                                break;
                            }
                        }
                        if (near) continue;
                        int clear = 0;
                        if (map.CanSpawnMobile(x - 1, y, z)) clear++;
                        if (map.CanSpawnMobile(x + 1, y, z)) clear++;
                        if (map.CanSpawnMobile(x, y - 1, z)) clear++;
                        if (map.CanSpawnMobile(x, y + 1, z)) clear++;
                        if (clear < 3) continue;

                        T npc = null;
                        try
                        {
                            npc = factory();
                            npc.Name = label;
                            npc.Home = loc;
                            npc.RangeHome = 1;
                            npc.MoveToWorld(loc, map);
                            Console.WriteLine("BeginnerServices: placed {0} at {1}.", label, loc);
                            return;
                        }
                        catch (Exception ex)
                        {
                            if (npc != null && !npc.Deleted) npc.Delete();
                            Console.WriteLine("BeginnerServices: failed to place {0}: {1}", label, ex.Message);
                            return;
                        }
                    }
                }
            }
            Console.WriteLine("BeginnerServices: no safe nearby tile for {0}; skipped.", label);
        }

        private static void Place(BaseCreature npc, int side)
        {
            Map map = Map.Trammel;
            for (int distance = 1; distance <= 5; distance++)
            {
                for (int dy = -distance; dy <= distance; dy++)
                {
                    int x = BritainInn.X + distance * side, y = BritainInn.Y + dy;
                    int z = BritainInn.Z;
                    if (!map.CanSpawnMobile(x, y, z)) continue;
                    Point3D loc = new Point3D(x, y, z);
                    npc.Home = loc;
                    npc.RangeHome = 1;
                    npc.MoveToWorld(loc, map);
                    return;
                }
            }
            Console.WriteLine("BeginnerServices: no usable Britain tile for {0}; NPC not placed.", npc.GetType().Name);
            npc.Delete();
        }

        internal static bool CanUseRoute(PlayerMobile player, bool returning)
        {
            if (player == null || player.Deleted || player.NetState == null || player.Map != Map.Trammel)
                return false;
            return player.InRange(returning ? MineEntry : BritainInn, returning ? 6 : 12);
        }

        public static void OpenTravel(PlayerMobile player)
        {
            if (player == null || player.Deleted || player.NetState == null) return;
            player.CloseGump(typeof(BeginnerMineGump));
            player.SendGump(new BeginnerMineGump(player));
        }
    }


    // Native persistent spawners: one per slot, bounded population, normal loot/taming.
    // Only our own tagged spawners are managed; existing world spawns are untouched.
    internal static class BritainOutskirtsSpawns
    {
        private const string Prefix = "Britain beginner outskirts v1/";
        private static readonly string[][] Creatures =
        {
            new[] { "Rabbit", "Rabbit", "Chicken", "Chicken", "Hind", "Hind",
                "Dog", "Dog", "Cat", "Cat", "Chicken", "Chicken" },
            new[] { "Boar", "Boar", "TimberWolf", "TimberWolf", "BlackBear", "Hind" },
            new[] { "Mongbat", "Mongbat", "Mongbat", "Ratman", "Ratman", "TimberWolf" },
            new[] { "Orc", "Orc", "Ettin", "Ratman", "Mongbat", "BlackBear" }
        };
        // North of Britain's guarded rectangles, with progressively more distant camps.
        // Candidate tiles are checked against the actual map and region at runtime.
        private static readonly Point2D[] Centers =
        {
            new Point2D(1578, 1460), new Point2D(1640, 1448),
            new Point2D(1440, 1448), new Point2D(1370, 1390)
        };

        internal static void Ensure()
        {
            Map map = Map.Trammel;
            var existing = new HashSet<string>(StringComparer.Ordinal);
            var occupied = new List<Point3D>();
            foreach (Item item in World.Items.Values)
            {
                if (item.Deleted || item.Map != map || !(item is Spawner)) continue;
                if (item.Name != null && item.Name.StartsWith(Prefix, StringComparison.Ordinal))
                    existing.Add(item.Name);
                // Respect nearby existing native spawners as well as our own.
                if (item.X >= 1300 && item.X <= 1700 && item.Y >= 1330 && item.Y <= 1500)
                    occupied.Add(item.Location);
            }

            int created = 0, skipped = 0;
            for (int zone = 0; zone < Centers.Length; zone++)
            {
                for (int slot = 0; slot < Creatures[zone].Length; slot++)
                {
                    string key = Prefix + zone + "/" + slot;
                    if (existing.Contains(key)) continue;
                    Point3D location;
                    if (!TryFindTile(map, Centers[zone], occupied, out location))
                    {
                        skipped++;
                        Console.WriteLine("BritainOutskirtsSpawns: no safe tile for {0}.", key);
                        continue;
                    }
                    Spawner spawner = null;
                    try
                    {
                        // One creature per spawner; replacement 1-2 minutes after loss.
                        // Fixed spawn tile prevents random spawn into town or blocked terrain.
                        spawner = new Spawner(1, 1, 2, 0, 0, Creatures[zone][slot]);
                        spawner.Name = key;
                        spawner.HomeRange = 0;
                        spawner.SpawnRange = 0;
                        spawner.WalkingRange = 6;
                        spawner.MoveToWorld(location, map);
                        spawner.Spawn();
                        occupied.Add(location);
                        existing.Add(key);
                        created++;
                    }
                    catch (Exception ex)
                    {
                        if (spawner != null && !spawner.Deleted) spawner.Delete();
                        skipped++;
                        Console.WriteLine("BritainOutskirtsSpawns: {0}: {1}", key, ex.Message);
                    }
                }
            }
            Console.WriteLine("BritainOutskirtsSpawns: existing+created={0}, created={1}, skipped={2}, target=30.",
                existing.Count, created, skipped);
        }

        private static bool TryFindTile(Map map, Point2D center, List<Point3D> occupied, out Point3D result)
        {
            // Prefer the center; spread each slot by at least six tiles.
            for (int radius = 0; radius <= 16; radius += 2)
            {
                for (int dx = -radius; dx <= radius; dx += 2)
                {
                    for (int dy = -radius; dy <= radius; dy += 2)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                        int x = center.X + dx, y = center.Y + dy;
                        int z = map.GetAverageZ(x, y);
                        if (!map.CanSpawnMobile(x, y, z) || !OutsideGuardBuffer(map, x, y)) continue;
                        bool near = false;
                        foreach (Point3D p in occupied)
                        {
                            if (Math.Max(Math.Abs(x - p.X), Math.Abs(y - p.Y)) < 6)
                            {
                                near = true;
                                break;
                            }
                        }
                        if (near) continue;
                        result = new Point3D(x, y, z);
                        return true;
                    }
                }
            }
            result = Point3D.Zero;
            return false;
        }

        private static bool OutsideGuardBuffer(Map map, int x, int y)
        {
            // Sample a 24-tile buffer around every candidate. Guarded regions,
            // including nested town regions, are excluded conservatively.
            for (int dx = -24; dx <= 24; dx += 8)
            {
                for (int dy = -24; dy <= 24; dy += 8)
                {
                    int px = x + dx, py = y + dy;
                    var region = Region.Find(new Point3D(px, py, map.GetAverageZ(px, py)), map);
                    if (region.IsPartOf<Server.Regions.GuardedRegion>()) return false;
                }
            }
            return true;
        }
    }

    internal sealed class BeginnerMineGump : Gump
    {
        private readonly PlayerMobile _owner;
        private readonly DateTime _expires;
        public BeginnerMineGump(PlayerMobile player) : base(25, 25)
        {
            _owner = player;
            _expires = DateTime.UtcNow.AddSeconds(30);
            AddPage(0);
            AddBackground(0, 0, 370, 270, 5054);
            AddLabel(18, 15, 1153, "입문 던전 - 헤이븐 광산 (트라멜)");
            AddHtml(18, 45, 334, 130, "<BASEFONT COLOR=#FFFFFF>원본 입문 광산입니다.<BR>주력 전투 기술 60~80 권장(참고값).<BR>대지 정령부터 연습하세요. 깊은 곳의 오우거 로드는 강합니다.<BR>브리튼 여관과 광산 입구 근처에서만 무료 이동이 가능합니다.</BASEFONT>", false, true);
            if (BeginnerServices.CanUseRoute(player, false))
            {
                AddButton(18, 188, 4005, 4007, 1, GumpButtonType.Reply, 0);
                AddLabel(53, 188, 1153, "광산 입구 이동 (무료)");
            }
            if (BeginnerServices.CanUseRoute(player, true))
            {
                AddButton(18, 188, 4005, 4007, 2, GumpButtonType.Reply, 0);
                AddLabel(53, 188, 1153, "브리튼 여관 복귀 (무료)");
            }
            AddButton(18, 230, 4017, 4019, 0, GumpButtonType.Reply, 0);
            AddLabel(53, 230, 1153, "닫기");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || DateTime.UtcNow > _expires) return;
            if (info.ButtonID == 1 || info.ButtonID == 2)
                DungeonTravel.TryBeginnerMine(_owner, info.ButtonID == 2);
        }
    }
}

namespace Server.Mobiles
{
    public sealed class BeginnerEquipmentVendor : BaseVendor
    {
        private readonly List<SBInfo> _stock = new List<SBInfo>();
        protected override List<SBInfo> SBInfos { get { return _stock; } }
        public override bool ForceStayHome { get { return true; } }

        [Constructable]
        public BeginnerEquipmentVendor() : base("초보자 장비 상인")
        {
            Name = "초보자 장비 상인";
        }

        public BeginnerEquipmentVendor(Serial serial) : base(serial) { }

        public override void InitSBInfo()
        {
            // Existing price tables and normal vendor stock/payment/sell rules.
            _stock.Add(new SBSwordWeapon());
            _stock.Add(new SBKnifeWeapon());
            _stock.Add(new SBMaceWeapon());
            _stock.Add(new SBSpearForkWeapon());
            _stock.Add(new SBRangedWeapon());
            _stock.Add(new SBStavesWeapon());
            _stock.Add(new SBLeatherArmor());
            _stock.Add(new SBProvisioner());
        }

        public override void Serialize(GenericWriter writer) { base.Serialize(writer); writer.Write(0); }
        public override void Deserialize(GenericReader reader) { base.Deserialize(reader); reader.ReadInt(); }
    }

    public sealed class BeginnerSkillTrainer : BaseVendor
    {
        private readonly List<SBInfo> _stock = new List<SBInfo>();
        protected override List<SBInfo> SBInfos { get { return _stock; } }
        public override bool IsActiveVendor { get { return false; } }
        public override bool ForceStayHome { get { return true; } }

        [Constructable]
        public BeginnerSkillTrainer() : base("초보자 기술 교관")
        {
            Name = "초보자 기술 교관";
            SkillName[] skills = {
                SkillName.Swords, SkillName.Fencing, SkillName.Macing, SkillName.Archery,
                SkillName.Tactics, SkillName.Anatomy, SkillName.Healing, SkillName.Parry,
                SkillName.Magery, SkillName.EvalInt, SkillName.Meditation, SkillName.MagicResist,
                SkillName.AnimalTaming, SkillName.AnimalLore, SkillName.Veterinary,
                SkillName.Musicianship, SkillName.Discordance, SkillName.Peacemaking, SkillName.Provocation,
                SkillName.Mining, SkillName.Lumberjacking, SkillName.Fishing,
                SkillName.Blacksmith, SkillName.Tailoring, SkillName.Carpentry
            };
            // Native NPC training enforces cost, skill cap, locks and max teachable value.
            foreach (SkillName skill in skills) SetSkill(skill, 90.0);
        }
        public BeginnerSkillTrainer(Serial serial) : base(serial) { }
        public override void InitSBInfo() { }
        public override void Serialize(GenericWriter writer) { base.Serialize(writer); writer.Write(0); }
        public override void Deserialize(GenericReader reader) { base.Deserialize(reader); reader.ReadInt(); }
    }
}
