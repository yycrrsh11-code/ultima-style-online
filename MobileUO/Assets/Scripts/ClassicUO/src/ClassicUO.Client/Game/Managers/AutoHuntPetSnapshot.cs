using System;

namespace ClassicUO.Game.Managers
{
    internal enum AutoHuntPetOrder
    {
        Attack,
        Follow,
        Stay,
        Guard,
        Stop,
        Retreat
    }

    internal sealed class AutoHuntPetSnapshot
    {
        public AutoHuntPetSnapshot(uint serial, ushort graphic, ushort x, ushort y, sbyte z, byte mapIndex, ushort hits, ushort hitsMax, byte flags, string name)
        {
            Serial = serial;
            Graphic = graphic;
            X = x;
            Y = y;
            Z = z;
            MapIndex = mapIndex;
            Hits = hits;
            HitsMax = hitsMax;
            Flags = flags;
            Name = string.IsNullOrWhiteSpace(name) ? "펫" : name;
        }

        public uint Serial { get; }
        public ushort Graphic { get; }
        public ushort X { get; }
        public ushort Y { get; }
        public sbyte Z { get; }
        public byte MapIndex { get; }
        public ushort Hits { get; }
        public ushort HitsMax { get; }
        public byte Flags { get; }
        public string Name { get; }
        public bool IsDead => (Flags & 0x01) != 0;
        public bool IsPoisoned => (Flags & 0x02) != 0;
        public bool IsCommandable => (Flags & 0x04) != 0;
        public int HealthPercent => HitsMax == 0 ? 100 : Math.Min(100, Hits * 100 / HitsMax);
    }
}
