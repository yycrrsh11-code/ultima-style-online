using System;
using System.Collections.Generic;
using System.Text;
using Server;
using Server.Mobiles;
using Server.Network;

namespace Server.Mobiles
{
    /// <summary>
    /// Read-only, owner-authoritative pet roster used by the MobileUO AutoHunt UI.
    /// Pet orders reuse ServUO's BaseAI order and target validation paths.
    /// </summary>
    public static class AutoHuntPets
    {
        private const int RequestSubcommand = 0x7F01;
        private const int PetOrderRequestSubcommand = 0x7F03;
        private const short ResponseSubcommand = 0x7F02;
        private const short PetOrderResponseSubcommand = 0x7F04;
        private const int MaximumPets = 32;
        private const int MaximumNameBytes = 64;
        private const int QueryRange = 18;
        private static readonly object RateLimitLock = new object();
        private static readonly Dictionary<Serial, DateTime> LastRequests = new Dictionary<Serial, DateTime>();
        private static readonly Dictionary<Serial, OrderStamp> LastPetOrders = new Dictionary<Serial, OrderStamp>();

        public static void Initialize()
        {
            PacketHandlers.RegisterExtended(RequestSubcommand, true, HandleRosterRequest);
            PacketHandlers.RegisterExtended(PetOrderRequestSubcommand, true, HandlePetOrderRequest);
        }

        private static void HandleRosterRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (owner == null || !owner.Alive || owner.Map == null || owner.Map == Map.Internal || !TryPassRateLimit(owner.Serial))
            {
                return;
            }

            List<BaseCreature> ownedPets = new List<BaseCreature>();
            IPooledEnumerable nearby = owner.Map.GetMobilesInRange(owner.Location, QueryRange);
            try
            {
                foreach (Mobile mobile in nearby)
                {
                    BaseCreature pet = mobile as BaseCreature;
                    if (pet == null || pet.Deleted || !pet.Controlled || pet.ControlMaster != owner || !pet.Commandable)
                    {
                        continue;
                    }

                    ownedPets.Add(pet);
                    if (ownedPets.Count >= MaximumPets)
                    {
                        break;
                    }
                }
            }
            finally
            {
                nearby.Free();
            }

            ownedPets.Sort((left, right) => left.GetDistanceToSqrt(owner).CompareTo(right.GetDistanceToSqrt(owner)));
            state.Send(new AutoHuntPetRosterPacket(ownedPets));
        }

        private static bool TryPassRateLimit(Serial serial)
        {
            DateTime now = DateTime.UtcNow;
            lock (RateLimitLock)
            {
                if (LastRequests.TryGetValue(serial, out DateTime last) && now - last < TimeSpan.FromSeconds(2))
                {
                    return false;
                }

                if (LastRequests.Count > 2048)
                {
                    List<Serial> expired = new List<Serial>();
                    foreach (KeyValuePair<Serial, DateTime> pair in LastRequests)
                    {
                        if (now - pair.Value > TimeSpan.FromMinutes(10))
                        {
                            expired.Add(pair.Key);
                        }
                    }

                    foreach (Serial expiredSerial in expired)
                    {
                        LastRequests.Remove(expiredSerial);
                    }
                }

                LastRequests[serial] = now;
                return true;
            }
        }

        private static void HandlePetOrderRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (owner == null || reader == null || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 10)
            {
                return;
            }

            if (reader.ReadByte() != 1)
            {
                return;
            }

