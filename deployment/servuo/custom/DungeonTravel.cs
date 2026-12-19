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
            Timer.DelayCall(TimeSpan.FromSeconds(45), EnsureDungeonPortals);
            OrdinaryArtifactDrops.Register();
            PetCare.Register();
            Convenience.Register();
            CommandSystem.Register("HuntGuide", AccessLevel.Player, e => HuntGuideGump.Open(e.Mobile as PlayerMobile));
            CommandSystem.Register("DungeonTravel", AccessLevel.Player, OpenPlayerMenu);
            CommandSystem.Register("DungeonTravelAdmin", AccessLevel.Administrator, OpenAdminMenu);
        }

        private sealed class NativePortal
        {
            internal readonly string Dungeon;
            internal readonly Map Map;
            internal readonly Point3D Source, Destination;
            internal NativePortal(string dungeon, Map map, int x, int y, int z, int dx, int dy, int dz)
            {
                Dungeon = dungeon; Map = map;
                Source = new Point3D(x, y, z); Destination = new Point3D(dx, dy, dz);
            }
        }

        // Pinned ServUO pub57 Data/teleporters.csv, restricted to ordinary
        // entrance/exit and same-dungeon links. Cross-dungeon quest links excluded.
        private static readonly NativePortal[] NativePortals =
        {
            // Wrong: 38 directed routes from pinned upstream CSV.
            new NativePortal("Wrong", Map.Felucca, 5824, 631, 5, 2041, 215, 14),
            new NativePortal("Wrong", Map.Felucca, 2041, 215, 14, 5824, 631, 5),
            new NativePortal("Wrong", Map.Felucca, 5825, 631, 5, 2043, 215, 14),
            new NativePortal("Wrong", Map.Felucca, 2042, 215, 14, 5825, 631, 5),
            new NativePortal("Wrong", Map.Felucca, 2043, 215, 14, 5825, 631, 5),
            new NativePortal("Wrong", Map.Felucca, 5698, 662, 0, 5793, 527, 10),
            new NativePortal("Wrong", Map.Trammel, 5824, 631, 5, 2041, 215, 14),
            new NativePortal("Wrong", Map.Trammel, 2041, 215, 14, 5824, 631, 5),
            new NativePortal("Wrong", Map.Trammel, 5825, 631, 5, 2043, 215, 14),
            new NativePortal("Wrong", Map.Trammel, 2042, 215, 14, 5825, 631, 5),
            new NativePortal("Wrong", Map.Trammel, 2043, 215, 14, 5825, 631, 5),
            new NativePortal("Wrong", Map.Trammel, 5698, 662, 0, 5793, 527, 10),
            new NativePortal("Wrong", Map.Trammel, 5827, 593, 0, 5690, 569, 25),
            new NativePortal("Wrong", Map.Trammel, 5829, 593, 0, 5690, 569, 25),
            new NativePortal("Wrong", Map.Trammel, 5871, 531, 15, 5690, 569, 25),
            new NativePortal("Wrong", Map.Trammel, 5870, 530, 15, 5690, 569, 25),
            new NativePortal("Wrong", Map.Trammel, 5871, 530, 15, 5690, 569, 25),
            new NativePortal("Wrong", Map.Trammel, 5870, 531, 15, 5690, 569, 25),
            new NativePortal("Wrong", Map.Trammel, 5867, 528, 15, 5703, 639, 0),
            new NativePortal("Wrong", Map.Trammel, 5868, 528, 15, 5703, 639, 0),
            new NativePortal("Wrong", Map.Trammel, 5868, 529, 15, 5703, 639, 0),
            new NativePortal("Wrong", Map.Trammel, 5867, 529, 15, 5703, 639, 0),
            new NativePortal("Wrong", Map.Trammel, 5705, 625, 0, 5703, 639, 0),
            new NativePortal("Wrong", Map.Trammel, 5733, 554, 20, 5829, 595, 0),
            new NativePortal("Wrong", Map.Trammel, 5690, 569, 25, 5829, 595, 0),
            new NativePortal("Wrong", Map.Felucca, 5827, 593, 0, 5690, 569, 25),
            new NativePortal("Wrong", Map.Felucca, 5829, 593, 0, 5690, 569, 25),
            new NativePortal("Wrong", Map.Felucca, 5871, 531, 15, 5690, 569, 25),
            new NativePortal("Wrong", Map.Felucca, 5870, 530, 15, 5690, 569, 25),
            new NativePortal("Wrong", Map.Felucca, 5871, 530, 15, 5690, 569, 25),
            new NativePortal("Wrong", Map.Felucca, 5870, 531, 15, 5690, 569, 25),
            new NativePortal("Wrong", Map.Felucca, 5867, 528, 15, 5703, 639, 0),
            new NativePortal("Wrong", Map.Felucca, 5868, 528, 15, 5703, 639, 0),
            new NativePortal("Wrong", Map.Felucca, 5868, 529, 15, 5703, 639, 0),
            new NativePortal("Wrong", Map.Felucca, 5867, 529, 15, 5703, 639, 0),
            new NativePortal("Wrong", Map.Felucca, 5705, 625, 0, 5703, 639, 0),
            new NativePortal("Wrong", Map.Felucca, 5733, 554, 20, 5829, 595, 0),
            new NativePortal("Wrong", Map.Felucca, 5690, 569, 25, 5829, 595, 0),
            // Despise: 45 directed routes from pinned upstream CSV.
            new NativePortal("Despise", Map.Felucca, 5504, 569, 46, 5574, 628, 37),
            new NativePortal("Despise", Map.Felucca, 5504, 570, 46, 5574, 629, 37),
            new NativePortal("Despise", Map.Felucca, 5504, 571, 46, 5574, 630, 37),
            new NativePortal("Despise", Map.Felucca, 5572, 632, 17, 5521, 672, 27),
            new NativePortal("Despise", Map.Felucca, 5572, 633, 17, 5521, 673, 27),
            new NativePortal("Despise", Map.Felucca, 5572, 634, 17, 5521, 674, 27),
            new NativePortal("Despise", Map.Felucca, 5573, 628, 42, 5503, 569, 51),
            new NativePortal("Despise", Map.Felucca, 5573, 629, 42, 5503, 570, 51),
            new NativePortal("Despise", Map.Felucca, 5573, 630, 42, 5503, 571, 51),
            new NativePortal("Despise", Map.Felucca, 5588, 632, 30, 1296, 1082, 0),
            new NativePortal("Despise", Map.Felucca, 1296, 1082, 0, 5588, 632, 30),
            new NativePortal("Despise", Map.Felucca, 5588, 630, 30, 1296, 1080, 0),
            new NativePortal("Despise", Map.Felucca, 1296, 1080, 0, 5588, 630, 30),
            new NativePortal("Despise", Map.Felucca, 5588, 631, 30, 1296, 1081, 0),
            new NativePortal("Despise", Map.Felucca, 1296, 1081, 0, 5588, 631, 30),
            new NativePortal("Despise", Map.Felucca, 5522, 672, 32, 5573, 632, 22),
            new NativePortal("Despise", Map.Felucca, 5522, 673, 32, 5573, 633, 22),
            new NativePortal("Despise", Map.Felucca, 5522, 674, 32, 5573, 634, 22),
            new NativePortal("Despise", Map.Felucca, 5386, 756, -8, 5408, 859, 47),
            new NativePortal("Despise", Map.Felucca, 5386, 757, -8, 5408, 860, 47),
            new NativePortal("Despise", Map.Felucca, 5386, 755, -8, 5408, 858, 47),
            new NativePortal("Despise", Map.Felucca, 5409, 860, 52, 5387, 757, -3),
            new NativePortal("Despise", Map.Felucca, 5409, 858, 52, 5387, 755, -3),
            new NativePortal("Despise", Map.Felucca, 5409, 859, 52, 5387, 756, -3),
            new NativePortal("Despise", Map.Trammel, 5504, 569, 46, 5574, 628, 37),
            new NativePortal("Despise", Map.Trammel, 5504, 570, 46, 5574, 629, 37),
            new NativePortal("Despise", Map.Trammel, 5504, 571, 46, 5574, 630, 37),
            new NativePortal("Despise", Map.Trammel, 5572, 632, 17, 5521, 672, 27),
            new NativePortal("Despise", Map.Trammel, 5572, 633, 17, 5521, 673, 27),
            new NativePortal("Despise", Map.Trammel, 5572, 634, 17, 5521, 674, 27),
            new NativePortal("Despise", Map.Trammel, 5573, 628, 42, 5503, 569, 51),
            new NativePortal("Despise", Map.Trammel, 5573, 629, 42, 5503, 570, 51),
            new NativePortal("Despise", Map.Trammel, 5573, 630, 42, 5503, 571, 51),
            new NativePortal("Despise", Map.Trammel, 5588, 632, 30, 1296, 1082, 0),
            new NativePortal("Despise", Map.Trammel, 1296, 1082, 0, 5588, 632, 30),
            new NativePortal("Despise", Map.Trammel, 5588, 630, 30, 1296, 1080, 0),
            new NativePortal("Despise", Map.Trammel, 1296, 1080, 0, 5588, 630, 30),
            new NativePortal("Despise", Map.Trammel, 5588, 631, 30, 1296, 1081, 0),
            new NativePortal("Despise", Map.Trammel, 1296, 1081, 0, 5588, 631, 30),
            new NativePortal("Despise", Map.Trammel, 5522, 672, 32, 5573, 632, 22),
            new NativePortal("Despise", Map.Trammel, 5522, 673, 32, 5573, 633, 22),
            new NativePortal("Despise", Map.Trammel, 5522, 674, 32, 5573, 634, 22),
            new NativePortal("Despise", Map.Trammel, 5386, 756, -8, 5408, 859, 47),
            new NativePortal("Despise", Map.Trammel, 5386, 757, -8, 5408, 860, 47),
            new NativePortal("Despise", Map.Trammel, 5386, 755, -8, 5408, 858, 47),
            // Deceit: 38 directed routes from pinned upstream CSV.
            new NativePortal("Deceit", Map.Felucca, 4110, 430, 5, 5187, 639, 0),
            new NativePortal("Deceit", Map.Felucca, 4111, 430, 5, 5188, 639, 0),
            new NativePortal("Deceit", Map.Felucca, 4112, 430, 5, 5189, 639, 0),
            new NativePortal("Deceit", Map.Felucca, 5187, 639, 0, 4110, 430, 5),
            new NativePortal("Deceit", Map.Felucca, 5188, 639, 0, 4111, 430, 5),
            new NativePortal("Deceit", Map.Felucca, 5189, 639, 0, 4112, 430, 5),
            new NativePortal("Deceit", Map.Felucca, 5216, 586, -13, 5304, 533, 2),
            new NativePortal("Deceit", Map.Felucca, 5217, 586, -13, 5305, 533, 2),
            new NativePortal("Deceit", Map.Felucca, 5218, 586, -13, 5306, 533, 2),
            new NativePortal("Deceit", Map.Felucca, 5304, 532, 7, 5216, 585, -8),
            new NativePortal("Deceit", Map.Felucca, 5305, 532, 7, 5217, 585, -8),
            new NativePortal("Deceit", Map.Felucca, 5306, 532, 7, 5218, 585, -8),
            new NativePortal("Deceit", Map.Felucca, 5218, 761, -28, 5305, 651, 7),
            new NativePortal("Deceit", Map.Felucca, 5219, 761, -28, 5306, 651, 7),
            new NativePortal("Deceit", Map.Felucca, 5305, 650, 12, 5218, 760, -23),
            new NativePortal("Deceit", Map.Felucca, 5306, 650, 12, 5219, 760, -23),
            new NativePortal("Deceit", Map.Felucca, 5346, 578, 5, 5137, 649, 5),
            new NativePortal("Deceit", Map.Felucca, 5137, 649, 5, 5346, 578, 5),
            new NativePortal("Deceit", Map.Felucca, 5186, 639, 0, 4110, 430, 5),
            new NativePortal("Deceit", Map.Trammel, 4110, 430, 5, 5187, 639, 0),
            new NativePortal("Deceit", Map.Trammel, 4111, 430, 5, 5188, 639, 0),
            new NativePortal("Deceit", Map.Trammel, 4112, 430, 5, 5189, 639, 0),
            new NativePortal("Deceit", Map.Trammel, 5187, 639, 0, 4110, 430, 5),
            new NativePortal("Deceit", Map.Trammel, 5188, 639, 0, 4111, 430, 5),
            new NativePortal("Deceit", Map.Trammel, 5189, 639, 0, 4112, 430, 5),
            new NativePortal("Deceit", Map.Trammel, 5216, 586, -13, 5304, 533, 2),
            new NativePortal("Deceit", Map.Trammel, 5217, 586, -13, 5305, 533, 2),
            new NativePortal("Deceit", Map.Trammel, 5218, 586, -13, 5306, 533, 2),
            new NativePortal("Deceit", Map.Trammel, 5304, 532, 7, 5216, 585, -8),
            new NativePortal("Deceit", Map.Trammel, 5305, 532, 7, 5217, 585, -8),
            new NativePortal("Deceit", Map.Trammel, 5306, 532, 7, 5218, 585, -8),
            new NativePortal("Deceit", Map.Trammel, 5218, 761, -28, 5305, 651, 7),
            new NativePortal("Deceit", Map.Trammel, 5219, 761, -28, 5306, 651, 7),
            new NativePortal("Deceit", Map.Trammel, 5305, 650, 12, 5218, 760, -23),
            new NativePortal("Deceit", Map.Trammel, 5306, 650, 12, 5219, 760, -23),
            new NativePortal("Deceit", Map.Trammel, 5346, 578, 5, 5137, 649, 5),
            new NativePortal("Deceit", Map.Trammel, 5137, 649, 5, 5346, 578, 5),
            new NativePortal("Deceit", Map.Trammel, 5186, 639, 0, 4110, 430, 5),
            // Covetous: 80 directed routes from pinned upstream CSV.
            new NativePortal("Covetous", Map.Felucca, 2498, 916, 0, 5455, 1864, 0),
            new NativePortal("Covetous", Map.Felucca, 5455, 1864, 0, 2498, 916, 0),
            new NativePortal("Covetous", Map.Felucca, 2499, 916, 0, 5456, 1864, 0),
            new NativePortal("Covetous", Map.Felucca, 5456, 1864, 0, 2499, 916, 0),
            new NativePortal("Covetous", Map.Felucca, 2500, 916, 0, 5457, 1864, 0),
            new NativePortal("Covetous", Map.Felucca, 5457, 1864, 0, 2500, 916, 0),
            new NativePortal("Covetous", Map.Felucca, 2384, 836, 0, 5615, 1996, 0),
            new NativePortal("Covetous", Map.Felucca, 5615, 1996, 0, 2384, 836, 0),
            new NativePortal("Covetous", Map.Felucca, 2384, 837, 0, 5615, 1997, 0),
            new NativePortal("Covetous", Map.Felucca, 5615, 1997, 0, 2384, 837, 0),
            new NativePortal("Covetous", Map.Felucca, 2384, 838, 0, 5615, 1998, 0),
            new NativePortal("Covetous", Map.Felucca, 5615, 1998, 0, 2384, 838, 0),
            new NativePortal("Covetous", Map.Felucca, 2420, 883, 0, 5392, 1959, 0),
            new NativePortal("Covetous", Map.Felucca, 5392, 1959, 0, 2420, 883, 0),
            new NativePortal("Covetous", Map.Felucca, 2421, 883, 0, 5393, 1959, 0),
            new NativePortal("Covetous", Map.Felucca, 5393, 1959, 0, 2421, 883, 0),
            new NativePortal("Covetous", Map.Felucca, 2422, 883, 0, 5394, 1959, 0),
            new NativePortal("Covetous", Map.Felucca, 5394, 1959, 0, 2422, 883, 0),
            new NativePortal("Covetous", Map.Felucca, 2455, 858, 0, 5388, 2027, 0),
            new NativePortal("Covetous", Map.Felucca, 5388, 2027, 0, 2455, 858, 0),
            new NativePortal("Covetous", Map.Felucca, 2456, 858, 0, 5389, 2027, 0),
            new NativePortal("Covetous", Map.Felucca, 5389, 2027, 0, 2456, 858, 0),
            new NativePortal("Covetous", Map.Felucca, 2457, 858, 0, 5390, 2027, 0),
            new NativePortal("Covetous", Map.Felucca, 5390, 2027, 0, 2457, 858, 0),
            new NativePortal("Covetous", Map.Felucca, 2544, 850, 0, 5578, 1927, 0),
            new NativePortal("Covetous", Map.Felucca, 5578, 1927, 0, 2544, 850, 0),
            new NativePortal("Covetous", Map.Felucca, 2545, 850, 0, 5579, 1927, 0),
            new NativePortal("Covetous", Map.Felucca, 5579, 1927, 0, 2545, 850, 0),
            new NativePortal("Covetous", Map.Felucca, 2546, 850, 0, 5580, 1927, 0),
            new NativePortal("Covetous", Map.Felucca, 5580, 1927, 0, 2546, 850, 0),
            new NativePortal("Covetous", Map.Felucca, 5551, 1805, 12, 5556, 1825, -3),
            new NativePortal("Covetous", Map.Felucca, 5552, 1805, 12, 5557, 1825, -3),
            new NativePortal("Covetous", Map.Felucca, 5553, 1805, 12, 5557, 1825, -3),
            new NativePortal("Covetous", Map.Felucca, 5556, 1826, -10, 5551, 1806, 7),
            new NativePortal("Covetous", Map.Felucca, 5557, 1826, -10, 5552, 1806, 7),
            new NativePortal("Covetous", Map.Felucca, 5466, 1804, 12, 5593, 1840, -3),
            new NativePortal("Covetous", Map.Felucca, 5466, 1805, 12, 5593, 1841, -3),
            new NativePortal("Covetous", Map.Felucca, 5466, 1806, 12, 5593, 1842, -3),
            new NativePortal("Covetous", Map.Felucca, 5594, 1840, -8, 5467, 1804, 7),
            new NativePortal("Covetous", Map.Felucca, 5594, 1841, -8, 5467, 1805, 7),
            new NativePortal("Covetous", Map.Trammel, 2498, 916, 0, 5455, 1864, 0),
            new NativePortal("Covetous", Map.Trammel, 5455, 1864, 0, 2498, 916, 0),
            new NativePortal("Covetous", Map.Trammel, 2499, 916, 0, 5456, 1864, 0),
            new NativePortal("Covetous", Map.Trammel, 5456, 1864, 0, 2499, 916, 0),
            new NativePortal("Covetous", Map.Trammel, 2500, 916, 0, 5457, 1864, 0),
            new NativePortal("Covetous", Map.Trammel, 5457, 1864, 0, 2500, 916, 0),
            new NativePortal("Covetous", Map.Trammel, 2384, 836, 0, 5615, 1996, 0),
            new NativePortal("Covetous", Map.Trammel, 5615, 1996, 0, 2384, 836, 0),
            new NativePortal("Covetous", Map.Trammel, 2384, 837, 0, 5615, 1997, 0),
            new NativePortal("Covetous", Map.Trammel, 5615, 1997, 0, 2384, 837, 0),
            new NativePortal("Covetous", Map.Trammel, 2384, 838, 0, 5615, 1998, 0),
            new NativePortal("Covetous", Map.Trammel, 5615, 1998, 0, 2384, 838, 0),
            new NativePortal("Covetous", Map.Trammel, 2420, 883, 0, 5392, 1959, 0),
            new NativePortal("Covetous", Map.Trammel, 5392, 1959, 0, 2420, 883, 0),
            new NativePortal("Covetous", Map.Trammel, 2421, 883, 0, 5393, 1959, 0),
            new NativePortal("Covetous", Map.Trammel, 5393, 1959, 0, 2421, 883, 0),
            new NativePortal("Covetous", Map.Trammel, 2422, 883, 0, 5394, 1959, 0),
            new NativePortal("Covetous", Map.Trammel, 5394, 1959, 0, 2422, 883, 0),
            new NativePortal("Covetous", Map.Trammel, 2455, 858, 0, 5388, 2027, 0),
            new NativePortal("Covetous", Map.Trammel, 5388, 2027, 0, 2455, 858, 0),
            new NativePortal("Covetous", Map.Trammel, 2456, 858, 0, 5389, 2027, 0),
            new NativePortal("Covetous", Map.Trammel, 5389, 2027, 0, 2456, 858, 0),
            new NativePortal("Covetous", Map.Trammel, 2457, 858, 0, 5390, 2027, 0),
            new NativePortal("Covetous", Map.Trammel, 5390, 2027, 0, 2457, 858, 0),
            new NativePortal("Covetous", Map.Trammel, 2544, 850, 0, 5578, 1927, 0),
            new NativePortal("Covetous", Map.Trammel, 5578, 1927, 0, 2544, 850, 0),
            new NativePortal("Covetous", Map.Trammel, 2545, 850, 0, 5579, 1927, 0),
            new NativePortal("Covetous", Map.Trammel, 5579, 1927, 0, 2545, 850, 0),
            new NativePortal("Covetous", Map.Trammel, 2546, 850, 0, 5580, 1927, 0),
            new NativePortal("Covetous", Map.Trammel, 5580, 1927, 0, 2546, 850, 0),
            new NativePortal("Covetous", Map.Trammel, 5551, 1805, 12, 5556, 1825, -3),
            new NativePortal("Covetous", Map.Trammel, 5552, 1805, 12, 5557, 1825, -3),
            new NativePortal("Covetous", Map.Trammel, 5553, 1805, 12, 5557, 1825, -3),
            new NativePortal("Covetous", Map.Trammel, 5556, 1826, -10, 5551, 1806, 7),
            new NativePortal("Covetous", Map.Trammel, 5557, 1826, -10, 5552, 1806, 7),
            new NativePortal("Covetous", Map.Trammel, 5466, 1804, 12, 5593, 1840, -3),
            new NativePortal("Covetous", Map.Trammel, 5466, 1805, 12, 5593, 1841, -3),
            new NativePortal("Covetous", Map.Trammel, 5466, 1806, 12, 5593, 1842, -3),
            new NativePortal("Covetous", Map.Trammel, 5594, 1840, -8, 5467, 1804, 7),
            new NativePortal("Covetous", Map.Trammel, 5594, 1841, -8, 5467, 1805, 7),
            // Shame: 28 directed routes from pinned upstream CSV.
            new NativePortal("Shame", Map.Felucca, 512, 1559, 0, 5394, 127, 0),
            new NativePortal("Shame", Map.Felucca, 5394, 127, 0, 512, 1559, 0),
            new NativePortal("Shame", Map.Felucca, 513, 1559, 0, 5395, 127, 0),
            new NativePortal("Shame", Map.Felucca, 5395, 127, 0, 513, 1559, 0),
            new NativePortal("Shame", Map.Felucca, 514, 1559, 0, 5396, 127, 0),
            new NativePortal("Shame", Map.Felucca, 5396, 127, 0, 514, 1559, 0),
            new NativePortal("Shame", Map.Felucca, 5490, 19, -25, 5514, 10, 5),
            new NativePortal("Shame", Map.Felucca, 5514, 10, 5, 5490, 19, -25),
            new NativePortal("Shame", Map.Felucca, 5875, 19, -5, 5507, 162, 5),
            new NativePortal("Shame", Map.Felucca, 5507, 162, 5, 5875, 19, -5),
            new NativePortal("Shame", Map.Felucca, 5604, 102, 5, 5514, 147, 25),
            new NativePortal("Shame", Map.Felucca, 5514, 147, 25, 5604, 102, 5),
            new NativePortal("Shame", Map.Felucca, 5513, 176, 5, 5540, 187, 0),
            new NativePortal("Shame", Map.Felucca, 5538, 170, 5, 5517, 176, 0),
            new NativePortal("Shame", Map.Trammel, 512, 1559, 0, 5394, 127, 0),
            new NativePortal("Shame", Map.Trammel, 5394, 127, 0, 512, 1559, 0),
            new NativePortal("Shame", Map.Trammel, 513, 1559, 0, 5395, 127, 0),
            new NativePortal("Shame", Map.Trammel, 5395, 127, 0, 513, 1559, 0),
            new NativePortal("Shame", Map.Trammel, 514, 1559, 0, 5396, 127, 0),
            new NativePortal("Shame", Map.Trammel, 5396, 127, 0, 514, 1559, 0),
            new NativePortal("Shame", Map.Trammel, 5490, 19, -25, 5514, 10, 5),
            new NativePortal("Shame", Map.Trammel, 5514, 10, 5, 5490, 19, -25),
            new NativePortal("Shame", Map.Trammel, 5875, 19, -5, 5507, 162, 5),
            new NativePortal("Shame", Map.Trammel, 5507, 162, 5, 5875, 19, -5),
            new NativePortal("Shame", Map.Trammel, 5604, 102, 5, 5514, 147, 25),
            new NativePortal("Shame", Map.Trammel, 5514, 147, 25, 5604, 102, 5),
            new NativePortal("Shame", Map.Trammel, 5513, 176, 5, 5540, 187, 0),
            new NativePortal("Shame", Map.Trammel, 5538, 170, 5, 5517, 176, 0),
            // Destard: 44 directed routes from pinned upstream CSV.
            new NativePortal("Destard", Map.Felucca, 5242, 1007, 0, 1175, 2635, 0),
            new NativePortal("Destard", Map.Felucca, 1175, 2635, 0, 5242, 1007, 0),
            new NativePortal("Destard", Map.Felucca, 5243, 1007, 0, 1176, 2635, 0),
            new NativePortal("Destard", Map.Felucca, 1176, 2635, 0, 5243, 1007, 0),
            new NativePortal("Destard", Map.Felucca, 5244, 1007, 0, 1177, 2635, 0),
            new NativePortal("Destard", Map.Felucca, 1177, 2635, 0, 5244, 1007, 0),
            new NativePortal("Destard", Map.Felucca, 5142, 797, 22, 5129, 908, -23),
            new NativePortal("Destard", Map.Felucca, 5143, 797, 22, 5130, 908, -23),
            new NativePortal("Destard", Map.Felucca, 5144, 797, 22, 5131, 908, -23),
            new NativePortal("Destard", Map.Felucca, 5145, 797, 22, 5132, 908, -23),
            new NativePortal("Destard", Map.Felucca, 5153, 808, -25, 5134, 984, 17),
            new NativePortal("Destard", Map.Felucca, 5153, 809, -25, 5134, 985, 17),
            new NativePortal("Destard", Map.Felucca, 5153, 810, -25, 5134, 986, 17),
            new NativePortal("Destard", Map.Felucca, 5153, 811, -25, 5134, 987, 17),
            new NativePortal("Destard", Map.Felucca, 5129, 909, -28, 5142, 798, 17),
            new NativePortal("Destard", Map.Felucca, 5130, 909, -28, 5143, 798, 17),
            new NativePortal("Destard", Map.Felucca, 5131, 909, -28, 5144, 798, 17),
            new NativePortal("Destard", Map.Felucca, 5132, 909, -28, 5145, 798, 17),
            new NativePortal("Destard", Map.Felucca, 5133, 984, 22, 5152, 808, -19),
            new NativePortal("Destard", Map.Felucca, 5133, 985, 22, 5152, 809, -19),
            new NativePortal("Destard", Map.Felucca, 5133, 986, 22, 5152, 810, -19),
            new NativePortal("Destard", Map.Felucca, 5133, 987, 22, 5152, 811, -19),
            new NativePortal("Destard", Map.Trammel, 5242, 1007, 0, 1175, 2635, 0),
            new NativePortal("Destard", Map.Trammel, 1175, 2635, 0, 5242, 1007, 0),
            new NativePortal("Destard", Map.Trammel, 5243, 1007, 0, 1176, 2635, 0),
            new NativePortal("Destard", Map.Trammel, 1176, 2635, 0, 5243, 1007, 0),
            new NativePortal("Destard", Map.Trammel, 5244, 1007, 0, 1177, 2635, 0),
            new NativePortal("Destard", Map.Trammel, 1177, 2635, 0, 5244, 1007, 0),
            new NativePortal("Destard", Map.Trammel, 5142, 797, 22, 5129, 908, -23),
            new NativePortal("Destard", Map.Trammel, 5143, 797, 22, 5130, 908, -23),
            new NativePortal("Destard", Map.Trammel, 5144, 797, 22, 5131, 908, -23),
            new NativePortal("Destard", Map.Trammel, 5145, 797, 22, 5132, 908, -23),
            new NativePortal("Destard", Map.Trammel, 5153, 808, -25, 5134, 984, 17),
            new NativePortal("Destard", Map.Trammel, 5153, 809, -25, 5134, 985, 17),
            new NativePortal("Destard", Map.Trammel, 5153, 810, -25, 5134, 986, 17),
            new NativePortal("Destard", Map.Trammel, 5153, 811, -25, 5134, 987, 17),
            new NativePortal("Destard", Map.Trammel, 5129, 909, -28, 5142, 798, 17),
            new NativePortal("Destard", Map.Trammel, 5130, 909, -28, 5143, 798, 17),
            new NativePortal("Destard", Map.Trammel, 5131, 909, -28, 5144, 798, 17),
            new NativePortal("Destard", Map.Trammel, 5132, 909, -28, 5145, 798, 17),
            new NativePortal("Destard", Map.Trammel, 5133, 984, 22, 5152, 808, -19),
            new NativePortal("Destard", Map.Trammel, 5133, 985, 22, 5152, 809, -19),
            new NativePortal("Destard", Map.Trammel, 5133, 986, 22, 5152, 810, -19),
            new NativePortal("Destard", Map.Trammel, 5133, 987, 22, 5152, 811, -19),
            // Haven: 2 directed routes from pinned upstream CSV.
            new NativePortal("Haven", Map.Trammel, 3508, 2777, 26, 5912, 355, 0),
            new NativePortal("Haven", Map.Trammel, 5912, 355, 0, 3508, 2777, 26),
        };

        private static void EnsureDungeonPortals()
        {
            var totals = new Dictionary<string, int[]>();
            foreach (NativePortal route in NativePortals)
            {
                if (!totals.TryGetValue(route.Dungeon, out int[] count))
                    totals[route.Dungeon] = count = new int[4];
                try { count[EnsureNativePortal(route)]++; }
                catch (Exception ex)
                {
                    count[3]++;
                    Console.WriteLine("DungeonPortalAudit: {0} {1} {2}: {3}", route.Dungeon, route.Map, route.Source, ex.Message);
                }
            }
            foreach (var entry in totals)
                Console.WriteLine("DungeonPortalAudit: {0} created={1} enabled={2} existing={3} conflict={4}",
                    entry.Key, entry.Value[0], entry.Value[1], entry.Value[2], entry.Value[3]);
            foreach (DungeonDestination d in Destinations)
            {
                var anchor = new Point3D(d.X, d.Y, d.Z);
                if (IsNativeEntrance(d.Name, anchor) && TryFindEntranceLanding(d.Map, anchor, false, out Point3D landing))
                    Console.WriteLine("DungeonPortalAudit: {0} map={1} landing={2}", d.Name, d.Map, landing);
                else
                    Console.WriteLine("DungeonPortalAudit: {0} map={1} requires landing review: {2}", d.Name, d.Map, anchor);
                foreach (DungeonFloor floor in DungeonFloor.Find(d))
                {
                    if (!floor.Enabled)
                    {
                        Console.WriteLine("DungeonFloorAudit: {0} L{1} special/disabled", floor.Dungeon, floor.Level);
                        continue;
                    }
                    bool ok = TryFindEntranceLanding(d.Map, floor.Anchor, false, out Point3D floorLanding, floor.Dungeon);
                    Region actual = Region.Find(floor.Anchor, d.Map);
                    Console.WriteLine("DungeonFloorAudit: {0} L{1} anchor={2} {3} landing={4} region={5} type={6}", floor.Dungeon, floor.Level, floor.Anchor, ok ? "OK" : "BLOCKED", floorLanding, actual.Name, actual.GetType().Name);
                }
            }
        }

        // Preserve existing custom/quest portals and all non-portal world objects.
        // A conflict is logged rather than silently overriding an operator's route.
        private static int EnsureNativePortal(NativePortal route)
        {
            Map map = route.Map;
            Point3D source = route.Source, dest = route.Destination;
            Teleporter matching = null;
            bool conflict = false;
            var items = map.GetItemsInRange(source, 0);
            try
            {
                foreach (Item item in items)
                {
                    if (item.Deleted || !(item is Teleporter portal) ||
                        Math.Abs(item.Z - source.Z) > 12) continue;
                    if (item.GetType() == typeof(Teleporter) && item.Z == source.Z &&
                        portal.PointDest == dest && (portal.MapDest == map || portal.MapDest == null))
                    {
                        if (matching != null) conflict = true;
                        matching = portal;
                    }
                    else conflict = true;
                }
            }
            finally { items.Free(); }
            if (conflict)
            {
                Console.WriteLine("DungeonPortalAudit: conflict {0} {1} {2} -> {3}; preserved.", route.Dungeon, map, source, dest);
                return 3;
            }
            if (matching != null)
            {
                if (!matching.Active) { matching.Active = true; return 1; }
                return 2;
            }
            new Teleporter(dest, map).MoveToWorld(source, map);
            return 0;
        }

        private static Point3D NormalizeEntrance(string name, Point3D point)
        {
            if (name.IndexOf("Wrong", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(2043, 238, 10))
                return new Point3D(2042, 215, 14);
            if (name.IndexOf("Despise", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(1293, 1080, 0))
                return new Point3D(1296, 1081, 0);
            if (name.IndexOf("Deceit", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(4111, 432, 5))
                return new Point3D(4111, 430, 5);
            if (name.IndexOf("Covetous", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(2499, 919, 0))
                return new Point3D(2499, 916, 0);
            if (name.IndexOf("Shame", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(514, 1564, 0))
                return new Point3D(513, 1559, 0);
            if (name.IndexOf("Destard", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(1176, 2639, 0))
                return new Point3D(1176, 2635, 0);
            return point;
        }

        internal static bool IsNativeEntrance(string name, Point3D point)
        {
            if (name.IndexOf("Wrong", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(2042, 215, 14)) return true;
            if (name.IndexOf("Despise", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(1296, 1081, 0)) return true;
            if (name.IndexOf("Deceit", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(4111, 430, 5)) return true;
            if (name.IndexOf("Covetous", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(2499, 916, 0)) return true;
            if (name.IndexOf("Shame", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(513, 1559, 0)) return true;
            if (name.IndexOf("Destard", StringComparison.OrdinalIgnoreCase) >= 0 && point == new Point3D(1176, 2635, 0)) return true;
            return false;
        }

        private static void EnsureDefaults()
        {
            if (_destinations != null)
                return;

            _destinations = new List<DungeonDestination>
            {
                new DungeonDestination("Wrong 입구", DungeonCost(0), 2042, 215, 14, Map.Felucca, "입문"),
                new DungeonDestination("Despise 입구", DungeonCost(1), 1296, 1081, 0, Map.Felucca, "초급"),
                new DungeonDestination("Deceit 입구", DungeonCost(2), 4111, 430, 5, Map.Felucca, "중급"),
                new DungeonDestination("Covetous 입구", DungeonCost(3), 2499, 916, 0, Map.Felucca, "상급"),
                new DungeonDestination("Shame 입구", DungeonCost(4), 513, 1559, 0, Map.Felucca, "최상급"),
                new DungeonDestination("Destard 입구", DungeonCost(5), 1176, 2635, 0, Map.Felucca, "최고난도")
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
                            Point3D normalized = NormalizeEntrance(name, new Point3D(x, y, z));
                            if (normalized != new Point3D(x, y, z))
                                Console.WriteLine("DungeonPortalAudit: migrated {0} {1},{2},{3} -> {4}", name, x, y, z, normalized);
                            loaded.Add(new DungeonDestination(name, DungeonCost(tier), normalized.X, normalized.Y, normalized.Z, map, tiers[tier]));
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

        internal static void TryTravelFloor(PlayerMobile player, int index, DungeonFloor floor)
        {
            if (floor == null || !floor.Enabled || index < 0 || index >= Destinations.Count) return;
            DungeonDestination d = Destinations[index];
            if (d.Map != Map.Felucca || !IsNativeEntrance(d.Name, new Point3D(d.X, d.Y, d.Z)) ||
                d.Name.IndexOf(floor.Dungeon, StringComparison.OrdinalIgnoreCase) < 0) return;
            // The anchor is a reference, not necessarily a legal standing tile.
            // Validate the resolved candidate, not the reference tile, before charging.
            TryTravelTo(player, DungeonTravelGump.KoreanDungeonName(floor.Dungeon) + " " + floor.Level + "층",
                d.Cost, floor.Anchor.X, floor.Anchor.Y, floor.Anchor.Z, d.Map, false, false, floor.Dungeon);
        }

        // Only the six registered ordinary Felucca dungeon regions may use the paid floor route.
        private static bool IsOrdinaryFloorRegion(Map map, Point3D location, string dungeon = null)
        {
            if (map != Map.Felucca) return false;
            Region region = Region.Find(location, map);
            if (!region.IsPartOf<Server.Regions.DungeonRegion>()) return false;
            // Native champion spawn rectangles overlap ordinary dungeon floors. Do not
            // reject a whole floor on account of those three known arrival altars.
            var champion = region.GetRegion(typeof(Server.Engines.CannedEvil.ChampionSpawnRegion))
                as Server.Engines.CannedEvil.ChampionSpawnRegion;
            if (champion != null)
            {
                var spawn = champion.ChampionSpawn;
                if (spawn == null || spawn.Deleted || spawn.Map != map) return false;
                bool known = (spawn.SpawnName == "Deceit" && spawn.X == 5178 && spawn.Y == 708 && region.IsPartOf("Deceit"))
                    || (spawn.SpawnName == "Despise" && spawn.X == 5557 && spawn.Y == 824 && region.IsPartOf("Despise"))
                    || (spawn.SpawnName == "Destard" && spawn.X == 5259 && spawn.Y == 837 && region.IsPartOf("Destard"));
                if (!known || (dungeon != null && !String.Equals(spawn.SpawnName, dungeon, StringComparison.OrdinalIgnoreCase))) return false;
                // Avoid landing right at an altar/boss. Existing combat rules remain.
                if (dungeon != null && Math.Max(Math.Abs(location.X - spawn.X), Math.Abs(location.Y - spawn.Y)) <= 18) return false;
            }
            // Wrong level 3 contains prison/quest mechanics; never bypass its restrictions.
            if (region.IsPartOf("Wrong") && location.X >= 5687 && location.X < 5720 &&
                location.Y >= 623 && location.Y < 667) return false;
            if (dungeon != null) return region.IsPartOf(dungeon);
            return region.IsPartOf("Wrong") || region.IsPartOf("Despise") || region.IsPartOf("Deceit") ||
                region.IsPartOf("Covetous") || region.IsPartOf("Shame") || region.IsPartOf("Destard");
        }

        public static void TryTravelTown(PlayerMobile player, int index)
        {
            if (index < 0 || index >= _towns.Length)
                return;

            if (player == null || player.Map == null || player.Map == Map.Internal)
                return;

            TownDestination town = _towns[index];
            // Town destinations are always on the safe Trammel facet, independent of origin.
            Map map = Map.Trammel;
            bool britainReturn = index == 0 && IsDungeonReturnSource(player);
            Point3D target = index == 0 ? new Point3D(1601, 1568, 20) : new Point3D(town.X, town.Y, map.GetAverageZ(town.X, town.Y));
            TryTravelTo(player, town.Name, player.Alive ? 2000 : 0, target.X, target.Y, target.Z, map, true, britainReturn);
        }

        internal static int SupplyFare(Map map, Point3D origin, out string floor)
        {
            floor = null;
            if (map != Map.Trammel && map != Map.Felucca) return -1;
            Region region = Region.Find(origin, map);
            if (!region.IsPartOf<Server.Regions.DungeonRegion>()) return 2000;
            string[] names = { "Wrong", "Despise", "Deceit", "Covetous", "Shame", "Destard" };
            for (int i = 0; i < names.Length; i++)
                if (IsOrdinaryFloorRegion(map, origin, names[i]))
                { floor = names[i]; return DungeonCost(i); }
            return -1;
        }

        internal static void ResumeHunt(PlayerMobile player, Map map, Point3D origin, int cost, string floor)
        {
            if (!player.Alive || player.Map != Map.Trammel || !player.InRange(new Point3D(1601, 1568, 20), 8) ||
                cost <= 0 || SupplyFare(map, origin, out string expected) != cost || expected != floor) return;
            TryTravelTo(player, "원래 사냥터", cost, origin.X, origin.Y, origin.Z, map, false, false, floor);
        }

        private static bool IsDungeonReturnSource(PlayerMobile player)
        {
            if (player.Region.IsPartOf<Server.Regions.DungeonRegion>()) return true;
            return player.Map == Map.Trammel && player.X >= 5850 && player.X < 6000 &&
                player.Y >= 250 && player.Y < 370;
        }

        internal static void TryBeginnerMine(PlayerMobile player, bool returning)
        {
            if (!BeginnerServices.CanUseRoute(player, returning))
            {
                if (player != null) player.SendMessage(38, "브리튼 여관 또는 광산 입구 근처에서 이용하세요.");
                return;
            }
            Point3D target = returning ? BeginnerServices.BritainInn : BeginnerServices.MineEntry;
            TryTravelTo(player, returning ? "브리튼 여관" : "헤이븐 광산 입구", 0, target.X, target.Y, target.Z, Map.Trammel);
        }

        public static void TryTravelBeginnerHunt(PlayerMobile player)
        {
            Point3D target = BeginnerServices.MineEntry;
            TryTravelTo(player, "초보자 사냥터 - 헤이븐 광산", 1000, target.X, target.Y, target.Z, Map.Trammel);
        }

        private static void TryTravelTo(PlayerMobile player, string name, int cost, int x, int y, int z, Map map, bool townTravel = false, bool britainReturn = false, string floorRegion = null)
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

                bool ghostTownTravel = !player.Alive && townTravel;
                if (!player.Alive && !ghostTownTravel)
                {
                    player.SendMessage(38, "유령 상태에서는 마을로만 무료 이동할 수 있습니다.");
                    return;
                }
                if (ghostTownTravel) cost = 0;

                // A dead, deleted, or out-of-range old NPC target must not lock travel forever.
                Mobile combatant = player.Combatant as Mobile;
                bool activeTarget = player.Combatant != null && (combatant == null ||
                    (!combatant.Deleted && combatant.Alive && combatant.Map == player.Map && player.InRange(combatant, 18)));
                if (!britainReturn && !ghostTownTravel && (activeTarget || SpellHelper.CheckCombat(player)))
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
                if ((!britainReturn && (player.Criminal || player.Spell != null || player.Frozen || player.Paralyzed
                    || (!ghostTownTravel && Server.Misc.WeightOverloading.IsOverloaded(player))))
                    || player.Holding != null || Server.Factions.Sigil.ExistsOn(player)
                    || Server.Engines.CityLoyalty.CityTradeSystem.HasTrade(player))
                {
                    player.SendMessage(38, "현재 상태에서는 순간이동할 수 없습니다.");
                    return;
                }

                if (map == Map.Felucca && player.Young)
                {
                    player.SendMessage(38, "펠루카 던전은 초보자 보호 상태에서는 이동할 수 없습니다. 보호 해제는 선택 사항이며 계정 전체에 적용됩니다.");
                    player.SendMessage(38, "보호 해제에 동의하면 확인창에서 승인한 후 던전을 다시 선택하세요. 비용은 차감하지 않았습니다.");
                    player.CloseGump(typeof(RenounceYoungGump));
                    player.SendGump(new RenounceYoungGump());
                    return;
                }

                if (SpellHelper.RestrictRedTravel && player.Murderer && map.Rules != MapRules.FeluccaRules)
                {
                    player.SendMessage(38, "살인자 상태에서는 해당 지역에 이동할 수 없습니다.");
                    return;
                }

                // Native RecallFrom/RecallTo forbid ordinary Felucca dungeons. The paid
                // floor menu is a separate teleport route, not a Recall spell.
                TravelCheckType fromCheck = floorRegion != null && IsOrdinaryFloorRegion(player.Map, player.Location)
                    ? TravelCheckType.TeleportFrom : TravelCheckType.RecallFrom;
                if (!britainReturn && !SpellHelper.CheckTravel(player, fromCheck))
                {
                    player.SendMessage(38, "현재 지역의 순간이동 제한으로 이동할 수 없습니다. 비용은 차감하지 않았습니다.");
                    return;
                }
                // The original mine entrance is a world teleporter endpoint, not
                // necessarily a free standing tile. Resolve a nearby player landing
                // before checking destination restrictions or withdrawing gold.
                bool mineLanding = map == Map.Trammel && location == BeginnerServices.MineEntry;
                bool entranceLanding = floorRegion != null || (!townTravel && IsNativeEntrance(name, location)) || (townTravel && name == "브리튼");
                if ((mineLanding || entranceLanding) && !TryFindEntranceLanding(map, location, mineLanding || townTravel, out location, floorRegion))
                {
                    player.SendMessage(38, "던전 입구 주변에 안전한 이동 좌표가 없습니다. 비용은 차감하지 않았습니다.");
                    Region anchorRegion = Region.Find(new Point3D(x, y, z), map);
                    Console.WriteLine("DungeonPortalAudit: travel blocked {0} map={1} anchor={2},{3},{4} region={5} type={6}", name, map, x, y, z, anchorRegion.Name, anchorRegion.GetType().Name);
                    return;
                }

                if (floorRegion != null && !IsOrdinaryFloorRegion(map, location, floorRegion))
                {
                    player.SendMessage(38, "해당 층의 일반 사냥터 착지 위치를 확인할 수 없습니다. 비용은 차감하지 않았습니다.");
                    return;
                }

                TravelCheckType toCheck = floorRegion != null ? TravelCheckType.TeleportTo : TravelCheckType.RecallTo;
                if (!britainReturn && !SpellHelper.CheckTravel(player, map, location, toCheck))
                {
                    player.SendMessage(38, "목적지의 순간이동 제한으로 이동할 수 없습니다. 비용은 차감하지 않았습니다.");
                    return;
                }

                if (!map.CanFit(location, 16, true, true) ||
                    (!(mineLanding || entranceLanding) && !map.CanSpawnMobile(location.X, location.Y, location.Z)) ||
                    SpellHelper.CheckMulti(location, map))
                {
                    player.SendMessage(38, "목적지 좌표가 안전하지 않아 이동할 수 없습니다. 비용은 차감하지 않았습니다.");
                    Console.WriteLine("DungeonTravel blocked destination {0}: {1},{2},{3} on {4}", name, x, y, z, map);
                    return;
                }

                if (player.Map == map && player.InRange(location, 2))
                {
                    player.SendMessage(38, "이미 목적지 근처에 있습니다. 비용은 차감하지 않았습니다.");
                    return;
                }

                if (cost > 0 && !TryWithdraw(player, cost))
                {
                    player.SendMessage(38, "이동 비용 {0} 골드가 필요합니다.", cost);
                    return;
                }

                // Preserve native three-tile/order rules; ordinary newly tamed
                // pets can accompany the paid travel without requiring a bond.
                var followers = PetCare.Roster(player);
                foreach (BaseCreature pet in followers)
                {
                    if (!ghostTownTravel && pet.Map == player.Map && player.InRange(pet, 3) &&
                        (pet.ControlOrder == OrderType.Guard || pet.ControlOrder == OrderType.Follow ||
                         pet.ControlOrder == OrderType.Come) &&
                        (pet.Alive || pet.IsDeadPet))
                        pet.MoveToWorld(location, map);
                }
                if (britainReturn)
                {
                    if (player.Spell is Spell spell) spell.Disturb(DisturbType.NewCast);
                    player.Combatant = null;
                }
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

        internal static bool TryFindEntranceLanding(Map map, Point3D entrance, bool mine, out Point3D result, string floorRegion = null)
        {
            // Stay on the same side of the dungeon entrance and never land on a portal.
            Region entranceRegion = Region.Find(entrance, map);
            for (int radius = floorRegion != null ? 0 : 1; radius <= 6; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                        int x = entrance.X + dx, y = entrance.Y + dy;
                        if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) continue;
                        int ground = map.GetAverageZ(x, y);
                        // Dungeon floors are often static surfaces rather than land Z.
                        var heights = new List<int> { entrance.Z, ground };
                        for (int dz = 1; dz <= 8; dz++)
                        {
                            heights.Add(entrance.Z + dz);
                            heights.Add(entrance.Z - dz);
                        }
                        foreach (int z in heights)
                        {
                            if (Math.Abs(z - entrance.Z) > 8) continue;
                            Point3D candidate = new Point3D(x, y, z);
                            if ((floorRegion == null && Region.Find(candidate, map) != entranceRegion) ||
                                (floorRegion != null && !IsOrdinaryFloorRegion(map, candidate, floorRegion)) ||
                                !map.CanFit(candidate, 16, true, true) ||
                                SpellHelper.CheckMulti(candidate, map)) continue;
                            if (!mine && radius != 0 && !map.LineOfSight(new Point3D(x, y, z + 10),
                                new Point3D(entrance.X, entrance.Y, entrance.Z + 10))) continue;
                            bool portal = false;
                            foreach (NativePortal route in NativePortals)
                                if (route.Map == map && route.Source.X == x && route.Source.Y == y &&
                                    Math.Abs(route.Source.Z - z) <= 16) { portal = true; break; }
                            if (portal) continue;
                            var items = map.GetItemsInRange(candidate, 0);
                            try
                            {
                                foreach (Item item in items)
                                    if (item is Teleporter && Math.Abs(item.Z - z) <= 16)
                                    {
                                        portal = true;
                                        break;
                                    }
                            }
                            finally { items.Free(); }
                            if (portal) continue;
                            result = candidate;
                            Console.WriteLine("DungeonTravel: entrance landing resolved {0} -> {1}", entrance, result);
                            return true;
                        }
                    }
                }
            }
            result = entrance;
            return false;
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
            _page = page >= 0 && page <= 2 ? page : 0;
            int count = _page == 0 ? DungeonTravel.TownCount : _page == 1 ? DungeonTravel.Destinations.Count : 1;
            _offset = Math.Max(0, Math.Min(offset, Math.Max(0, (count - 1) / PageSize) * PageSize));
            AddPage(0);
            AddBackground(0, 0, 360, 396, 5054);
            AddButton(20, 363, 4005, 4007, 1006, GumpButtonType.Reply, 0);
            AddLabel(55, 363, 1153, "펫 관리");
            AddButton(180, 363, 4005, 4007, 1007, GumpButtonType.Reply, 0);
            AddLabel(215, 363, 1153, "편의 기능");
            AddLabel(20, 12, 1153, "순간이동");
            AddButton(180, 12, 4005, 4007, 1004, GumpButtonType.Reply, 0);
            AddLabel(215, 12, 1153, "전체 지역 정보");
            AddButton(20, 42, 4005, 4007, 1000, GumpButtonType.Reply, 0);
            AddLabel(55, 42, _page == 0 ? 63 : 1153, "마을");
            AddButton(128, 42, 4005, 4007, 1001, GumpButtonType.Reply, 0);
            AddLabel(163, 42, _page == 1 ? 63 : 1153, "던전");
            AddButton(240, 42, 4005, 4007, 1005, GumpButtonType.Reply, 0);
            AddLabel(275, 42, _page == 2 ? 63 : 1153, "초보자");
            Map townMap = Map.Trammel;
            AddLabel(20, 67, 1153, _page == 0
                ? (player.Alive ? "마을: 2,000 골드 / " : "유령: 마을 무료 이동 / ") + FacetName(townMap)
                : _page == 1 ? "던전 선택 / 층별 몬스터·드랍·이동" : "헤이븐 광산 입구 / 1,000 골드");
            int y = 94;
            for (int i = _offset; i < Math.Min(count, _offset + PageSize); i++)
            {
                AddButton(20, y, 4005, 4007, i + 1, GumpButtonType.Reply, 0);
                if (_page == 0)
                {
                    AddLabel(55, y, 1153, DungeonTravel.GetTownName(i));
                }
                else if (_page == 1)
                {
                    DungeonDestination d = DungeonTravel.Destinations[i];
                    AddLabel(55, y, 1153, String.Format("{0} / {1}", KoreanDungeonName(d.Name), d.Difficulty));
                    AddLabel(55, y + 19, 1153, String.Format("{0:N0} 골드 / {1}", d.Cost, FacetName(d.Map)));
                }
                else
                {
                    AddLabel(55, y, 1153, "초보자 사냥터 - 헤이븐 광산");
                    AddLabel(55, y + 19, 1153, "1,000 골드 / 트라멜");
                }
                y += 38;
            }
            AddButton(105,331,4005,4007,1008,GumpButtonType.Reply,0);
            AddLabel(140,331,63,"사냥터 추천");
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
            if (info.ButtonID == 1008) HuntGuideGump.Open(player);
            else if (info.ButtonID == 1007)
                player.SendGump(new ConvenienceGump(player));
            else if (info.ButtonID == 1006)
                player.SendGump(new PetCareGump(player, 0));
            else if (info.ButtonID == 1004)
                player.SendGump(new SourceRegionCatalogGump(player, 0, 0));
            else if (info.ButtonID == 1000 || info.ButtonID == 1001 || info.ButtonID == 1005)
                player.SendGump(new DungeonTravelGump(player, info.ButtonID == 1001 ? 1 : info.ButtonID == 1005 ? 2 : 0));
            else if (info.ButtonID == 1002 || info.ButtonID == 1003)
                player.SendGump(new DungeonTravelGump(player, _page, _offset + (info.ButtonID == 1002 ? -PageSize : PageSize)));
            else if (info.ButtonID > 0)
            {
                int index = info.ButtonID - 1;
                int count = _page == 0 ? DungeonTravel.TownCount : _page == 1 ? DungeonTravel.Destinations.Count : 1;
                if (index >= _offset && index < Math.Min(count, _offset + PageSize))
                {
                    player.CloseGump(typeof(DungeonTravelConfirmGump));
                    if (_page == 1)
                    {
                        player.CloseGump(typeof(DungeonTravelInfoGump));
                        DungeonDestination d = DungeonTravel.Destinations[index];
                        if (DungeonFloor.Find(d).Count > 0)
                            player.SendGump(new DungeonFloorGump(player, _offset, index));
                        else player.SendGump(new DungeonTravelInfoGump(player, _offset, index));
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
            if (Matches(d, "Wrong", 2042, 215, 14))
                return new DungeonReferenceInfo("중상급 / 마법 공격 주의", "주 전투 기술 80~100 권장",
                    "주카 전사 · 주카 로드", "주카 마법사 · 골렘",
                    "주카 로드 기본 체력 241~300", "주요 표본 조련 대상 없음",
                    "아케인 보석 · 일반 전리품", "임뷰잉: 분해 가능한 장비 별도 확인",
                    "챔피언 설정 확인되지 않음");
            if (Matches(d, "Despise", 1296, 1081, 0))
                return new DungeonReferenceInfo("초급~중급 / 깊은 층 주의", "주 전투 기술 50~80 권장",
                    "리자드맨 · 에틴 · 트롤", "대지 정령 · 오우거 로드",
                    "리자드맨 58~72 / 에틴 82~99 HP", "주요 표본 조련 대상 없음",
                    "가시 원피(리자드맨) · 광석", "보석 · 일반 전리품",
                    "챔피언: 해충 군단 / 보상 조건부");
            if (Matches(d, "Deceit", 4111, 430, 5))
                return new DungeonReferenceInfo("중급~상급 / 언데드·마법", "주 전투 기술 70~100 권장",
                    "스켈레톤 · 구울 · 좀비", "레이스 · 리치 · 리치 로드",
                    "구울 46~60 / 리치 103~120 HP", "주요 표본 조련 대상 없음",
                    "무기 · 주문 스크롤", "임뷰잉: 분해 가능한 장비 별도 확인",
                    "챔피언: 불경한 공포 / 보상 조건부");
            if (Matches(d, "Covetous", 2499, 916, 0))
                return new DungeonReferenceInfo("중급~상급 / 거미·언데드", "주 전투 기술 70~100 권장",
                    "게이저 · 스켈레톤 · 미라", "거대 거미 · 드레드 스파이더",
                    "게이저 기본 체력 58~75", "조련: 거대 거미 59.1 / 드레드 96.0",
                    "거미줄 · 나이트셰이드 · 물약", "임뷰잉: 분해 가능한 장비 별도 확인",
                    "챔피언 설정 확인되지 않음");
            if (Matches(d, "Shame", 513, 1559, 0))
                return new DungeonReferenceInfo("초급~최상급 / 층별 편차 큼", "입구 60~80 / 심층 100 이상 권장",
                    "대지 · 불 · 물 · 공기 정령", "독·피 정령 · 크라켄 · 전갈",
                    "대지 76~93 / 독 256~309 HP", "조련: 전갈 47.1",
                    "광석 · 보석 · 마법 시약", "임뷰잉: 분해 가능한 장비 별도 확인",
                    "챔피언 설정 확인되지 않음");
            if (Matches(d, "Destard", 1176, 2635, 0))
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


    internal static class OrdinaryArtifactDrops
    {
        // Exact types only: no boss subclasses or livestock.
        private static readonly Dictionary<Type, int> Tiers = new Dictionary<Type, int>
        {
            { typeof(Mongbat), 0 },
            { typeof(Skeleton), 0 },
            { typeof(GiantSpider), 0 },
            { typeof(Ratman), 1 },
            { typeof(Orc), 1 },
            { typeof(Ettin), 1 },
            { typeof(Lizardman), 1 },
            { typeof(Troll), 1 },
            { typeof(EarthElemental), 1 },
            { typeof(Ghoul), 1 },
            { typeof(Zombie), 1 },
            { typeof(Wraith), 1 },
            { typeof(Gazer), 1 },
            { typeof(FireElemental), 1 },
            { typeof(WaterElemental), 1 },
            { typeof(AirElemental), 1 },
            { typeof(Scorpion), 1 },
            { typeof(Golem), 1 },
            { typeof(JukaWarrior), 1 },
            { typeof(Lich), 2 },
            { typeof(Mummy), 2 },
            { typeof(DreadSpider), 2 },
            { typeof(Drake), 2 },
            { typeof(Wyvern), 2 },
            { typeof(Kraken), 2 },
            { typeof(JukaLord), 2 },
            { typeof(JukaMage), 2 },
            { typeof(OgreLord), 3 },
            { typeof(LichLord), 3 },
            { typeof(PoisonElemental), 3 },
            { typeof(BloodElemental), 3 },
            { typeof(Dragon), 3 },
            { typeof(GreaterDragon), 3 },
            { typeof(AncientWyrm), 3 },
        };
        private static readonly int[] Odds = { 20000, 5000, 2000, 1000 };
        private static readonly string[] Labels = { "0.005%", "0.02%", "0.05%", "0.1%" };
        private static readonly Type[][] Pools =
        {
            new Type[]
            {
                typeof(CavortingClub), typeof(OrcishVisage), typeof(GlovesOfThePugilist), typeof(PolarBearMask),
                typeof(LuckyNecklace), typeof(PhoenixTicket), typeof(ArtsGlasses), typeof(TradeGlasses),
                typeof(TreasureTrinketGlasses), typeof(WizardsGlasses)
            },
            new Type[]
            {
                typeof(AlchemistsBauble), typeof(BurglarsBandana), typeof(GwennosHarp), typeof(IolosLute), typeof(NightsKiss),
                typeof(PetrifiedMatriarchsTongue), typeof(ShadowCloakOfRejuvenation), typeof(RangersCloakOfAugmentation),
                typeof(ObiDiEnse), typeof(ConjureresGarb), typeof(ConjureresGarbHarbringer),
                typeof(CloakOfDeath), typeof(CloakOfLife), typeof(CloakOfPower), typeof(CloakOfSilence)
            },
            new Type[]
            {
                typeof(ArcticDeathDealer), typeof(BlazeOfDeath), typeof(EnchantedTitanLegBone), typeof(VioletCourage), typeof(NoxRangersHeavyCrossbow),
                typeof(JadeSnakeHead), typeof(FrostguardTalisman), typeof(TheRedeemer), typeof(EarringBoxSet),
                typeof(WardedDemonboneBracers), typeof(MyrmidonBascinet), typeof(LeafweaveChest),
                typeof(InitiationSuitBag), typeof(AloronsShorts)
            },
            new Type[]
            {
                typeof(BowOfTheJukaKing), typeof(HeartOfTheLion), typeof(LunaLance), typeof(StaffOfPower), typeof(ShieldOfInvulnerability),
                typeof(ConjurersGrimoire), typeof(OssianGrimoire), typeof(ScrappersCompendium),
                typeof(TomeOfLostKnowledge), typeof(TomeOfEnlightenment), typeof(ClaininsSpellbook),
                typeof(HallowedSpellbook), typeof(FallenMysticsSpellbook)
            },
        };
        internal static bool TryTier(Type type, out int tier) { return Tiers.TryGetValue(type, out tier); }
        internal static string Chance(Type type)
        {
            return Tiers.TryGetValue(type, out int tier) ? Labels[tier] : "대상 제외";
        }
        internal static void Register()
        {
            // Filter native drops before rolling any custom rewards or auto-looting.
            EventSink.CreatureDeath += HuntingGrowth.BalanceDrops;
            EventSink.CreatureDeath += OnDeath;
            EventSink.CreatureDeath += HuntingGrowth.OnDeath;
        }
        private static void OnDeath(CreatureDeathEventArgs e)
        {
            BaseCreature creature = e.Creature as BaseCreature;
            Corpse corpse = e.Corpse as Corpse;
            if (creature == null || corpse == null || corpse.Deleted ||
                e.ClearCorpse || e.PreventDefault || creature.NoKillAwards || creature.NoLootOnDeath ||
                creature.Controlled || creature.Summoned || creature.Allured || creature.IsBonded ||
                creature.LastOwner != null || creature.IsParagon || creature.IsChampionSpawn ||
                creature.GivesMLMinorArtifact || !Tiers.TryGetValue(creature.GetType(), out int tier)) return;
            // One roll per death; existing damage rights credit controlled pets' masters.
            PlayerMobile winner = null;
            int best = -1;
            foreach (var right in creature.GetLootingRights())
            {
                PlayerMobile player = right.m_Mobile as PlayerMobile;
                if (!right.m_HasRight || player == null || player.Deleted ||
                    player.AccessLevel != AccessLevel.Player || player.Map != corpse.Map ||
                    !player.InRange(corpse.GetWorldLocation(), 18)) continue;
                if (right.m_Damage > best) { winner = player; best = right.m_Damage; }
            }
            if (winner == null || Utility.Random(Odds[tier]) != 0) return;
            Item reward = null;
            try
            {
                Type[] pool = Pools[tier];
                reward = (Item)Activator.CreateInstance(pool[Utility.Random(pool.Length)]);
                if (reward == null) return;
                if (winner.Backpack != null && winner.Backpack.TryDropItem(winner, reward, false))
                {
                    AutoHuntPets.TrackDrop(winner, reward, 0);
                    winner.SendMessage(0x35, "일반 사냥 아티팩트를 획득했습니다! 가방을 확인하세요.");
                }
                else
                {
                    corpse.AddCarvedItem(reward, winner);
                    winner.SendMessage(0x35, "아티팩트가 드랍되었습니다! 가방에 공간이 없어 시체에 남았습니다.");
                }
                Convenience.RecordArtifact(winner);
                Console.WriteLine("OrdinaryArtifact: {0} / {1} / {2}", winner.Serial, creature.GetType().Name, reward.GetType().Name);
            }
            catch (Exception ex)
            {
                if (reward != null && !reward.Deleted && reward.Parent == null) reward.Delete();
                Console.WriteLine("OrdinaryArtifact error: {0}", ex);
            }
        }
    }


    // Server-only hunting progression. Existing native boss, pet and treasure systems remain intact.
    public static class HuntingGrowth
    {
        private const string ElitePrefix = "정예 ";
        private static readonly int[] PowerOdds = { 40000, 15000, 6000, 3000 };
        private static readonly int[] AlacrityOdds = { 2000, 1000, 500, 250 };
        private static readonly string[] DungeonNames = { "Wrong", "Despise", "Deceit", "Covetous", "Shame", "Destard" };

        private static bool IsWild(BaseCreature c)
        {
            return c != null && !c.Controlled && !c.Summoned && !c.Allured && !c.IsBonded &&
                c.LastOwner == null && !c.NoKillAwards && !c.NoLootOnDeath;
        }
        private static bool IsElite(BaseCreature c)
        {
            return c.Name != null && c.Name.StartsWith(ElitePrefix, StringComparison.Ordinal);
        }
        private static bool InDungeon(Point3D location, Map map)
        {
            if (map != Map.Felucca && map != Map.Trammel) return false;
            Region region = Region.Find(location, map);
            if (region == null || region.IsPartOf(typeof(Server.Engines.CannedEvil.ChampionSpawnRegion))) return false;
            foreach (string name in DungeonNames)
                if (region.IsPartOf(name)) return true;
            return false;
        }

        // Called by native BaseCreature.OnBeforeSpawn only after its original Paragon roll.
        public static void OnSpawn(BaseCreature creature, Point3D location, Map map)
        {
            PetCare.OnSpawn(creature, location, map);
            if (!Core.AOS || !IsWild(creature) || creature.IsParagon || creature.IsChampionSpawn ||
                creature.GivesMLMinorArtifact || IsElite(creature) ||
                !OrdinaryArtifactDrops.TryTier(creature.GetType(), out int tier) || !InDungeon(location, map)) return;

            // Mutually exclusive variants. Existing Ilshenar Paragons are untouched.
            int roll = Utility.Random(1000);
            if (roll < 10 && creature.CanBeParagon && !creature.Tamable)
            {
                creature.IsParagon = true;
                return;
            }
            if (roll < 10 || roll >= 40 || creature.Tamable || creature.HitsMaxSeed <= 0) return;
            creature.Name = ElitePrefix + creature.Name;
            creature.Hue = 0x489;
            creature.HitsMaxSeed = (int)Math.Ceiling(creature.HitsMaxSeed * 1.5);
            creature.Hits = creature.HitsMax;
            creature.DamageMin += 2;
            creature.DamageMax += 3;
            // Native Mobile/BaseCreature serialization preserves name, hue and stats.
        }

        public static double TreasureChance(BaseCreature creature, double original)
        {
            // Preserve the native chance, including shard-specific settings.
            return original;
        }

        private static readonly HashSet<Type> Materials = new HashSet<Type>
        {
            typeof(IronOre), typeof(DullCopperOre), typeof(IronIngot), typeof(FertileDirt),
            typeof(Log), typeof(Board), typeof(Bone), typeof(Gears), typeof(ArcaneGem),
            typeof(PowerCrystal), typeof(ClockworkAssembly), typeof(Leather), typeof(Hides),
            typeof(Feather), typeof(Cloth), typeof(Wool)
        };

        private static int Reduction(Item item)
        {
            if (item.Deleted || item.IsArtifact || item.Insured || item.QuestItem ||
                item.BlessedFor != null || item.LootType != LootType.Regular ||
                item is Gold || item is PowerScroll || item is ScrollOfAlacrity ||
                item is TreasureMap || item is Container) return 0;
            if (item is BaseWeapon || item is BaseArmor || item is BaseJewel || item is BaseClothing)
            {
                if (item is BaseWeapon w && (w.IsSetItem || w.PlayerConstructed || w.Crafter != null)) return 0;
                if (item is BaseArmor a && (a.PlayerConstructed || a.Crafter != null)) return 0;
                return AutoHuntPets.AllowAutoLoot(item) ? 50 : 70;
            }
            Type t = item.GetType();
            if (item is SpellScroll || Materials.Contains(t) ||
                Array.IndexOf(Loot.GemTypes, t) >= 0 || Array.IndexOf(Loot.RareGemTypes, t) >= 0 ||
                Array.IndexOf(Loot.RegTypes, t) >= 0 || Array.IndexOf(Loot.NecroRegTypes, t) >= 0 ||
                Array.IndexOf(Loot.MysticRegTypes, t) >= 0 || Array.IndexOf(Loot.MLResources, t) >= 0 ||
                Array.IndexOf(Loot.ImbuingEssenceIngreds, t) >= 0) return 40;
            return 0;
        }

        internal static void BalanceDrops(CreatureDeathEventArgs e)
        {
            var mob = e.Creature as BaseCreature;
            var corpse = e.Corpse as Corpse;
            if (!IsWild(mob) || corpse == null || corpse.Deleted || corpse.Owner != mob ||
                e.ClearCorpse || e.PreventDefault || mob is BaseChampion || mob.IsChampionSpawn ||
                mob.IsParagon || mob.GivesMLMinorArtifact) return;
            // Match exact species so boss subclasses never inherit ordinary reductions.
            if (!OrdinaryArtifactDrops.TryTier(mob.GetType(), out int tier) &&
                !DungeonMonsterDrop.ContainsSpecies(mob.GetType())) return;

            for (int i = corpse.Items.Count - 1; i >= 0; --i)
            {
                Item item = corpse.Items[i];
                if (item.Deleted || item.Parent != corpse) continue;
                // Juka mages spawn a plain bag of reagents. Never discard a container.
                if (mob is JukaMage && item.GetType() == typeof(Bag) && !item.QuestItem &&
                    !item.IsArtifact && item.LootType == LootType.Regular)
                {
                    var bag = (Bag)item;
                    for (int j = bag.Items.Count - 1; j >= 0; --j)
                    {
                        Item reagent = bag.Items[j];
                        if (Reduction(reagent) == 40 &&
                            Utility.Random(100) < 40) reagent.Delete();
                    }
                    continue;
                }
                // Roll once per stack, after luck and affixes. Retained stacks keep their size.
                int percent = Reduction(item);
                if (percent > 0 && Utility.Random(100) < percent) item.Delete();
            }
        }

        internal static void OnDeath(CreatureDeathEventArgs e)
        {
            BaseCreature creature = e.Creature as BaseCreature;
            Corpse corpse = e.Corpse as Corpse;
            if (!IsWild(creature) || corpse == null || corpse.Deleted || e.ClearCorpse || e.PreventDefault) return;
            bool champion = creature is BaseChampion;
            if (!champion && (creature.IsParagon || creature.IsChampionSpawn || creature.GivesMLMinorArtifact)) return;
            int tier = 0;
            if (!champion && !OrdinaryArtifactDrops.TryTier(creature.GetType(), out tier)) return;
            PlayerMobile winner = null;
            int best = -1;
            foreach (var right in creature.GetLootingRights())
            {
                PlayerMobile player = right.m_Mobile as PlayerMobile;
                if (!right.m_HasRight || player == null || player.Deleted || player.AccessLevel != AccessLevel.Player ||
                    player.Map != corpse.Map || !player.InRange(corpse.GetWorldLocation(), 18)) continue;
                if (right.m_Damage > best) { best = right.m_Damage; winner = player; }
            }
            if (winner == null) return;
            try
            {
                if (champion)
                {
                    Give(winner, corpse, ScrollOfAlacrity.CreateRandom(), "챔피언 추가 보상: 수련 가속 스크롤");
                    return;
                }
                if (IsElite(creature))
                {
                    // Flat extra gold, no multiplication of native item drops.
                    int[] bonuses = { 15, 40, 100, 200 };
                    corpse.AddCarvedItem(new Gold(bonuses[tier]), winner);
                }
                if (Utility.Random(PowerOdds[tier]) == 0)
                    Give(winner, corpse, PowerScroll.CreateRandomNoCraft(5, tier == 3 ? 10 : 5), "파워스크롤 획득");
                if (Utility.Random(AlacrityOdds[tier]) == 0)
                    Give(winner, corpse, ScrollOfAlacrity.CreateRandom(), "수련 가속 스크롤 획득 (15분)");
            }
            catch (Exception ex) { Console.WriteLine("HuntingGrowth reward error: {0}", ex); }
        }
        private static void Give(PlayerMobile winner, Corpse corpse, Item item, string message)
        {
            if (item == null) return;
            try
            {
                if (winner.Backpack != null && winner.Backpack.TryDropItem(winner, item, false))
                {
                    AutoHuntPets.TrackDrop(winner, item, 0);
                    winner.SendMessage(0x35, message + " - 가방에 지급되었습니다.");
                }
                else
                {
                    corpse.AddCarvedItem(item, winner);
                    winner.SendMessage(0x35, message + " - 시체에 남았습니다.");
                }
            }
            catch
            {
                if (!item.Deleted && item.Parent == null) item.Delete();
                throw;
            }
        }
    }


    // Opt-in paid care; session settings intentionally reset on reconnect/restart.
    internal static class PetCare
    {
        internal const int ResurrectionFee = 1000;
        internal sealed class Settings
        {
            internal NetState Connection;
            internal bool Heal, Resurrect;
            internal DateTime NextHeal, NextResurrection;
        }
        private static readonly Dictionary<Serial, Settings> Options = new Dictionary<Serial, Settings>();
        private static readonly Dictionary<Type, int> RareHits = new Dictionary<Type, int>
        {
            { typeof(TimberWolf), 48 }, { typeof(BlackBear), 60 }, { typeof(Hind), 29 },
            { typeof(Drake), 258 }, { typeof(Dragon), 495 },
            { typeof(GiantSpider), 60 }, { typeof(Scorpion), 63 }
        };
        internal static Settings Get(PlayerMobile owner)
        {
            if (!Options.TryGetValue(owner.Serial, out Settings settings) || settings.Connection != owner.NetState)
            {
                settings = new Settings { Connection = owner.NetState };
                Options[owner.Serial] = settings;
            }
            return settings;
        }
        internal static bool Owned(PlayerMobile owner, BaseCreature pet)
        {
            return pet != null && !pet.Deleted && pet.Controlled && pet.ControlMaster == owner &&
                !pet.Summoned && !pet.Allured && !pet.IsStabled;
        }
        internal static List<BaseCreature> Roster(PlayerMobile owner)
        {
            var pets = new List<BaseCreature>();
            foreach (Mobile follower in owner.AllFollowers)
                if (follower is BaseCreature pet && Owned(owner, pet)) pets.Add(pet);
            return pets;
        }
        internal static void Register()
        {
            EventSink.TameCreature += OnTamed;
            Timer.DelayCall(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3), Tick);
        }
        private static void OnTamed(TameCreatureEventArgs e)
        {
            var owner = e.Mobile as PlayerMobile;
            var pet = e.Creature as BaseCreature;
            if (owner == null || !Owned(owner, pet)) return;
            var session = owner.NetState;
            if (session == null || !session.Running || session.IsDisposing) return;
            Timer.DelayCall(TimeSpan.FromMilliseconds(750), () =>
            {
                if (World.Loading || World.Saving || Core.Closing || owner.Deleted || !owner.Alive ||
                    owner.NetState != session || !session.Running || session.IsDisposing ||
                    !Owned(owner, pet) || pet.Map != owner.Map) return;
                var pets = Roster(owner);
                int index = pets.IndexOf(pet);
                if (index < 0) return;
                owner.CloseGump(typeof(PetCareGump));
                owner.SendGump(new PetCareGump(owner, index));
            });
        }

        internal static void OnSpawn(BaseCreature pet, Point3D location, Map map)
        {
            if (pet == null || pet.Controlled || pet.Summoned || pet.Allured || pet.LastOwner != null ||
                pet.IsParagon || pet.IsChampionSpawn || !pet.Tamable || pet.HitsMaxSeed <= 0 ||
                (map != Map.Trammel && map != Map.Felucca) ||
                !RareHits.TryGetValue(pet.GetType(), out int maxHits)) return;
            Region region = Region.Find(location, map);
            if (region == null || region.IsPartOf(typeof(Server.Engines.CannedEvil.ChampionSpawnRegion))) return;
            if (Utility.Random(200) != 0) return;
            // Rare specimens receive a distinctive hue and top natural HP roll,
            // never a higher pet training cap, control slot change or extra skill points.
            pet.Hue = Utility.Random(2) == 0 ? 0x47E : 0x48D;
            pet.HitsMaxSeed = Math.Max(pet.HitsMaxSeed, maxHits);
            pet.Hits = pet.HitsMax;
        }
        private static void Tick()
        {
            if (World.Saving || World.Loading || Core.Closing) return;
            var stale = new List<Serial>();
            foreach (var pair in Options)
                if (pair.Value.Connection == null || pair.Value.Connection.Mobile == null ||
                    pair.Value.Connection.Mobile.NetState != pair.Value.Connection)
                    stale.Add(pair.Key);
            foreach (Serial serial in stale) Options.Remove(serial);
            // Only inspect players who opened this menu; avoid scanning all connections.
            foreach (Settings entry in Options.Values)
            {
                NetState state = entry.Connection;
                PlayerMobile owner = state == null ? null : state.Mobile as PlayerMobile;
                if (state == null || !state.Running || state.IsDisposing || owner == null || owner.Deleted || owner.NetState != state || !owner.Alive || owner.Hidden ||
                    owner.Map == null || owner.Map == Map.Internal || owner.Target != null ||
                    owner.Spell != null || owner.Holding != null || owner.Backpack == null ||
                    !Options.TryGetValue(owner.Serial, out Settings options) || options.Connection != state ||
                    (!options.Heal && !options.Resurrect)) continue;
                try { Care(owner, options); }
                catch (Exception ex)
                {
                    options.Heal = options.Resurrect = false;
                    Console.WriteLine("PetCare paused for {0}: {1}", owner.Serial, ex);
                    owner.SendMessage("펫 자동 관리가 오류로 중지되었습니다.");
                }
            }
        }
        private static void Care(PlayerMobile owner, Settings options)
        {
            DateTime now = DateTime.UtcNow;
            if (BandageContext.GetContext(owner) != null) return;
            foreach (BaseCreature pet in Roster(owner))
            {
                if (pet.Map != owner.Map || !owner.InRange(pet, Bandage.Range) ||
                    !owner.CanSee(pet) || !owner.InLOS(pet)) continue;
                if (pet.IsDeadPet)
                {
                    // Paid auto-resurrection is limited to Trammel, bonded pets, safe geometry,
                    // no ongoing combat and the native resurrection restrictions.
                    if (!options.Resurrect || now < options.NextResurrection || !pet.IsBonded ||
                        owner.Map != Map.Trammel || owner.Combatant != null ||
                        !pet.Map.CanFit(pet.Location, 16, false, false) ||
                        (pet.Region != null && pet.Region.IsPartOf("Khaldun")) ||
                        !owner.CanBeBeneficial(pet, false, true)) continue;
                    options.NextResurrection = now.AddSeconds(60);
                    if (!Banker.Withdraw(owner, ResurrectionFee, false))
                    {
                        owner.SendMessage("펫 자동 부활: 은행 골드가 부족합니다.");
                        return;
                    }
                    try
                    {
                        pet.ResurrectPet();
                        if (!pet.IsDeadPet)
                        {
                            for (int i = 0; i < pet.Skills.Length; i++)
                                pet.Skills[i].Base = Math.Max(0.0, pet.Skills[i].Base - 0.1);
                            pet.PlaySound(0x214);
                            pet.FixedEffect(0x376A, 10, 16);
                            owner.SendMessage(0x35, "펫이 부활했습니다. 은행 골드 1,000 차감.");
                            return;
                        }
                    }
                    finally
                    {
                        if (pet.IsDeadPet && !Banker.Deposit(owner, ResurrectionFee, false))
                            owner.AddToBackpack(new Gold(ResurrectionFee));
                    }
                    return;
                }
                if (!options.Heal || now < options.NextHeal || !pet.Alive || pet.IsGolem || pet.IsAnimatedDead ||
                    (!pet.Poisoned && (long)pet.Hits * 100 >= (long)pet.HitsMax * 65) ||
                    !owner.CanBeBeneficial(pet, false, true)) continue;
                Bandage bandage = owner.Backpack.FindItemByType<Bandage>();
                if (bandage == null) continue;
                options.NextHeal = now.AddSeconds(3);
                // Native handler checks range, consumes the actual bandage, and applies
                // veterinary skill checks, healing delay, beneficial action and combat rules.
                Bandage.BandageTargetRequest(bandage, owner, pet);
                return;
            }
        }
    }

    internal sealed class PetCareGump : Gump
    {
        private readonly PlayerMobile _owner;
        private readonly BaseCreature _pet;
        private readonly int _index, _skillPage;
        private static readonly Dictionary<SkillName, string> Names = new Dictionary<SkillName, string>
        {
            { SkillName.Wrestling, "격투" }, { SkillName.Tactics, "전술" },
            { SkillName.Anatomy, "해부학" }, { SkillName.MagicResist, "마법 저항" },
            { SkillName.Magery, "마법" }, { SkillName.EvalInt, "지능 평가" },
            { SkillName.Meditation, "명상" }, { SkillName.Focus, "집중" },
            { SkillName.Poisoning, "독술" }, { SkillName.Necromancy, "강령술" },
            { SkillName.Chivalry, "기사도" }, { SkillName.Bushido, "무사도" },
            { SkillName.Ninjitsu, "인술" }, { SkillName.Mysticism, "신비술" },
            { SkillName.Spellweaving, "주문 직조" }, { SkillName.Healing, "치료" },
            { SkillName.Veterinary, "수의학" }, { SkillName.DetectHidden, "은신 탐지" },
            { SkillName.Parry, "방어" }, { SkillName.Swords, "검술" },
            { SkillName.Fencing, "창술" }, { SkillName.Macing, "둔기술" },
            { SkillName.Archery, "궁술" }, { SkillName.Tracking, "추적" },
            { SkillName.Hiding, "은신" }, { SkillName.Stealth, "잠행" }
        };
        public PetCareGump(PlayerMobile owner, int index, int skillPage = 0) : base(30, 30)
        {
            _owner = owner;
            var pets = PetCare.Roster(owner);
            _index = Math.Max(0, Math.Min(index, pets.Count - 1));
            _pet = pets.Count == 0 ? null : pets[_index];
            var opts = PetCare.Get(owner);
            AddPage(0); AddBackground(0, 0, 380, 464, 5054);
            AddLabel(18, 12, 1153, "펫 관리 / 접속 중 설정");
            AddButton(18, 38, 4005, 4007, 10, GumpButtonType.Reply, 0);
            AddLabel(53, 38, opts.Heal ? 63 : 1153, "자동 붕대 치료: " + (opts.Heal ? "켜짐" : "꺼짐"));
            AddButton(18, 62, 4005, 4007, 11, GumpButtonType.Reply, 0);
            AddLabel(53, 62, opts.Resurrect ? 63 : 1153, "자동 부활(1,000G): " + (opts.Resurrect ? "켜짐" : "꺼짐"));
            AddLabel(18, 86, 1153, "부활: 트라멜 / 유대 펫 / 비전투 / 숙련도 -0.1");
            var skills = new List<int>();
            if (_pet != null)
            {
                for (int i = 0; i < _pet.Skills.Length; i++) if (_pet.Skills[i].Base > 0) skills.Add(i);
                AddLabel(18, 112, 63, String.Format("{0}/{1}  {2} {3}", _index + 1, pets.Count, _pet.Name, _pet.IsDeadPet ? "(사망)" : ""));
                AddLabel(18, 134, 1153, String.Format("체력 {0}/{1}  마나 {2}/{3}  기력 {4}/{5}", _pet.Hits, _pet.HitsMax, _pet.Mana, _pet.ManaMax, _pet.Stam, _pet.StamMax));
                AddLabel(18, 156, 1153, String.Format("힘 {0}  민첩 {1}  지능 {2}  충성 {3}", _pet.Str, _pet.Dex, _pet.Int, _pet.Loyalty));
                AddLabel(18, 178, 1153, String.Format("물리 {0}  화염 {1}  냉기 {2}  독 {3}  에너지 {4}", _pet.PhysicalResistance, _pet.FireResistance, _pet.ColdResistance, _pet.PoisonResistance, _pet.EnergyResistance));
                AddLabel(18, 200, 1153, String.Format("공격 {0}~{1}  슬롯 {2}  유대 {3}", _pet.DamageMin, _pet.DamageMax, _pet.ControlSlots, _pet.IsBonded ? "완료" : "미완료"));
                var profile = _pet.TrainingProfile;
                AddLabel(18, 222, 1153, profile != null && profile.TrainingProgressMax > 0
                    ? String.Format("훈련 진행 {0:0.0}%", 100 * profile.TrainingProgress / profile.TrainingProgressMax)
                    : "훈련 진행 정보 없음");
            }
            else AddLabel(18, 112, 1153, "현재 소유한 활동 펫이 없습니다.");
            int pages = Math.Max(1, (skills.Count + 7) / 8);
            _skillPage = Math.Max(0, Math.Min(skillPage, pages - 1));
            if (_pet != null)
            {
                for (int i = 0; i < 8 && _skillPage * 8 + i < skills.Count; i++)
                {
                    int id = skills[_skillPage * 8 + i];
                    Skill skill = _pet.Skills[id];
                    string name = Names.TryGetValue((SkillName)id, out string ko) ? ko : skill.Name;
                    AddLabel(18 + (i / 4) * 180, 250 + (i % 4) * 22, 1153, String.Format("{0} {1:0.0}", name, skill.Base));
                }
                if (_skillPage > 0) { AddButton(18, 345, 4014, 4016, 3, GumpButtonType.Reply, 0); AddLabel(53, 345, 1153, "기술 이전"); }
                AddLabel(172, 345, 1153, String.Format("{0}/{1}", _skillPage + 1, pages));
                if (_skillPage + 1 < pages) { AddButton(245, 345, 4005, 4007, 4, GumpButtonType.Reply, 0); AddLabel(280, 345, 1153, "기술 다음"); }
                if (_index > 0) { AddButton(18, 375, 4014, 4016, 1, GumpButtonType.Reply, 0); AddLabel(53, 375, 1153, "이전 펫"); }
                if (_index + 1 < pets.Count) { AddButton(245, 375, 4005, 4007, 2, GumpButtonType.Reply, 0); AddLabel(280, 375, 1153, "다음 펫"); }
            }
            AddButton(18, 420, 4017, 4019, 5, GumpButtonType.Reply, 0);
            AddLabel(53, 420, 1153, "이동 메뉴");
            AddButton(245, 420, 4005, 4007, 6, GumpButtonType.Reply, 0);
            AddLabel(280, 420, 1153, "새로고침");
        }
        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _owner.NetState != sender ||
                !sender.Running || sender.IsDisposing || !_owner.Alive || World.Saving || World.Loading || Core.Closing) return;
            int id = info.ButtonID;
            if (id == 0) return;
            if (id == 5) { _owner.SendGump(new DungeonTravelGump(_owner)); return; }
            var opts = PetCare.Get(_owner);
            if (id == 10) opts.Heal = !opts.Heal;
            if (id == 11) opts.Resurrect = !opts.Resurrect;
            _owner.SendGump(new PetCareGump(_owner, _index + (id == 1 ? -1 : id == 2 ? 1 : 0),
                id == 1 || id == 2 ? 0 : _skillPage + (id == 3 ? -1 : id == 4 ? 1 : 0)));
        }
    }


    // Convenience services, deliberately scoped to existing native transactions.
    internal static class Convenience
    {
        internal sealed class Session
        {
            internal NetState Connection;
            internal Container SellBag, UnravelBag;
            internal bool Sell, Unravel, Repair;
            internal long Gold, Gear, Artifacts, Sold, Unraveled, Repairs;
        }
        private static readonly Dictionary<Serial, Session> Sessions = new Dictionary<Serial, Session>();
        internal static Session Get(PlayerMobile owner)
        {
            if (!Sessions.TryGetValue(owner.Serial, out Session result) || result.Connection != owner.NetState)
            {
                result = new Session { Connection = owner.NetState };
                Sessions[owner.Serial] = result;
            }
            return result;
        }
        internal static void RecordLoot(PlayerMobile owner, long gold, bool gear)
        {
            if (owner == null || owner.NetState == null) return;
            Session session = Get(owner);
            session.Gold += Math.Max(0, gold);
            if (gear) session.Gear++;
        }
        internal static void RecordArtifact(PlayerMobile owner)
        {
            if (owner != null && owner.NetState != null) Get(owner).Artifacts++;
        }
        internal static void Register()
        {
            Timer.DelayCall(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), Tick);
        }
        // The native vendor-search safe-zone rules are also used for remote services.
        internal static bool Safe(PlayerMobile owner)
        {
            return owner != null && !owner.Deleted && owner.Alive && !owner.Hidden &&
                owner.NetState != null && owner.Map == Map.Trammel && owner.Region != null &&
                owner.Combatant == null && !owner.Warmode && !owner.HasTrade && owner.Holding == null &&
                owner.Target == null && owner.Spell == null && owner.Backpack != null &&
                Server.Engines.VendorSearching.VendorSearch.CanSearch(owner);
        }
        internal static bool ValidBag(PlayerMobile owner, Container bag)
        {
            return bag != null && !bag.Deleted && bag.Movable && bag.Parent == owner.Backpack &&
                bag.LootType == LootType.Regular && !bag.Insured && !bag.QuestItem && bag.BlessedFor == null;
        }
        internal static bool Gear(Item item)
        {
            return item is BaseWeapon || item is BaseArmor || item is BaseJewel || item is BaseHat;
        }
        private static bool Disposable(PlayerMobile owner, Item item)
        {
            if (item == null || item.Deleted || !Gear(item) || item.Amount != 1 || !item.Movable ||
                item.Nontransferable || item.QuestItem || item.Insured || item.BlessedFor != null ||
                item.LootType != LootType.Regular || item.IsArtifact || !item.IsStandardLoot() ||
                item.IsLockedDown || item.IsSecure || !String.IsNullOrEmpty(item.Name) ||
                Server.SkillHandlers.Imbuing.IsSpecialItem(item)) return false;
            if (item is BaseWeapon w && (w.PlayerConstructed || w.Crafter != null)) return false;
            if (item is BaseArmor a && (a.PlayerConstructed || a.Crafter != null)) return false;
            if (AutoHuntPets.KeepUpgrade(owner,item,AutoHuntPets.UsesMagicSupplies(owner))) return false;
            // Jewelry and hats are kept out of automatic disposal unless manually handled.
            return item is BaseWeapon || item is BaseArmor;
        }
        private static void Tick()
        {
            if (World.Saving || World.Loading || Core.Closing) return;
            var stale = new List<Serial>();
            foreach (var pair in Sessions)
            {
                NetState state = pair.Value.Connection;
                if (state == null || !state.Running || state.IsDisposing || state.Mobile == null || state.Mobile.NetState != state)
                    stale.Add(pair.Key);
            }
            foreach (Serial serial in stale) Sessions.Remove(serial);
            foreach (Session session in Sessions.Values)
            {
                PlayerMobile owner = session.Connection.Mobile as PlayerMobile;
                if ((!session.Sell && !session.Unravel && !session.Repair) || !Safe(owner)) continue;
                try
                {
                    if (!ValidBag(owner, session.SellBag)) session.Sell = false;
                    if (!ValidBag(owner, session.UnravelBag)) session.Unravel = false;
                    if (session.Sell && SellOne(owner, session)) continue;
                    if (session.Unravel && UnravelOne(owner, session)) continue;
                    if (session.Repair) RepairOne(owner, session);
                }
                catch (Exception ex)
                {
                    session.Sell = session.Unravel = session.Repair = false;
                    Console.WriteLine("Convenience stopped for {0}: {1}", owner.Serial, ex);
                    owner.SendMessage("편의 자동 기능이 오류로 중지되었습니다.");
                }
            }
        }
        private static bool SellOne(PlayerMobile owner, Session session)
        {
            // Only ordinary unmodified weapons/armor placed in a dedicated bag.
            foreach (Item item in new List<Item>(session.SellBag.Items))
            {
                if (!Disposable(owner,item) || Server.SkillHandlers.Imbuing.GetTotalWeight(item, -1, false, true) > 0) continue;
                IPooledEnumerable nearby = owner.Map.GetMobilesInRange(owner.Location, 2);
                try
                {
                    foreach (Mobile m in nearby)
                    {
                        BaseVendor vendor = m as BaseVendor;
                        if (vendor == null || vendor.Deleted || !vendor.Alive || !vendor.IsActiveBuyer ||
                            !owner.CanSee(vendor) || !owner.InLOS(vendor) || !vendor.CheckVendorAccess(owner)) continue;
                        foreach (IShopSellInfo info in vendor.GetSellInfo())
                        {
                            if (!info.IsSellable(item)) continue;
                            int price = info.GetSellPriceFor(item, vendor);
                            if (price <= 0 || price > 1000) continue;
                            if (vendor.OnSellItems(owner, new List<SellItemResponse> { new SellItemResponse(item, 1) }) &&
                                (item.Deleted || !item.IsChildOf(owner.Backpack)))
                                session.Sold++;
                            return true;
                        }
                    }
                }
                finally { nearby.Free(); }
            }
            return false;
        }
        private static bool UnravelOne(PlayerMobile owner, Session session)
        {
            if (!Server.SkillHandlers.Imbuing.CheckSoulForge(owner, 2, false, false)) return false;
            foreach (Item item in new List<Item>(session.UnravelBag.Items))
            {
                if (!Disposable(owner,item)) continue;
                int weight = Server.SkillHandlers.Imbuing.GetTotalWeight(item, -1, false, true);
                // Keep high-value items out of automatic processing.
                if (weight <= 0 || weight >= 200 ||
                    !Server.SkillHandlers.Imbuing.CanUnravelItem(owner, item, false)) continue;
                if (Server.SkillHandlers.Imbuing.UnravelItem(owner, item, false)) session.Unraveled++;
                return true;
            }
            return false;
        }
        internal sealed class RepairLine
        {
            internal Item Gear;
            internal int Hp, Max, Price;
            internal Action<int> Restore;

            internal static RepairLine Quote(PlayerMobile owner, Item item, bool automatic)
            {
                if (item == null || item.Deleted || item.Parent != owner || item.QuestItem ||
                    item.Nontransferable || (automatic && item.IsArtifact) ||
                    !Server.Engines.Craft.Repair.AllowsRepair(item, null)) return null;
                int hp, max;
                Action<int> restore;
                if (item is BaseWeapon w)
                { hp = w.HitPoints; max = w.MaxHitPoints; restore = v => w.HitPoints = v; }
                else if (item is BaseArmor a)
                { hp = a.HitPoints; max = a.MaxHitPoints; restore = v => a.HitPoints = v; }
                else if (!automatic && item is BaseClothing c)
                { hp = c.HitPoints; max = c.MaxHitPoints; restore = v => c.HitPoints = v; }
                else if (!automatic && item is BaseJewel j)
                { hp = j.HitPoints; max = j.MaxHitPoints; restore = v => j.HitPoints = v; }
                else if (!automatic && item is BaseTalisman t)
                { hp = t.HitPoints; max = t.MaxHitPoints; restore = v => t.HitPoints = v; }
                else return null;
                if (hp < 0 || max <= hp || (automatic && (max <= 10 || hp * 100L > max * 30L))) return null;
                long fee = Math.Max(50L, (max - hp) * 5L);
                if (fee > Int32.MaxValue) return null;
                return new RepairLine { Gear = item, Hp = hp, Max = max, Price = (int)fee, Restore = restore };
            }
        }

        private static void RepairOne(PlayerMobile owner, Session session)
        {
            foreach (Item item in new List<Item>(owner.Items))
            {
                var line = RepairLine.Quote(owner, item, true);
                if (line == null) continue;
                if (!Banker.Withdraw(owner, line.Price, false))
                { session.Repair = false; owner.SendMessage("자동 수리: 은행 골드 부족으로 중지."); return; }
                line.Restore(line.Max);
                session.Repairs++;
                owner.SendMessage("장비 자동 수리: {0} 골드, 최대 내구도 유지.", line.Price);
                return;
            }
        }
        internal static AnimalTrainer FindTrainer(PlayerMobile owner)
        {
            // Reuse an existing trainer; never instantiate a vendor or mutate NPC position.
            foreach (Mobile m in World.Mobiles.Values)
                if (m is AnimalTrainer trainer && !trainer.Deleted && trainer.Alive &&
                    trainer.Map == owner.Map && trainer.CheckVendorAccess(owner)) return trainer;
            return null;
        }
        internal static void SelectBag(PlayerMobile owner, bool sale)
        {
            owner.SendMessage(sale ? "가방 안의 판매 전용 가방을 선택하세요." : "가방 안의 분해 전용 가방을 선택하세요.");
            owner.Target = new BagTarget(owner, sale);
        }
        private sealed class BagTarget : Server.Targeting.Target
        {
            private readonly PlayerMobile _owner;
            private readonly bool _sale;
            internal BagTarget(PlayerMobile owner, bool sale) : base(2, false, Server.Targeting.TargetFlags.None)
            { _owner = owner; _sale = sale; }
            protected override void OnTarget(Mobile from, object targeted)
            {
                if (from != _owner || !(targeted is Container bag) || !ValidBag(_owner, bag)) return;
                var options = Get(_owner);
                if (_sale ? bag == options.UnravelBag : bag == options.SellBag)
                { from.SendMessage("판매와 분해는 서로 다른 가방을 선택하세요."); return; }
                if (_sale) { options.SellBag = bag; options.Sell = false; }
                else { options.UnravelBag = bag; options.Unravel = false; }
                from.SendMessage("전용 가방이 지정되었습니다. 메뉴에서 자동 기능을 켜세요.");
                from.SendGump(new ConvenienceGump(_owner));
            }
        }
    }

    internal sealed class ConvenienceGump : Gump
    {
        private readonly PlayerMobile _owner;
        public ConvenienceGump(PlayerMobile owner) : base(30, 30)
        {
            _owner = owner;
            var c = Convenience.Get(owner);
            AddPage(0); AddBackground(0, 0, 380, 510, 5054);
            AddLabel(18, 12, 1153, "편의 기능 / 접속 중 설정");
            AddLabel(18, 36, 63, "자동 기능과 원격 서비스: 트라멜 안전 지역");
            AddButton(18, 64, 4005, 4007, 1, GumpButtonType.Reply, 0);
            AddLabel(53, 64, 1153, "원격 은행");
            AddButton(195, 64, 4005, 4007, 2, GumpButtonType.Reply, 0);
            AddLabel(230, 64, 1153, "원격 마구간");
            AddButton(18, 94, 4005, 4007, 3, GumpButtonType.Reply, 0);
            AddLabel(53, 94, 1153, "개인상점 검색");
            AddButton(18, 130, 4005, 4007, 4, GumpButtonType.Reply, 0);
            AddLabel(53, 130, 1153, "판매 가방 지정");
            AddButton(195, 130, 4005, 4007, 5, GumpButtonType.Reply, 0);
            AddLabel(230, 130, c.Sell ? 63 : 1153, "자동 판매 " + (c.Sell ? "켜짐" : "꺼짐"));
            AddLabel(18, 154, 1153, "상점 2타일 / 일반 무기·방어구만");
            AddButton(18, 182, 4005, 4007, 6, GumpButtonType.Reply, 0);
            AddLabel(53, 182, 1153, "분해 가방 지정");
            AddButton(195, 182, 4005, 4007, 7, GumpButtonType.Reply, 0);
            AddLabel(230, 182, c.Unravel ? 63 : 1153, "자동 분해 " + (c.Unravel ? "켜짐" : "꺼짐"));
            AddLabel(18, 206, 1153, "소울포지 2타일 / 낮은 마법 옵션만");
            AddButton(18, 234, 4005, 4007, 8, GumpButtonType.Reply, 0);
            AddLabel(53, 234, c.Repair ? 63 : 1153, "자동 수리 " + (c.Repair ? "켜짐" : "꺼짐"));
            AddLabel(18, 258, 1153, "내구 30% 이하 / 손상당 5G (최소 50G)");
            AddLabel(18, 280, 1153, "착용 무기·방어구 / 최대 내구도 유지");
            AddLabel(18, 315, 63, "접속 중 전리품 / 자동 처리 통계");
            AddLabel(18, 338, 1153, String.Format("자동 획득 골드 {0:N0} / 장비 {1:N0}", c.Gold, c.Gear));
            AddLabel(18, 360, 1153, String.Format("일반 아티팩트 {0:N0} / 판매 {1:N0}", c.Artifacts, c.Sold));
            AddLabel(18, 382, 1153, String.Format("분해 {0:N0} / 수리 {1:N0}", c.Unraveled, c.Repairs));
            AddButton(18, 416, 4005, 4007, 11, GumpButtonType.Reply, 0);
            AddLabel(53, 416, 1153, "은행 장비 최적화");
            AddButton(18, 456, 4017, 4019, 9, GumpButtonType.Reply, 0);
            AddLabel(53, 456, 1153, "이동 메뉴");
            AddButton(210, 456, 4005, 4007, 10, GumpButtonType.Reply, 0);
            AddLabel(245, 456, 1153, "새로고침");
        }
        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || info.ButtonID == 0) return;
            int id = info.ButtonID;
            var c = Convenience.Get(_owner);
            if (id == 9) { _owner.SendGump(new DungeonTravelGump(_owner)); return; }
            if (id == 11) { BankGearOptimizer.Open(_owner); return; }
            if (id == 1 || id == 2 || id == 3)
            {
                if (!Convenience.Safe(_owner)) _owner.SendMessage("트라멜 안전 지역에서 전투를 종료한 후 이용하세요.");
                else if (id == 1) { _owner.BankBox.Open(); return; }
                else if (id == 2) { _owner.SendGump(new RemoteStableGump(_owner)); return; }
                else { new Server.Engines.VendorSearching.SearchVendors(_owner).OnClick(); return; }
            }
            if (id == 4 || id == 6) { Convenience.SelectBag(_owner, id == 4); return; }
            if (id == 5) c.Sell = !c.Sell && Convenience.ValidBag(_owner, c.SellBag);
            if (id == 7) c.Unravel = !c.Unravel && Convenience.ValidBag(_owner, c.UnravelBag);
            if (id == 8) c.Repair = !c.Repair;
            _owner.SendGump(new ConvenienceGump(_owner));
        }
    }

    internal sealed class RemoteStableGump : Gump
    {
        private readonly PlayerMobile _owner;
        private readonly List<BaseCreature> _pets;
        public RemoteStableGump(PlayerMobile owner) : base(30, 30)
        {
            _owner = owner; _pets = PetCare.Roster(owner);
            AddPage(0); AddBackground(0, 0, 380, 400, 5054);
            AddLabel(18, 12, 1153, "원격 마구간");
            AddLabel(18, 36, 1153, String.Format("보관 {0}/{1} / 비용 30G", owner.Stabled.Count, AnimalTrainer.GetMaxStabled(owner)));
            AddLabel(18, 60, 1153, "근처의 살아있는 소유 펫만 보관 가능");
            for (int i = 0; i < Math.Min(8, _pets.Count); i++)
            {
                AddButton(18, 90 + i * 28, 4005, 4007, 100 + i, GumpButtonType.Reply, 0);
                AddLabel(53, 90 + i * 28, 1153, _pets[i].Name + " 보관");
            }
            AddButton(18, 330, 4005, 4007, 1, GumpButtonType.Reply, 0);
            AddLabel(53, 330, 1153, "보관 펫 모두 꺼내기 (슬롯 한도)");
            AddButton(18, 365, 4017, 4019, 2, GumpButtonType.Reply, 0);
            AddLabel(53, 365, 1153, "편의 메뉴");
        }
        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _owner.NetState != sender ||
                !sender.Running || sender.IsDisposing || World.Saving || World.Loading || Core.Closing ||
                info.ButtonID == 0) return;
            if (info.ButtonID == 2) { _owner.SendGump(new ConvenienceGump(_owner)); return; }
            if (!Convenience.Safe(_owner)) return;
            AnimalTrainer trainer = Convenience.FindTrainer(_owner);
            if (trainer == null) { _owner.SendMessage("이용 가능한 마구간 NPC가 없습니다."); return; }
            if (info.ButtonID == 1)
            {
                if (_owner.Map.CanFit(_owner.Location, 16, false, false)) trainer.Claim(_owner);
            }
            else
            {
                int index = info.ButtonID - 100;
                if (index < 0 || index >= Math.Min(8, _pets.Count)) return;
                BaseCreature pet = _pets[index];
                if (!PetCare.Owned(_owner, pet) || pet.IsDeadPet || !pet.Alive || pet.Map != _owner.Map ||
                    !_owner.InRange(pet, 2) || !_owner.InLOS(pet) || pet.Combatant != null ||
                    (pet.Backpack != null && pet.Backpack.Items.Count > 0)) return;
                trainer.EndStable(_owner, pet);
            }
            _owner.SendGump(new RemoteStableGump(_owner));
        }
    }

    // Shared reference catalog for every ordinary creature in the six dungeon floor menus.
    // Source: ServUO pub57 creature constructors / GenerateLoot and SE LootPack tables.
    // Reference values are not live stats; loot rolls, expansion and server modifiers may vary.
    internal sealed class DungeonMonsterDrop
    {
        internal readonly Type Type;
        internal readonly string Name, Gold, Loot, Extra, Stats, Taming;
        private DungeonMonsterDrop(Type type, string gold, string loot, string extra, string hp, string damage, string tame)
        {
            Type = type; Name = DungeonFloor.Korean(type.Name); Gold = gold; Loot = loot; Extra = extra;
            Stats = "HP " + hp + " / 공격 " + damage;
            Taming = tame.Length == 0 ? "조련 불가 (원본)" : "조련 " + tame + " 이상 (원본)";
        }

        private static readonly DungeonMonsterDrop[] Catalog =
        {
            new DungeonMonsterDrop(typeof(Golem), "0", "철 주괴 13~21 / 기어 25%", "아케인 보석·태엽·크리스탈 확률", "151~210", "13~24", ""),
            new DungeonMonsterDrop(typeof(GolemController), "240~375", "아케인 보석 70%", "", "76~90", "6~12", ""),
            new DungeonMonsterDrop(typeof(JukaLord), "348~555", "아케인 보석·화살·붕대", "", "241~300", "10~12", ""),
            new DungeonMonsterDrop(typeof(JukaMage), "216~360", "아케인 보석·시약 주머니", "중급 주문서 2회·특이 씨앗", "121~180", "4~10", ""),
            new DungeonMonsterDrop(typeof(JukaWarrior), "152~260", "아케인 보석 확률·보석", "", "151~210", "7~9", ""),
            new DungeonMonsterDrop(typeof(Brigand), "108~180", "잘린 귀 확률(75%)", "랜덤 장비", "별도 HP 설정 없음", "10~23", ""),
            new DungeonMonsterDrop(typeof(Lizardman), "44~80", "랜덤 장비", "채취: 가죽 12·고기 1", "58~72", "5~7", ""),
            new DungeonMonsterDrop(typeof(EarthElemental), "152~260", "광석·보석·맨드레이크", "비옥한 흙 1~4", "76~93", "9~16", ""),
            new DungeonMonsterDrop(typeof(Ettin), "152~260", "물약", "채취: 고기 4", "82~99", "7~17", ""),
            new DungeonMonsterDrop(typeof(Cyclops), "348~555", "랜덤 마법 장비", "", "202~231", "7~23", ""),
            new DungeonMonsterDrop(typeof(OgreLord), "480~750", "곤봉·랜덤 마법 장비", "", "476~552", "20~25", ""),
            new DungeonMonsterDrop(typeof(ToxicElemental), "348~555", "랜덤 마법 장비", "", "196~213", "9~15", ""),
            new DungeonMonsterDrop(typeof(Troll), "108~180", "랜덤 장비", "채취: 고기 2", "106~123", "8~14", ""),
            new DungeonMonsterDrop(typeof(Ghoul), "44~80", "랜덤 무기", "", "46~60", "7~9", ""),
            new DungeonMonsterDrop(typeof(Mummy), "240~375", "붕대 10·마늘 5·보석", "물약·특이 씨앗(조건)", "208~222", "13~23", ""),
            new DungeonMonsterDrop(typeof(Shade), "44~80", "일반 시약 10", "", "46~60", "7~11", ""),
            new DungeonMonsterDrop(typeof(Skeleton), "22~40", "뼈 방어구 5종 중 1개", "", "34~48", "3~7", ""),
            new DungeonMonsterDrop(typeof(Spectre), "44~80", "일반 시약 10", "", "46~60", "7~11", ""),
            new DungeonMonsterDrop(typeof(WaterElemental), "152~260", "흑진주 3·물약", "", "76~93", "7~9", ""),
            new DungeonMonsterDrop(typeof(Zombie), "44~80", "랜덤 장비", "", "28~42", "3~7", ""),
            new DungeonMonsterDrop(typeof(BoneKnight), "152~260", "판금 방어구 1개", "시미터·나무 방패", "118~150", "8~18", ""),
            new DungeonMonsterDrop(typeof(BoneMagi), "108~180", "뼈·일반 시약·강령 시약", "저급 주문서·물약", "46~60", "3~7", ""),
            new DungeonMonsterDrop(typeof(SkeletalKnight), "152~260", "판금 방어구 1개", "시미터·나무 방패", "118~150", "8~18", ""),
            new DungeonMonsterDrop(typeof(Wraith), "44~80", "일반 시약 10", "", "46~60", "7~11", ""),
            new DungeonMonsterDrop(typeof(Lich), "240~375", "지팡이·강령 시약", "중급 주문서·강령 주문서 확률", "103~120", "24~26", ""),
            new DungeonMonsterDrop(typeof(PoisonElemental), "643~1075", "나이트셰이드 4·약한 독 물약", "중급 주문서", "256~309", "12~18", ""),
            new DungeonMonsterDrop(typeof(FireElemental), "152~260", "유황재 3·보석", "", "76~93", "7~9", ""),
            new DungeonMonsterDrop(typeof(LichLord), "403~700", "지팡이·강령 시약", "중급 주문서·강령 주문서 확률", "250~303", "11~13", ""),
            new DungeonMonsterDrop(typeof(SilverSerpent), "108~180", "보석 2회·은빛 뱀 독 10%", "채취: 고기 1", "97~216", "5~21", ""),
            new DungeonMonsterDrop(typeof(Corpser), "44~80", "목재 또는 통나무 10", "맨드레이크 3", "94~108", "10~23", ""),
            new DungeonMonsterDrop(typeof(Gazer), "108~180", "나이트셰이드 4·물약", "", "58~75", "5~10", ""),
            new DungeonMonsterDrop(typeof(GazerLarva), "22~40", "나이트셰이드 2~3", "채취: 고기 1", "36~47", "2~9", ""),
            new DungeonMonsterDrop(typeof(Harpy), "88~160", "랜덤 장비", "채취: 깃털 50·고기 4", "58~72", "5~7", ""),
            new DungeonMonsterDrop(typeof(HeadlessOne), "22~40", "랜덤 장비", "채취: 고기 1", "16~30", "5~10", ""),
            new DungeonMonsterDrop(typeof(StoneHarpy), "216~360", "보석 2회·랜덤 장비", "채취: 깃털 50·고기 1", "178~192", "8~16", ""),
            new DungeonMonsterDrop(typeof(DreadSpider), "403~700", "거미줄 8·랜덤 장비", "", "118~132", "5~17", "96.0"),
            new DungeonMonsterDrop(typeof(ElderGazer), "403~700", "랜덤 마법 장비", "", "178~195", "8~19", ""),
            new DungeonMonsterDrop(typeof(GiantSpider), "22~40", "거미줄 5", "", "46~60", "5~13", "59.1"),
            new DungeonMonsterDrop(typeof(Slime), "22~40", "보석·랜덤 장비", "", "15~19", "1~5", "23.1"),
            new DungeonMonsterDrop(typeof(Dragon), "806~1400", "보석 8회·랜덤 마법 장비", "채취: 가죽 20·비늘 7·고기 19", "478~495", "16~22", "93.9"),
            new DungeonMonsterDrop(typeof(Drake), "240~375", "시약·중급 주문서", "채취: 가죽 20·비늘 2·고기 10", "241~258", "11~17", "84.3"),
            new DungeonMonsterDrop(typeof(RottingCorpse), "806~1400", "랜덤 마법 장비", "", "1200", "8~10", ""),
            new DungeonMonsterDrop(typeof(AirElemental), "152~260", "저급·중급 주문서", "강령 주문서 확률", "76~93", "8~10", ""),
            new DungeonMonsterDrop(typeof(DullCopperElemental), "108~180", "덜코퍼 광석·보석 2회", "", "136~153", "9~16", ""),
            new DungeonMonsterDrop(typeof(Kraken), "240~375", "밧줄 확률", "", "454~468", "19~33", ""),
            new DungeonMonsterDrop(typeof(SeaSerpent), "44~80", "유황재 또는 흑진주 4·생선", "채취: 가죽 10·비늘 8", "110~127", "7~13", ""),
            new DungeonMonsterDrop(typeof(Scorpion), "44~80", "약한 독 물약", "채취: 고기 1", "50~63", "5~10", "47.1"),
            new DungeonMonsterDrop(typeof(EvilMage), "108~180", "로브·일반 시약·중급 주문서", "강령 주문서 확률·채취 고기 1", "49~63", "5~10", ""),
            new DungeonMonsterDrop(typeof(EvilMageLord), "152~260", "로브·마법사 모자·시약", "중급/강령 주문서·채취 고기 1", "49~63", "5~10", ""),
            new DungeonMonsterDrop(typeof(BloodElemental), "643~1075", "랜덤 마법 장비", "", "316~369", "17~27", ""),
            new DungeonMonsterDrop(typeof(GiantSerpent), "108~180", "뼈", "채취: 가죽 15·고기 4", "112~129", "7~17", ""),
            new DungeonMonsterDrop(typeof(GreaterDragon), "1612~2800", "보석 8회·랜덤 마법 장비", "채취: 가죽 30·비늘 7·고기 19", "1000~2000", "24~33", "104.7"),
            new DungeonMonsterDrop(typeof(Wyvern), "152~260", "약한 독 물약·중급 주문서", "채취: 가죽 20·고기 10", "125~141", "8~19", ""),
            new DungeonMonsterDrop(typeof(Daemon), "456~735", "중급 주문서 2회", "강령 주문서 확률·랜덤 장비", "286~303", "7~14", ""),
            new DungeonMonsterDrop(typeof(ShadowWyrm), "1209~2100", "보석 5회·랜덤 마법 장비", "채취: 가죽 20·비늘 10·고기 19", "558~599", "29~35", "105.0"),
            new DungeonMonsterDrop(typeof(AncientWyrm), "1209~2100", "보석 5회·랜덤 마법 장비", "채취: 가죽 40·비늘 12·고기 19", "658~711", "29~35", ""),
        };

        internal static bool ContainsSpecies(Type type)
        {
            foreach (var row in Catalog)
                if (row.Type == type) return true;
            return false;
        }

        internal static DungeonMonsterDrop[] Find(DungeonDestination d)
        {
            var result = new List<DungeonMonsterDrop>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DungeonFloor floor in DungeonFloor.Find(d))
                foreach (string name in floor.Monsters)
                    if (seen.Add(name))
                        foreach (DungeonMonsterDrop row in Catalog)
                            if (String.Equals(row.Type.Name, name, StringComparison.OrdinalIgnoreCase))
                            { result.Add(row); break; }
            return result.ToArray();
        }
    }

    internal sealed class DungeonMonsterDropGump : Gump
    {
        private const int PageSize = 2;
        private readonly PlayerMobile _player;
        private readonly DungeonDestination _destination;
        private readonly int _offset, _index, _page;
        public DungeonMonsterDropGump(PlayerMobile player, int offset, int index, int page = 0) : base(30, 30)
        {
            _player = player; _offset = offset; _index = index;
            _destination = DungeonTravel.Destinations[index];
            DungeonMonsterDrop[] rows = DungeonMonsterDrop.Find(_destination);
            int pages = Math.Max(1, (rows.Length + PageSize - 1) / PageSize);
            _page = Math.Max(0, Math.Min(page, pages - 1));
            AddPage(0);
            AddBackground(0, 0, 380, 414, 5054);
            AddLabel(18, 12, 1153, DungeonTravelGump.KoreanDungeonName(_destination.Name) + " - 몬스터 드랍");
            AddLabel(18, 36, 63, "일반 장비 -70% / 마법 장비 -50%");
            AddLabel(18, 59, 1153, Core.SE ? "보석·주문서·시약·재료 -40% (표는 원본)" : "골드: SE 이후 기준 (현재 설정과 다름)");
            for (int i = 0; i < PageSize && _page * PageSize + i < rows.Length; i++)
            {
                DungeonMonsterDrop row = rows[_page * PageSize + i];
                int y = 88 + 120 * i;
                AddLabel(18, y, 1153, row.Name + " / 골드 " + row.Gold);
                AddLabel(18, y + 18, 1153, row.Stats);
                AddLabel(18, y + 36, 1153, row.Loot);
                if (!String.IsNullOrEmpty(row.Extra)) AddLabel(18, y + 54, 1153, row.Extra);
                AddLabel(18, y + 72, 1153, row.Taming);
                AddLabel(18, y + 90, 63, "일반 아티팩트: " + OrdinaryArtifactDrops.Chance(row.Type));
            }
            AddButton(18, 342, 4005, 4007, 4, GumpButtonType.Reply, 0);
            AddLabel(53, 342, 1153, "아티팩트 종류 확인");
            AddButton(18, 370, 4017, 4019, 1, GumpButtonType.Reply, 0);
            AddLabel(52, 370, 1153, "정보");
            if (_page > 0) { AddButton(105, 370, 4014, 4016, 2, GumpButtonType.Reply, 0); AddLabel(138, 370, 1153, "이전"); }
            AddLabel(186, 370, 1153, String.Format("{0}/{1}", _page + 1, pages));
            if (_page + 1 < pages) { AddButton(243, 370, 4005, 4007, 3, GumpButtonType.Reply, 0); AddLabel(278, 370, 1153, "다음"); }
        }
        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted) return;
            if (_index < 0 || _index >= DungeonTravel.Destinations.Count ||
                !Object.ReferenceEquals(_destination, DungeonTravel.Destinations[_index]))
            { _player.SendGump(new DungeonTravelGump(_player, 1, _offset)); return; }
            if (info.ButtonID == 1) _player.SendGump(new DungeonTravelInfoGump(_player, _offset, _index));
            else if (info.ButtonID == 4) _player.SendGump(new DungeonArtifactPoolGump(_player, _offset, _index, _page));
            else if (info.ButtonID == 2 || info.ButtonID == 3)
                _player.SendGump(new DungeonMonsterDropGump(_player, _offset, _index, _page + (info.ButtonID == 2 ? -1 : 1)));
        }
    }

    internal sealed class DungeonArtifactPoolGump : Gump
    {
        private readonly PlayerMobile _player;
        private readonly DungeonDestination _destination;
        private readonly int _offset, _index, _page, _view;
        public DungeonArtifactPoolGump(PlayerMobile player, int offset, int index, int page, int view = 0) : base(30, 30)
        {
            _player = player; _offset = offset; _index = index; _page = page; _view = view;
            _destination = DungeonTravel.Destinations[index];
            AddPage(0);
            AddBackground(0, 0, 380, 414, 5054);
            AddLabel(18, 12, 1153, "일반 사냥 아티팩트 목록");
            if (_view == 1)
            {
                AddLabel(18, 40, 63, "획득처 누락 장비 26종 연결 완료");
                AddLabel(18, 68, 1153, "행운 목걸이 · 피닉스 티켓 · 예술가 안경");
                AddLabel(18, 90, 1153, "장인 안경 · 보물 안경 · 마법사 안경");
                AddLabel(18, 112, 1153, "석화된 여왕의 혀 · 회춘의 그림자 망토");
                AddLabel(18, 134, 1153, "레인저 망토 · 오비 디 엔세 · 소환사 의복 2종");
                AddLabel(18, 156, 1153, "죽음 · 생명 · 힘 · 침묵의 망토");
                AddLabel(18, 178, 1153, "옥뱀 머리 · 프로스트가드 부적 · 구원자");
                AddLabel(18, 200, 1153, "귀걸이 상자 · 악마뼈 팔보호구 · 미르미돈 투구");
                AddLabel(18, 222, 1153, "리프위브 흉갑 · 입문 세트 · 알로론 하의");
                AddLabel(18, 260, 63, "각 몬스터 등급 풀에서 동일 확률로 1종 추첨");
                AddButton(18, 300, 4005, 4007, 3, GumpButtonType.Reply, 0);
                AddLabel(53, 300, 1153, "마법서 8종 보기");
                AddButton(18, 340, 4014, 4016, 4, GumpButtonType.Reply, 0);
                AddLabel(53, 340, 1153, "확률 요약");
            }
            else if (_view == 2)
            {
                AddLabel(18, 40, 63, "마법·강령술 아티팩트 마법서 8종");
                AddLabel(18, 74, 1153, "소환사의 그리모어 · 오시안의 그리모어");
                AddLabel(18, 100, 1153, "스크래퍼의 개론서 · 잃어버린 지식의 서");
                AddLabel(18, 126, 1153, "계몽의 서 · 클레이닌의 마법서");
                AddLabel(18, 152, 1153, "할로우드 마법서 · 타락한 신비술사의 마법서");
                AddLabel(18, 194, 63, "최상급 대상 처치 시 0.1%로 풀 전체 1종");
                AddLabel(18, 218, 63, "마법서 개별 확률은 최상급 풀 품목 수로 나뉩니다.");
                AddButton(18, 278, 4005, 4007, 2, GumpButtonType.Reply, 0);
                AddLabel(53, 278, 1153, "누락 장비 26종 보기");
                AddButton(18, 318, 4014, 4016, 4, GumpButtonType.Reply, 0);
                AddLabel(53, 318, 1153, "확률 요약");
            }
            else
            {
                AddLabel(18, 40, 63, "등급별 풀 전체에서 무작위 1개 / 보스 보상 별도");
                AddLabel(18, 76, 1153, "초급 0.005% (10종)");
                AddLabel(18, 102, 1153, "중급 0.02% (15종)");
                AddLabel(18, 128, 1153, "상급 0.05% (14종)");
                AddLabel(18, 154, 1153, "최상급 0.1% (13종, 마법서 8종 포함)");
                AddLabel(18, 196, 63, "소환·길들인 생물·챔피언·파라곤 제외");
                AddButton(18, 244, 4005, 4007, 2, GumpButtonType.Reply, 0);
                AddLabel(53, 244, 1153, "누락 장비 26종 보기");
                AddButton(18, 284, 4005, 4007, 3, GumpButtonType.Reply, 0);
                AddLabel(53, 284, 1153, "마법서 8종 보기");
            }
            AddButton(18, 370, 4017, 4019, 1, GumpButtonType.Reply, 0);
            AddLabel(53, 370, 1153, "몬스터 목록");
        }
        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || info.ButtonID < 1 || info.ButtonID > 4) return;
            if (_index < 0 || _index >= DungeonTravel.Destinations.Count ||
                !Object.ReferenceEquals(_destination, DungeonTravel.Destinations[_index]))
                _player.SendGump(new DungeonTravelGump(_player, 1, _offset));
            else if (info.ButtonID == 1) _player.SendGump(new DungeonMonsterDropGump(_player, _offset, _index, _page));
            else if (info.ButtonID == 2) _player.SendGump(new DungeonArtifactPoolGump(_player, _offset, _index, _page, 1));
            else if (info.ButtonID == 3) _player.SendGump(new DungeonArtifactPoolGump(_player, _offset, _index, _page, 2));
            else if (info.ButtonID == 4) _player.SendGump(new DungeonArtifactPoolGump(_player, _offset, _index, _page, 0));
        }
    }

    // Felucca pinned pub57 spawn groups. The numbered spawn IDs are grouped by
    // classic floor layout; extra named rows were matched by their source coordinates.
    // Floor anchors are classic travel locations, validated against live map on use.
    internal sealed class DungeonFloor
    {
        internal readonly string Dungeon;
        internal readonly int Level;
        internal readonly Point3D Anchor;
        internal readonly bool Enabled;
        internal readonly string[] Monsters;
        private DungeonFloor(string dungeon, int level, int x, int y, int z, bool enabled, string[] monsters)
        { Dungeon = dungeon; Level = level; Anchor = new Point3D(x,y,z); Enabled = enabled; Monsters = monsters; }
        private static readonly DungeonFloor[] Floors =
        {
            new DungeonFloor("Wrong", 1, 5825, 630, 0, true, new string[] { "golem", "golemcontroller", "jukalord", "jukamage", "jukawarrior" }),
            new DungeonFloor("Wrong", 2, 5694, 569, 20, true, new string[] { "brigand", "golem", "jukalord", "jukamage", "jukawarrior" }),
            new DungeonFloor("Wrong", 3, 5703, 630, 0, false, new string[] {  }),
            new DungeonFloor("Despise", 1, 5499, 571, 59, true, new string[] { "lizardman" }),
            new DungeonFloor("Despise", 2, 5518, 673, 20, true, new string[] { "earthelemental", "ettin" }),
            new DungeonFloor("Despise", 3, 5405, 860, 45, true, new string[] { "cyclops", "ettin", "ogrelord", "toxicelemental", "troll" }),
            new DungeonFloor("Deceit", 1, 5189, 637, 0, true, new string[] { "ghoul", "mummy", "shade", "skeleton", "spectre", "waterelemental", "zombie" }),
            new DungeonFloor("Deceit", 2, 5310, 531, 0, true, new string[] { "boneknight", "bonemagi", "ghoul", "mummy", "shade", "skeletalknight", "skeleton", "wraith", "zombie" }),
            new DungeonFloor("Deceit", 3, 5141, 651, 0, true, new string[] { "ghoul", "lich", "poisonelemental", "shade", "spectre", "wraith" }),
            new DungeonFloor("Deceit", 4, 5307, 655, 0, true, new string[] { "fireelemental", "ghoul", "lich", "lichlord", "silverserpent" }),
            new DungeonFloor("Covetous", 1, 5456, 1862, 0, true, new string[] { "corpser", "gazer", "gazerlarva", "harpy", "headlessone", "stoneharpy" }),
            new DungeonFloor("Covetous", 2, 5613, 1998, 0, true, new string[] { "corpser", "dreadspider", "eldergazer", "gazer", "gazerlarva", "giantspider", "harpy", "headlessone", "slime", "stoneharpy", "waterelemental" }),
            new DungeonFloor("Covetous", 3, 5580, 1926, 0, true, new string[] { "boneknight", "dragon", "drake", "lich", "lichlord", "mummy", "rottingcorpse", "shade", "skeletalknight", "skeleton", "spectre", "wraith", "zombie" }),
            new DungeonFloor("Shame", 1, 5395, 126, 0, true, new string[] { "earthelemental", "scorpion" }),
            new DungeonFloor("Shame", 2, 5515, 15, 5, true, new string[] { "airelemental", "dullcopperelemental", "kraken", "seaserpent", "waterelemental" }),
            new DungeonFloor("Shame", 3, 5516, 142, 25, true, new string[] { "airelemental", "dullcopperelemental", "earthelemental", "eldergazer", "evilmage", "evilmagelord", "fireelemental", "kraken", "poisonelemental", "scorpion", "seaserpent", "waterelemental" }),
            new DungeonFloor("Shame", 4, 5876, 22, -10, true, new string[] { "airelemental", "bloodelemental", "earthelemental", "eldergazer", "evilmage", "evilmagelord", "fireelemental", "kraken", "scorpion", "seaserpent", "toxicelemental", "waterelemental" }),
            new DungeonFloor("Destard", 1, 5243, 1004, 0, true, new string[] { "dragon", "drake", "giantserpent", "greaterdragon", "waterelemental", "wyvern" }),
            new DungeonFloor("Destard", 2, 5152, 808, -19, true, new string[] { "daemon", "drake", "evilmage", "shadowwyrm", "wyvern" }),
            new DungeonFloor("Destard", 3, 5134, 984, 17, true, new string[] { "ancientwyrm", "fireelemental", "giantserpent", "wyvern" }),
        };
        internal static List<DungeonFloor> Find(DungeonDestination d)
        {
            var list = new List<DungeonFloor>();
            if (d.Map != Map.Felucca || !DungeonTravel.IsNativeEntrance(d.Name, new Point3D(d.X,d.Y,d.Z))) return list;
            foreach (DungeonFloor floor in Floors)
                if (d.Name.IndexOf(floor.Dungeon, StringComparison.OrdinalIgnoreCase) >= 0) list.Add(floor);
            return list;
        }
        internal static string Korean(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "golem": return "골렘";
                case "golemcontroller": return "골렘 조종사";
                case "jukalord": return "주카 로드";
                case "jukamage": return "주카 마법사";
                case "jukawarrior": return "주카 전사";
                case "brigand": return "도적";
                case "lizardman": return "리자드맨";
                case "ettin": return "에틴";
                case "earthelemental": return "대지 정령";
                case "troll": return "트롤";
                case "ogrelord": return "오우거 로드";
                case "cyclops": return "사이클롭스";
                case "toxicelemental": return "독성 정령";
                case "ghoul": return "구울";
                case "shade": return "셰이드";
                case "skeleton": return "스켈레톤";
                case "zombie": return "좀비";
                case "mummy": return "미라";
                case "waterelemental": return "물 정령";
                case "spectre": return "스펙터";
                case "wraith": return "레이스";
                case "lich": return "리치";
                case "lichlord": return "리치 로드";
                case "silverserpent": return "은빛 뱀";
                case "boneknight": return "뼈 기사";
                case "skeletalknight": return "해골 기사";
                case "bonemagi": return "뼈 마법사";
                case "poisonelemental": return "독 정령";
                case "fireelemental": return "불 정령";
                case "gazer": return "게이저";
                case "gazerlarva": return "게이저 유충";
                case "eldergazer": return "엘더 게이저";
                case "corpser": return "콥서";
                case "harpy": return "하피";
                case "stoneharpy": return "스톤 하피";
                case "headlessone": return "헤드리스";
                case "giantspider": return "거대 거미";
                case "dreadspider": return "드레드 스파이더";
                case "slime": return "슬라임";
                case "rottingcorpse": return "썩은 시체";
                case "dragon": return "드래곤";
                case "drake": return "드레이크";
                case "airelemental": return "공기 정령";
                case "dullcopperelemental": return "덜코퍼 정령";
                case "scorpion": return "전갈";
                case "evilmage": return "악의 마법사";
                case "evilmagelord": return "악의 마법사 로드";
                case "kraken": return "크라켄";
                case "seaserpent": return "바다뱀";
                case "bloodelemental": return "피 정령";
                case "giantserpent": return "거대 뱀";
                case "greaterdragon": return "그레이터 드래곤";
                case "wyvern": return "와이번";
                case "shadowwyrm": return "섀도우 웜";
                case "daemon": return "데몬";
                case "ancientwyrm": return "고대 웜";
                default: return name;
            }
        }
    }

    internal sealed class HuntGuideGump : Gump
    {
        // Estimated readiness thresholds per floor, indexed by dungeon name, not menu order.
        private static readonly Dictionary<string,int[]> Requirements = new Dictionary<string,int[]>
        {
            { "Despise", new[] { 32, 45, 69 } },
            { "Deceit", new[] { 40, 54, 72, 82 } },
            { "Wrong", new[] { 60, 65 } },
            { "Covetous", new[] { 50, 68, 89 } },
            { "Shame", new[] { 47, 64, 78, 86 } },
            { "Destard", new[] { 85, 91, 95 } }
        };

        private sealed class Choice
        {
            public int Index, Need;
            public DungeonDestination Destination;
            public DungeonFloor Floor;
        }

        private readonly List<Choice> _choices = new List<Choice>();
        private readonly PlayerMobile _owner;
        private bool _handled;

        internal static void Open(PlayerMobile p)
        {
            if (p == null || p.Deleted) return;
            if (!p.Alive) { p.SendMessage("부활 후 사냥터를 추천받을 수 있습니다."); return; }
            p.CloseGump(typeof(HuntGuideGump));
            p.SendGump(new HuntGuideGump(p));
        }

        private static double Skill(PlayerMobile p, SkillName name)
        {
            return Math.Min(120.0, p.Skills[name].Value);
        }

        private static int Estimate(PlayerMobile p, string style, out string summary, out string advice)
        {
            bool mage = style == "마법";
            BaseWeapon weapon = p.Weapon as BaseWeapon;
            bool armed = weapon != null && weapon.Parent == p && !(weapon is Fists);
            double main = Skill(p, mage ? SkillName.Magery : armed ? weapon.Skill : SkillName.Wrestling);
            if (!mage && armed && weapon.WeaponAttributes.UseBestSkill > 0)
                main = Math.Max(main,Math.Max(Skill(p,SkillName.Swords),
                    Math.Max(Skill(p,SkillName.Fencing),Skill(p,SkillName.Macing))));
            double support = Skill(p,mage ? SkillName.EvalInt : SkillName.Tactics);
            double recovery = mage ? Skill(p,SkillName.Meditation) :
                Math.Max(Skill(p,SkillName.Healing),Skill(p,SkillName.Chivalry));
            int bonus = AosAttributes.GetValue(p,mage ? AosAttribute.SpellDamage : AosAttribute.WeaponDamage);
            double attack = main * .68 + support * .22 + recovery * .10 + Math.Min(10,Math.Max(0,bonus) / 4.0);
            if (!mage && !armed) attack *= .65;

            double companion = 0;
            foreach (var pet in PetCare.Roster(p))
            {
                if (!pet.Alive || pet.IsDeadPet || pet.Map != p.Map || !p.InRange(pet,14) ||
                    pet.Hits * 2L < pet.HitsMax || (pet is IMount mount && mount.Rider != null)) continue;
                double handling = Math.Min(Skill(p,SkillName.AnimalTaming),Skill(p,SkillName.AnimalLore));
                companion = Math.Max(companion,Math.Min(handling,
                    Math.Min(45,pet.HitsMax / 10.0) + Math.Min(55,Math.Max(0,pet.DamageMax) * 2.0)));
            }
            double bard = Math.Min(Skill(p,SkillName.Musicianship),Skill(p,SkillName.Discordance));
            attack = Math.Max(attack,companion * .85 + Skill(p,SkillName.Veterinary) * .15);
            int resist = (p.PhysicalResistance + p.FireResistance + p.ColdResistance +
                p.PoisonResistance + p.EnergyResistance) / 5;
            int score = (int)(Math.Min(110,attack) * .55 + Math.Min(70,Math.Max(0,resist)) * .40 +
                Math.Min(15,p.HitsMax / 10.0) + Math.Min(5,bard / 20.0));
            summary = style + " " + main.ToString("0.#") + " · 평균 저항 " + resist + "% · 최대 체력 " + p.HitsMax;
            advice = companion > 0 ? "동행 펫과 조련·수의학 반영" :
                resist < 30 ? "더 깊은 층은 방어구 저항 보강 권장" : "장비 교체 후 새로고침하세요.";
            if (Math.Max(main,companion) < 30) score = Math.Min(score,31);
            if (resist < 25 || p.HitsMax < 65) score = Math.Min(score,54);
            if (p.Hits * 2L < p.HitsMax) advice = "체력 50% 미만 · 출발 전 회복 권장";
            if (!mage && weapon is BaseRanged bow && bow.AmmoType != null)
            {
                var quiver = p.FindItemOnLayer(Layer.Cloak) as BaseQuiver;
                if ((quiver == null || quiver.GetAmount(bow.AmmoType) == 0) &&
                    (p.Backpack == null || p.Backpack.GetAmount(bow.AmmoType) == 0))
                { advice = "탄약 부족 · 출발 전 보충 필요"; score = 0; }
            }
            return Math.Max(0,Math.Min(100,score));
        }

        private static int Need(PlayerMobile p, DungeonFloor floor, int baseScore)
        {
            int penalty = 0;
            foreach (string mob in floor.Monsters)
            {
                if ((mob.Contains("dragon") || mob.Contains("wyrm") || mob == "fireelemental") && p.FireResistance < 45)
                    penalty = Math.Max(penalty,10);
                if ((mob.Contains("poison") || mob.Contains("toxic") || mob == "dreadspider") && p.PoisonResistance < 40)
                    penalty = Math.Max(penalty,8);
                if ((mob.Contains("lich") || mob.Contains("mage")) && Skill(p,SkillName.MagicResist) < 50)
                    penalty = Math.Max(penalty,6);
            }
            return baseScore + penalty;
        }

        private HuntGuideGump(PlayerMobile p) : base(12,12)
        {
            _owner = p;
            string style = AutoHuntPets.Style(p,AutoDiscordance.Profile(p).Mode);
            int score = Estimate(p,style,out string summary,out string advice);
            var options = new List<Choice>();
            var destinations = DungeonTravel.Destinations;
            if (!p.Young)
                for (int i = 0; i < destinations.Count; ++i)
                {
                    Choice best = null;
                    foreach (var floor in DungeonFloor.Find(destinations[i]))
                    {
                        if (!floor.Enabled || floor.Monsters.Length == 0 || !Requirements.TryGetValue(floor.Dungeon,out var levels) ||
                            floor.Level < 1 || floor.Level > levels.Length) continue;
                        int need = Need(p,floor,levels[floor.Level-1]);
                        if (need > score || (best != null && best.Need >= need)) continue;
                        best = new Choice { Index=i, Destination=destinations[i], Floor=floor, Need=need };
                    }
                    if (best != null) options.Add(best);
                }
            options.Sort((a,b) => a.Need != b.Need ? b.Need.CompareTo(a.Need) : a.Index.CompareTo(b.Index));
            if (options.Count < 3) options.Add(new Choice { Index = -1 });
            AddPage(0);
            AddBackground(0,0,380,378,5054);
            AddLabel(18,12,63,"사냥터 추천   /   예상 전투력 " + score + "점");
            AddLabel(18,42,1153,summary);
            AddLabel(18,67,1153,advice);
            AddLabel(18,94,63,p.Young ? "초보자 보호 중 · 트라멜만 추천" :
                "층별 몬스터 기준 · 펠루카는 PvP 가능");
            for (int i = 0; i < Math.Min(3,options.Count); ++i)
            {
                Choice c = options[i];
                _choices.Add(c);
                int y = 130 + 63*i;
                AddButton(18,y,4005,4007,i+1,GumpButtonType.Reply,0);
                if (c.Index < 0)
                {
                    AddLabel(54,y,63,"헤이븐 광산 · 초보자");
                    AddLabel(54,y+23,1153,"트라멜 / 1,000 골드");
                    continue;
                }
                string name = DungeonTravelGump.KoreanDungeonName(c.Floor.Dungeon);
                AddLabel(54,y,63,name + " " + c.Floor.Level + "층 · " +
                    (score-c.Need >= 12 ? "여유" : "적정") + " / 기준 " + c.Need + "점");
                AddLabel(54,y+23,1153,"펠루카 / " + c.Destination.Cost.ToString("N0") + " 골드 · " +
                    DungeonFloor.Korean(c.Floor.Monsters[0]));
            }
            AddButton(18,332,4017,4019,10,GumpButtonType.Reply,0);
            AddLabel(54,332,1153,"이동 메뉴");
            AddButton(205,332,4005,4007,11,GumpButtonType.Reply,0);
            AddLabel(241,332,1153,"새로고침");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (_handled || sender.Mobile != _owner || _owner.Deleted || !_owner.Alive) return;
            _handled = true;
            int id = info.ButtonID;
            if (id == 10) { _owner.SendGump(new DungeonTravelGump(_owner)); return; }
            if (id == 11) { Open(_owner); return; }
            if (id < 1 || id > _choices.Count) return;
            Choice c = _choices[id-1];
            if (c.Index < 0)
            {
                _owner.CloseGump(typeof(DungeonTravelConfirmGump));
                _owner.SendGump(new DungeonTravelConfirmGump(_owner,2,0,0));
                return;
            }
            if (_owner.Young || c.Index >= DungeonTravel.Destinations.Count ||
                !ReferenceEquals(c.Destination,DungeonTravel.Destinations[c.Index]) ||
                !DungeonFloor.Find(c.Destination).Contains(c.Floor)) { Open(_owner); return; }
            _owner.CloseGump(typeof(DungeonFloorDetailGump));
            _owner.SendGump(new DungeonFloorDetailGump(_owner,c.Index/6*6,c.Index,c.Floor,0));
        }
    }

    internal sealed class DungeonFloorGump : Gump
    {
        private readonly PlayerMobile _player;
        private readonly int _offset, _index;
        private readonly DungeonDestination _destination;
        private readonly List<DungeonFloor> _floors;
        public DungeonFloorGump(PlayerMobile player, int offset, int index) : base(30, 30)
        {
            _player = player; _offset = offset; _index = index;
            _destination = DungeonTravel.Destinations[index];
            _floors = DungeonFloor.Find(_destination);
            AddPage(0);
            AddBackground(0, 0, 380, 400, 5054);
            AddLabel(18, 12, 1153, DungeonTravelGump.KoreanDungeonName(_destination.Name) + " / 층 선택");
            AddLabel(18, 36, 63, "펠루카 원본 스폰 기준 / 1회 " + _destination.Cost.ToString("N0") + " 골드");
            for (int i = 0; i < _floors.Count; i++)
            {
                DungeonFloor floor = _floors[i];
                int y = 65 + i * 60;
                AddButton(18, y, 4005, 4007, i + 1, GumpButtonType.Reply, 0);
                AddLabel(53, y, 1153, floor.Level + "층 / " + (floor.Enabled ? "몬스터 " + floor.Monsters.Length + "종 (원본)" : "특수 구역 / 이동 미지원"));
                string sample = "";
                for (int j = 0; j < Math.Min(3, floor.Monsters.Length); j++)
                    sample += (j == 0 ? "" : ", ") + DungeonFloor.Korean(floor.Monsters[j]);
                AddLabel(53, y + 21, 1153, sample);
            }
            AddButton(18, 313, 4005, 4007, 100, GumpButtonType.Reply, 0);
            AddLabel(53, 313, 1153, "기존 입구·전체 정보");
            AddButton(18, 352, 4017, 4019, 101, GumpButtonType.Reply, 0);
            AddLabel(53, 352, 1153, "던전 목록");
        }
        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || _index >= DungeonTravel.Destinations.Count ||
                !ReferenceEquals(_destination, DungeonTravel.Destinations[_index])) return;
            if (info.ButtonID == 101) _player.SendGump(new DungeonTravelGump(_player, 1, _offset));
            else if (info.ButtonID == 100) _player.SendGump(new DungeonTravelInfoGump(_player, _offset, _index));
            else if (info.ButtonID >= 1 && info.ButtonID <= _floors.Count)
                _player.SendGump(new DungeonFloorDetailGump(_player, _offset, _index, _floors[info.ButtonID-1], 0));
        }
    }

    internal sealed class DungeonFloorDetailGump : Gump
    {
        private const int PageSize = 2;
        private readonly PlayerMobile _player;
        private readonly int _offset, _index, _page;
        private readonly DungeonFloor _floor;
        private readonly DungeonDestination _destination;
        private readonly Map _sourceMap;
        private readonly DateTime _expires = DateTime.UtcNow.AddSeconds(90);
        private bool _handled;
        public DungeonFloorDetailGump(PlayerMobile player, int offset, int index, DungeonFloor floor, int page) : base(30,30)
        {
            _player = player; _offset = offset; _index = index; _floor = floor; _sourceMap = player.Map;
            _destination = DungeonTravel.Destinations[index];
            _page = Math.Max(0, Math.Min(page, Math.Max(0,(floor.Monsters.Length-1)/PageSize)));
            DungeonMonsterDrop[] loot = DungeonMonsterDrop.Find(_destination);
            AddPage(0);
            AddBackground(0, 0, 380, 435, 5054);
            AddLabel(18, 12, 1153, DungeonTravelGump.KoreanDungeonName(floor.Dungeon) + " " + floor.Level + "층");
            AddLabel(18, 36, 63, "SE 기본 골드 / 실제 전리품은 확률·조건 적용");
            AddLabel(18, 58, 1153, "펠루카 PvP / 요금 " + _destination.Cost.ToString("N0") + " 골드");
            for (int i = 0; i < PageSize && _page*PageSize+i < floor.Monsters.Length; i++)
            {
                string typeName = floor.Monsters[_page*PageSize+i];
                int y = 86 + i*120;
                DungeonMonsterDrop found = null;
                foreach (DungeonMonsterDrop row in loot)
                    if (string.Equals(row.Type.Name,typeName,StringComparison.OrdinalIgnoreCase)) { found = row; break; }
                AddLabel(18, y, 1153, DungeonFloor.Korean(typeName) + (found == null ? "" : " / 골드 " + found.Gold));
                if (found != null)
                {
                    AddLabel(18, y+18, 1153, found.Stats);
                    AddLabel(18, y+36, 1153, found.Loot);
                    if (!String.IsNullOrEmpty(found.Extra)) AddLabel(18, y+54, 1153, found.Extra);
                    AddLabel(18, y+72, 1153, found.Taming);
                    AddLabel(18, y+90, 63, "일반 아티팩트: " + OrdinaryArtifactDrops.Chance(found.Type));
                }
                else AddLabel(18, y+18, 38, "원본 목록에 없는 몬스터");
            }
            if (floor.Monsters.Length == 0) AddLabel(18, 100, 1153, "일반 스폰 정보 없음 / 특수 구역");
            if (_page > 0) { AddButton(18, 330, 4014, 4016, 2, GumpButtonType.Reply, 0); AddLabel(52, 330, 1153, "이전"); }
            if ((_page+1)*PageSize < floor.Monsters.Length) { AddButton(220, 330, 4005, 4007, 3, GumpButtonType.Reply, 0); AddLabel(254,330,1153,"다음"); }
            if (floor.Enabled)
            {
                AddButton(18, 367, 4005, 4007, 1, GumpButtonType.Reply, 0);
                AddLabel(52, 367, 1153, "이 층으로 이동 (" + _destination.Cost.ToString("N0") + "G)");
            }
            else AddLabel(18,367,38,"특수 구역 직접 이동은 지원하지 않습니다.");
            AddButton(18, 402, 4017, 4019, 4, GumpButtonType.Reply, 0);
            AddLabel(52, 402, 1153, "층 목록");
        }
        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted || _handled || _index >= DungeonTravel.Destinations.Count ||
                !ReferenceEquals(_destination, DungeonTravel.Destinations[_index])) return;
            _handled = true;
            if (info.ButtonID == 4) _player.SendGump(new DungeonFloorGump(_player,_offset,_index));
            else if (info.ButtonID == 2 || info.ButtonID == 3)
                _player.SendGump(new DungeonFloorDetailGump(_player,_offset,_index,_floor,_page+(info.ButtonID==2?-1:1)));
            else if (info.ButtonID == 1 && _floor.Enabled)
            {
                if (_player.Map != _sourceMap || DateTime.UtcNow > _expires)
                {
                    _player.SendMessage(38,"이동 확인 시간이 지났거나 맵이 바뀌었습니다.");
                    _player.SendGump(new DungeonFloorGump(_player,_offset,_index));
                    return;
                }
                DungeonTravel.TryTravelFloor(_player,_index,_floor);
            }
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
                AddLabel(18, 314, 1153, "일반 아티팩트: 몬스터별 드랍 정보 참고");
            }
            else
            {
                AddLabel(18, 90, 1153, "사용자 지정 목적지 또는 다른 지역입니다.");
                AddLabel(18, 114, 1153, "현재 위치의 몬스터 정보는 미확인입니다.");
            }
            if (reference != null)
            {
                AddButton(18, 337, 4005, 4007, 3, GumpButtonType.Reply, 0);
                AddLabel(53, 337, 1153, "몬스터별 드랍 정보");
            }
            else AddLabel(18, 337, 1153, "권장 숙련도는 참고값 / 드랍 보장 없음");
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
            if (info.ButtonID == 3 && _index >= 0 && _index < DungeonTravel.Destinations.Count)
            {
                DungeonDestination selected = DungeonTravel.Destinations[_index];
                if (selected.Name == _name && selected.X == _x && selected.Y == _y && selected.Z == _z && selected.Map == _map && DungeonReferenceInfo.Find(selected) != null)
                    _player.SendGump(new DungeonMonsterDropGump(_player, _offset, _index));
                else _player.SendGump(new DungeonTravelGump(_player, 1, _offset));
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


    // Read-only source catalog: Data/Regions.xml and Config/ChampionSpawns.xml
    // upstream d76bf4443cf76d081ddaf8f57c87ff33749256af. No destination, fee or live spawn is inferred.
    internal sealed class SourceRegionEntry
    {
        internal readonly int Facet;
        internal readonly string Name, Category, Champion, Objects1, Objects2;
        internal readonly int SpawnDefinitions;
        internal SourceRegionEntry(int facet, string name, string category, string champion, int count, string objects1, string objects2)
        {
            Facet = facet; Name = name; Category = category; Champion = champion;
            SpawnDefinitions = count; Objects1 = objects1; Objects2 = objects2;
        }
    }

    internal sealed class SourceRegionCatalogGump : Gump
    {
        private static readonly string[] Facets = { "펠루카", "트라멜", "일셰나르", "말라스", "토쿠노", "테르무르" };
        private static readonly SourceRegionEntry[] CatalogEntries =
        {
            new SourceRegionEntry(0, "BlackthornDungeon", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(0, "Blighted Grove", "던전 정의", "", 22, "insanedryad / bogling", "changeling / harpy"),
            new SourceRegionEntry(0, "Covetous", "던전 정의", "", 43, "Skeleton / Shade", "TreasureLevel3 / Zombie"),
            new SourceRegionEntry(0, "Deceit", "던전 정의", "UnholyTerror / 그룹 순환", 37, "Ghoul / Skeleton", "Zombie / Wraith"),
            new SourceRegionEntry(0, "Despise", "던전 정의", "VerminHorde / 그룹 순환", 39, "Ettin / Lizardman", "TreasureLevel2 / TreasureLevel3"),
            new SourceRegionEntry(0, "Destard", "던전 정의", "ColdBlood / 그룹 순환", 29, "Drake / Wyvern", "Dragon / TreasureLevel3"),
            new SourceRegionEntry(0, "Fire", "던전 정의", "Abyss / 그룹 순환", 56, "Fireelemental / Evilmage", "Hellhound / Hellcat"),
            new SourceRegionEntry(0, "Hythloth", "던전 정의", "", 81, "Imp / TreasureLevel1", "TreasureLevel3 / Gargoyle"),
            new SourceRegionEntry(0, "Ice", "던전 정의", "", 34, "TreasureLevel4 / TreasureLevel3", "Snowelemental / Frosttroll"),
            new SourceRegionEntry(0, "Khaldun", "던전 정의", "무작위 유형 / 그룹 순환", 94, "Shadowfiend / Zombie", "Cursed / Skeleton"),
            new SourceRegionEntry(0, "Misc Dungeons", "던전 정의", "", 27, "Bullfrog / sewerrat", "alligator / Dreadspider"),
            new SourceRegionEntry(0, "Orc Cave", "던전 정의", "", 19, "Orc / Orcishlord", "Orcbomber / Orccaptain"),
            new SourceRegionEntry(0, "Painted Caves", "던전 정의", "", 5, "troglodyte / cat", "dog / giantrat"),
            new SourceRegionEntry(0, "Palace of Paroxysmus", "던전 정의", "", 31, "corrosiveslime / plaguebeast", "poisonelemental / toxicelemental"),
            new SourceRegionEntry(0, "Paroxysmus Exit", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(0, "Prism of Light", "던전 정의", "", 39, "wisp / crystaldaemon", "CrystalDaemon / CrystalWisp"),
            new SourceRegionEntry(0, "Sanctuary", "던전 정의", "", 36, "ratman / titan", "bird / bull"),
            new SourceRegionEntry(0, "Sanctuary Entrance", "던전 정의", "", 1, "evilhealer", ""),
            new SourceRegionEntry(0, "Shame", "던전 정의", "", 114, "TreasureLevel2 / TreasureLevel3", "TreasureLevel1 / Earthelemental"),
            new SourceRegionEntry(0, "Solen Hives", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(0, "Terathan Keep", "던전 정의", "", 41, "Terathanavenger / Terathandrone", "Terathanmatriarch / Terathanwarrior"),
            new SourceRegionEntry(0, "Wrong", "던전 정의", "", 10, "Jukawarrior / Jukalord", "Jukamage / Golem"),
            new SourceRegionEntry(0, "A Cabbage Field in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Cabbage Field in Skara Brae 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Cabbage Field in Skara Brae 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Carrot Field in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Carrot Field in Britain 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Carrot Field in Skara Brae", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Cotton Field in Moonglow", "일반 지역 / 사냥 여부 미확인", "", 1, "Chicken", ""),
            new SourceRegionEntry(0, "A Cotton Field in Skara Brae", "일반 지역 / 사냥 여부 미확인", "", 1, "Chicken / Cow", "Sheep"),
            new SourceRegionEntry(0, "A Farm in Yew", "일반 지역 / 사냥 여부 미확인", "", 1, "Sheep", ""),
            new SourceRegionEntry(0, "A Field of Sheep in Yew 1", "일반 지역 / 사냥 여부 미확인", "", 1, "Sheep", ""),
            new SourceRegionEntry(0, "A Field of Sheep in Yew 2", "일반 지역 / 사냥 여부 미확인", "", 1, "Sheep", ""),
            new SourceRegionEntry(0, "A Turnip Field in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Turnip Field in Britain 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Wheatfield in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Wheatfield in Britain 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Wheatfield in Britain 3", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Wheatfield in Britain 4", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Wheatfield in Britain 5", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Wheatfield in Skara Brae 1", "일반 지역 / 사냥 여부 미확인", "", 1, "Chicken / Cow", "Sheep"),
            new SourceRegionEntry(0, "A Wheatfield in Skara Brae 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "A Wheatfield in Yew 1", "일반 지역 / 사냥 여부 미확인", "", 1, "Chicken", ""),
            new SourceRegionEntry(0, "A Wheatfield in Yew 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "An Onion Field in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 1, "hirepeasant", ""),
            new SourceRegionEntry(0, "An Onion Field in Skara Brae", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Avatar Isle Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Blackthorn Castle", "일반 지역 / 사냥 여부 미확인", "", 2, "Chaosguard", ""),
            new SourceRegionEntry(0, "Britain", "마을·경비 지역", "", 104, "barkeeper / cook", "tavernkeeper / waiter"),
            new SourceRegionEntry(0, "Britain Graveyard", "일반 지역 / 사냥 여부 미확인", "", 1, "Skeleton / Spectre", "Wraith / Zombie"),
            new SourceRegionEntry(0, "Britain Mine 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Britain Mine 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Buccaneer's Den", "마을·경비 지역", "", 16, "architect / barkeeper", "Bird / carpenter"),
            new SourceRegionEntry(0, "Cave 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Cave 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Cave 3", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Cave 4", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Chaos Shrine", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Cove", "마을·경비 지역", "", 8, "armorer / banker", "Bird / Cat"),
            new SourceRegionEntry(0, "Covetous Entrance", "일반 지역 / 사냥 여부 미확인", "", 5, "Skeleton / evilhealer", ""),
            new SourceRegionEntry(0, "Covetous Mine", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Delucia", "마을·경비 지역", "", 18, "alchemist / banker", "blacksmith / blacksmithguildmaster"),
            new SourceRegionEntry(0, "Despise Entrance", "일반 지역 / 사냥 여부 미확인", "", 1, "EvilHealer", ""),
            new SourceRegionEntry(0, "Despise Passage", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Heartwood", "마을·경비 지역", "", 67, "MiniatureMushroom / bird", "Abbein / Acob"),
            new SourceRegionEntry(0, "Huntsman's Forest", "일반 지역 / 사냥 여부 미확인", "", 4, "TimberWolf / airelemental", "Bird / BlackBear"),
            new SourceRegionEntry(0, "Ice Isle Cave 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Ice Isle Cave 2", "일반 지역 / 사냥 여부 미확인", "", 1, "Aminia", ""),
            new SourceRegionEntry(0, "Jhelom", "마을·경비 지역", "", 38, "armorer / tailor", "tailorguildmaster / weaponsmith"),
            new SourceRegionEntry(0, "Jhelom Islands", "일반 지역 / 사냥 여부 미확인", "", 9, "fisherman / boar", "bull / chicken"),
            new SourceRegionEntry(0, "Magincia", "마을·경비 지역", "", 8, "Banker / Bird", "BlackBear / Blacksmith"),
            new SourceRegionEntry(0, "Minoc", "마을·경비 지역", "", 27, "Bird / Cat", "cobbler / Dog"),
            new SourceRegionEntry(0, "Minoc Cave 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Minoc Cave 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Minoc Cave 3", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Minoc Mine", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Moongates", "마을·경비 지역", "", 1, "EvilWanderingHealer", ""),
            new SourceRegionEntry(0, "Moonglow", "마을·경비 지역", "", 37, "Giantserpent / alchemist", "Alligator / armorer"),
            new SourceRegionEntry(0, "Mt Kendall", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "North Territory Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "North Territory Mine 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "North Territory Mine 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Nujel'm", "마을·경비 지역", "", 25, "barkeeper / cook", "tavernkeeper / waiter"),
            new SourceRegionEntry(0, "Ocllo", "마을·경비 지역", "", 23, "alchemist / Bird", "Cat / Dog"),
            new SourceRegionEntry(0, "Papua", "마을·경비 지역", "", 23, "alchemist / architect", "carpenter / customhairstylist"),
            new SourceRegionEntry(0, "Sea Market", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Serpent's Hold", "마을·경비 지역", "", 32, "alchemist / barkeeper", "cook / tavernkeeper"),
            new SourceRegionEntry(0, "Shrine of Compassion", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Shrine of Honesty", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Shrine of Honor", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Shrine of Humility", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Shrine of Justice", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Shrine of Sacrifice", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Shrine of Spirituality", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Shrine of Valor", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "Skara Brae", "마을·경비 지역", "", 24, "alchemist / armorer", "butcher / Escortablemage"),
            new SourceRegionEntry(0, "South Britannian Sea", "일반 지역 / 사냥 여부 미확인", "", 6, "Dolphin / SeaSerpent", "WaterElemental"),
            new SourceRegionEntry(0, "Trinsic", "마을·경비 지역", "", 31, "animaltrainer / banker", "cobbler / innkeeper"),
            new SourceRegionEntry(0, "Vesper", "마을·경비 지역", "", 45, "alchemist / mage", "mageguildmaster / tailor"),
            new SourceRegionEntry(0, "Wind", "마을·경비 지역", "", 18, "alchemist / mage", "mageguildmaster / innkeeper"),
            new SourceRegionEntry(0, "Wrong Entrance", "일반 지역 / 사냥 여부 미확인", "", 1, "evilhealer", ""),
            new SourceRegionEntry(0, "Yew", "마을·경비 지역", "", 19, "architect / bowyer", "carpenter / Chicken"),
            new SourceRegionEntry(0, "Yew Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(0, "미분류 필드", "좌표 매칭 불가 / 세부 위치 미확인", "", 943, "orc / Hind", "Horse / Bird"),
            new SourceRegionEntry(1, "BlackthornDungeon", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(1, "Blighted Grove", "던전 정의", "", 16, "bogling / harpy", "insanedryad / snake"),
            new SourceRegionEntry(1, "Covetous", "던전 정의", "", 65, "Skeleton / Shade", "TreasureLevel2 / TreasureLevel3"),
            new SourceRegionEntry(1, "Deceit", "던전 정의", "", 39, "Ghoul / Skeleton", "Zombie / ghoul"),
            new SourceRegionEntry(1, "Despise", "던전 정의", "", 47, "BirlingBlades / Darkmane", "Echidnite / Hellion"),
            new SourceRegionEntry(1, "Destard", "던전 정의", "", 34, "Wyvern / Drake", "Dragon / drake"),
            new SourceRegionEntry(1, "Fire", "던전 정의", "", 68, "Evilmage / Fireelemental", "Hellhound / Hellcat"),
            new SourceRegionEntry(1, "Hythloth", "던전 정의", "", 130, "Imp / TreasureLevel1", "Hellhound / TreasureLevel3"),
            new SourceRegionEntry(1, "Ice", "던전 정의", "", 47, "TreasureLevel4 / TreasureLevel3", "Snowelemental / Frosttroll"),
            new SourceRegionEntry(1, "Khaldun", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(1, "Misc Dungeons", "던전 정의", "", 28, "Bullfrog / sewerrat", "alligator / Dreadspider"),
            new SourceRegionEntry(1, "Orc Cave", "던전 정의", "", 19, "Orc / Orcishlord", "Orcbomber / Orccaptain"),
            new SourceRegionEntry(1, "Painted Caves", "던전 정의", "", 4, "cat / dog", "rat / troglodyte"),
            new SourceRegionEntry(1, "Palace of Paroxysmus", "던전 정의", "", 28, "corrosiveslime / plaguebeast", "plaguespawn / poisonelemental"),
            new SourceRegionEntry(1, "Paroxysmus Exit", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(1, "Prism of Light", "던전 정의", "", 30, "wisp / CrystalDaemon", "CrystalWisp / CrystalLatticeSeeker"),
            new SourceRegionEntry(1, "Sanctuary", "던전 정의", "", 32, "rat / bird", "bull / cow"),
            new SourceRegionEntry(1, "Sanctuary Entrance", "던전 정의", "", 1, "wanderinghealer", ""),
            new SourceRegionEntry(1, "Shame", "던전 정의", "", 168, "TreasureLevel2 / treasurelevel2", "TreasureLevel1 / TreasureLevel3"),
            new SourceRegionEntry(1, "Solen Hives", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(1, "Terathan Keep", "던전 정의", "", 71, "Terathanavenger / Terathandrone", "Terathanmatriarch / Terathanwarrior"),
            new SourceRegionEntry(1, "Wrong", "던전 정의", "", 10, "Jukawarrior / Jukalord", "Jukamage / brigand"),
            new SourceRegionEntry(1, "A Cabbage Field in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Cabbage Field in Skara Brae 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Cabbage Field in Skara Brae 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Carrot Field in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Carrot Field in Britain 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Carrot Field in Skara Brae", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Cotton Field in Moonglow", "일반 지역 / 사냥 여부 미확인", "", 1, "Chicken", ""),
            new SourceRegionEntry(1, "A Cotton Field in Skara Brae", "일반 지역 / 사냥 여부 미확인", "", 1, "Chicken / Cow", "Sheep"),
            new SourceRegionEntry(1, "A Farm in Yew", "일반 지역 / 사냥 여부 미확인", "", 1, "Sheep", ""),
            new SourceRegionEntry(1, "A Field of Sheep in Yew 1", "일반 지역 / 사냥 여부 미확인", "", 1, "Sheep", ""),
            new SourceRegionEntry(1, "A Field of Sheep in Yew 2", "일반 지역 / 사냥 여부 미확인", "", 1, "Sheep", ""),
            new SourceRegionEntry(1, "A Turnip Field in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Turnip Field in Britain 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Wheatfield in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Wheatfield in Britain 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Wheatfield in Britain 3", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Wheatfield in Britain 4", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Wheatfield in Britain 5", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Wheatfield in Skara Brae 1", "일반 지역 / 사냥 여부 미확인", "", 1, "Chicken / Cow", "Sheep"),
            new SourceRegionEntry(1, "A Wheatfield in Skara Brae 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "A Wheatfield in Yew 1", "일반 지역 / 사냥 여부 미확인", "", 1, "Chicken", ""),
            new SourceRegionEntry(1, "A Wheatfield in Yew 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "An Onion Field in Britain 1", "일반 지역 / 사냥 여부 미확인", "", 1, "hirepeasant", ""),
            new SourceRegionEntry(1, "An Onion Field in Skara Brae", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Avatar Isle Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Blackthorn Castle", "일반 지역 / 사냥 여부 미확인", "", 4, "Chaosguard", ""),
            new SourceRegionEntry(1, "Bravehorn's drinking pool", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Britain", "마을·경비 지역", "", 109, "Bird / farmer", "rancher / alchemist"),
            new SourceRegionEntry(1, "Britain Graveyard", "일반 지역 / 사냥 여부 미확인", "", 1, "Skeleton / Spectre", "Wraith / Zombie"),
            new SourceRegionEntry(1, "Britain Mine 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Britain Mine 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Buccaneer's Den", "마을·경비 지역", "", 15, "Bird / Cat", "Dog / fisherman"),
            new SourceRegionEntry(1, "Cave 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Cave 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Cave 3", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Cave 4", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Chaos Shrine", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Cove", "마을·경비 지역", "", 8, "armorer / banker", "Bird / Cat"),
            new SourceRegionEntry(1, "Covetous Entrance", "일반 지역 / 사냥 여부 미확인", "", 9, "skeleton / Skeleton", "WanderingHealer"),
            new SourceRegionEntry(1, "Covetous Mine", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Custeau Perron House", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Delucia", "마을·경비 지역", "", 14, "chicken / alchemist", "animaltrainer / banker"),
            new SourceRegionEntry(1, "Despise Entrance", "일반 지역 / 사냥 여부 미확인", "", 1, "wanderinghealer", ""),
            new SourceRegionEntry(1, "Despise Passage", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Enhanced Tracking Skill", "일반 지역 / 사냥 여부 미확인", "", 42, "bird / blackbear", "brownbear / bull"),
            new SourceRegionEntry(1, "FireIsleCasino", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Gorge's Shop", "일반 지역 / 사냥 여부 미확인", "", 5, "blacksmith / Blacksmith", "blacksmithguildmaster / GeorgeHephaestus"),
            new SourceRegionEntry(1, "Haven Dojo", "일반 지역 / 사냥 여부 미확인", "", 3, "Chiyo / Jun", "Ryuichi"),
            new SourceRegionEntry(1, "Haven Island", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Haven Library", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Haven Moongate", "마을·경비 지역", "", 0, "", ""),
            new SourceRegionEntry(1, "Haven Mountains", "일반 지역 / 사냥 여부 미확인", "", 7, "Ettin / bird", "blackbear / brownbear"),
            new SourceRegionEntry(1, "Heartwood", "마을·경비 지역", "", 51, "MiniatureMushroom / bird", "Abbein / Acob"),
            new SourceRegionEntry(1, "Huntsman's Forest", "일반 지역 / 사냥 여부 미확인", "", 6, "TimberWolf / airelemental", "Bird / BlackBear"),
            new SourceRegionEntry(1, "Ice Isle Cave 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Ice Isle Cave 2", "일반 지역 / 사냥 여부 미확인", "", 2, "Aminia", ""),
            new SourceRegionEntry(1, "Ice Wyrm", "일반 지역 / 사냥 여부 미확인", "", 1, "Arcticogrelord", ""),
            new SourceRegionEntry(1, "Jhelom", "마을·경비 지역", "", 37, "armorer / weaponsmith", "Bird / blacksmith"),
            new SourceRegionEntry(1, "Jhelom Islands", "일반 지역 / 사냥 여부 미확인", "", 9, "boar / bull", "chicken / Chicken"),
            new SourceRegionEntry(1, "Magincia", "마을·경비 지역", "", 9, "Fisherman / Banker", "Bird / BlackBear"),
            new SourceRegionEntry(1, "Mercutio The Unsavory", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Minoc", "마을·경비 지역", "", 22, "Bird / Cat", "Dog / Rat"),
            new SourceRegionEntry(1, "Minoc Cave 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Minoc Cave 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Minoc Cave 3", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Minoc Mine", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Moongates", "마을·경비 지역", "", 1, "WanderingHealer", ""),
            new SourceRegionEntry(1, "Moonglow", "마을·경비 지역", "", 38, "Giantserpent / alchemist", "herbalist / Alligator"),
            new SourceRegionEntry(1, "Mt Kendall", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "New Haven", "마을·경비 지역", "", 40, "waiter / baseescortable", "bird / cat"),
            new SourceRegionEntry(1, "North Territory Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "North Territory Mine 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "North Territory Mine 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Nujel'm", "마을·경비 지역", "", 22, "barkeeper / blacksmith", "blacksmithguildmaster / cook"),
            new SourceRegionEntry(1, "Obsidian Wyvern", "일반 지역 / 사냥 여부 미확인", "", 1, "Fireelemental", ""),
            new SourceRegionEntry(1, "Old Haven Training", "일반 지역 / 사냥 여부 미확인", "", 5, "skeleton / zombie", "Skeleton / spellbinder"),
            new SourceRegionEntry(1, "Orc Engineer", "일반 지역 / 사냥 여부 미확인", "", 1, "Orc / Orcbomber", ""),
            new SourceRegionEntry(1, "Papua", "마을·경비 지역", "", 19, "alchemist / animaltrainer", "architect / armorer"),
            new SourceRegionEntry(1, "Sea Market", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Serpent's Hold", "마을·경비 지역", "", 30, "alchemist / animaltrainer", "barkeeper / cook"),
            new SourceRegionEntry(1, "Shrine of Compassion", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Shrine of Honesty", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Shrine of Honor", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Shrine of Humility", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Shrine of Justice", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Shrine of Sacrifice", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Shrine of Spirituality", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Shrine of Valor", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Skara Brae", "마을·경비 지역", "", 24, "alchemist / armorer", "butcher / Escortablemage"),
            new SourceRegionEntry(1, "South Britannian Sea", "일반 지역 / 사냥 여부 미확인", "", 6, "Dolphin / SeaSerpent", "WaterElemental"),
            new SourceRegionEntry(1, "Springs And Things Workshop", "일반 지역 / 사냥 여부 미확인", "", 3, "Amelia / Nibbet", "tinker / tinkerguildmaster"),
            new SourceRegionEntry(1, "the New Haven Alchemist", "일반 지역 / 사냥 여부 미확인", "", 3, "alchemist / hairstylist", "herbalist"),
            new SourceRegionEntry(1, "the New Haven Bank", "일반 지역 / 사냥 여부 미확인", "", 5, "banker / minter", ""),
            new SourceRegionEntry(1, "the New Haven Bard", "일반 지역 / 사냥 여부 미확인", "", 2, "actor / Bard", ""),
            new SourceRegionEntry(1, "the New Haven Bowyer", "일반 지역 / 사냥 여부 미확인", "", 3, "AldenArmstrong / MilitiaFighter", "Recaro"),
            new SourceRegionEntry(1, "the New Haven Carpenter", "일반 지역 / 사냥 여부 미확인", "", 2, "Carpenter / Hargrove", "Lowel"),
            new SourceRegionEntry(1, "the New Haven Docks", "일반 지역 / 사냥 여부 미확인", "", 5, "fisherman / FisherGuildmaster", "Fisherman / Norton"),
            new SourceRegionEntry(1, "the New Haven Farm", "일반 지역 / 사냥 여부 미확인", "", 14, "pumpkin / sheep", "Andric / Brigand"),
            new SourceRegionEntry(1, "the New Haven Inn", "일반 지역 / 사냥 여부 미확인", "", 3, "Asandos / cook", "innkeeper / waiter"),
            new SourceRegionEntry(1, "the New Haven Mage", "일반 지역 / 사냥 여부 미확인", "", 4, "Herbalist / Kaelynna", "Mage / Mithneral"),
            new SourceRegionEntry(1, "the New Haven Mapmaker", "일반 지역 / 사냥 여부 미확인", "", 1, "shipwright", ""),
            new SourceRegionEntry(1, "the New Haven Tailor", "일반 지역 / 사냥 여부 미확인", "", 5, "Clairesse / tailor", "Tailor / tailorguildmaster"),
            new SourceRegionEntry(1, "the New Haven Warrior", "일반 지역 / 사냥 여부 미확인", "", 12, "noble / Aelorn", "Blacksmith / blacksmithguildmaster"),
            new SourceRegionEntry(1, "The Scholar's Inn", "일반 지역 / 사냥 여부 미확인", "", 2, "innkeeper", ""),
            new SourceRegionEntry(1, "Trinsic", "마을·경비 지역", "", 35, "animaltrainer / banker", "Brigand / Brigandcamp"),
            new SourceRegionEntry(1, "Underwater World", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "Vesper", "마을·경비 지역", "", 38, "alchemist / butcher", "armorer / Bird"),
            new SourceRegionEntry(1, "Wind", "마을·경비 지역", "", 14, "alchemist / innkeeper", "mage / mageguildmaster"),
            new SourceRegionEntry(1, "Wrong Entrance", "일반 지역 / 사냥 여부 미확인", "", 1, "WanderingHealer", ""),
            new SourceRegionEntry(1, "Yew", "마을·경비 지역", "", 18, "bowyer / Chicken", "healer / healerguildmaster"),
            new SourceRegionEntry(1, "Yew Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(1, "미분류 필드", "좌표 매칭 불가 / 세부 위치 미확인", "", 970, "orc / Hind", "Horse / ettin"),
            new SourceRegionEntry(2, "Ancient Lair", "던전 정의", "", 6, "fireelemental / lavalizard", "AncientWyrm"),
            new SourceRegionEntry(2, "Ankh Dungeon", "던전 정의", "", 17, "Evilmage / Imp", "Lich / Skeletalknight"),
            new SourceRegionEntry(2, "Blood Dungeon", "던전 정의", "", 16, "Imp / Bloodelemental", "Daemon / Hellcat"),
            new SourceRegionEntry(2, "Exodus Dungeon", "던전 정의", "", 22, "GolemController / ExodusMinion", "ExodusOverseer / GargoyleDestroyer"),
            new SourceRegionEntry(2, "Rock Dungeon", "던전 정의", "", 15, "EvilMage / Executioner", "Lich / LichLord"),
            new SourceRegionEntry(2, "Sorcerer's Dungeon", "던전 정의", "", 35, "Bloodelemental / Gargoyle", "Shade / Mongbat"),
            new SourceRegionEntry(2, "Spectre Dungeon", "던전 정의", "", 1, "Ghoul / Shade", "Spectre / Wraith"),
            new SourceRegionEntry(2, "Spider Cave", "던전 정의", "", 5, "TerathanWarrior / Dreadspider", "GiantBlackWidow / Giantspider"),
            new SourceRegionEntry(2, "Twisted Weald", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(2, "Wisp Dungeon", "던전 정의", "", 21, "Shade / Imp", "Balron / Boneknight"),
            new SourceRegionEntry(2, "Alexandretta's Bowl", "마을·경비 지역", "", 6, "Drake / Efreet", "Ettin / Gargoyle"),
            new SourceRegionEntry(2, "Ancient Citadel", "마을·경비 지역", "", 6, "Boneknight / Bonemagi", "Ghoul / Lich"),
            new SourceRegionEntry(2, "Bet-Lem Reg", "마을·경비 지역", "", 1, "Pixie", ""),
            new SourceRegionEntry(2, "Chaos Shrine", "일반 지역 / 사냥 여부 미확인", "", 1, "wanderinghealer", ""),
            new SourceRegionEntry(2, "Cyclops Temple", "일반 지역 / 사냥 여부 미확인", "", 1, "Cyclops / Ettin", "Titan"),
            new SourceRegionEntry(2, "Djinn", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance Ancient Lair", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance Blood Dungeon", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance Lizards Passage", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance Mushroom Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance Rat Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance Serpentine Passage", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance Spectre Dungeon", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance to Central Ilshenar 1", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance to Central Ilshenar 2", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Entrance to Rock Dungeon", "일반 지역 / 사냥 여부 미확인", "", 1, "wanderinghealer", ""),
            new SourceRegionEntry(2, "Entrance to Spider Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Gypsy Camp", "일반 지역 / 사냥 여부 미확인", "", 1, "Brigand / Evilmage", ""),
            new SourceRegionEntry(2, "Gypsy Camp 1", "일반 지역 / 사냥 여부 미확인", "", 7, "alchemist / animaltrainer", "armorer / baker"),
            new SourceRegionEntry(2, "Gypsy Camp 2", "일반 지역 / 사냥 여부 미확인", "", 6, "banker / cobbler", "healer / healerguildmaster"),
            new SourceRegionEntry(2, "Gypsy Camp 3", "일반 지역 / 사냥 여부 미확인", "", 1, "Gargoyle", ""),
            new SourceRegionEntry(2, "Gypsy Camp 4", "일반 지역 / 사냥 여부 미확인", "", 1, "Skeletalknight / Skeletalmage", "Skeleton / Wraith"),
            new SourceRegionEntry(2, "Gypsy Camp 5", "일반 지역 / 사냥 여부 미확인", "", 6, "blacksmith / blacksmithguildmaster", "gypsyanimaltrainer / gypsybanker"),
            new SourceRegionEntry(2, "Gypsy Camp 6", "일반 지역 / 사냥 여부 미확인", "", 4, "gypsyanimaltrainer / gypsybanker", "gypsymaiden / Yorus"),
            new SourceRegionEntry(2, "Juka Camp", "일반 지역 / 사냥 여부 미확인", "", 12, "savage / savageshaman", "savagerider / ridgeback"),
            new SourceRegionEntry(2, "Kirin passage", "일반 지역 / 사냥 여부 미확인", "", 14, "Earthelemental / Poisonelemental", "wanderinghealer / Dragon"),
            new SourceRegionEntry(2, "Lake Shire", "마을·경비 지역", "", 4, "Giantserpent / Jelrice", "MeerCaptain / MeerEternal"),
            new SourceRegionEntry(2, "Lenmir Anfinmotas", "마을·경비 지역", "", 0, "", ""),
            new SourceRegionEntry(2, "Lizard Man's Huts", "일반 지역 / 사냥 여부 미확인", "", 2, "Lizardman", ""),
            new SourceRegionEntry(2, "Lizard Passage", "일반 지역 / 사냥 여부 미확인", "", 2, "Lizardman", ""),
            new SourceRegionEntry(2, "Lord Blackthorn's Ilshenar Castle", "일반 지역 / 사냥 여부 미확인", "", 29, "Jukawarrior / Jukamage", "Golemcontroller / Golem"),
            new SourceRegionEntry(2, "Mistas", "마을·경비 지역", "", 3, "animaltrainer / ChaosDragoon", "ChaosDragoonElite / Golem"),
            new SourceRegionEntry(2, "Montor", "마을·경비 지역", "", 6, "Balron / Daemon", "Drake / Earthelemental"),
            new SourceRegionEntry(2, "Mushroom Cave", "일반 지역 / 사냥 여부 미확인", "", 5, "mushroomtrap / wanderinghealer", ""),
            new SourceRegionEntry(2, "Nox Tereg", "일반 지역 / 사냥 여부 미확인", "", 3, "Alligator / Corpser", "Gianttoad / Reaper"),
            new SourceRegionEntry(2, "Pass of Karnaugh", "일반 지역 / 사냥 여부 미확인", "", 4, "Dreadspider / Ghoul", "Shade / Skeleton"),
            new SourceRegionEntry(2, "Pormir Felwis", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Pormir Harm", "일반 지역 / 사냥 여부 미확인", "", 1, "Eldergazer / Gazer", ""),
            new SourceRegionEntry(2, "Rat Cave Territory", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Rat Fort", "일반 지역 / 사냥 여부 미확인", "", 2, "Boar / Forestostard", "Giantserpent / Gorilla"),
            new SourceRegionEntry(2, "Rat Fort Cellar", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Ratman Cave", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Reg Volon", "마을·경비 지역", "", 2, "Etherealwarrior / EtherealWarrior", ""),
            new SourceRegionEntry(2, "Serpentine Passage", "일반 지역 / 사냥 여부 미확인", "", 5, "centaur / Pixie", "serpentinedragon / Serpentinedragon"),
            new SourceRegionEntry(2, "Sheep Farm", "일반 지역 / 사냥 여부 미확인", "", 2, "cobbler / provisioner", "Sheep"),
            new SourceRegionEntry(2, "Shrine of Compassion", "일반 지역 / 사냥 여부 미확인", "", 1, "wanderinghealer", ""),
            new SourceRegionEntry(2, "Shrine of Honesty", "일반 지역 / 사냥 여부 미확인", "", 1, "Gazer / Imp", ""),
            new SourceRegionEntry(2, "Shrine of Honor", "일반 지역 / 사냥 여부 미확인", "", 1, "wanderinghealer", ""),
            new SourceRegionEntry(2, "Shrine of Humility", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Shrine of Sacrifice", "일반 지역 / 사냥 여부 미확인", "", 2, "Ghoul / Skeleton", "wanderinghealer / Zombie"),
            new SourceRegionEntry(2, "Shrine of Spirituality", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Shrine of the Virtues", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Shrine of Valor", "일반 지역 / 사냥 여부 미확인", "", 1, "wanderinghealer", ""),
            new SourceRegionEntry(2, "Termir Flam", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Terort Skitas", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Twin Oaks", "일반 지역 / 사냥 여부 미확인", "", 1, "innkeeper", ""),
            new SourceRegionEntry(2, "Twisted Weald Desert", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Ver Lor Reg", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(2, "Vinculum Inn", "일반 지역 / 사냥 여부 미확인", "", 4, "ratman / ratmanarcher", "ratmanmage / innkeeper"),
            new SourceRegionEntry(2, "미분류 필드", "좌표 매칭 불가 / 세부 위치 미확인", "", 185, "Boar / Forestostard", "Giantserpent / Gorilla"),
            new SourceRegionEntry(3, "Bedlam", "던전 정의", "Corrupt", 14, "GoreFiend / Gibberling", "RottingCorpse / Cohenn"),
            new SourceRegionEntry(3, "Doom", "던전 정의", "", 48, "skeleton / patchworkskeleton", "vampirebat / lich"),
            new SourceRegionEntry(3, "Doom Gauntlet", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(3, "Fan Dancer's Dojo", "던전 정의", "", 20, "headlessone / fandancer", "hordeminion / daemon"),
            new SourceRegionEntry(3, "Gravewater Dock", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(3, "Labyrinth", "던전 정의", "", 20, "minotaur / tropicalbird", "bird / rat"),
            new SourceRegionEntry(3, "TheCitadel", "던전 정의", "", 32, "serpentsfangassassin / dragonsflamemage", "EliteNinja / tigersclawthief"),
            new SourceRegionEntry(3, "Yomotsu Mines", "던전 정의", "", 9, "dullcopperelemental / earthelemental", "yomotsupriest / yomotsuwarrior"),
            new SourceRegionEntry(3, "Crystal Cave Entrance", "일반 지역 / 사냥 여부 미확인", "", 1, "Horus", ""),
            new SourceRegionEntry(3, "Doom Guardian Room", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(3, "Grand Arena", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(3, "Gravewater Lake [Underwater]", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(3, "Hanse's Hostel", "일반 지역 / 사냥 여부 미확인", "", 3, "innkeeper / barkeeper", "cook / tavernkeeper"),
            new SourceRegionEntry(3, "Isle of the Divide", "일반 지역 / 사냥 여부 미확인", "", 3, "wanderinghealer / Scorpion", "Snake"),
            new SourceRegionEntry(3, "Luna", "마을·경비 지역", "", 14, "animaltrainer / healer", "healerguildmaster / keeperofchivalry"),
            new SourceRegionEntry(3, "Ninja cave", "일반 지역 / 사냥 여부 미확인", "", 14, "HiddenFigure / EnshroudedFigure", "JedahEntille"),
            new SourceRegionEntry(3, "Ninja start location", "일반 지역 / 사냥 여부 미확인", "", 2, "Emino / Zoel", ""),
            new SourceRegionEntry(3, "Orc Fortress", "일반 지역 / 사냥 여부 미확인", "", 5, "orc / orcbomber", "orcbrute / orcishlord"),
            new SourceRegionEntry(3, "Protected Island", "일반 지역 / 사냥 여부 미확인", "", 4, "Gorefiend / Kirin", "Unicorn / wanderinghealer"),
            new SourceRegionEntry(3, "Samurai start location", "일반 지역 / 사냥 여부 미확인", "", 18, "HaochisGuardsman / DeadlyImp", "FierceDragon / Haochi"),
            new SourceRegionEntry(3, "Umbra", "마을·경비 지역", "", 16, "Aernya / alchemist", "animaltrainer / architect"),
            new SourceRegionEntry(3, "미분류 필드", "좌표 매칭 불가 / 세부 위치 미확인", "", 70, "bird / icesnake", "polarbear / snowleopard"),
            new SourceRegionEntry(4, "Bushido Dojo", "일반 지역 / 사냥 여부 미확인", "", 4, "ronin / wanderinghealer", ""),
            new SourceRegionEntry(4, "Fan Dancer's Dojo", "일반 지역 / 사냥 여부 미확인", "", 1, "fandancer", ""),
            new SourceRegionEntry(4, "Moongates", "마을·경비 지역", "", 0, "", ""),
            new SourceRegionEntry(4, "Tokuno Docks", "일반 지역 / 사냥 여부 미확인", "", 3, "bird / cat", "crane / fisherguildmaster"),
            new SourceRegionEntry(4, "Zento", "마을·경비 지역", "", 41, "bird / cat", "dog / rat"),
            new SourceRegionEntry(4, "미분류 필드", "좌표 매칭 불가 / 세부 위치 미확인", "", 427, "bird / crane", "horse / blackbear"),
            new SourceRegionEntry(5, "Abyss", "던전 정의", "", 5, "GargishOutcast / coralsnake", "giantserpent / lavasnake"),
            new SourceRegionEntry(5, "Atoll Bend", "던전 정의", "", 1, "greatermongbat / horse", "lowlandboura / snake"),
            new SourceRegionEntry(5, "Chicken Chase", "던전 정의", "", 1, "bird / chickenlizard", "horse"),
            new SourceRegionEntry(5, "Fishermans Reach", "던전 정의", "", 2, "GargishRefugee", ""),
            new SourceRegionEntry(5, "Gated Isle", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "GreatApeLair", "던전 정의", "", 4, "Silverbackgorilla", ""),
            new SourceRegionEntry(5, "High Plain", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "Kepetch Waste", "던전 정의", "", 1, "headlessone / kepetch", "stoneslith"),
            new SourceRegionEntry(5, "KotlCity", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "Lost Settlement", "던전 정의", "", 3, "MinionOfScelestus / wanderinghealer", ""),
            new SourceRegionEntry(5, "MyrmidexQueenLair", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "Northern Steppes", "던전 정의", "", 3, "RuddyBoura", ""),
            new SourceRegionEntry(5, "Raptor Island", "던전 정의", "", 4, "trapdoorspider / raptor", "horse / mongbat"),
            new SourceRegionEntry(5, "Royal Park", "던전 정의", "", 1, "bird / hind", "horse / rabbit"),
            new SourceRegionEntry(5, "Slith Valley", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "Spider Island", "던전 정의", "", 3, "trapdoorspider / giantblackwidow", "giantspider"),
            new SourceRegionEntry(5, "StygianDragonLair", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "Talon Point", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "Tomb of Kings", "던전 정의", "", 4, "gargoyleshade / undeadguardian", "Effeteputridgargoyle / effeteundeadgargoyle"),
            new SourceRegionEntry(5, "Toxic Desert", "던전 정의", "", 6, "CoralSnake / DesertOstard", "KepetchAmbusher / SandVortex"),
            new SourceRegionEntry(5, "Underworld", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "Void Island", "던전 정의", "", 1, "bird / kepetch", "snake / treefellowguardian"),
            new SourceRegionEntry(5, "Volcano", "던전 정의", "", 11, "fireelemental / lavaelemental", "firegargoyle / lavasnake"),
            new SourceRegionEntry(5, "Walled Circus", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "Waterfall Point", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "ZipactriotlLair", "던전 정의", "", 0, "", ""),
            new SourceRegionEntry(5, "Abyssal Lair", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Cavern of the Discarded", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Chamber of Virtue", "일반 지역 / 사냥 여부 미확인", "", 1, "SlasherOfVeils", ""),
            new SourceRegionEntry(5, "Crimson Veins", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Enslaved Goblins", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Fairy Dragon Lair", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Fire Temple Ruins", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Fractured City", "일반 지역 / 사냥 여부 미확인", "", 1, "hellhound", ""),
            new SourceRegionEntry(5, "Holy City", "일반 지역 / 사냥 여부 미확인", "", 9, "armorer / baker", "bird / blacksmith"),
            new SourceRegionEntry(5, "Lands of the Lich", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Lava Caldera", "일반 지역 / 사냥 여부 미확인", "", 1, "fireant / firedaemon", "firedaemonrenowned / hellhound"),
            new SourceRegionEntry(5, "MedusasLair", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Moongates", "마을·경비 지역", "", 0, "", ""),
            new SourceRegionEntry(5, "MyrmidexBattleground", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "NPC Encampment", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Passage of Tears", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Queen's Palace", "일반 지역 / 사냥 여부 미확인", "", 4, "gargishwarrior", ""),
            new SourceRegionEntry(5, "Royal City", "마을·경비 지역", "", 31, "carpenter / farmer", "healer / Agralem"),
            new SourceRegionEntry(5, "Royal City Inn", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Secret Garden", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Serpents Lair", "일반 지역 / 사냥 여부 미확인", "", 9, "giantserpent / silverserpent", "SerpentNest / snake"),
            new SourceRegionEntry(5, "Shrine of Singularity", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "Silver Sapling", "일반 지역 / 사냥 여부 미확인", "", 1, "pixie / wisp", ""),
            new SourceRegionEntry(5, "Skeletal Dragon", "일반 지역 / 사냥 여부 미확인", "", 1, "boneknight / bonemagi", "patchworkskeleton / skeletaldragonrenowned"),
            new SourceRegionEntry(5, "Sutek the Mage", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "ToK Bridge", "일반 지역 / 사냥 여부 미확인", "", 0, "", ""),
            new SourceRegionEntry(5, "미분류 필드", "좌표 매칭 불가 / 세부 위치 미확인", "", 79, "wanderingshaman / corpser", "Corpser / ForestOstard"),
        };
        private const int PageSize = 6;
        private readonly PlayerMobile _player;
        private readonly int _facet, _offset;
        private readonly List<SourceRegionEntry> _entries = new List<SourceRegionEntry>();

        internal SourceRegionCatalogGump(PlayerMobile player, int facet, int offset) : base(30, 30)
        {
            _player = player;
            _facet = Math.Max(0, Math.Min(facet, Facets.Length - 1));
            foreach (SourceRegionEntry entry in CatalogEntries)
                if (entry.Facet == _facet)
                    _entries.Add(entry);
            _offset = Math.Max(0, Math.Min(offset, Math.Max(0, (_entries.Count - 1) / PageSize) * PageSize));
            AddPage(0);
            AddBackground(0, 0, 380, 408, 5054);
            AddLabel(18, 12, 1153, "전체 지역 정보 / 원본 정의");
            for (int i = 0; i < Facets.Length; i++)
            {
                int x = 18 + (i % 3) * 120;
                int y = 42 + (i / 3) * 26;
                AddButton(x, y, 4005, 4007, 2000 + i, GumpButtonType.Reply, 0);
                AddLabel(x + 34, y, i == _facet ? 63 : 1153, Facets[i]);
            }
            AddLabel(18, 96, 1153, String.Format("{0} / {1}개 지역 / 실제 스폰 미검증", Facets[_facet], _entries.Count));
            for (int i = _offset; i < Math.Min(_entries.Count, _offset + PageSize); i++)
            {
                int y = 122 + (i - _offset) * 38;
                AddButton(18, y, 4005, 4007, i - _offset + 1, GumpButtonType.Reply, 0);
                AddLabel(52, y, 1153, DungeonTravelGump.KoreanDungeonName(_entries[i].Name));
                AddLabel(52, y + 18, 1153, _entries[i].Category);
            }
            if (_offset > 0)
            {
                AddButton(18, 358, 4014, 4016, 2010, GumpButtonType.Reply, 0);
                AddLabel(52, 358, 1153, "이전");
            }
            if (_offset + PageSize < _entries.Count)
            {
                AddButton(120, 358, 4005, 4007, 2011, GumpButtonType.Reply, 0);
                AddLabel(154, 358, 1153, "다음");
            }
            AddButton(244, 358, 4017, 4019, 2012, GumpButtonType.Reply, 0);
            AddLabel(278, 358, 1153, "이동 메뉴");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _player || _player.Deleted)
                return;
            int id = info.ButtonID;
            if (id >= 2000 && id < 2000 + Facets.Length)
                _player.SendGump(new SourceRegionCatalogGump(_player, id - 2000, 0));
            else if (id == 2010 || id == 2011)
                _player.SendGump(new SourceRegionCatalogGump(_player, _facet, _offset + (id == 2010 ? -PageSize : PageSize)));
            else if (id == 2012)
                _player.SendGump(new DungeonTravelGump(_player, 1));
            else if (id >= 1 && id <= PageSize && _offset + id - 1 < _entries.Count)
            {
                SourceRegionEntry entry = _entries[_offset + id - 1];
                // The six known paid destinations already have their separate detail screen.
                if (entry.Facet == 0)
                {
                    for (int i = 0; i < DungeonTravel.Destinations.Count; i++)
                    {
                        DungeonDestination d = DungeonTravel.Destinations[i];
                        if (d.Name.StartsWith(entry.Name + " ", StringComparison.OrdinalIgnoreCase)
                            && DungeonReferenceInfo.Find(d) != null)
                        {
                            _player.SendGump(new DungeonTravelInfoGump(_player, (i / PageSize) * PageSize, i));
                            return;
                        }
                    }
                }
                _player.SendGump(new SourceRegionDetailGump(_player, entry, _offset, Facets[_facet]));
            }
        }
    }

    internal sealed class SourceRegionDetailGump : Gump
    {
        private readonly PlayerMobile _player;
        private readonly SourceRegionEntry _entry;
        private readonly int _offset;
        // Constructor and GenerateLoot definitions of selected upstream BaseCreature classes.
        // Base HP and item examples are source values, not live stats or guaranteed drops.
        private static string CreatureSample(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "fireelemental": return "불 정령 HP 76~93 / 유황·보석";
                case "hellhound": return "헬하운드 HP 130~300 / 조련 85.5";
                case "frosttroll": return "서리 트롤 HP 140~156 / 도끼·보석";
                case "snowelemental": return "눈 정령 HP 196~213 / 광석·흑진주";
                case "orc": return "오크 HP 58~72 / 무기·고기";
                case "orcishlord": return "오크 로드 HP 95~123 / 갑옷·시약";
                case "terathanavenger": return "테라탄 어벤저 HP 296~372 / Rich";
                case "terathandrone": return "테라탄 드론 HP 22~39 / 거미줄";
                case "terathanmatriarch": return "테라탄 매트리악 HP 190~243 / 거미줄";
                case "terathanwarrior": return "테라탄 전사 HP 100~129 / 씨앗";
                case "imp": return "임프 HP 55~70 / 조련 83.1";
                case "gargoyle": return "가고일 HP 88~105 / 보석·스크롤";
                case "poisonelemental": return "독 정령 HP 256~309 / 독 물약·시약";
                case "bloodelemental": return "피 정령 HP 316~369 / Rich";
                case "ancientwyrm": return "고대 웜 HP 658~711 / 가죽·비늘";
                case "daemon": return "데몬 HP 286~303 / 스크롤";
                case "giantspider": return "거대 거미 HP 46~60 / 조련 59.1";
                case "dreadspider": return "드레드 거미 HP 118~132 / 조련 96.0";
                default: return null;
            }
        }

        private static List<string> CreatureSamples(SourceRegionEntry entry)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in (entry.Objects1 + " / " + entry.Objects2).Split(new string[] { " / " }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!seen.Add(name))
                    continue;
                string sample = CreatureSample(name);
                if (sample != null)
                    result.Add(sample);
                if (result.Count == 2)
                    break;
            }
            return result;
        }

        internal SourceRegionDetailGump(PlayerMobile player, SourceRegionEntry entry, int offset, string facet) : base(30, 30)
        {
            _player = player; _entry = entry; _offset = offset;
            AddPage(0);
            AddBackground(0, 0, 380, 500, 5054);
            AddLabel(18, 12, 1153, DungeonTravelGump.KoreanDungeonName(entry.Name));
            AddLabel(18, 38, 1153, facet + " / " + entry.Category);
            AddLabel(18, 64, 63, "원본 지역 정의 / 운영 서버 미검증");
            AddLabel(18, 92, 1153, entry.Facet == 0 ? "PvP 위험: 펠루카" : "PvP 위험: 지역 규칙 확인 필요");
            AddLabel(18, 118, 1153, "난이도·권장 숙련도: 미확인");
            AddLabel(18, 144, 1153, String.Format("원본 스폰 정의: {0}개 (2D 좌표 참고)", entry.SpawnDefinitions));
            AddLabel(18, 167, 1153, "스폰 객체 후보 / 몬스터 여부 미검증");
            AddLabel(18, 190, 1153, String.IsNullOrEmpty(entry.Objects1) ? "표본 없음 / 스폰 존재 여부 미확인" : entry.Objects1);
            AddLabel(18, 213, 1153, entry.Objects2);
            List<string> samples = CreatureSamples(entry);
            AddLabel(18, 236, 63, "원본 몬스터 표본 / 드랍 보장 없음");
            AddLabel(18, 259, 1153, samples.Count > 0 ? samples[0] : "몬스터 능력치·전리품 미확인");
            if (samples.Count > 1)
                AddLabel(18, 282, 1153, samples[1]);
            AddLabel(18, 305, 1153, "기타 조련·임뷰잉·전리품: 미확인");
            AddLabel(18, 328, 1153, String.IsNullOrEmpty(entry.Champion) ? "챔피언 정의: 이름 일치 항목 없음" : "챔피언: " + entry.Champion);
            AddLabel(18, 351, 1153, "파워스크롤·아티팩트: 지급 조건 미검증");
            AddLabel(18, 374, 1153, "순간이동: 미등록 / 비용 미정");
            AddLabel(18, 397, 1153, "검증 전에는 골드를 차감하지 않습니다.");
            AddButton(18, 445, 4017, 4019, 1, GumpButtonType.Reply, 0);
            AddLabel(52, 445, 1153, "지역 목록");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile == _player && !_player.Deleted && info.ButtonID == 1)
                _player.SendGump(new SourceRegionCatalogGump(_player, _entry.Facet, _offset));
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
            _expiresAt = DateTime.UtcNow.AddSeconds(90);
            if (page == 0)
            {
                _name = DungeonTravel.GetTownName(index);
                _cost = player.Alive ? 2000 : 0;
                _map = Map.Trammel;
            }
            else if (page == 2)
            {
                Point3D target = BeginnerServices.MineEntry;
                _name = "초보자 사냥터 - 헤이븐 광산";
                _cost = 1000;
                _x = target.X; _y = target.Y; _z = target.Z; _map = Map.Trammel;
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
                if (_cost != (_player.Alive ? 2000 : 0))
                {
                    _player.SendMessage(38, "사망 또는 부활로 이동 비용이 변경되었습니다. 다시 선택하세요.");
                    _player.SendGump(new DungeonTravelGump(_player, _page, _offset));
                    return;
                }
                DungeonTravel.TryTravelTown(_player, _index);
                return;
            }
            if (_page == 2)
            {
                Point3D target = BeginnerServices.MineEntry;
                if (_index != 0 || _name != "초보자 사냥터 - 헤이븐 광산" || _cost != 1000
                    || _x != target.X || _y != target.Y || _z != target.Z || _map != Map.Trammel)
                {
                    _player.SendMessage(38, "초보자 사냥터 정보가 변경되었습니다. 다시 선택해 주세요.");
                    _player.SendGump(new DungeonTravelGump(_player, _page, _offset));
                    return;
                }
                DungeonTravel.TryTravelBeginnerHunt(_player);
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
                    || !(DungeonTravel.IsNativeEntrance(name, new Point3D(x, y, z))
                        ? DungeonTravel.TryFindEntranceLanding(targetMap, new Point3D(x, y, z), false, out Point3D ignored)
                        : targetMap.CanFit(new Point3D(x, y, z), 16, true, false)))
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
