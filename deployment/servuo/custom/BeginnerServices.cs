using System;
using System.IO;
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
        // Player-requested public service cluster; keep beginner trainer/vendor and travel at the inn.
        private static readonly Point3D BritainServiceCenter = new Point3D(1601, 1568, 20);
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
            Timer.DelayCall(TimeSpan.FromMinutes(2), EnsureNpcs);
            Timer.DelayCall(TimeSpan.FromSeconds(20), BritainOutskirtsSpawns.Ensure);
            Timer.DelayCall(TimeSpan.FromSeconds(25), MissingWorldCreatureSpawns.Begin);
        }

        private static void EnsureNpcs()
        {
            foreach (Map map in new[] { Map.Trammel, Map.Felucca })
            {
                try { EnsureNpcs(map); }
                catch (Exception ex) { Console.WriteLine("BritainNpcAudit: {0} {1}", map, ex); }
            }
        }

        private static void EnsureNpcs(Map map)
        {
            bool vendor = false, trainer = false;
            foreach (Mobile m in World.Mobiles.Values)
            {
                if (m.Deleted || m.Map != map || InnDistance(m.X, m.Y) > 18) continue;
                if (m is BeginnerEquipmentVendor) vendor = true;
                if (m is BeginnerSkillTrainer) trainer = true;
            }
            // Use validated nearby tiles rather than placing NPCs in walls.
            // No duplicate spawn on restart; NPCs are saved by normal world persistence.
            if (!vendor) Place(new BeginnerEquipmentVendor(), 1, map);
            if (!trainer) Place(new BeginnerSkillTrainer(), -1, map);

            Console.WriteLine("BeginnerServices: plaza center {0} map={1} region={2}", BritainServiceCenter, map, Region.Find(BritainServiceCenter, map).GetType().Name);
            // Native NPCs retain their normal buying, selling, training, stable,
            // banking and resurrection rules. Do not move existing world NPCs.
            EnsureService<Banker>("은행원", () => new Banker(), map);
            EnsureService<Mage>("마법·시약 상인", () => new Mage(), map);
            EnsureService<Healer>("치료사", () => new Healer(), map);
            EnsureService<AnimalTrainer>("동물 조련·마구간", () => new AnimalTrainer(), map);
            EnsureService<Alchemist>("연금술·물약 상인", () => new Alchemist(), map);
            EnsureService<Bard>("악기 상인", () => new Bard(), map);
            EnsureService<Blacksmith>("대장장이", () => new Blacksmith(), map);
            EnsureService<Provisioner>("잡화 상인", () => new Provisioner(), map);
            EnsureService<Tinker>("공구 상인", () => new Tinker(), map);
            EnsureSoulForge(map);
        }

        // A real native one-tile soulforge (item 17607), recognized by the
        // original Imbuing.CheckSoulForge. No private-house or royal bonus.
        private static void EnsureSoulForge(Map map)
        {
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
                                || !ServiceEyeSight(map, BritainInn, loc)) continue;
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
                            if (HasAdjacentAccess(map, loc, -1, 0)) clear++;
                            if (HasAdjacentAccess(map, loc, 1, 0)) clear++;
                            if (HasAdjacentAccess(map, loc, 0, -1)) clear++;
                            if (HasAdjacentAccess(map, loc, 0, 1)) clear++;
                            if (clear < 2) continue;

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

        // Native mobile LOS starts 14 units above the ground. A ground-level
        // point-to-point ray intersects ordinary land and rejects valid plazas.
        private static bool ServiceEyeSight(Map map, Point3D origin, Point3D destination)
        {
            return map.LineOfSight(new Point3D(origin.X, origin.Y, origin.Z + 14),
                new Point3D(destination.X, destination.Y, destination.Z + 14));
        }

        private static bool HasAdjacentAccess(Map map, Point3D loc, int dx, int dy)
        {
            for (int dz = -2; dz <= 2; dz++)
                if (map.CanFit(loc.X + dx, loc.Y + dy, loc.Z + dz, 16, true, false, true)) return true;
            return false;
        }

        private static int ServiceDistance(int x, int y)
        {
            return Math.Max(Math.Abs(x - BritainServiceCenter.X), Math.Abs(y - BritainServiceCenter.Y));
        }

        private static void EnsureService<T>(string label, Func<T> factory, Map map) where T : BaseCreature
        {
            T existing = null;
            var occupied = new List<Point3D>();
            foreach (Mobile mobile in World.Mobiles.Values)
            {
                if (mobile.Deleted || mobile.Map != map) continue;
                // Only relocate a service explicitly created by our earlier patch.
                // Never move standard named vendors, player pets, or quest NPCs.
                if (mobile is T service && !service.Controlled && !service.Summoned
                    && string.Equals(mobile.Name, label, StringComparison.Ordinal)
                    && (InnDistance(service.Home.X, service.Home.Y) <= 12
                        || ServiceDistance(service.Home.X, service.Home.Y) <= 12))
                {
                    if (ServiceDistance(mobile.X, mobile.Y) <= 12
                        && ServiceDistance(service.Home.X, service.Home.Y) <= 12)
                    {
                        Console.WriteLine("BeginnerServices: {0} already at requested plaza {1}.", label, mobile.Location);
                        return;
                    }
                    if (existing == null) existing = service;
                }
                if (ServiceDistance(mobile.X, mobile.Y) <= 15)
                    occupied.Add(mobile.Location);
            }

            int fitRejected = 0, regionRejected = 0, houseRejected = 0, sightRejected = 0,
                spacingRejected = 0, doorRejected = 0, accessRejected = 0;
            // Search around the visible plaza, keeping the player's center tile,
            // doorways and walking space free. Prefer near positions at Z20.
            for (int radius = 2; radius <= 20; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                        int x = BritainServiceCenter.X + dx, y = BritainServiceCenter.Y + dy;
                        int ground = map.GetAverageZ(x, y);
                        foreach (int z in new[] { BritainServiceCenter.Z, ground })
                        {
                            if (Math.Abs(z - BritainServiceCenter.Z) > 5) continue;
                            var loc = new Point3D(x, y, z);
                            if (!map.CanFit(loc, 16, true, true)) { fitRejected++; continue; }
                            if (!Region.Find(loc, map).IsPartOf<Server.Regions.GuardedRegion>()) { regionRejected++; continue; }
                            if (BaseHouse.FindHouseAt(loc, map, 16) != null) { houseRejected++; continue; }
                            if (radius <= 12 && !ServiceEyeSight(map, BritainServiceCenter, loc)) { sightRejected++; continue; }

                            bool near = false;
                            foreach (Point3D other in occupied)
                            {
                                if (Math.Max(Math.Abs(x - other.X), Math.Abs(y - other.Y)) < (radius <= 12 ? 3 : 2))
                                {
                                    near = true;
                                    break;
                                }
                            }
                            if (near) { spacingRejected++; continue; }

                            bool doorNearby = false;
                            var items = map.GetItemsInRange(loc, 1);
                            try
                            {
                                foreach (Item item in items)
                                    if (item is BaseDoor && Math.Abs(item.Z - z) <= 20)
                                    {
                                        doorNearby = true;
                                        break;
                                    }
                            }
                            finally { items.Free(); }
                            if (doorNearby) { doorRejected++; continue; }

                            int clear = 0;
                            if (HasAdjacentAccess(map, loc, -1, 0)) clear++;
                            if (HasAdjacentAccess(map, loc, 1, 0)) clear++;
                            if (HasAdjacentAccess(map, loc, 0, -1)) clear++;
                            if (HasAdjacentAccess(map, loc, 0, 1)) clear++;
                            if (clear < 2) { accessRejected++; continue; }

                            T npc = existing;
                            try
                            {
                                if (npc == null)
                                {
                                    npc = factory();
                                    npc.Name = label;
                                }
                                npc.MoveToWorld(loc, map);
                                npc.Home = loc;
                                npc.RangeHome = 1;
                                Console.WriteLine("BeginnerServices: {0} {1} at requested plaza {2} map={3}.",
                                    existing == null ? "placed" : "relocated", typeof(T).Name, loc, map);
                                return;
                            }
                            catch (Exception ex)
                            {
                                // Preserve existing NPCs even if relocation fails.
                                if (existing == null && npc != null && !npc.Deleted) npc.Delete();
                                Console.WriteLine("BeginnerServices: failed to place {0}: {1}", label, ex.Message);
                                return;
                            }
                        }
                    }
                }
            }
            Console.WriteLine("BeginnerServices: no safe plaza tile for {0} map={1}; fit={2} region={3} house={4} sight={5} spacing={6} door={7} access={8}; existing NPC preserved.",
                typeof(T).Name, map, fitRejected, regionRejected, houseRejected, sightRejected, spacingRejected, doorRejected, accessRejected);
        }

        private static void Place(BaseCreature npc, int side, Map map)
        {
            for (int distance = 1; distance <= 12; distance++)
            {
                for (int dy = -distance; dy <= distance; dy++)
                {
                    int x = BritainInn.X + distance * side, y = BritainInn.Y + dy;
                    int z = BritainInn.Z;
                    if (!map.CanFit(new Point3D(x, y, z), 16, true, true)) continue;
                    Point3D loc = new Point3D(x, y, z);
                    if (!Region.Find(loc, map).IsPartOf("Britain") || BaseHouse.FindHouseAt(loc, map, 16) != null) continue;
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


    // Restore ordinary missing creature spawners from the upstream world files.
    // Never replace a saved spawner, reset the world, or activate event scripts.
    internal static class MissingWorldCreatureSpawns
    {
        private const int BatchSize = 24;
        private static readonly string[] Files =
        {
            "trammel.xml", "felucca.xml", "ilshenar.xml", "malas.xml",
            "tokuno.xml", "termur.xml", "Eodon.xml", "solenhives.xml",
            "twistedweald.xml", "underworld.xml", "GravewaterLake.xml"
        };
        private static readonly Queue<SourceRow> Pending = new Queue<SourceRow>();
        private static bool _started;
        private static readonly List<SourceRow> GraveyardRows = new List<SourceRow>();
        private static readonly List<SourceRow> BritainRows = new List<SourceRow>();
        private static readonly List<SourceRow> OtherRows = new List<SourceRow>();
        private static readonly HashSet<string> SeenRows = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static int _fileIndex;
        private static int _existing, _added, _failed, _special, _cemeteryAdded, _dungeonTuned;
        private sealed class SourceRow
        {
            internal System.Xml.XmlElement Xml;
            internal string File, Id, Name;
            internal Map Map;
            internal int X, Y, Z;
            internal bool Cemetery, Dungeon;
        }

        private static string Value(System.Xml.XmlElement row, string field)
        {
            return row[field] == null ? string.Empty : row[field].InnerText.Trim();
        }

        // Only the two original Britain graveyard spawners; do not touch
        // nearby livestock, other dungeons, or custom/event spawners.
        private static bool IsBritainGraveyard(Map map, string id, int x, int y)
        {
            if (x != 1369 || y != 1475) return false;
            return (map == Map.Trammel && string.Equals(id, "d7b1139b-0764-4254-b783-50cc8a92a7cb", StringComparison.OrdinalIgnoreCase))
                || (map == Map.Felucca && string.Equals(id, "3665f70c-a0df-4d6d-aa47-33d5c256a902", StringComparison.OrdinalIgnoreCase));
        }

        private static void TuneGraveyard(XmlSpawner xml)
        {
            if (!IsBritainGraveyard(xml.Map, xml.UniqueId, xml.X, xml.Y)) return;
            TimeSpan min = TimeSpan.FromMinutes(1), max = TimeSpan.FromMinutes(2);
            if (xml.MinDelay == min && xml.MaxDelay == max) return;
            // Avoid an inverted range during the native setter's timer reset.
            if (xml.MaxDelay < min) xml.MaxDelay = max;
            xml.MinDelay = min;
            xml.MaxDelay = max;
            Console.WriteLine("Britain cemetery: {0} respawn interval set to 1-2 minutes.", xml.Map);
        }

        // Restrict the timing change to ordinary creature rows in native dungeon regions.
        private static readonly HashSet<string> BossTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AbyssalInfernal", "Barracoon", "ChiefParoxysmus", "CrimsonDragon", "DreadHorn",
            "Harrower", "HarrowerTentacles", "LadyMelisande", "LordOaks", "Medusa", "Mephitis",
            "MonstrousInterredGrizzle", "EyeOfNavrey", "Navrey", "Neira", "PrimevalLich", "Rikktor",
            "Semidar", "Serado", "ServantOfSemidar", "ShimmeringEffusion", "Silvani", "SlasherOfVeils",
            "StygianDragon", "Travesty"
        };

        private static bool IsOrdinaryDungeon(Map map, int x, int y, int z, XmlSpawner.SpawnObject[] objects)
        {
            if (map == null || map == Map.Internal || objects == null || objects.Length == 0) return false;
            Region region = Region.Find(new Point3D(x, y, z), map);
            if (region == null || !region.IsPartOf<Server.Regions.DungeonRegion>() ||
                region.IsPartOf(typeof(Server.Engines.CannedEvil.ChampionSpawnRegion))) return false;
            foreach (var obj in objects)
            {
                string name = obj.TypeName;
                if (string.IsNullOrWhiteSpace(name)) return false;
                foreach (char c in name)
                    if (!char.IsLetterOrDigit(c) && c != '_' && c != '.') return false;
                Type type = ScriptCompiler.FindTypeByName(name);
                if (type == null || type.IsAbstract || !typeof(BaseCreature).IsAssignableFrom(type) ||
                    typeof(BaseVendor).IsAssignableFrom(type) || typeof(BaseChampion).IsAssignableFrom(type) ||
                    typeof(BasePeerless).IsAssignableFrom(type) || BossTypes.Contains(type.Name)) return false;
            }
            return true;
        }

        // The original Haven mine is not a native DungeonRegion. Restrict its
        // timing override to the fifteen known upstream Trammel spawn IDs.
        private static readonly HashSet<string> HavenMineIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "0733d485-3ba3-4620-9064-d4efebafa300",
            "0910148d-b24b-4605-bf47-de7825347db5",
            "2f78548a-9b22-4e83-8fd0-10774cf7a7b3",
            "42f911e2-64e9-4b82-bc6c-2b658886eb55",
            "5cf84f6f-b7b8-42a9-8fd7-38c2bf226de2",
            "5dcba42e-eccb-4876-9a18-b0e46b456322",
            "7839052f-550e-475b-a1c8-2e49854c79e8",
            "864805b8-a288-48b4-8c51-fbe49c50ebc2",
            "891fe792-06fb-466d-95a6-d24d4bcc85fa",
            "8dbca78d-38a3-4cd8-9443-e1861d2bfe69",
            "c2df3d1e-5e77-4d16-8efe-1aa20072f827",
            "c3c5eec4-071b-4828-bd55-55897f068b4a",
            "c9d1e973-7d9f-4c07-b385-d135415b43f2",
            "ea934036-2908-4ba2-afb6-5ac326d433f1",
            "f22a28ed-5e96-4d68-b4c6-fb31e01d895d"
        };

        private static bool IsHavenMine(Map map, string id, XmlSpawner.SpawnObject[] objects)
        {
            if (map != Map.Trammel || !HavenMineIds.Contains(id) || objects == null || objects.Length == 0)
                return false;
            foreach (var obj in objects)
            {
                Type type = ScriptCompiler.FindTypeByName(obj.TypeName);
                if (type != typeof(EarthElemental) && type != typeof(Lizardman) && type != typeof(OgreLord))
                    return false;
            }
            return true;
        }

        private static void TuneDungeon(XmlSpawner xml, SourceRow row)
        {
            if (!row.Dungeon || xml.Map != row.Map || xml.X != row.X || xml.Y != row.Y || xml.Z != row.Z ||
                !xml.Running || xml.ExternalTriggering || xml.SpawnOnTrigger || xml.ProximityRange >= 0 ||
                xml.SequentialSpawn >= 0 || (!IsOrdinaryDungeon(xml.Map, xml.X, xml.Y, xml.Z, xml.SpawnObjects) &&
                !IsHavenMine(xml.Map, xml.UniqueId, xml.SpawnObjects))) return;
            bool haven = HavenMineIds.Contains(row.Id) && row.Map == Map.Trammel;
            TimeSpan min = TimeSpan.FromMinutes(haven ? 5 : 2), max = TimeSpan.FromMinutes(haven ? 7 : 3);
            if (xml.MinDelay == min && xml.MaxDelay == max) return;
            if (xml.MaxDelay < min) xml.MaxDelay = max;
            xml.MinDelay = min;
            xml.MaxDelay = max;
            _dungeonTuned++;
        }

        private static string PositionKey(Map map, int x, int y)
        {
            return map.MapID + ":" + x + ":" + y;
        }

        // Linked triggers, special scripted object rows and inactive rows require
        // their native quest/event generator; don't blindly instantiate them.
        private static bool OrdinaryCreatureRow(System.Xml.XmlElement row, bool britain)
        {
            if (!string.Equals(Value(row, "IsRunning"), "True", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Value(row, "InContainer"), "True", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Value(row, "ExternalTriggering"), "True", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Value(row, "SpawnOnTrigger"), "True", StringComparison.OrdinalIgnoreCase))
                return false;
            foreach (string field in new[] { "SetPropertyItemName", "ObjectPropertyItemName", "ObjectPropertyName",
                "ProximityMessage", "ItemTriggerName", "NoItemTriggerName", "SpeechTrigger",
                "MobTriggerName", "MobPropertyName", "PlayerPropertyName", "SkillTrigger", "ConfigFile", "Waypoint" })
                if (!string.IsNullOrEmpty(Value(row, field))) return false;
            if (int.TryParse(Value(row, "ProximityRange"), out int proximity) && proximity >= 0) return false;
            if (int.TryParse(Value(row, "SequentialSpawning"), out int sequence) && sequence >= 0) return false;
            var objects = XmlSpawner.SpawnObject.LoadSpawnObjectsFromString2(Value(row, "Objects2"));
            if (objects == null || objects.Length == 0) return false;
            foreach (var obj in objects)
            {
                string name = obj.TypeName;
                if (string.IsNullOrWhiteSpace(name)) return false;
                foreach (char c in name)
                    if (!char.IsLetterOrDigit(c) && c != '_' && c != '.') return false;
                Type type = ScriptCompiler.FindTypeByName(name);
                if (type == null || type.IsAbstract || !typeof(BaseCreature).IsAssignableFrom(type)
                    || (!britain && typeof(BaseVendor).IsAssignableFrom(type))) return false;
            }
            return true;
        }

        internal static void Begin()
        {
            if (_started) return;
            _started = true;
            if (System.IO.File.Exists("Saves/Misc/DisableMissingSpawnRepair"))
            {
                Console.WriteLine("MissingWorldCreatureSpawns: disabled by operator.");
                return;
            }
            Timer.DelayCall(TimeSpan.FromSeconds(1), ReadNextFile);
        }

        private static void ReadNextFile()
        {
            if (Core.Closing) return;
            if (World.Saving || World.Loading)
            {
                Timer.DelayCall(TimeSpan.FromSeconds(1), ReadNextFile);
                return;
            }
            // Parse at most one source file per tick; keep cemetery-first import order.
            if (_fileIndex < Files.Length)
            {
                string file = Files[_fileIndex++];
                ReadFile(file);
                Timer.DelayCall(TimeSpan.FromSeconds(1), ReadNextFile);
                return;
            }
            int cemeteryCount = GraveyardRows.Count;
            foreach (var row in GraveyardRows) Pending.Enqueue(row);
            foreach (var row in BritainRows) Pending.Enqueue(row);
            BritainRows.Clear();
            foreach (var row in OtherRows) Pending.Enqueue(row);
            GraveyardRows.Clear();
            OtherRows.Clear();
            SeenRows.Clear();
            Console.WriteLine("MissingWorldCreatureSpawns: queued {0}, Britain cemetery={1}, excluded special/noncreature={2}.",
                Pending.Count, cemeteryCount, _special);
            Timer.DelayCall(TimeSpan.FromSeconds(1), Process);
        }

        private static void ReadFile(string file)
        {
                try
                {
                    string path = System.IO.Path.Combine("Spawns", file);
                    if (!System.IO.File.Exists(path))
                    {
                        Console.WriteLine("MissingWorldCreatureSpawns: source not found: {0}", path);
                        return;
                    }
                    var doc = new System.Xml.XmlDocument { XmlResolver = null };
                    var settings = new System.Xml.XmlReaderSettings
                    {
                        DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null,
                        MaxCharactersInDocument = 25000000
                    };
                    using (var reader = System.Xml.XmlReader.Create(path, settings)) doc.Load(reader);
                    int accepted = 0;
                    foreach (System.Xml.XmlNode node in doc.SelectNodes("/Spawns/Points"))
                    {
                        if (!(node is System.Xml.XmlElement row)) continue;
                        try
                        {
                            if (!Guid.TryParse(Value(row, "UniqueId"), out Guid id)
                                || !int.TryParse(Value(row, "CentreX"), out int x)
                                || !int.TryParse(Value(row, "CentreY"), out int y)
                                || !int.TryParse(Value(row, "CentreZ"), out int z)) { _failed++; continue; }
                            Map map = Map.Parse(Value(row, "Map"));
                            if (map == null || map == Map.Internal || x < 0 || y < 0
                                || x >= map.Width || y >= map.Height) { _failed++; continue; }
                            bool britain = (map == Map.Trammel || map == Map.Felucca) && Region.Find(new Point3D(x, y, z), map).IsPartOf("Britain");
                            if (!OrdinaryCreatureRow(row, britain)) { _special++; continue; }
                            if (!SeenRows.Add(id.ToString())) continue;
                            bool cemetery = (map == Map.Trammel || map == Map.Felucca)
                                && x >= 1333 && x < 1417 && y >= 1441 && y < 1523;
                            if (IsBritainGraveyard(map, id.ToString(), x, y))
                            {
                                row["MinDelay"].InnerText = "1";
                                row["MaxDelay"].InnerText = "2";
                                row["DelayInSec"].InnerText = "False";
                            }
                            var spawnObjects = XmlSpawner.SpawnObject.LoadSpawnObjectsFromString2(Value(row, "Objects2"));
                            bool dungeon = !cemetery && (IsOrdinaryDungeon(map, x, y, z, spawnObjects) ||
                                IsHavenMine(map, id.ToString(), spawnObjects));
                            if (dungeon)
                            {
                                if (row["MinDelay"] == null || row["MaxDelay"] == null || row["DelayInSec"] == null)
                                    dungeon = false;
                                else
                                {
                                    bool haven = map == Map.Trammel && HavenMineIds.Contains(id.ToString());
                                    row["MinDelay"].InnerText = haven ? "5" : "2";
                                    row["MaxDelay"].InnerText = haven ? "7" : "3";
                                    row["DelayInSec"].InnerText = "False";
                                }
                            }
                            var entry = new SourceRow { Xml = row, File = file, Id = id.ToString(),
                                Name = Value(row, "Name"), Map = map, X = x, Y = y, Z = z, Cemetery = cemetery, Dungeon = dungeon };
                            (cemetery ? GraveyardRows : britain ? BritainRows : OtherRows).Add(entry);
                            accepted++;
                        }
                        catch (Exception ex)
                        {
                            _failed++;
                            Console.WriteLine("MissingWorldCreatureSpawns: row skipped in {0}: {1}", file, ex.Message);
                        }
                    }
                    Console.WriteLine("MissingWorldCreatureSpawns: {0}: {1} ordinary source rows.", file, accepted);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("MissingWorldCreatureSpawns: {0}: {1}", file, ex.Message);
                }
        }

        private static void Process()
        {
            try
            {
                if (World.Saving || World.Loading || Core.Closing) return;
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var savedXml = new Dictionary<string, XmlSpawner>(StringComparer.OrdinalIgnoreCase);
                var nativePositions = new HashSet<string>(StringComparer.Ordinal);
                var xmlPositions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Item item in World.Items.Values)
                {
                    if (item == null || item.Deleted) continue;
                    if (item is XmlSpawner xml)
                    {
                        TuneGraveyard(xml);
                        if (!string.IsNullOrEmpty(xml.UniqueId))
                        {
                            ids.Add(xml.UniqueId);
                            if (!savedXml.ContainsKey(xml.UniqueId)) savedXml.Add(xml.UniqueId, xml);
                        }
                        if (item.Map != null && item.Map != Map.Internal)
                            xmlPositions.Add(PositionKey(item.Map, item.X, item.Y) + ":" + item.Z + ":" + item.Name);
                    }
                    else if (item is Spawner && item.Map != null && item.Map != Map.Internal)
                        nativePositions.Add(PositionKey(item.Map, item.X, item.Y));
                }

                var batch = new List<SourceRow>();
                var doc = new System.Xml.XmlDocument();
                var root = doc.CreateElement("Spawns");
                doc.AppendChild(root);
                // Limit expensive native imports, not cheap existing-row lookups.
                while (Pending.Count > 0 && batch.Count < BatchSize)
                {
                    var row = Pending.Dequeue();
                    string pos = PositionKey(row.Map, row.X, row.Y);
                    if (savedXml.TryGetValue(row.Id, out XmlSpawner existingXml)) TuneDungeon(existingXml, row);
                    if (ids.Contains(row.Id) || nativePositions.Contains(pos)
                        || xmlPositions.Contains(pos + ":" + row.Z + ":" + row.Name))
                    {
                        _existing++;
                        continue;
                    }
                    // Existing spawners are excluded BEFORE calling the native
                    // loader (which would otherwise replace matching GUIDs).
                    batch.Add(row);
                    root.AppendChild(doc.ImportNode(row.Xml, true));
                }

                if (batch.Count > 0)
                {
                    using (var stream = new System.IO.MemoryStream())
                    {
                        doc.Save(stream);
                        stream.Position = 0;
                        XmlSpawner.XmlLoadFromStream(stream, "missing-world-creatures.xml", string.Empty,
                            null, Point3D.Zero, Map.Internal, false, 0, false, out int maps, out int processed);
                    }
                    // Verify real registered GUIDs, rather than trusting the loader counter.
                    var current = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Item item in World.Items.Values)
                        if (item is XmlSpawner xml && !xml.Deleted && !string.IsNullOrEmpty(xml.UniqueId))
                            current.Add(xml.UniqueId);
                    foreach (var row in batch)
                    {
                        if (current.Contains(row.Id))
                        {
                            _added++;
                            if (row.Cemetery) _cemeteryAdded++;
                        }
                        else _failed++;
                    }
                }
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("MissingWorldCreatureSpawns: batch failed safely: {0}", ex);
            }
            finally
            {
                if (Pending.Count > 0 && !Core.Closing)
                    Timer.DelayCall(TimeSpan.FromSeconds(1), Process);
                else
                    Console.WriteLine("MissingWorldCreatureSpawns: completed existing={0}, restored={1}, failed={2}, excluded={3}, Britain cemetery restored={4}, ordinary dungeon intervals updated={5}.",
                        _existing, _added, _failed, _special, _cemeteryAdded, _dungeonTuned);
            }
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

namespace Server.Custom
{
    // Public Trammel taming grounds. Native species, native taming and pet training.
    internal static class BritainTamingFarm
    {
        internal static readonly string[] Labels = { "회색곰 (59.1)", "다이어 울프 (83.1)", "드레이크 (84.3)", "헬하운드 (85.5)", "드래곤 (93.9)", "에이션트 웜 (100.0)", "스왐프 드래곤 (93.9)", "렙탈론 (101.1)", "히류 (98.7)", "그레이터 드래곤 (100.0)" };
        internal static readonly Point3D Plaza = new Point3D(1601, 1568, 20);
        private static readonly TamingFarmPen[] Pens = new TamingFarmPen[Labels.Length];
        private static bool _ready;

        public static void Initialize()
        {
            CommandSystem.Register("TamingFarm", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile p) Open(p);
            });
            EventSink.TameCreature += OnTamed;
            EventSink.ServerStarted += Start;
        }

        private static void Start()
        {
            try
            {
                // Upgrade only previously wild ancient wyrms and greater dragons, never alter owned pets.
                foreach (Mobile m in World.Mobiles.Values)
                    if (m is BaseCreature wyrm && (wyrm is AncientWyrm || wyrm is GreaterDragon) && !wyrm.Deleted && !wyrm.Controlled && !wyrm.Summoned && !wyrm.IsStabled && wyrm.Owners.Count == 0 && wyrm.ControlMaster == null)
                    {
                        wyrm.Tamable = true;
                        wyrm.MinTameSkill = 100.0;
                        wyrm.CurrentTameSkill = 100.0;
                        wyrm.ControlSlotsMin = 4;
                        wyrm.ControlSlotsMax = 4;
                        wyrm.ControlSlots = 4;
                    }
                foreach (Item item in World.Items.Values)
                    if (item is TamingFarmPen pen && !pen.Deleted && pen.Map == Map.Trammel &&
                        pen.Species >= 0 && pen.Species < Pens.Length && Pens[pen.Species] == null)
                        Pens[pen.Species] = pen;

                for (int i = 0; i < Pens.Length; i++)
                {
                    if (Pens[i] == null && TryFindPen(out Point3D center))
                    {
                        Pens[i] = new TamingFarmPen(i);
                        Pens[i].MoveToWorld(center, Map.Trammel);
                    }
                    if (Pens[i] != null)
                    {
                        Pens[i].Activate();
                        Console.WriteLine("TamingFarmAudit: {0} at {1}", Labels[i], Pens[i].Location);
                    }
                    else Console.WriteLine("TamingFarmAudit: {0} BLOCKED: no verified area", Labels[i]);
                }
                _ready = true;
                EnsureEntrance();
                Timer.DelayCall(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), Tick);
            }
            catch (Exception ex) { Console.WriteLine("TamingFarmAudit: startup failed: {0}", ex); }
        }

        private static void Tick()
        {
            foreach (TamingFarmPen pen in Pens)
                if (pen != null && !pen.Deleted)
                    try { pen.Maintain(); }
                    catch (Exception ex) { Console.WriteLine("TamingFarmAudit: pen {0}: {1}", pen.Species, ex.Message); }
        }

        private static bool TryFindPen(out Point3D center)
        {
            Map map = Map.Trammel;
            // Northern guarded edge of Britain, avoiding the castle and housing.
            // Each 9x9 region has a clear 5x5 core; no guessed fixed landing tiles.
            for (int y = 1504; y <= 1532; y += 2)
            for (int x = 1560; x <= 1726; x += 2)
            {
                int z = map.GetAverageZ(x, y);
                var p = new Point3D(x, y, z);
                bool valid = true;
                foreach (TamingFarmPen existing in Pens)
                    if (existing != null && Math.Max(Math.Abs(existing.X-x), Math.Abs(existing.Y-y)) < 12)
                        { valid = false; break; }
                if (!valid) continue;
                Region parent = Region.Find(p, map);
                if (!parent.IsPartOf<Server.Regions.GuardedRegion>() || !parent.IsPartOf("Britain")) continue;
                for (int dx = -4; dx <= 4 && valid; dx++)
                for (int dy = -4; dy <= 4 && valid; dy++)
                {
                    int tz = map.GetAverageZ(x+dx, y+dy);
                    var tile = new Point3D(x+dx, y+dy, tz);
                    if (!ReferenceEquals(Region.Find(tile,map), parent) || BaseHouse.FindHouseAt(tile,map,16) != null)
                        { valid = false; break; }
                    if (Math.Abs(dx) <= 2 && Math.Abs(dy) <= 2 &&
                        (Math.Abs(tz-z) > 3 || !map.CanFit(tile,16,true,false)))
                        { valid = false; break; }
                }
                if (!valid) continue;
                var mobiles = map.GetMobilesInRange(p, 6);
                try { foreach (Mobile m in mobiles) if (!m.Player) { valid = false; break; } }
                finally { mobiles.Free(); }
                if (!valid) continue;
                var items = map.GetItemsInRange(p, 7);
                try { foreach (Item item in items) if (item is Spawner || item is BaseDoor || item is BaseMulti) { valid = false; break; } }
                finally { items.Free(); }
                if (!valid) continue;
                center = p;
                return true;
            }
            center = Point3D.Zero;
            return false;
        }

        private static void EnsureEntrance()
        {
            foreach (Item item in World.Items.Values)
                if (item is TamingFarmEntrance && !item.Deleted && item.Map == Map.Trammel) return;
            Map map = Map.Trammel;
            for (int r = 3; r <= 9; r++)
            for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                if (Math.Max(Math.Abs(dx),Math.Abs(dy)) != r) continue;
                var p = new Point3D(Plaza.X+dx, Plaza.Y+dy, Plaza.Z);
                if (!map.CanFit(p,16,true,true) || !Region.Find(p,map).IsPartOf<Server.Regions.GuardedRegion>() ||
                    BaseHouse.FindHouseAt(p,map,16) != null || !map.LineOfSight(new Point3D(Plaza.X,Plaza.Y,Plaza.Z+14),new Point3D(p.X,p.Y,p.Z+14))) continue;
                new TamingFarmEntrance().MoveToWorld(p,map);
                Console.WriteLine("TamingFarmAudit: entrance at {0}",p);
                return;
            }
            Console.WriteLine("TamingFarmAudit: entrance sign unavailable; [TamingFarm remains available");
        }

        private static bool CanUse(PlayerMobile p)
        {
            return _ready && p != null && !p.Deleted && p.Alive && p.NetState != null &&
                p.Map == Map.Trammel && (p.InRange(Plaza,15) || p.Region.IsPartOf<TamingFarmRegion>());
        }

        internal static void Open(PlayerMobile p)
        {
            if (!CanUse(p)) { p?.SendMessage("브리튼 광장 또는 테이밍 사육장에서 이용할 수 있습니다."); return; }
            p.CloseGump(typeof(TamingFarmGump));
            p.SendGump(new TamingFarmGump(p));
        }

        internal static bool IsProtectedWild(BaseCreature creature)
        {
            if (creature == null || creature.Deleted || creature.Controlled || creature.Summoned) return false;
            foreach (TamingFarmPen pen in Pens)
                if (pen != null && !pen.Deleted && pen.Active && pen.Wild == creature && creature.Map == Map.Trammel && creature.Region == pen.Protection) return true;
            return false;
        }

        internal static bool IsAvailable(int index)
        {
            return index >= 0 && index < Pens.Length && Pens[index] != null && Pens[index].Active;
        }

        internal static void Travel(PlayerMobile p, int index)
        {
            if (!CanUse(p)) return;
            if (p.Criminal || Server.Spells.SpellHelper.CheckCombat(p) || p.Combatant != null)
            { p.SendMessage("전투 상태 또는 범죄 상태에서는 이동할 수 없습니다."); return; }
            if (index != -1 && !IsAvailable(index)) { p.SendMessage("현재 해당 사육장을 이용할 수 없습니다."); return; }
            Point3D anchor = index < 0 ? Plaza : Pens[index].Location;
            Map map = Map.Trammel;
            for (int r = 1; r <= 3; r++)
            for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                if (Math.Max(Math.Abs(dx),Math.Abs(dy)) != r) continue;
                var loc = new Point3D(anchor.X+dx,anchor.Y+dy,map.GetAverageZ(anchor.X+dx,anchor.Y+dy));
                Region region = Region.Find(loc,map);
                if (!map.CanFit(loc,16,true,true) || BaseHouse.FindHouseAt(loc,map,16) != null ||
                    (index >= 0 ? region != Pens[index].Protection : !region.IsPartOf<Server.Regions.GuardedRegion>())) continue;
                BaseCreature.TeleportPets(p,loc,map);
                p.MoveToWorld(loc,map);
                p.SendMessage(index < 0 ? "브리튼 광장에 도착했습니다." : "테이밍 사육장에 도착했습니다. 공격 없이 길들이세요.");
                return;
            }
            p.SendMessage("안전한 이동 위치가 없습니다. 다시 시도해 주세요.");
        }

        private static void OnTamed(TameCreatureEventArgs e)
        {
            if (!(e.Creature is BaseCreature creature) || !creature.Controlled) return;
            foreach (TamingFarmPen pen in Pens)
                if (pen != null && pen.Wild == creature) { pen.Graduate(); break; }
        }
    }

    internal sealed class TamingFarmRegion : Server.Regions.BaseRegion
    {
        public TamingFarmRegion(Point3D p, Region parent)
            : base("브리튼 테이밍 사육장", Map.Trammel, parent, new Rectangle2D(p.X-4,p.Y-4,9,9)) { }
        public override bool AllowHarmful(Mobile from, IDamageable target) { return false; }
        public override bool OnDamage(Mobile m, ref int damage) { return false; }
        public override bool AllowHousing(Mobile from, Point3D p) { return false; }
        public override bool AllowSpawn() { return false; }
        public override bool OnMoveInto(Mobile m, Direction d, Point3D next, Point3D old)
        {
            if (m is BaseCreature creature && !creature.Controlled && !creature.Summoned) return false;
            return base.OnMoveInto(m,d,next,old);
        }
    }

    // Persistent slot stores only its own native wild animal. Owned pets are
    // detached on tame, so neither respawn nor restart can delete a player's pet.
    public sealed class TamingFarmPen : Item
    {
        private int _species;
        private BaseCreature _wild;
        private FightMode _originalFight;
        private DateTime _next;
        private TamingFarmRegion _region;
        internal int Species { get { return _species; } }
        internal BaseCreature Wild { get { return _wild; } }
        internal bool Active { get { return _region != null && _region.Registered; } }
        internal Region Protection { get { return _region; } }

        public TamingFarmPen(int species) : base(0x1B7A)
        { _species=species; Movable=false; Visible=false; Name="Britain taming pen " + species; }
        public TamingFarmPen(Serial serial) : base(serial) { }

        internal void Activate()
        {
            if (Active) return;
            Region parent = Region.Find(Location,Map);
            if (Map != Map.Trammel || !parent.IsPartOf<Server.Regions.GuardedRegion>() || !parent.IsPartOf("Britain")) return;
            _region = new TamingFarmRegion(Location,parent);
            _region.Register();
            Maintain();
        }

        private BaseCreature CreateCreature()
        {
            switch (_species)
            {
                case 0: return new GrizzlyBear();
                case 1: return new DireWolf();
                case 2: return new Drake();
                case 3: return new HellHound();
                case 4: return new Dragon();
                case 5: return new AncientWyrm();
                case 6: return new SwampDragon();
                case 7: return new Reptalon();
                case 8: return new Hiryu();
                case 9: return new GreaterDragon();
                default: return null;
            }
        }

        private void Protect(BaseCreature creature)
        {
            creature.Blessed=true;
            creature.Frozen=true;
            creature.FightMode=FightMode.None;
            creature.Combatant=null;
            creature.Home=Location;
            creature.RangeHome=0;
            creature.NoLootOnDeath=true;
            creature.NoKillAwards=true;
            creature.RemoveIfUntamed=false;
        }

        internal void Graduate()
        {
            BaseCreature pet = _wild;
            if (pet == null || pet.Deleted || !pet.Controlled) return;
            pet.Blessed=false;
            pet.Frozen=false;
            pet.FightMode=_originalFight;
            pet.Home=Point3D.Zero;
            pet.Loyalty=BaseCreature.MaxLoyalty;
            // Remain non-lootable even if deliberately released and killed.
            _wild=null;
            _next=DateTime.UtcNow.AddSeconds(Utility.RandomMinMax(60,120));
        }

        internal void Maintain()
        {
            if (!Active) return;
            if (_wild != null && !_wild.Deleted && _wild.Controlled) Graduate();
            if (_wild != null && !_wild.Deleted)
            {
                Protect(_wild);
                if (_wild.Map != Map || _wild.Location != Location)
                    if (Map.CanFit(Location,16,true,true)) _wild.MoveToWorld(Location,Map);
                return;
            }
            if (_wild != null) { _wild=null; _next=DateTime.UtcNow.AddSeconds(Utility.RandomMinMax(60,120)); }
            if (DateTime.UtcNow < _next || !Map.CanFit(Location,16,true,true)) return;
            BaseCreature creature=CreateCreature();
            if (creature == null) return;
            try
            {
                _originalFight=creature.FightMode;
                Protect(creature);
                creature.MoveToWorld(Location,Map);
                _wild=creature;
            }
            catch { if (!creature.Deleted) creature.Delete(); throw; }
        }

        public override void Serialize(GenericWriter w)
        { base.Serialize(w); w.Write(0); w.Write(_species); w.Write((Mobile)_wild); w.Write((int)_originalFight); w.Write(_next); }
        public override void Deserialize(GenericReader r)
        { base.Deserialize(r); r.ReadInt(); _species=r.ReadInt(); _wild=r.ReadMobile() as BaseCreature; _originalFight=(FightMode)r.ReadInt(); _next=r.ReadDateTime(); }
    }

    public sealed class TamingFarmEntrance : Item
    {
        public TamingFarmEntrance() : base(0x0BD2) { Movable=false; Name="무료 테이밍 사육장"; }
        public TamingFarmEntrance(Serial serial) : base(serial) { }
        public override void OnDoubleClick(Mobile from)
        { if (from is PlayerMobile p && p.Map==Map && p.InRange(Location,4)) BritainTamingFarm.Open(p); }
        public override void Serialize(GenericWriter w) { base.Serialize(w); w.Write(0); }
        public override void Deserialize(GenericReader r) { base.Deserialize(r); r.ReadInt(); }
    }

    internal sealed class TamingFarmGump : Gump
    {
        private readonly PlayerMobile _owner;
        private readonly DateTime _expires;
        public TamingFarmGump(PlayerMobile player) : base(25,25)
        {
            _owner=player; _expires=DateTime.UtcNow.AddMinutes(2);
            AddPage(0); AddBackground(0,0,450,310,5054);
            AddLabel(18,15,1153,"브리튼 테이밍 사육장 (무료)");
            for (int i=0;i<BritainTamingFarm.Labels.Length;i++)
            {
                int x=18+(i/5)*218, y=48+(i%5)*35;
                if (BritainTamingFarm.IsAvailable(i)) AddButton(x,y,4005,4007,i+1,GumpButtonType.Reply,0);
                AddLabel(x+32,y,1153,BritainTamingFarm.Labels[i]+(BritainTamingFarm.IsAvailable(i)?"":" (준비 중)"));
            }
            AddButton(18,245,4005,4007,100,GumpButtonType.Reply,0); AddLabel(55,245,1153,"브리튼 광장 복귀");
            AddButton(236,245,4017,4019,0,GumpButtonType.Reply,0); AddLabel(268,245,1153,"닫기");
        }
        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender==null || sender.Mobile!=_owner || _owner.NetState!=sender || DateTime.UtcNow>_expires) return;
            if (info.ButtonID==100) BritainTamingFarm.Travel(_owner,-1);
            else if (info.ButtonID>=1 && info.ButtonID<=BritainTamingFarm.Labels.Length) BritainTamingFarm.Travel(_owner,info.ButtonID-1);
        }
    }
}