            byte order = reader.ReadByte();
            uint petSerial = reader.ReadUInt32();
            uint targetSerial = reader.ReadUInt32();
            bool accepted = TryApplyPetOrder(owner, order, petSerial, targetSerial);
            state.Send(new AutoHuntPetOrderResultPacket(order, petSerial, targetSerial, accepted));
        }

        private static bool TryApplyPetOrder(Mobile owner, byte order, uint petSerial, uint targetSerial)
        {
            if (!owner.Alive || owner.Map == null || owner.Map == Map.Internal || petSerial == 0 || petSerial > Int32.MaxValue)
            {
                return false;
            }

            BaseCreature pet = World.FindMobile(unchecked((int)petSerial)) as BaseCreature;
            if (pet == null || pet.Deleted || !pet.Alive || !pet.Controlled || pet.ControlMaster != owner || !pet.Commandable || pet.Map != owner.Map || !owner.InRange(pet, 14))
            {
                return false;
            }

            if (!TryPassPetOrderRateLimit(pet.Serial, order, targetSerial))
            {
                return false;
            }

            switch (order)
            {
                case 1: // Attack
                    if (pet.IsDeadPet || pet.AIObject == null)
                    {
                        return false;
                    }

                    if (targetSerial == 0)
                    {
                        if (owner.Target != null || !pet.CheckControlChance(owner))
                        {
                            return false;
                        }

                        pet.AIObject.BeginPickTarget(owner, OrderType.Attack);
                        return true;
                    }

                    if (targetSerial > Int32.MaxValue)
                    {
                        return false;
                    }

                    Mobile target = World.FindMobile(unchecked((int)targetSerial));
                    if (target == null || target.Deleted || !target.Alive || target == owner || target is PlayerMobile || (target is BaseCreature targetCreature && targetCreature.Controlled) || target.Map != owner.Map || !owner.InRange(target, QueryRange) || !owner.InLOS(target) || !owner.CanBeHarmful(target, false))
                    {
                        return false;
                    }

                    bool alreadyAttackingTarget = pet.ControlOrder == OrderType.Attack && pet.ControlTarget == target;
                    pet.AIObject.EndPickTarget(owner, target, OrderType.Attack);
                    return alreadyAttackingTarget || (pet.ControlOrder == OrderType.Attack && pet.ControlTarget == target);
                case 2: // Follow
                    if (!pet.CheckControlChance(owner))
                    {
                        return false;
                    }

                    pet.ControlTarget = owner;
                    pet.ControlOrder = OrderType.Follow;
                    return true;
                case 3: // Stay
                    if (!pet.CheckControlChance(owner))
                    {
                        return false;
                    }

                    pet.ControlTarget = null;
                    pet.ControlOrder = OrderType.Stay;
                    return true;
                case 4: // Guard
                    if (!pet.CheckControlChance(owner))
                    {
                        return false;
                    }

                    pet.ControlTarget = null;
                    pet.ControlOrder = OrderType.Guard;
                    return true;
                case 5: // Stop
                    if (!pet.CheckControlChance(owner))
                    {
                        return false;
                    }

                    pet.ControlTarget = null;
                    pet.ControlOrder = OrderType.Stop;
                    return true;
                default:
                    return false;
            }
        }

        private static bool TryPassPetOrderRateLimit(Serial petSerial, byte order, uint targetSerial)
        {
            DateTime now = DateTime.UtcNow;
            lock (RateLimitLock)
            {
                if (LastPetOrders.TryGetValue(petSerial, out OrderStamp last) && last.Order == order && last.Target == targetSerial && now - last.Time < TimeSpan.FromMilliseconds(250))
                {
                    return false;
                }

                LastPetOrders[petSerial] = new OrderStamp(order, targetSerial, now);
                if (LastPetOrders.Count > 2048)
                {
                    List<Serial> expired = new List<Serial>();
                    foreach (KeyValuePair<Serial, OrderStamp> pair in LastPetOrders)
                    {
                        if (now - pair.Value.Time > TimeSpan.FromMinutes(10))
                        {
                            expired.Add(pair.Key);
                        }
                    }

                    foreach (Serial expiredSerial in expired)
                    {
                        LastPetOrders.Remove(expiredSerial);
                    }
                }

                return true;
            }
        }

        private sealed class OrderStamp
        {
            public OrderStamp(byte order, uint target, DateTime time)
            {
                Order = order;
                Target = target;
                Time = time;
            }

            public byte Order { get; }
            public uint Target { get; }
            public DateTime Time { get; }
        }

        private sealed class AutoHuntPetRosterPacket : Packet
        {
            public AutoHuntPetRosterPacket(IList<BaseCreature> pets)
                : base(0xBF)
            {
                List<byte[]> names = new List<byte[]>(pets.Count);
                int length = 8;
                foreach (BaseCreature pet in pets)
                {
                    byte[] encoded = EncodeName(pet.Name);
                    names.Add(encoded);
                    length += 18 + encoded.Length;
                }

                EnsureCapacity(length);
                m_Stream.Write(ResponseSubcommand);
                m_Stream.Write((byte)1); // payload version
                m_Stream.Write((ushort)pets.Count);

                for (int i = 0; i < pets.Count; i++)
                {
                    BaseCreature pet = pets[i];
                    byte flags = 0;
                    if (!pet.Alive)
                    {
                        flags |= 0x01;
                    }

                    if (pet.Poisoned)
                    {
                        flags |= 0x02;
                    }

                    if (pet.Commandable && pet.Controlled)
                    {
                        flags |= 0x04;
                    }

                    m_Stream.Write(pet.Serial);
                    m_Stream.Write((ushort)pet.Body);
                    m_Stream.Write((ushort)pet.X);
                    m_Stream.Write((ushort)pet.Y);
                    m_Stream.Write((sbyte)pet.Z);
                    m_Stream.Write((byte)pet.Map.MapID);
                    m_Stream.Write((ushort)Math.Max(0, Math.Min(ushort.MaxValue, pet.Hits)));
                    m_Stream.Write((ushort)Math.Max(0, Math.Min(ushort.MaxValue, pet.HitsMax)));
                    m_Stream.Write(flags);
                    m_Stream.Write((byte)names[i].Length);
                    m_Stream.Write(names[i], 0, names[i].Length);
                }
            }

            private static byte[] EncodeName(string name)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(name ?? String.Empty);
                int length = Math.Min(bytes.Length, MaximumNameBytes);
                while (length > 0 && length < bytes.Length && (bytes[length] & 0xC0) == 0x80)
                {
                    length--;
                }

                if (length == bytes.Length)
                {
                    return bytes;
                }

                byte[] trimmed = new byte[length];
                Buffer.BlockCopy(bytes, 0, trimmed, 0, length);
                return trimmed;
            }
        }

        private sealed class AutoHuntPetOrderResultPacket : Packet
        {
            public AutoHuntPetOrderResultPacket(byte order, uint petSerial, uint targetSerial, bool accepted)
                : base(0xBF)
            {
                EnsureCapacity(16);
                m_Stream.Write(PetOrderResponseSubcommand);
                m_Stream.Write((byte)1);
                m_Stream.Write(order);
                m_Stream.Write(petSerial);
                m_Stream.Write(targetSerial);
                m_Stream.Write((byte)(accepted ? 1 : 0));
            }
        }
    }
}
