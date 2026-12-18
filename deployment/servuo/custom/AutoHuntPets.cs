using System;
using System.Collections.Generic;
using System.Text;
using Server.Factions;
using Server;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.SkillHandlers;
using Server.Spells.SkillMasteries;
using Server.Targeting;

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
        private const int BardStatusRequestSubcommand = 0x7F05;
        private const int InstrumentSelectRequestSubcommand = 0x7F07;
        private const int AggressorRequestSubcommand = 0x7F09;
        private const int MasteryStatusRequestSubcommand = 0x7F0B;
        private const int SlayerInstrumentRequestSubcommand = 0x7F0D;
        private const int SessionRequestSubcommand = 0x7F0F;
        private const int SessionPetOrderRequestSubcommand = 0x7F11;
        private const int SessionActionRequestSubcommand = 0x7F13;
        private const short ResponseSubcommand = 0x7F02;
        private const short PetOrderResponseSubcommand = 0x7F04;
        private const short BardStatusResponseSubcommand = 0x7F06;
        private const short InstrumentSelectResponseSubcommand = 0x7F08;
        private const short AggressorResponseSubcommand = 0x7F0A;
        private const short MasteryStatusResponseSubcommand = 0x7F0C;
        private const short SlayerInstrumentResponseSubcommand = 0x7F0E;
        private const short SessionResponseSubcommand = 0x7F10;
        private const int MaximumPets = 32;
        private const int MaximumNameBytes = 64;
        private const int QueryRange = 18;
        private static readonly object RateLimitLock = new object();
        private static readonly Dictionary<Serial, DateTime> LastRequests = new Dictionary<Serial, DateTime>();
        private static readonly Dictionary<Serial, OrderStamp> LastPetOrders = new Dictionary<Serial, OrderStamp>();
        private static readonly Dictionary<Serial, OrderWindow> OwnerOrderWindows = new Dictionary<Serial, OrderWindow>();
        private static readonly Dictionary<Serial, DateTime> LastBardStatusRequests = new Dictionary<Serial, DateTime>();
        private static readonly Dictionary<Serial, DateTime> LastInstrumentRequests = new Dictionary<Serial, DateTime>();
        private static readonly Dictionary<Serial, DateTime> LastAggressorRequests = new Dictionary<Serial, DateTime>();
        private static readonly Dictionary<Serial, DateTime> LastMasteryStatusRequests = new Dictionary<Serial, DateTime>();
        private static readonly Dictionary<Serial, DateTime> LastSlayerInstrumentRequests = new Dictionary<Serial, DateTime>();
        private static readonly Dictionary<Serial, AutoHuntSession> Sessions = new Dictionary<Serial, AutoHuntSession>();
        private static readonly Dictionary<Serial, DateTime> LastSessionRequests = new Dictionary<Serial, DateTime>();
        private static readonly Dictionary<Serial, SessionActionWindow> LastSessionActions = new Dictionary<Serial, SessionActionWindow>();

        public static void Initialize()
        {
            PacketHandlers.RegisterExtended(RequestSubcommand, true, HandleRosterRequest);
            PacketHandlers.RegisterExtended(PetOrderRequestSubcommand, true, HandlePetOrderRequest);
            PacketHandlers.RegisterExtended(BardStatusRequestSubcommand, true, HandleBardStatusRequest);
            PacketHandlers.RegisterExtended(InstrumentSelectRequestSubcommand, true, HandleInstrumentSelectRequest);
            PacketHandlers.RegisterExtended(AggressorRequestSubcommand, true, HandleAggressorRequest);
            PacketHandlers.RegisterExtended(MasteryStatusRequestSubcommand, true, HandleMasteryStatusRequest);
            PacketHandlers.RegisterExtended(SlayerInstrumentRequestSubcommand, true, HandleSlayerInstrumentRequest);
            PacketHandlers.RegisterExtended(SessionRequestSubcommand, true, HandleSessionRequest);
            PacketHandlers.RegisterExtended(SessionPetOrderRequestSubcommand, true, HandleSessionPetOrderRequest);
            PacketHandlers.RegisterExtended(SessionActionRequestSubcommand, true, HandleSessionActionRequest);
            EventSink.Disconnected += OnDisconnected;
            Server.Commands.CommandSystem.Register("RecoverCorpse", AccessLevel.Player, RecoverOwnCorpse);
            Timer.DelayCall(TimeSpan.FromMilliseconds(750), TimeSpan.FromMilliseconds(750), TickGoldLoot);
            Timer.DelayCall(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TickPetAssist);
        }

        private static void OnDisconnected(DisconnectedEventArgs args)
        {
            Mobile owner = args == null ? null : args.Mobile;
            if (owner == null)
            {
                return;
            }

            AutoLootRetryAt.Remove(owner.Serial);
            LastAutoRecoveredCorpse.Remove(owner.Serial);
            lock (RateLimitLock)
            {
                LastRequests.Remove(owner.Serial);
                OwnerOrderWindows.Remove(owner.Serial);
                LastBardStatusRequests.Remove(owner.Serial);
                LastInstrumentRequests.Remove(owner.Serial);
                LastAggressorRequests.Remove(owner.Serial);
                LastMasteryStatusRequests.Remove(owner.Serial);
                LastSlayerInstrumentRequests.Remove(owner.Serial);
                Sessions.Remove(owner.Serial);
                LastSessionRequests.Remove(owner.Serial);
                LastSessionActions.Remove(owner.Serial);
                List<Serial> expired = new List<Serial>();
                foreach (KeyValuePair<Serial, OrderStamp> pair in LastPetOrders)
                {
                    if (pair.Value.Owner == owner.Serial)
                    {
                        expired.Add(pair.Key);
                    }
                }

                foreach (Serial serial in expired)
                {
                    LastPetOrders.Remove(serial);
                }
            }
        }

        private static bool ActiveOwner(NetState state, Mobile owner)
        {
            return state != null && state.Running && !state.IsDisposing &&
                owner != null && !owner.Deleted && owner.NetState == state &&
                !World.Saving && !World.Loading && !Core.Closing;
        }

        private static void HandleRosterRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (!ActiveOwner(state, owner)) return;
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
            if (!ActiveOwner(state, owner)) return;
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

        private static void HandleSessionRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (!ActiveOwner(state, owner)) return;
            if (owner == null || reader == null || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 7 || reader.ReadByte() != 2) return;
            byte operation = reader.ReadByte();
            byte radius = reader.ReadByte();
            uint suppliedToken = reader.ReadUInt32();
            bool accepted = false;
            uint responseToken = 0;
            DateTime now = DateTime.UtcNow;
            if (operation != 3 && !TryPassTimedRequest(LastSessionRequests, owner.Serial, TimeSpan.FromMilliseconds(500)))
            {
                state.Send(new AutoHuntSessionResultPacket(operation, false, 0));
                return;
            }

            lock (RateLimitLock)
            {
                if ((operation == 1 || operation == 5) && owner.Alive && owner.Map != null && owner.Map != Map.Internal && radius >= 5 && radius <= 18)
                {
                    uint token = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0);
                    if (token == 0) token = 1;
                    Sessions[owner.Serial] = new AutoHuntSession(token, owner.Map, owner.Location, radius, now.AddSeconds(15), operation == 5);
                    accepted = true;
                    responseToken = token;
                }
                else if (operation == 2)
                {
                    if (Sessions.TryGetValue(owner.Serial, out AutoHuntSession sessionForHeartbeat)
                        && sessionForHeartbeat.Token == suppliedToken && sessionForHeartbeat.ExpiresAt > now
                        && owner.Alive && owner.Map == sessionForHeartbeat.Map && owner.InRange(sessionForHeartbeat.Center, sessionForHeartbeat.Radius))
                    {
                        sessionForHeartbeat.ExpiresAt = now.AddSeconds(15);
                        accepted = true;
                        responseToken = sessionForHeartbeat.Token;
                    }
                    else if (sessionForHeartbeat != null && sessionForHeartbeat.Token == suppliedToken)
                        Sessions.Remove(owner.Serial);
                }
                else if (operation == 3)
                {
                    if (Sessions.TryGetValue(owner.Serial, out AutoHuntSession sessionForStop)
                        && (suppliedToken == 0 || sessionForStop.Token == suppliedToken)) Sessions.Remove(owner.Serial);
                    accepted = true;
                }
            }
            state.Send(new AutoHuntSessionResultPacket(operation, accepted, responseToken));
        }

        private static void HandleSessionPetOrderRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (!ActiveOwner(state, owner)) return;
            if (owner == null || reader == null || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 14 || reader.ReadByte() != 1) return;
            uint token = reader.ReadUInt32();
            byte order = reader.ReadByte();
            uint petSerial = reader.ReadUInt32();
            uint targetSerial = reader.ReadUInt32();
            bool accepted = IsSessionValidForOrder(owner, token, petSerial, targetSerial)
                && TryApplyPetOrder(owner, order, petSerial, targetSerial);
            state.Send(new AutoHuntPetOrderResultPacket(order, petSerial, targetSerial, accepted));
        }

        private static bool IsSessionValidForOrder(Mobile owner, uint token, uint petSerial, uint targetSerial)
        {
            if (owner == null || !owner.Alive || owner.Map == null || owner.Map == Map.Internal || token == 0) return false;
            lock (RateLimitLock)
            {
                if (!Sessions.TryGetValue(owner.Serial, out AutoHuntSession session)) return false;
                if (session.Token != token) return false;
                if (session.ExpiresAt <= DateTime.UtcNow || session.Map != owner.Map || !owner.InRange(session.Center, session.Radius))
                {
                    Sessions.Remove(owner.Serial);
                    return false;
                }
                if (petSerial == 0 || petSerial > Int32.MaxValue) return false;
                BaseCreature pet = World.FindMobile(unchecked((int)petSerial)) as BaseCreature;
                if (pet == null || pet.Map != session.Map || !pet.InRange(session.Center, session.Radius)) return false;
                if (targetSerial != 0)
                {
                    if (targetSerial > Int32.MaxValue) return false;
                    Mobile target = World.FindMobile(unchecked((int)targetSerial));
                    if (target == null || target.Map != session.Map || !target.InRange(session.Center, session.Radius)) return false;
                }
                return true;
            }
        }


        // Version 2 action envelope. Only automatic actions use this path; normal
        // player packets retain the original ServUO handlers. Do not forward arbitrary opcodes.
        private static void HandleSessionActionRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (owner == null || owner.NetState != state || !state.Running || state.IsDisposing || World.Saving || World.Loading || Core.Closing ||
                reader == null || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 6 || reader.ReadByte() != 2)
                return;
            uint token = reader.ReadUInt32();
            int count = reader.ReadByte();
            bool accepted = false;
            try
            {
                if (count < 1 || count > 2 || !TryGetActionSession(owner, token, out AutoHuntSession session))
                    return;
                var packets = new List<byte[]>(count);
                for (int i = 0; i < count; i++)
                {
                    if (reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 1) return;
                    int length = reader.ReadByte();
                    if (length < 5 || length > 64 || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < length) return;
                    var data = new byte[length];
                    for (int j = 0; j < length; j++) data[j] = reader.ReadByte();
                    packets.Add(data);
                }
                if (reader.Seek(0, System.IO.SeekOrigin.Current) != reader.Size ||
                    !TryPassSessionActionRate(owner.Serial)) return;
                if (count == 2)
                    accepted = TrySessionLoot(state, owner, session, packets[0], packets[1]);
                else
                    accepted = TrySessionNativeAction(state, owner, session, packets[0]);
            }
            catch (Exception ex)
            {
                Console.WriteLine("AutoHunt action rejected: {0}", ex.GetType().Name);
            }
            finally
            {
                // Acknowledgment describes admission, not damage, spell success or loot received.
                state.Send(new AutoHuntSessionResultPacket(4, accepted, token));
            }
        }

        private sealed class SessionActionWindow
        {
            internal DateTime Start;
            internal int Count;
        }

        private static bool TryPassSessionActionRate(Serial owner)
        {
            DateTime now = DateTime.UtcNow;
            lock (RateLimitLock)
            {
                if (!LastSessionActions.TryGetValue(owner, out SessionActionWindow window))
                {
                    window = new SessionActionWindow { Start = now };
                    LastSessionActions[owner] = window;
                }
                if (now - window.Start >= TimeSpan.FromSeconds(1))
                {
                    window.Start = now;
                    window.Count = 0;
                }
                // Allow a short burst of different actions during the same client tick.
                if (window.Count >= 12) return false;
                window.Count++;
                return true;
            }
        }

        private static bool TryGetActionSession(Mobile owner, uint token, out AutoHuntSession session)
        {
            session = null;
            if (owner.Deleted || !owner.Alive || owner.Map == null || owner.Map == Map.Internal || token == 0) return false;
            lock (RateLimitLock)
            {
                if (!Sessions.TryGetValue(owner.Serial, out session) || session.Token != token) return false;
                if (session.ExpiresAt <= DateTime.UtcNow || session.Map != owner.Map || !owner.InRange(session.Center, session.Radius))
                {
                    Sessions.Remove(owner.Serial);
                    return false;
                }
                return true;
            }
        }

        private static uint UInt32At(byte[] b, int i)
        {
            return ((uint)b[i] << 24) | ((uint)b[i + 1] << 16) | ((uint)b[i + 2] << 8) | b[i + 3];
        }

        private static int UInt16At(byte[] b, int i)
        {
            return (b[i] << 8) | b[i + 1];
        }

        private static bool IsSessionMobile(Mobile owner, AutoHuntSession session, Mobile target, bool harmful)
        {
            if (target == null || target.Deleted || target.Map != session.Map || !target.InRange(session.Center, session.Radius) ||
                !owner.InRange(target, QueryRange) || !owner.CanSee(target) || !owner.InLOS(target)) return false;
            if (harmful) return IsSafeAttackTarget(owner, target, null);
            BaseCreature pet = target as BaseCreature;
            return target == owner || (pet != null && pet.Controlled && pet.ControlMaster == owner)
                || IsSafeAttackTarget(owner, target, null);
        }

        private static bool IsSessionCorpse(Mobile owner, AutoHuntSession session, Corpse corpse)
        {
            return corpse != null && !corpse.Deleted && corpse.Map == session.Map
                && Utility.InRange(corpse.GetWorldLocation(), session.Center, session.Radius)
                && owner.InRange(corpse.GetWorldLocation(), 2) && owner.CanSee(corpse) && owner.InLOS(corpse);
        }

        private static bool IsSessionItem(Mobile owner, AutoHuntSession session, Item item)
        {
            return item != null && !item.Deleted && ((owner.Backpack != null && item.IsChildOf(owner.Backpack))
                || IsSessionCorpse(owner, session, item as Corpse));
        }

        private static bool TrySessionNativeAction(NetState state, Mobile owner, AutoHuntSession session, byte[] b)
        {
            switch (b[0])
            {
                case 0x05: // Attack: never attack other players or pets through automation.
                    if (owner is PlayerMobile hunter && (StopIfNeeded(state, hunter, session) ||
                        AutoDiscordance.HasPendingPetCare(hunter) || BandageContext.GetContext(hunter) != null)) return false;
                    if (b.Length != 5 || !IsSessionMobile(owner, session, World.FindMobile(unchecked((int)UInt32At(b, 1))), true)) return false;
                    break;
                case 0x06: // Double click: owned tool/bandage or nearby corpse.
                    if (b.Length != 5 || !IsSessionItem(owner, session, World.FindItem(unchecked((int)UInt32At(b, 1))))) return false;
                    break;
                case 0x6C: // Object targeting only; native cursor remains authoritative.
                    if (b.Length != 19 || b[1] != 0 || owner.Target == null ||
                        (uint)owner.Target.TargetID != UInt32At(b, 2)) return false;
                    uint serial = UInt32At(b, 7);
                    if (serial == 0 || serial > Int32.MaxValue) return false;
                    Mobile target = World.FindMobile(unchecked((int)serial));
                    if (target != null)
                    {
                        if (!IsSessionMobile(owner, session, target, owner.Target.Flags == TargetFlags.Harmful)) return false;
                        if (owner.Target is Discordance.DiscordanceTarget && target is BaseCreature bardTarget &&
                            (Discordance.UnderEffects(bardTarget) || Discordance.UnderPVPEffects(bardTarget)))
                        {
                            Target.Cancel(owner);
                            owner.SendLocalizedMessage(1049540);
                            return true;
                        }
                        if (owner.Target.Flags == TargetFlags.Beneficial && target != owner &&
                            !(target is BaseCreature beneficialPet && beneficialPet.Controlled && beneficialPet.ControlMaster == owner)) return false;
                    }
                    else if (owner.Target.Flags == TargetFlags.Harmful || !IsSessionItem(owner, session, World.FindItem(unchecked((int)serial)))) return false;
                    break;
                case 0x12: // Legacy cast / use skill only, no arbitrary text commands.
                    if (b.Length < 5 || UInt16At(b, 1) != b.Length || (b[3] != 0x24 && b[3] != 0x56)) return false;
                    for (int i = 4; i < b.Length; i++)
                        if (b[i] != 0 && b[i] != 32 && (b[i] < 48 || b[i] > 57)) return false;
                    break;
                case 0xBF:
                    if (UInt16At(b, 1) != b.Length) return false;
                    int sub = UInt16At(b, 3);
                    if (!((sub == 0x1C && b.Length == 9 && UInt16At(b, 5) == 2) ||
                        ((sub == 0x09 || sub == 0x0A) && b.Length == 5))) return false;
                    break;
                case 0xD7: // AOS weapon special move only.
                    if (b.Length != 15 || UInt16At(b, 1) != b.Length || UInt32At(b, 3) != (uint)(int)owner.Serial ||
                        UInt16At(b, 7) != 0x19 || UInt32At(b, 9) != 0 || b[14] != 0x0A) return false;
                    break;
                default: return false;
            }
            return DispatchSessionNative(state, b);
        }


        // Server-side pickup; native loot rights and backpack restrictions still apply.
        // Match maximum configured combat range; only legitimate corpse loot.
        private const int AutoGoldRange = 10;
        private const int AutoItemRange = 10;
        private static readonly Dictionary<Serial, DateTime> AutoLootRetryAt = new Dictionary<Serial, DateTime>();
        private static readonly Dictionary<Serial, Serial> LastAutoRecoveredCorpse = new Dictionary<Serial, Serial>();

        private static bool HasMonsterLootRights(Mobile owner, Corpse corpse)
        {
            if (corpse == null || corpse.Deleted || corpse.IsCriminalAction(owner)) return false;
            BaseCreature creature = corpse.Owner as BaseCreature;
            if (creature == null || creature.Controlled || creature.Summoned || corpse.Aggressors == null)
                return false;
            if (corpse.Aggressors.Contains(owner)) return true;
            var party = Server.Engines.PartySystem.Party.Get(owner);
            if (party != null)
                foreach (Mobile participant in corpse.Aggressors)
                    if (participant != null && party.Contains(participant)) return true;
            return false;
        }

        private static bool CanReachLoot(Mobile owner, Corpse corpse, int range = 2)
        {
            return owner.Alive && owner.Map != null && owner.Map != Map.Internal &&
                corpse != null && !corpse.Deleted && corpse.Map == owner.Map &&
                owner.InRange(corpse.GetWorldLocation(), range) &&
                owner.CanSee(corpse) && owner.InLOS(corpse);
        }

        private static void RecoverOwnCorpse(Server.Commands.CommandEventArgs e)
        {
            Mobile owner = e.Mobile;
            if (!(owner is PlayerMobile) || owner.NetState == null || !owner.NetState.Running ||
                owner.NetState.IsDisposing || !owner.Alive || World.Saving || World.Loading || Core.Closing ||
                owner.Map == null || owner.Map == Map.Internal || owner.Backpack == null ||
                owner.Holding != null || owner.HasTrade)
            {
                owner.SendMessage("부활한 뒤 가방을 비우고 시체 근처에서 다시 시도하세요.");
                return;
            }
            Corpse chosen = null;
            IPooledEnumerable nearby = owner.Map.GetItemsInRange(owner.Location, 2);
            try
            {
                foreach (Item item in nearby)
                {
                    Corpse corpse = item as Corpse;
                    if (corpse == null || corpse.Owner != owner || !CanReachLoot(owner, corpse)) continue;
                    if (chosen == null || corpse == owner.Corpse)
                        chosen = corpse;
                    if (chosen == owner.Corpse) break;
                }
            }
            finally { nearby.Free(); }
            if (chosen == null)
            {
                owner.SendMessage("2칸 이내에 회수할 자신의 시체가 없습니다.");
                return;
            }
            // Native self-loot restores equipment and observes backpack capacity.
            // No teleport, resurrection, insurance or corpse-decay changes.
            chosen.OnDoubleClick(owner);
        }

        private static void TickGoldLoot()
        {
            if (World.Saving || World.Loading || Core.Closing) return;
            // Snapshot connected clients only; never scan every offline character.
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (NetState state in NetState.Instances)
            {
                PlayerMobile owner = state.Mobile as PlayerMobile;
                if (!state.Running || state.IsDisposing || owner == null || owner.Deleted || owner.NetState != state) continue;
                if (!owner.Alive)
                {
                    LastAutoRecoveredCorpse.Remove(owner.Serial);
                    continue;
                }
                if (owner.Hidden || owner.Map == null || owner.Map == Map.Internal ||
                    owner.Backpack == null || owner.Holding != null || owner.HasTrade ||
                    owner.Spell != null || owner.Target != null) continue;
                if (AutoLootRetryAt.TryGetValue(owner.Serial, out DateTime retryAt) && DateTime.UtcNow < retryAt) continue;
                try
                {
                    if (TryAutoRecoverCorpse(owner)) continue;
                    if (Core.TickCount - owner.NextActionTime >= 0)
                        TryCollectGold(owner);
                    AutoLootRetryAt.Remove(owner.Serial);
                }
                catch (Exception ex)
                {
                    AutoLootRetryAt[owner.Serial] = DateTime.UtcNow.AddSeconds(30);
                    Console.WriteLine("AutoLoot: retry in 30s for {0}: {1}", owner.Serial, ex);
                }
            }
            if (watch.ElapsedMilliseconds >= 100 && Core.TickCount >= _nextLootSlowLog)
            {
                _nextLootSlowLog = Core.TickCount + 60000;
                Console.WriteLine("AutoLootPerf: sweep took {0} ms.", watch.ElapsedMilliseconds);
            }
        }

        internal static bool Hunting(PlayerMobile owner)
        {
            lock (RateLimitLock)
                return Sessions.TryGetValue(owner.Serial, out var hunt) && hunt.ExpiresAt > DateTime.UtcNow &&
                    owner.Alive && owner.Map == hunt.Map && owner.InRange(hunt.Center, hunt.Radius);
        }

        private static bool OutOfAmmo(PlayerMobile owner)
        {
            if (!(owner.Weapon is BaseRanged bow) || bow.AmmoType == null) return false;
            var quiver = owner.FindItemOnLayer(Layer.Cloak) as BaseQuiver;
            return (quiver == null || quiver.GetAmount(bow.AmmoType) == 0) &&
                (owner.Backpack == null || owner.Backpack.GetAmount(bow.AmmoType) == 0);
        }

        private static bool StopIfNeeded(NetState state, PlayerMobile owner, AutoHuntSession session)
        {
            bool retreat = AutoDiscordance.ShouldReturn(owner);
            if (!retreat && !OutOfAmmo(owner)) return false;
            lock (RateLimitLock)
            {
                if (!Sessions.TryGetValue(owner.Serial, out var active) || active != session) return true;
                Sessions.Remove(owner.Serial);
            }
            state.Send(new AutoHuntSessionResultPacket(3, true, 0));
            owner.Combatant = null;
            owner.Warmode = false;
            if (!retreat)
            {
                owner.SendMessage("자동사냥 중지: 가방과 화살통에 맞는 화살 또는 볼트가 없습니다.");
                return true;
            }
            owner.SendMessage("체력 30% 이하: 자동사냥 중지, 브리튼 귀환 시도");
            var map = owner.Map;
            var location = owner.Location;
            Server.Custom.DungeonTravel.TryTravelTown(owner, 0);
            if (owner.Map == map && owner.Location == location)
                owner.SendMessage("귀환 실패: 자동사냥은 중지된 상태입니다.");
            return true;
        }

        private static bool NextEnemy(PlayerMobile owner, BaseCreature enemy, AutoHuntSession session)
        {
            return !enemy.IsDeadPet && !enemy.Blessed && !enemy.Summoned && !enemy.IsStabled &&
                enemy.GetMaster() == null && (enemy.Combatant == owner ||
                    (enemy.Karma < 0 && enemy.IsEnemy(owner) && enemy.FightMode != FightMode.None)) &&
                IsSessionMobile(owner, session, enemy, true);
        }

        // Reuse native attack packets. Only an active hunt can move or acquire a new enemy.
        private static void TickPetAssist()
        {
            if (World.Saving || World.Loading || Core.Closing) return;
            foreach (NetState state in NetState.Instances)
            {
                PlayerMobile owner = state.Mobile as PlayerMobile;
                if (!ActiveOwner(state, owner) || owner == null || !owner.Alive ||
                    owner.Map == null || owner.Map == Map.Internal) continue;
                try
                {
                    AutoHuntSession hunt;
                    lock (RateLimitLock) Sessions.TryGetValue(owner.Serial, out hunt);
                    if (hunt != null && TryGetActionSession(owner, hunt.Token, out var active) &&
                        StopIfNeeded(state, owner, active)) continue;
                    if (!owner.Warmode || owner.Hidden || owner.Frozen || owner.Paralyzed ||
                        owner.Spell != null || owner.Target != null || owner.Holding != null || owner.HasTrade ||
                        owner.Backpack == null || !(owner.Weapon is BaseWeapon weapon)) continue;
                    AssistPetTarget(state, owner, weapon);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("PetAssist: {0}: {1}", owner.Serial, ex.GetType().Name);
                }
            }
        }

        private static void AssistPetTarget(NetState state, PlayerMobile owner, BaseWeapon weapon)
        {
            // Do not interfere with a manual PvP fight or a non-monster combatant.
            Mobile current = owner.Combatant as Mobile;
            if (current != null && !current.Deleted && current.Alive && !(current is BaseCreature)) return;
            if (current is BaseCreature currentCreature && !currentCreature.Deleted && currentCreature.Alive &&
                !IsSafeAttackTarget(owner, currentCreature, null)) return;

            AutoHuntSession session;
            lock (RateLimitLock) Sessions.TryGetValue(owner.Serial, out session);
            if (session != null && (session.ExpiresAt <= DateTime.UtcNow ||
                session.Map != owner.Map || !owner.InRange(session.Center, session.Radius))) return;

            if (session != null && AutoDiscordance.ApproachPet(owner, session.Center, session.Radius)) return;
            if (BandageContext.GetContext(owner) != null || OutOfAmmo(owner)) return;
            bool vacant = current == null || current.Deleted || !current.Alive;
            BaseCreature chosen = null, fallback = null;
            IPooledEnumerable nearby = owner.Map.GetMobilesInRange(owner.Location, 14);
            try
            {
                foreach (Mobile mobile in nearby)
                {
                    if (session != null && vacant && mobile is BaseCreature enemy &&
                        owner.InRange(enemy, weapon.MaxRange) && NextEnemy(owner, enemy, session) &&
                        (fallback == null || owner.GetDistanceToSqrt(enemy) < owner.GetDistanceToSqrt(fallback)))
                        fallback = enemy;
                    if (!(mobile is BaseCreature pet) || pet.Deleted || !pet.Alive ||
                        !pet.Controlled || pet.ControlMaster != owner || pet.IsDeadPet ||
                        pet.IsStabled || pet.Map != owner.Map ||
                        pet.ControlOrder == OrderType.Stop || pet.ControlOrder == OrderType.Stay ||
                        pet.ControlOrder == OrderType.Follow ||
                        !(pet.Combatant is BaseCreature target) || target.IsDeadPet ||
                        target.IsInvulnerable || target.Blessed ||
                        !IsSafeAttackTarget(owner, target, pet) ||
                        !owner.InRange(target, weapon.MaxRange)) continue;
                    if (session != null && (!pet.InRange(session.Center, session.Radius) ||
                        !target.InRange(session.Center, session.Radius))) continue;
                    // Keep a shared target stable rather than switching between multiple pets.
                    if (target == current) return;
                    if (chosen == null || owner.GetDistanceToSqrt(target) < owner.GetDistanceToSqrt(chosen))
                        chosen = target;
                }
            }
            finally { nearby.Free(); }
            if (chosen == null) chosen = fallback;
            if (chosen == null || AutoDiscordance.HasPendingPetCare(owner)) return;
            if (!ActiveOwner(state, owner) || !owner.Warmode ||
                !IsSafeAttackTarget(owner, chosen, null) ||
                !owner.InRange(chosen, weapon.MaxRange)) return;

            uint serial = unchecked((uint)(int)chosen.Serial);
            DispatchSessionNative(state, new byte[] { 0x05, (byte)(serial >> 24),
                (byte)(serial >> 16), (byte)(serial >> 8), (byte)serial });
        }

        private static long _nextLootSlowLog;

        private static bool TryAutoRecoverCorpse(PlayerMobile owner)
        {
            // Only the most recent death corpse is automatically recovered.
            // Manual double-click or RecoverCorpse can still recover older corpses.
            Corpse corpse = owner.Corpse as Corpse;
            if (corpse == null || corpse.Owner != owner || !CanReachLoot(owner, corpse))
            {
                LastAutoRecoveredCorpse.Remove(owner.Serial);
                return false;
            }

            // One attempt per approach, avoiding repeated container windows or
            // repeated attempts when the backpack is full.
            if (LastAutoRecoveredCorpse.TryGetValue(owner.Serial, out Serial previous) &&
                previous == corpse.Serial) return false;

            bool hasBelongings = false;
            foreach (Item item in corpse.Items)
            {
                if (!item.Deleted && item.Movable && item.Layer != Layer.Hair &&
                    item.Layer != Layer.FacialHair)
                {
                    hasBelongings = true;
                    break;
                }
            }
            if (!hasBelongings) return false;

            LastAutoRecoveredCorpse[owner.Serial] = corpse.Serial;
            // Native double-click restores equipment, observes capacity and
            // removes the corpse waypoint. Never resurrect or teleport a player.
            corpse.OnDoubleClick(owner);
            return true;
        }

        // Skip ordinary equipment only; keep gold, reagents, scrolls, resources and rare items.
        // Inspect native item properties rather than localized item names or hues.
        internal static bool AllowAutoLoot(Item item)
        {
            if (item is BaseWeapon weapon)
                return weapon.ArtifactRarity > 0 || weapon.IsSetItem || weapon.IsImbued ||
                    !weapon.Attributes.IsEmpty || !weapon.WeaponAttributes.IsEmpty ||
                    !weapon.SkillBonuses.IsEmpty || !weapon.AbsorptionAttributes.IsEmpty ||
                    (int)weapon.Slayer != 0 || (int)weapon.Slayer2 != 0 || (int)weapon.Slayer3 != 0 ||
                    (int)weapon.DamageLevel != 0 || (int)weapon.AccuracyLevel != 0 ||
                    (int)weapon.DurabilityLevel != 0;
            if (item is BaseArmor armor)
                return armor.ArtifactRarity > 0 || armor.IsImbued ||
                    !armor.Attributes.IsEmpty || !armor.ArmorAttributes.IsEmpty ||
                    !armor.WeaponAttributes.IsEmpty || !armor.SkillBonuses.IsEmpty ||
                    !armor.AbsorptionAttributes.IsEmpty || (int)armor.ProtectionLevel != 0 ||
                    (int)armor.Durability != 0 || armor.PhysicalBonus != 0 || armor.FireBonus != 0 ||
                    armor.ColdBonus != 0 || armor.PoisonBonus != 0 || armor.EnergyBonus != 0;
            if (item is BaseJewel jewel)
                return jewel.ArtifactRarity > 0 || !jewel.Attributes.IsEmpty ||
                    !jewel.SkillBonuses.IsEmpty || !jewel.Resistances.IsEmpty ||
                    !jewel.AbsorptionAttributes.IsEmpty;
            if (item is BaseClothing clothing)
                return clothing.ArtifactRarity > 0 || !clothing.Attributes.IsEmpty ||
                    !clothing.SkillBonuses.IsEmpty || !clothing.Resistances.IsEmpty ||
                    !clothing.WeaponAttributes.IsEmpty;
            return true;
        }

        private static void TryCollectGold(Mobile owner)
        {
            // Keep the actual backpack and carry limits, not an artificial 90% cutoff.
            if (owner.Backpack == null || owner.TotalWeight >= owner.MaxWeight) return;
            Item candidate = null;
            IPooledEnumerable nearby = owner.Map.GetItemsInRange(owner.Location, AutoGoldRange);
            try
            {
                foreach (Item item in nearby)
                {
                    Corpse corpse = item as Corpse;
                    if (corpse == null || corpse.Deleted || corpse.Items.Count == 0 ||
                        !HasMonsterLootRights(owner, corpse) || !CanReachLoot(owner, corpse, AutoGoldRange)) continue;
                    bool near = owner.InRange(corpse.GetWorldLocation(), AutoItemRange);
                    foreach (Item content in corpse.Items)
                    {
                        if (content == null || content.Deleted || !content.Movable || content.Nontransferable ||
                            content.QuestItem || content.Insured || content.BlessedFor != null ||
                            content.IsLockedDown || content.IsSecure) continue;
                        bool gold = content is Gold;
                        if (!gold && (!near || !AllowAutoLoot(content))) continue;
                        if (owner.TotalWeight + content.TotalWeight + content.PileWeight > owner.MaxWeight) continue;
                        if (!owner.CanSee(content) || !owner.InLOS(content) ||
                            !corpse.IsChildVisibleTo(owner, content) || !corpse.CanLoot(owner, content) ||
                            !owner.Backpack.CheckHold(owner, content, false, true)) continue;
                        if (gold)
                        {
                            candidate = content;
                            break;
                        }
                        if (candidate == null) candidate = content;
                    }
                    if (candidate is Gold) break;
                }
            }
            finally { nearby.Free(); }
            if (candidate == null || candidate.Deleted || owner.Holding != null) return;
            Corpse source = candidate.Parent as Corpse;
            bool isGold = candidate is Gold;
            if (!CanReachLoot(owner, source, isGold ? AutoGoldRange : AutoItemRange) ||
                !HasMonsterLootRights(owner, source) || !source.CanLoot(owner, candidate) || !AllowAutoLoot(candidate)) return;
            // Only server-owned corpse pickup receives the scoped range extension.
            // Native loot, visibility, transfer and backpack checks remain intact.
            try
            {
                bool rejected;
                LRReason reason;
                owner.LiftNearbyAutoLootItem(candidate, candidate.Amount, out rejected, out reason);
                if (!rejected && owner.Holding == candidate)
                {
                    int before = owner.Backpack.GetAmount(typeof(Gold));
                    bool gear = Server.Custom.Convenience.Gear(candidate) || candidate is BaseClothing;
                    owner.Drop(owner.Backpack, new Point3D(-1, -1, 0));
                    if (owner is PlayerMobile player)
                        Server.Custom.Convenience.RecordLoot(player, (long)owner.Backpack.GetAmount(typeof(Gold)) - before,
                            gear && !candidate.Deleted && candidate.IsChildOf(owner.Backpack));
                }
            }
            finally { ReleaseBatchHolding(owner); }
        }

        private static void ReleaseBatchHolding(Mobile owner)
        {
            Item held = owner.Holding;
            if (held == null) return;
            bool shouldBounce = !held.Deleted && held.HeldBy == owner && held.Map == Map.Internal;
            owner.Holding = null;
            if (shouldBounce)
            {
                held.Bounce(owner);
                held.ClearBounce();
            }
        }

        private static bool TrySessionLoot(NetState state, Mobile owner, AutoHuntSession session, byte[] lift, byte[] drop)
        {
            // Lift+drop are admitted as one batch; the existing Lift/Drop handlers
            // still enforce loot rights, amount, weight, ownership and container checks.
            if (lift.Length != 7 || lift[0] != 0x07 || drop.Length != 15 || drop[0] != 0x08 ||
                owner.Holding != null || owner.Backpack == null || UInt32At(lift, 1) != UInt32At(drop, 1) ||
                UInt32At(drop, 11) != (uint)(int)owner.Backpack.Serial ||
                UInt16At(drop, 5) != 0xFFFF || UInt16At(drop, 7) != 0xFFFF) return false;
            Item item = World.FindItem(unchecked((int)UInt32At(lift, 1)));
            if (item == null || item.Deleted || UInt16At(lift, 5) == 0 || UInt16At(lift, 5) > item.Amount ||
                !IsSessionCorpse(owner, session, item.Parent as Corpse)) return false;
            Corpse source = (Corpse)item.Parent;
            if ((source.Owner != owner && (!HasMonsterLootRights(owner, source) || !AllowAutoLoot(item))) ||
                !source.CanLoot(owner, item) || !source.IsChildVisibleTo(owner, item) ||
                !owner.CanSee(item) || !item.Movable) return false;
            try
            {
                if (!DispatchSessionNative(state, lift) || owner.Holding != item) return false;
                int before = owner.Backpack.GetAmount(typeof(Gold));
                bool gear = Server.Custom.Convenience.Gear(item);
                bool result = DispatchSessionNative(state, drop);
                if (result && source.Owner != owner && owner is PlayerMobile player)
                    Server.Custom.Convenience.RecordLoot(player, (long)owner.Backpack.GetAmount(typeof(Gold)) - before,
                        gear && !item.Deleted && item.IsChildOf(owner.Backpack));
                return result;
            }
            finally
            {
                // Holding was null at entry; any newly held item belongs to this batch.
                ReleaseBatchHolding(owner);
            }
        }

        private static bool DispatchSessionNative(NetState state, byte[] data)
        {
            PacketHandler handler = state.GetHandler(data[0]);
            if (handler == null || handler.OnReceive == null ||
                (handler.Length > 0 && handler.Length != data.Length)) return false;
            if (handler.ThrottleCallback != null && !handler.ThrottleCallback(data[0], state, out bool drop)) return false;
            // Automated client session requests must not toggle the manual skill shortcut.
            bool previous = AutoDiscordance.InNativeSessionDispatch;
            AutoDiscordance.InNativeSessionDispatch = true;
            try { handler.OnReceive(state, new PacketReader(data, data.Length, handler.Length > 0)); }
            finally { AutoDiscordance.InNativeSessionDispatch = previous; }
            return true;
        }

        private static void HandleBardStatusRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (!ActiveOwner(state, owner)) return;
            if (owner == null || reader == null || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 5 || reader.ReadByte() != 1)
            {
                return;
            }

            uint targetSerial = reader.ReadUInt32();
            Mobile target = targetSerial == 0 || targetSerial > Int32.MaxValue ? null : World.FindMobile(unchecked((int)targetSerial));
            if (owner.Alive && owner.Map != null && owner.Map != Map.Internal && target != null && !target.Deleted && target.Map == owner.Map && owner.InRange(target, QueryRange))
            {
                if (!TryPassTimedRequest(LastBardStatusRequests, owner.Serial, TimeSpan.FromMilliseconds(500)))
                {
                    return;
                }

                byte flags = 0;
                if (Discordance.UnderEffects(target)) flags |= 0x01;
                if (Peacemaking.UnderEffects(target)) flags |= 0x02;
                state.Send(new AutoHuntBardStatusPacket(targetSerial, flags));
            }
        }

        private static void HandleInstrumentSelectRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (!ActiveOwner(state, owner)) return;
            if (owner == null || reader == null || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 5 || reader.ReadByte() != 1)
            {
                return;
            }

            uint serial = reader.ReadUInt32();
            BaseInstrument instrument = serial == 0 || serial > Int32.MaxValue ? null : World.FindItem(unchecked((int)serial)) as BaseInstrument;
            bool accepted = owner.Alive && owner.Backpack != null && instrument != null && !instrument.Deleted && instrument.UsesRemaining > 0 && instrument.IsChildOf(owner.Backpack)
                && TryPassTimedRequest(LastInstrumentRequests, owner.Serial, TimeSpan.FromMilliseconds(250));
            if (accepted)
            {
                BaseInstrument.SetInstrument(owner, instrument);
            }

            state.Send(new AutoHuntInstrumentSelectPacket(serial, accepted));
        }

        private static void HandleAggressorRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (!ActiveOwner(state, owner)) return;
            if (owner == null || reader == null || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 1 || reader.ReadByte() != 1
                || !owner.Alive || owner.Map == null || owner.Map == Map.Internal
                || !TryPassTimedRequest(LastAggressorRequests, owner.Serial, TimeSpan.FromSeconds(1)))
            {
                return;
            }

            List<Mobile> attackers = new List<Mobile>();
            IPooledEnumerable nearby = owner.Map.GetMobilesInRange(owner.Location, QueryRange);
            try
            {
                foreach (Mobile mobile in nearby)
                {
                    Mobile combatTarget = mobile == null ? null : mobile.Combatant as Mobile;
                    BaseCreature ownedPet = combatTarget as BaseCreature;
                    bool attacksOwnerOrPet = combatTarget == owner || ownedPet != null && ownedPet.Controlled && ownedPet.ControlMaster == owner;
                    if (attacksOwnerOrPet && IsSafeAttackTarget(owner, mobile, null) && !attackers.Contains(mobile))
                    {
                        attackers.Add(mobile);
                    }
                }
            }
            finally
            {
                nearby.Free();
            }

            attackers.Sort((left, right) => left.GetDistanceToSqrt(owner).CompareTo(right.GetDistanceToSqrt(owner)));
            if (attackers.Count > MaximumPets)
            {
                attackers.RemoveRange(MaximumPets, attackers.Count - MaximumPets);
            }

            state.Send(new AutoHuntAggressorPacket(attackers));
        }

        private static void HandleMasteryStatusRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (!ActiveOwner(state, owner)) return;
            if (owner == null || reader == null || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 5 || reader.ReadByte() != 1)
            {
                return;
            }

            uint clientSpellID = reader.ReadUInt32();
            if (!owner.Alive || !TryPassTimedRequest(LastMasteryStatusRequests, owner.Serial, TimeSpan.FromMilliseconds(500)))
            {
                return;
            }

            byte flags = 0;
            if (clientSpellID >= 701 && clientSpellID <= 745)
            {
                MasteryInfo info = MasteryInfo.GetInfo(unchecked((int)clientSpellID) - 1);
                if (info != null)
                {
                    if (info.Passive)
                    {
                        flags |= 0x04;
                    }
                    else if (info.SpellType != null)
                    {
                        int requiredVolume = MasteryInfo.GetVolume(info.SpellID, info.MasterySkill);
                        bool learned = owner.Skills[info.MasterySkill].Base >= MasteryInfo.MinSkillRequirement
                            && owner.Skills.CurrentMastery == info.MasterySkill
                            && MasteryInfo.HasLearned(owner, info.MasterySkill, requiredVolume);
                        if (learned)
                        {
                            flags |= 0x01;
                        }

                        if (SkillMasterySpell.GetSpell(owner, info.SpellType) != null)
                        {
                            flags |= 0x02;
                        }
                    }
                }
            }

            state.Send(new AutoHuntMasteryStatusPacket(clientSpellID, flags));
        }

        private static void HandleSlayerInstrumentRequest(NetState state, PacketReader reader)
        {
            Mobile owner = state == null ? null : state.Mobile;
            if (!ActiveOwner(state, owner)) return;
            if (owner == null || reader == null || reader.Size - reader.Seek(0, System.IO.SeekOrigin.Current) < 13 || reader.ReadByte() != 1)
            {
                return;
            }

            uint targetSerial = reader.ReadUInt32();
            uint primarySerial = reader.ReadUInt32();
            uint backupSerial = reader.ReadUInt32();
            Mobile target = targetSerial == 0 || targetSerial > Int32.MaxValue ? null : World.FindMobile(unchecked((int)targetSerial));
            BaseInstrument selected = null;
            if (owner.Alive && owner.Backpack != null && target != null && IsSafeAttackTarget(owner, target, null)
                && TryPassTimedRequest(LastSlayerInstrumentRequests, owner.Serial, TimeSpan.FromMilliseconds(500)))
            {
                foreach (BaseInstrument instrument in owner.Backpack.FindItemsByType<BaseInstrument>(true))
                {
                    if (instrument == null || instrument.Deleted || instrument.UsesRemaining <= 0)
                    {
                        continue;
                    }

                    SlayerEntry first = SlayerGroup.GetEntryByName(instrument.Slayer);
                    SlayerEntry second = SlayerGroup.GetEntryByName(instrument.Slayer2);
                    if ((first != null && first.Slays(target)) || (second != null && second.Slays(target)))
                    {
                        selected = instrument;
                        break;
                    }
                }

                if (selected == null)
                {
                    selected = FindOwnedInstrument(owner, primarySerial) ?? FindOwnedInstrument(owner, backupSerial);
                }
            }

            bool accepted = selected != null;
            if (accepted)
            {
                BaseInstrument.SetInstrument(owner, selected);
            }

            state.Send(new AutoHuntSlayerInstrumentPacket(targetSerial, selected == null ? 0U : (uint)(int)selected.Serial, accepted));
        }

        private static BaseInstrument FindOwnedInstrument(Mobile owner, uint serial)
        {
            if (serial == 0 || serial > Int32.MaxValue || owner == null || owner.Backpack == null)
            {
                return null;
            }

            BaseInstrument instrument = World.FindItem(unchecked((int)serial)) as BaseInstrument;
            return instrument != null && !instrument.Deleted && instrument.UsesRemaining > 0 && instrument.IsChildOf(owner.Backpack) ? instrument : null;
        }

        private static bool TryPassTimedRequest(Dictionary<Serial, DateTime> stamps, Serial serial, TimeSpan minimumInterval)
        {
            DateTime now = DateTime.UtcNow;
            lock (RateLimitLock)
            {
                if (stamps.TryGetValue(serial, out DateTime last) && now - last < minimumInterval)
                {
                    return false;
                }

                stamps[serial] = now;
                if (stamps.Count > 2048)
                {
                    List<Serial> expired = new List<Serial>();
                    foreach (KeyValuePair<Serial, DateTime> pair in stamps)
                    {
                        if (now - pair.Value > TimeSpan.FromMinutes(10)) expired.Add(pair.Key);
                    }
                    foreach (Serial old in expired) stamps.Remove(old);
                }
                return true;
            }
        }

        private static bool TryApplyPetOrder(Mobile owner, byte order, uint petSerial, uint targetSerial)
        {
            if (!owner.Alive || owner.NetState == null || !owner.NetState.Running || owner.NetState.IsDisposing ||
                World.Saving || World.Loading || Core.Closing || owner.Map == null || owner.Map == Map.Internal ||
                petSerial == 0 || petSerial > Int32.MaxValue)
            {
                return false;
            }

            BaseCreature pet = World.FindMobile(unchecked((int)petSerial)) as BaseCreature;
            if (pet == null || pet.Deleted || !pet.Alive || !pet.Controlled || pet.ControlMaster != owner || !pet.Commandable || pet.Map != owner.Map || !owner.InRange(pet, 14))
            {
                return false;
            }

            if (pet.IsDeadPet && (order == 1 || order == 4)) return false;
            if (!TryPassPetOrderRateLimit(owner.Serial, pet.Serial, order, targetSerial))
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
                        if (owner.Target != null)
                        {
                            return false;
                        }

                        owner.Target = new AutoHuntAttackTarget(owner, pet);
                        return owner.Target != null;
                    }

                    if (targetSerial > Int32.MaxValue)
                    {
                        return false;
                    }

                    Mobile target = World.FindMobile(unchecked((int)targetSerial));
                    if (!IsSafeAttackTarget(owner, target, pet))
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
                case 6: // Retreat: one control check and one acknowledged follow order
                    if (!pet.CheckControlChance(owner))
                    {
                        return false;
                    }

                    pet.ControlTarget = owner;
                    pet.ControlOrder = OrderType.Follow;
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsSafeAttackTarget(Mobile owner, Mobile target, BaseCreature pet)
        {
            if (owner == null || target == null || target.Deleted || !target.Alive || target == owner || target is PlayerMobile)
            {
                return false;
            }

            if (pet != null && (pet.Deleted || pet.Map != owner.Map || !owner.InRange(pet, 14)))
            {
                return false;
            }

            BaseCreature creature = target as BaseCreature;
            if (creature != null && (creature.Controlled || creature.Summoned && creature.SummonMaster != null || creature.IsInvulnerable || creature.IsHumanInTown() || creature is BaseVendor || creature is BaseFactionGuard))
            {
                return false;
            }

            return target.Map == owner.Map && owner.InRange(target, QueryRange) && owner.CanSee(target) &&
                owner.InLOS(target) && owner.CanBeHarmful(target, false);
        }

        private static bool TryPassPetOrderRateLimit(Serial ownerSerial, Serial petSerial, byte order, uint targetSerial)
        {
            DateTime now = DateTime.UtcNow;
            bool safetyOrder = order == 5 || order == 6;
            lock (RateLimitLock)
            {
                if (OwnerOrderWindows.TryGetValue(ownerSerial, out OrderWindow ownerWindow))
                {
                    if (now - ownerWindow.WindowStart >= TimeSpan.FromSeconds(1))
                    {
                        ownerWindow.WindowStart = now;
                        ownerWindow.Requests = 0;
                        ownerWindow.SafetyRequests = 0;
                    }

                    if (safetyOrder)
                    {
                        if (now - ownerWindow.LastSafetyRequest < TimeSpan.FromMilliseconds(100) || ownerWindow.SafetyRequests >= 8)
                        {
                            return false;
                        }

                        ownerWindow.SafetyRequests++;
                        ownerWindow.LastSafetyRequest = now;
                    }
                    else
                    {
                        if (now - ownerWindow.LastRequest < TimeSpan.FromMilliseconds(50) || ownerWindow.Requests >= 20)
                        {
                            return false;
                        }

                        ownerWindow.Requests++;
                    }

                    ownerWindow.LastRequest = now;
                }
                else
                {
                    ownerWindow = new OrderWindow(now, safetyOrder);
                    OwnerOrderWindows[ownerSerial] = ownerWindow;
                }

                // Count every command on a pet, independent of command kind or target.
                // This prevents changing Attack/Follow/Stop from bypassing the throttle.
                if (LastPetOrders.TryGetValue(petSerial, out OrderStamp last) && now - last.Time < TimeSpan.FromMilliseconds(250))
                {
                    if (safetyOrder)
                    {
                        ownerWindow.SafetyRequests = Math.Max(0, ownerWindow.SafetyRequests - 1);
                    }
                    else
                    {
                        ownerWindow.Requests = Math.Max(0, ownerWindow.Requests - 1);
                    }
                    return false;
                }

                LastPetOrders[petSerial] = new OrderStamp(ownerSerial, order, targetSerial, now);
                if (LastPetOrders.Count > 2048 || OwnerOrderWindows.Count > 2048)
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

                    List<Serial> oldOwners = new List<Serial>();
                    foreach (KeyValuePair<Serial, OrderWindow> pair in OwnerOrderWindows)
                    {
                        if (now - pair.Value.LastRequest > TimeSpan.FromMinutes(10))
                        {
                            oldOwners.Add(pair.Key);
                        }
                    }

                    foreach (Serial expiredOwner in oldOwners)
                    {
                        OwnerOrderWindows.Remove(expiredOwner);
                    }
                }

                return true;
            }
        }

        private sealed class AutoHuntSession
        {
            public AutoHuntSession(uint token, Map map, Point3D center, byte radius, DateTime expiresAt, bool serverOwnsLoot)
            {
                Token = token;
                Map = map;
                Center = center;
                Radius = radius;
                ExpiresAt = expiresAt;
                ServerOwnsLoot = serverOwnsLoot;
            }
            public bool ServerOwnsLoot { get; }
            public uint Token { get; }
            public Map Map { get; }
            public Point3D Center { get; }
            public byte Radius { get; }
            public DateTime ExpiresAt { get; set; }
        }

        private sealed class OrderStamp
        {
            public OrderStamp(Serial owner, byte order, uint target, DateTime time)
            {
                Owner = owner;
                Order = order;
                Target = target;
                Time = time;
            }

            public Serial Owner { get; }
            public byte Order { get; }
            public uint Target { get; }
            public DateTime Time { get; }
        }

        private sealed class OrderWindow
        {
            public OrderWindow(DateTime now, bool safetyOrder)
            {
                WindowStart = now;
                LastRequest = now;
                LastSafetyRequest = safetyOrder ? now : DateTime.MinValue;
                Requests = safetyOrder ? 0 : 1;
                SafetyRequests = safetyOrder ? 1 : 0;
            }

            public DateTime WindowStart { get; set; }
            public DateTime LastRequest { get; set; }
            public int Requests { get; set; }
            public DateTime LastSafetyRequest { get; set; }
            public int SafetyRequests { get; set; }
        }

        private sealed class AutoHuntAttackTarget : Target
        {
            private readonly Mobile _owner;
            private readonly BaseCreature _pet;
            private readonly NetState _session;

            public AutoHuntAttackTarget(Mobile owner, BaseCreature pet)
                : base(QueryRange, false, TargetFlags.Harmful)
            {
                _owner = owner;
                _pet = pet;
                _session = owner.NetState;
            }

            protected override void OnTarget(Mobile from, object targeted)
            {
                Mobile target = targeted as Mobile;
                if (from != _owner || !ActiveOwner(_session, from) || !from.Alive ||
                    _pet == null || _pet.Deleted || !_pet.Alive || _pet.IsDeadPet ||
                    !_pet.Controlled || !_pet.Commandable || _pet.AIObject == null ||
                    _pet.ControlMaster != from || !IsSafeAttackTarget(from, target, _pet))
                {
                    from.SendLocalizedMessage(501857); // You can't use that.
                    return;
                }

                _pet.AIObject.EndPickTarget(from, target, OrderType.Attack);
            }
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

        private sealed class AutoHuntSessionResultPacket : Packet
        {
            public AutoHuntSessionResultPacket(byte operation, bool accepted, uint token) : base(0xBF)
            {
                EnsureCapacity(12);
                m_Stream.Write(SessionResponseSubcommand);
                m_Stream.Write((byte)1);
                m_Stream.Write(operation);
                m_Stream.Write((byte)(accepted ? 1 : 0));
                m_Stream.Write(token);
            }
        }

        private sealed class AutoHuntBardStatusPacket : Packet
        {
            public AutoHuntBardStatusPacket(uint serial, byte flags)
                : base(0xBF)
            {
                EnsureCapacity(11);
                m_Stream.Write(BardStatusResponseSubcommand);
                m_Stream.Write((byte)1);
                m_Stream.Write(serial);
                m_Stream.Write(flags);
            }
        }

        private sealed class AutoHuntInstrumentSelectPacket : Packet
        {
            public AutoHuntInstrumentSelectPacket(uint serial, bool accepted)
                : base(0xBF)
            {
                EnsureCapacity(11);
                m_Stream.Write(InstrumentSelectResponseSubcommand);
                m_Stream.Write((byte)1);
                m_Stream.Write(serial);
                m_Stream.Write((byte)(accepted ? 1 : 0));
            }
        }

        private sealed class AutoHuntAggressorPacket : Packet
        {
            public AutoHuntAggressorPacket(IList<Mobile> attackers)
                : base(0xBF)
            {
                EnsureCapacity(8 + attackers.Count * 4);
                m_Stream.Write(AggressorResponseSubcommand);
                m_Stream.Write((byte)1);
                m_Stream.Write((ushort)attackers.Count);
                foreach (Mobile attacker in attackers)
                {
                    m_Stream.Write(attacker.Serial);
                }
            }
        }

        private sealed class AutoHuntMasteryStatusPacket : Packet
        {
            public AutoHuntMasteryStatusPacket(uint spellID, byte flags)
                : base(0xBF)
            {
                EnsureCapacity(12);
                m_Stream.Write(MasteryStatusResponseSubcommand);
                m_Stream.Write((byte)1);
                m_Stream.Write(spellID);
                m_Stream.Write(flags);
            }
        }

        private sealed class AutoHuntSlayerInstrumentPacket : Packet
        {
            public AutoHuntSlayerInstrumentPacket(uint targetSerial, uint instrumentSerial, bool accepted)
                : base(0xBF)
            {
                EnsureCapacity(15);
                m_Stream.Write(SlayerInstrumentResponseSubcommand);
                m_Stream.Write((byte)1);
                m_Stream.Write(targetSerial);
                m_Stream.Write(instrumentSerial);
                m_Stream.Write((byte)(accepted ? 1 : 0));
            }
        }
    }

    // Server-only, session-scoped automatic Discordance. Never targets players or pets.
    public static class AutoDiscordance
    {
        private const int ScreenRange = 8;
        private const int AutoBleedCareRange = 8;
        private const int PetHealPercent = 70;
        // Reserve time for client healing at any configurable threshold (up to 95%).
        private const int HealPriorityPercent = 95;
        private static readonly HashSet<PlayerMobile> Enabled = new HashSet<PlayerMobile>();
        private static readonly HashSet<PlayerMobile> SelfCare = new HashSet<PlayerMobile>();
        private static readonly HashSet<PlayerMobile> PetCare = new HashSet<PlayerMobile>();
        private static readonly HashSet<PlayerMobile> CareConfigured = new HashSet<PlayerMobile>();
        private static readonly Dictionary<PlayerMobile, DateTime> CareRetry = new Dictionary<PlayerMobile, DateTime>();
        internal static bool InNativeSessionDispatch;
        private static readonly Dictionary<PlayerMobile, DateTime> Retry = new Dictionary<PlayerMobile, DateTime>();

        public static void Initialize()
        {
            PacketHandlers.ManualSkillOverride = HandleSkillShortcut;
            Server.Commands.CommandSystem.Register("BowCheck", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile p) CheckBow(p);
            });
            Server.Commands.CommandSystem.Register("AutoDiscord", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile player) Open(player);
            });
            // Veterinary users default to pet care on login, independently of the bard toggle.
            EventSink.Login += e =>
            {
                if (e.Mobile is PlayerMobile player && player.Skills[SkillName.Veterinary].Value >= 60.0)
                    PetCare.Add(player);
            };
            EventSink.Disconnected += e =>
            {
                if (e.Mobile is PlayerMobile player) Disable(player);
            };
            Timer.DelayCall(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), Tick);
        }

        private static void CheckBow(PlayerMobile player)
        {
            if (!(player.Weapon is BaseRanged bow))
            {
                player.SendMessage("궁수 진단: 현재 활 또는 석궁이 장착되지 않았습니다.");
                return;
            }
            var quiver = player.FindItemOnLayer(Layer.Cloak) as BaseQuiver;
            int packAmmo = player.Backpack == null || bow.AmmoType == null ? 0 : player.Backpack.GetAmount(bow.AmmoType);
            int quiverAmmo = quiver == null || bow.AmmoType == null ? 0 : quiver.GetAmount(bow.AmmoType);
            player.SendMessage("궁수 진단: 무기={0}, 탄약={1}, 가방={2}, 화살통={3}, 전투모드={4}",
                bow.GetType().Name, bow.AmmoType == null ? "없음" : bow.AmmoType.Name, packAmmo, quiverAmmo, player.Warmode);
            player.SendMessage("궁술={0:F1}, 힘={1}, 민첩={2}, 스태미나={3}, 마비={4}, 동결={5}",
                player.Skills[SkillName.Archery].Value, player.Str, player.Dex, player.Stam, player.Paralyzed, player.Frozen);
            if (player.Combatant is Mobile target)
                player.SendMessage("공격 대상={0}, 거리={1:F1}, 사거리={2}, 시야={3}, 공격 허용={4}",
                    target.Name, player.GetDistanceToSqrt(target), bow.MaxRange, player.InLOS(target), player.CanBeHarmful(target, false));
            else player.SendMessage("공격 대상 없음: 몬스터를 더블터치하거나 공격 버튼을 누른 후 확인하세요.");
        }

        private static readonly HashSet<PlayerMobile> Retreat = new HashSet<PlayerMobile>();
        private static bool TreatPets(PlayerMobile owner)
        {
            return PetCare.Contains(owner) || (!CareConfigured.Contains(owner) && AutoHuntPets.Hunting(owner));
        }

        internal static bool ShouldReturn(PlayerMobile owner)
        {
            return Retreat.Contains(owner) && owner.HitsMax > 0 && owner.Hits * 100L <= owner.HitsMax * 30L;
        }

        private static void Disable(PlayerMobile player)
        {
            Enabled.Remove(player);
            SelfCare.Remove(player);
            PetCare.Remove(player);
            Retreat.Remove(player);
            CareConfigured.Remove(player);
            CareRetry.Remove(player);
            Retry.Remove(player);
        }

        private static void SetDiscord(PlayerMobile player, bool enabled)
        {
            if (enabled)
            {
                if (CareConfigured.Add(player))
                {
                    SelfCare.Add(player);
                    PetCare.Add(player);
                }
                Enabled.Add(player);
            }
            else
            {
                Enabled.Remove(player);
                Retry.Remove(player);
            }
            player.SendMessage(enabled ? "자동 불협화음 ON" : "자동 불협화음 OFF");
        }

        private static void ToggleCare(PlayerMobile player, bool pet)
        {
            if (pet && TreatPets(player)) PetCare.Add(player);
            CareConfigured.Add(player);
            var set = pet ? PetCare : SelfCare;
            bool enabled = !set.Remove(player);
            if (enabled) set.Add(player);
            player.SendMessage((pet ? "펫 자동 치료 " : "본인 자동 지혈 ") + (enabled ? "ON" : "OFF"));
        }

        private static bool HandleSkillShortcut(Mobile mobile, int skill)
        {
            if (!(mobile is PlayerMobile player) || player.Deleted || player.NetState == null ||
                !player.NetState.Running || player.NetState.IsDisposing ||
                World.Saving || World.Loading || Core.Closing) return false;
            if (InNativeSessionDispatch)
            {
                if (skill == (int)SkillName.Discordance && Enabled.Contains(player))
                {
                    // The existing APK waits for a bard result or cursor. Never silently consume
                    // its request, otherwise its pending bard action blocks recovery/combat.
                    player.SendLocalizedMessage(1049540);
                    return true;
                }
                return false;
            }
            if (skill == (int)SkillName.Discordance)
            {
                Open(player);
                return true;
            }
            // Passive skill buttons may not be available in the client; the settings gump also provides these switches.
            if (skill == (int)SkillName.Healing || skill == (int)SkillName.Veterinary)
            {
                ToggleCare(player, skill == (int)SkillName.Veterinary);
                return true;
            }
            return false;
        }

        private static void Open(PlayerMobile player)
        {
            player.CloseGump(typeof(SettingsGump));
            player.SendGump(new SettingsGump(player));
        }

        private sealed class SettingsGump : Server.Gumps.Gump
        {
            private readonly PlayerMobile _owner;
            public SettingsGump(PlayerMobile owner) : base(30, 40)
            {
                _owner = owner;
                AddPage(0);
                AddBackground(0, 0, 340, 320, 5054);
                AddLabel(20, 18, 1153, "자동 불협화음 설정");
                AddLabel(20, 50, 1153, Enabled.Contains(owner) ? "현재: 사용 중" : "현재: 꺼짐");
                AddLabel(20, 78, 1153, "주변 8칸 이내 적대 몬스터");
                AddLabel(20, 100, 1153, "펫 체력 70% 이하 치료 / 8칸");
                AddButton(20, 140, 4005, 4007, 1, Server.Gumps.GumpButtonType.Reply, 0);
                AddLabel(54, 140, 1153, "켜기");
                AddButton(155, 140, 4005, 4007, 2, Server.Gumps.GumpButtonType.Reply, 0);
                AddLabel(189, 140, 1153, "끄기");
                AddButton(20, 180, 4005, 4007, 3, Server.Gumps.GumpButtonType.Reply, 0);
                AddLabel(54, 180, 1153, SelfCare.Contains(owner) ? "본인 자동 지혈 ON" : "본인 자동 지혈 OFF");
                AddButton(20, 255, 4005, 4007, 5, Server.Gumps.GumpButtonType.Reply, 0);
                AddLabel(54, 255, 1153, "체력 30% 브리튼 귀환 " + (Retreat.Contains(owner) ? "ON" : "OFF"));
                AddLabel(20, 282, 1153, "2,000골드 / 동행 조건 밖 펫은 남음");
                AddButton(20, 215, 4005, 4007, 4, Server.Gumps.GumpButtonType.Reply, 0);
                AddLabel(54, 215, 1153, TreatPets(owner) ? "펫 자동 치료 ON" : "펫 자동 치료 OFF");
            }
            public override void OnResponse(NetState sender, Server.Gumps.RelayInfo info)
            {
                if (sender == null || sender.Mobile != _owner || _owner.NetState != sender ||
                    !sender.Running || _owner.Deleted) return;
                if (info.ButtonID == 1) SetDiscord(_owner, true);
                else if (info.ButtonID == 2) SetDiscord(_owner, false);
                else if (info.ButtonID == 3) ToggleCare(_owner, false);
                else if (info.ButtonID == 4) ToggleCare(_owner, true);
                else if (info.ButtonID == 5)
                {
                    if (!Retreat.Remove(_owner)) Retreat.Add(_owner);
                }
                else return;
                Open(_owner);
            }
        }

        private static bool IsCandidate(PlayerMobile player, BaseCreature creature, int range)
        {
            if (creature == null || creature.Deleted || !creature.Alive || creature.IsDeadPet ||
                creature.Controlled || creature.Summoned || creature.IsStabled || creature.GetMaster() != null ||
                creature.Blessed || creature.IsInvulnerable || creature.BardImmune ||
                creature is BaseVendor ||
                creature.Map != player.Map || !player.InRange(creature, range) ||
                !player.InUpdateRange(creature.Location) || !player.CanSee(creature) ||
                !player.InLOS(creature) || !player.CanBeHarmful(creature, false) ||
                Discordance.UnderEffects(creature) || Discordance.UnderPVPEffects(creature)) return false;

            if (player.Combatant == creature || creature.Combatant == player) return true;
            return creature.Karma < 0 && creature.IsEnemy(player) &&
                (creature.FightMode == FightMode.Closest || creature.FightMode == FightMode.Strongest ||
                 creature.FightMode == FightMode.Weakest || creature.FightMode == FightMode.Evil ||
                 creature.FightMode == FightMode.Good);
        }

        private static void Tick()
        {
            if (World.Saving || World.Loading || Core.Closing) return;
            var active = new HashSet<PlayerMobile>(Enabled);
            active.UnionWith(SelfCare);
            active.UnionWith(PetCare);
            foreach (NetState state in NetState.Instances)
                if (state.Mobile is PlayerMobile hunter && AutoHuntPets.Hunting(hunter)) active.Add(hunter);
            foreach (PlayerMobile player in active)
            {
                try { Process(player); }
                catch (Exception ex)
                {
                    Disable(player);
                    Console.WriteLine("AutoDiscordance: disabled after error: {0}", ex);
                }
            }
        }

        internal static bool ApproachPet(PlayerMobile owner, Point3D center, int radius)
        {
            if (!TreatPets(owner)) return false;
            var context = BandageContext.GetContext(owner);
            if (context == null && owner.Backpack.GetAmount(typeof(Bandage)) <= 0) return false;
            BaseCreature patient = null;
            var nearby = owner.GetMobilesInRange(14);
            try
            {
                foreach (Mobile m in nearby)
                {
                    if (!(m is BaseCreature pet) || pet.Deleted || !pet.Alive || pet.IsDeadPet ||
                        pet.IsStabled || !pet.Controlled || pet.Summoned || pet.ControlMaster != owner ||
                        !pet.InRange(center, radius) || !owner.CanSee(pet) || !owner.InLOS(pet) ||
                        !owner.CanBeBeneficial(pet, false, true)) continue;
                    if (context != null)
                    {
                        if (context.Patient != pet || context.TreatmentRange != AutoBleedCareRange) continue;
                    }
                    else if (!BleedAttack.IsBleeding(pet) && (pet.HitsMax <= 0 ||
                        pet.Hits * 100L > pet.HitsMax * (long)PetHealPercent)) continue;
                    if (owner.InRange(pet, AutoBleedCareRange)) return false;
                    if (patient == null || pet.Hits * (long)patient.HitsMax < patient.Hits * (long)pet.HitsMax)
                        patient = pet;
                }
            }
            finally { nearby.Free(); }
            if (patient == null) return false;
            // One normal step per tick, never teleport or walk outside the hunt area.
            Direction direction = owner.GetDirectionTo(patient);
            int x = owner.X, y = owner.Y;
            // UO compass starts at north and proceeds clockwise.
            int d = (int)direction & 7;
            if (d >= 1 && d <= 3) x++;
            if (d >= 5) x--;
            if (d >= 3 && d <= 5) y++;
            if (d == 7 || d <= 1) y--;
            if (Math.Abs(x - center.X) > radius || Math.Abs(y - center.Y) > radius) return false;
            return owner.Move(direction);
        }

        private static bool NeedsCare(PlayerMobile healer, Mobile patient)
        {
            if (patient == null || patient.Deleted || !patient.Alive || patient.IsDeadBondedPet ||
                patient.Map != healer.Map || !healer.InRange(patient, AutoBleedCareRange) ||
                !healer.CanSee(patient) || !healer.InLOS(patient) ||
                !healer.CanBeBeneficial(patient, false, true)) return false;
            if (BleedAttack.IsBleeding(patient)) return true;
            return patient is BaseCreature pet && pet.Controlled && !pet.Summoned &&
                !pet.IsStabled && !pet.IsDeadPet && pet.ControlMaster == healer &&
                pet.HitsMax > 0 && pet.Hits * 100L <= pet.HitsMax * (long)PetHealPercent;
        }

        // A pending veterinary treatment gets first chance to start before a new attack.
        // Missing bandages must not prevent the player from defending themselves.
        internal static bool HasPendingPetCare(PlayerMobile player)
        {
            if (!TreatPets(player) || player.Backpack == null ||
                player.Backpack.GetAmount(typeof(Bandage)) <= 0) return false;
            var nearby = player.GetMobilesInRange(AutoBleedCareRange);
            try
            {
                foreach (Mobile mobile in nearby)
                    if (mobile is BaseCreature pet && pet.Controlled && !pet.Summoned &&
                        pet.ControlMaster == player && !pet.IsDeadPet && !pet.IsStabled &&
                        NeedsCare(player, pet)) return true;
            }
            finally { nearby.Free(); }
            return false;
        }

        private static bool TryEmergencyCare(PlayerMobile player)
        {
            Mobile patient = null;
            if (TreatPets(player))
            {
                var nearby = player.GetMobilesInRange(AutoBleedCareRange);
                try
                {
                    foreach (Mobile mobile in nearby)
                        if (mobile is BaseCreature pet && pet.Controlled && !pet.Summoned &&
                            pet.ControlMaster == player && !pet.IsDeadPet && !pet.IsStabled &&
                            NeedsCare(player, pet) &&
                            (patient == null || pet.Hits * (double)patient.HitsMax < patient.Hits * (double)pet.HitsMax))
                            patient = pet;
                }
                finally { nearby.Free(); }
            }
            if (patient == null && SelfCare.Contains(player) && NeedsCare(player, player)) patient = player;
            if (patient == null) return false;
            Bandage bandage = null;
            foreach (Bandage item in player.Backpack.FindItemsByType<Bandage>())
                if (!item.Deleted && item.Amount > 0 && item.IsChildOf(player.Backpack))
                { bandage = item; break; }
            if (CareRetry.TryGetValue(player, out DateTime next) && DateTime.UtcNow < next) return bandage != null;
            if (bandage == null)
            {
                CareRetry[player] = DateTime.UtcNow.AddSeconds(5);
                player.SendMessage("자동 치료 실패: 가방에 붕대가 없습니다.");
                return false;
            }

            // Bleeding remains immediate; ordinary pet HP recovery uses the native
            // veterinary context, including native timing, skill checks and heal amount.
            // Neither path creates or cancels a client target cursor.
            if (!NeedsCare(player, patient) || bandage.Deleted || bandage.Amount <= 0 ||
                !bandage.IsChildOf(player.Backpack)) return true;
            CareRetry[player] = DateTime.UtcNow.AddSeconds(1);
            if (!BleedAttack.IsBleeding(patient))
            {
                if (patient == player || BandageContext.GetContext(player) != null) return true;
                var context = BandageContext.BeginHeal(player, patient, bandage is EnhancedBandage);
                if (context == null)
                {
                    CareRetry[player] = DateTime.UtcNow.AddSeconds(3);
                    player.SendMessage("펫 자동 치료 시작 실패: " + patient.Name);
                    return true;
                }
                context.TreatmentRange = AutoBleedCareRange;
                bandage.Consume();
                player.SendMessage("펫 자동 붕대 치료 시작: " + patient.Name + " (" +
                    (patient.Hits * 100 / patient.HitsMax) + "%, 붕대 1개)");
                return true;
            }
            player.DoBeneficial(patient);
            bandage.Consume();
            BleedAttack.EndBleed(patient, true);
            player.SendMessage(patient == player ? "자동 지혈 완료: 본인 (붕대 1개)" :
                "자동 지혈 완료: " + patient.Name + " (붕대 1개)");
            patient.PlaySound(0x57);
            return true;
        }

        private static bool RecoveryHasPriority(PlayerMobile player)
        {
            // A non-magery archer cannot heal to near-full continuously using spells.
            // Reserve bard suppression for significant injuries instead.
            int threshold = player.Weapon is BaseRanged && player.Skills[SkillName.Magery].Value < 20.0
                ? 50 : HealPriorityPercent;
            if (player.HitsMax <= 0 || player.Hits * 100L <= player.HitsMax * (long)threshold ||
                BleedAttack.IsBleeding(player) || player.Poisoned) return true;
            var nearby = player.GetMobilesInRange(ScreenRange);
            try
            {
                foreach (Mobile m in nearby)
                    if (m is BaseCreature pet && !pet.Deleted && pet.Alive && !pet.IsDeadPet &&
                        pet.Controlled && !pet.Summoned && !pet.IsStabled && pet.ControlMaster == player &&
                        (pet.HitsMax <= 0 || pet.Hits * 100L <= pet.HitsMax * (long)threshold ||
                         BleedAttack.IsBleeding(pet) || pet.Poisoned))
                        return true;
            }
            finally { nearby.Free(); }
            return false;
        }

        private static void Process(PlayerMobile player)
        {
            if (player.Deleted || player.NetState == null || !player.NetState.Running || player.NetState.IsDisposing)
            { Disable(player); return; }
            if (!player.Alive || player.Hidden || player.Frozen || player.Paralyzed ||
                player.Map == null || player.Map == Map.Internal || player.Backpack == null) return;
            // Pet HP care and emergency bleeding take precedence over bard automation.
            // Run independently of client spell/target selection; never restart active bandages.
            if (BandageContext.GetContext(player) == null && TryEmergencyCare(player)) return;
            if (BandageContext.GetContext(player) != null || player.Spell != null || player.Target != null) return;
            if (!Enabled.Contains(player)) return;
            if (RecoveryHasPriority(player))
            {
                // Do not cast or spend bandages for ordinary HP loss. Give existing healing
                // spells time to finish, including a short grace period after recovery.
                Retry[player] = DateTime.UtcNow.AddSeconds(3);
                return;
            }
            if (Core.TickCount < player.NextSkillTime ||
                (Retry.TryGetValue(player, out DateTime next) && DateTime.UtcNow < next)) return;

            int range = Math.Min(ScreenRange, BaseInstrument.GetBardRange(player, SkillName.Discordance));
            BaseCreature target = null;
            if (player.Combatant is BaseCreature current && IsCandidate(player, current, range))
                target = current;
            else
            {
                var nearby = player.GetMobilesInRange(range);
                try
                {
                    foreach (Mobile m in nearby)
                        if (m is BaseCreature bc && IsCandidate(player, bc, range) &&
                            (target == null || player.GetDistanceToSqrt(bc) < player.GetDistanceToSqrt(target)))
                            target = bc;
                }
                finally { nearby.Free(); }
            }
            if (target == null) return;

            BaseInstrument instrument = BaseInstrument.GetInstrument(player);
            if (instrument == null || instrument.Deleted || instrument.UsesRemaining <= 0)
            {
                instrument = null;
                foreach (BaseInstrument inst in player.Backpack.FindItemsByType<BaseInstrument>())
                    if (!inst.Deleted && inst.UsesRemaining > 0 && inst.IsChildOf(player.Backpack))
                    { instrument = inst; break; }
            }
            if (instrument == null)
            {
                Enabled.Remove(player);
                Retry.Remove(player);
                player.SendMessage("가방에 사용 가능한 악기가 없어 자동 불협화음을 종료합니다.");
                return;
            }
            // Same gates as Skills.UseSkill, then native targeting without sending a cursor.
            if (!player.CheckAlive() || !player.Region.OnSkillUse(player, (int)SkillName.Discordance) ||
                !player.AllowSkillUse(SkillName.Discordance)) return;

            // Avoid repeated failed music attempts every second; preserve native skill delay.
            Retry[player] = DateTime.UtcNow.AddSeconds(8);
            player.DisruptiveAction();
            player.NextSkillTime = Core.TickCount + 1000;
            new Discordance.DiscordanceTarget(player, instrument).Invoke(player, target);
            // Native Discordance sets success/failure cooldowns and consumes the instrument.
        }
    }
}