namespace Server.Custom
{
    public static class BlackmanDec17FarmRescue
    {
        private const string Done = "Saves/Misc/BlackmanDec17FarmRescue.done";
        public static void Initialize()
        {
            EventSink.ServerStarted += Run;
        }

        private static void Run()
        {
            if (File.Exists(Done)) return;
            try
            {
                var player = World.FindMobile((Serial)0x1AE) as PlayerMobile;
                if (player == null || player.Deleted || player.NetState != null ||
                    !string.Equals(player.Name, "blackman", StringComparison.OrdinalIgnoreCase) ||
                    player.Account == null || !string.Equals(player.Account.Username, "yycrrsh", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("BLACKMAN FARM RESCUE: identity check failed; no changes.");
                    return;
                }

                if (player.Alive)
                {
                    Console.WriteLine("BLACKMAN FARM RESCUE: already alive; no changes.");
                    return;
                }
                Corpse corpse = player.Corpse as Corpse;
                if (corpse == null || corpse.Deleted || corpse.Owner != player)
                {
                    corpse = null;
                    foreach (Item item in World.Items.Values)
                    {
                        var candidate = item as Corpse;
                        if (candidate != null && !candidate.Deleted && candidate.Owner == player &&
                            (corpse == null || candidate.TimeOfDeath > corpse.TimeOfDeath))
                            corpse = candidate;
                    }
                }

                Map map = Map.Trammel;
                Point3D safe = Point3D.Zero;
                bool found = false;
                for (int radius = 0; radius <= 5 && !found; radius++)
                    for (int dx = -radius; dx <= radius && !found; dx++)
                        for (int dy = -radius; dy <= radius && !found; dy++)
                        {
                            var loc = new Point3D(1601 + dx, 1568 + dy, 20);
                            if (map.CanSpawnMobile(loc) && Region.Find(loc, map).IsPartOf<Server.Regions.GuardedRegion>())
                            {
                                safe = loc;
                                found = true;
                            }
                        }
                if (!found)
                {
                    Console.WriteLine("BLACKMAN FARM RESCUE: no safe plaza tile; no changes.");
                    return;
                }

                if (corpse != null) corpse.BeginDecay(TimeSpan.FromHours(2));
                else Console.WriteLine("BLACKMAN FARM RESCUE: corpse not found; no items will be recreated.");
                player.MoveToWorld(safe, map);
                if (!player.Alive) player.Resurrect();
                if (!player.Alive)
                {
                    Console.WriteLine("BLACKMAN FARM RESCUE: resurrection refused.");
                    return;
                }
                player.Hits = player.HitsMax;
                player.Stam = player.StamMax;
                player.Mana = player.ManaMax;

                int recovered = 0, remaining = 0;
                if (corpse != null && player.Backpack != null)
                {
                    foreach (Item item in new List<Item>(corpse.Items))
                    {
                        if (item.Deleted || item.Parent != corpse || !item.Movable ||
                            item.Layer == Layer.Hair || item.Layer == Layer.FacialHair) continue;
                        if (corpse.EquipItems != null && corpse.EquipItems.Contains(item) && player.EquipItem(item))
                            recovered++;
                        else if (player.Backpack.CheckHold(player, item, false, true))
                        {
                            player.Backpack.AddItem(item);
                            recovered++;
                        }
                    }
                }
                if (corpse != null)
                {
                    foreach (Item item in corpse.Items)
                        if (!item.Deleted && item.Movable && item.Layer != Layer.Hair && item.Layer != Layer.FacialHair) remaining++;
                    if (remaining > 0)
                    {
                        corpse.MoveToWorld(safe, map);
                        corpse.BeginDecay(TimeSpan.FromHours(2));
                    }
                }

                player.LogoutLocation = safe;
                player.LogoutMap = map;
                player.Internalize();
                World.Save();
                Directory.CreateDirectory("Saves/Misc");
                File.WriteAllText(Done, DateTime.UtcNow.ToString("O"));
                Console.WriteLine("BLACKMAN FARM RESCUE: alive={0}, corpseFound={1}, recoveredStacks={2}, remainingStacks={3}, location={4}, STR={5}, INT={6}, DEX={7}",
                    player.Alive, corpse != null, recovered, remaining, safe, player.RawStr, player.RawInt, player.RawDex);
            }
            catch (Exception ex)
            {
                Console.WriteLine("BLACKMAN FARM RESCUE FAILED: {0}", ex);
            }
        }
    }
}
