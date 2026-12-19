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
            EventSink.CreatureDeath += PetDeath;
            EventSink.CreatureDeath += HuntKill;
            Server.Commands.CommandSystem.Register("HuntStop", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile p) ServerHunt(p, 0);
            });
            Server.Commands.CommandSystem.Register("RecoverCorpse", AccessLevel.Player, RecoverOwnCorpse);
            Timer.DelayCall(TimeSpan.FromMilliseconds(750), TimeSpan.FromMilliseconds(750), TickGoldLoot);
            var huntInterval = TimeSpan.FromMilliseconds(HuntIntervalMs);
            Timer.DelayCall(huntInterval, huntInterval, TickPetAssist);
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
                if (Sessions.TryGetValue(owner.Serial, out var running) && running.ServerMode)
                {
                    if (operation == 1 || operation == 5) owner.SendMessage("서버 사냥 중입니다. 먼저 [HuntStop 으로 종료하세요.");
                    state.Send(new AutoHuntSessionResultPacket(operation, false, 0));
                    return;
                }
                if ((operation == 1 || operation == 5) && owner.Alive && owner.Map != null && owner.Map != Map.Internal && radius >= 5 && radius <= 18)
                {
                    uint token = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0);
                    if (token == 0) token = 1;
                    Sessions[owner.Serial] = new AutoHuntSession(token, owner.Map, owner.Location, radius, now.AddSeconds(30), operation == 5);
                    accepted = true;
                    responseToken = token;
                }
                else if (operation == 2)
                {
                    if (Sessions.TryGetValue(owner.Serial, out AutoHuntSession sessionForHeartbeat)
                        && sessionForHeartbeat.Token == suppliedToken && sessionForHeartbeat.ExpiresAt > now
                        && owner.Alive && owner.Map == sessionForHeartbeat.Map && owner.InRange(sessionForHeartbeat.Center, sessionForHeartbeat.Radius))
                    {
                        sessionForHeartbeat.ExpiresAt = now.AddSeconds(30);
                        accepted = true;
                        responseToken = sessionForHeartbeat.Token;
                    }
                    else if (sessionForHeartbeat != null && sessionForHeartbeat.Token == suppliedToken)
                    {
                        Sessions.Remove(owner.Serial);
                        owner.SendMessage("자동사냥 중지: 사망, 사냥 범위 이탈 또는 연결 시간 초과");
                    }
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
                if (session.ServerMode || session.Token != token) return false;
                if (session.ExpiresAt <= DateTime.UtcNow || session.Map != owner.Map || !owner.InRange(session.Center, session.Radius))
                {
                    Sessions.Remove(owner.Serial);
                    owner.SendMessage("자동사냥 중지: 사냥 범위 이탈 또는 연결 시간 초과");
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
                    owner.SendMessage("자동사냥 중지: 사냥 범위 이탈 또는 연결 시간 초과");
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
            if (target == null || target.Deleted || target.Map != session.Map || !session.Contains(target.Location) ||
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
                PackBackpackReagents(owner);
                if (owner.Hidden || owner.Map == null || owner.Map == Map.Internal ||
                    owner.Backpack == null || owner.Holding != null || owner.HasTrade ||
                    owner.Spell != null || owner.Target != null) continue;
                if (AutoLootRetryAt.TryGetValue(owner.Serial, out DateTime retryAt) && DateTime.UtcNow < retryAt) continue;
                try
                {
                    if (TryAutoRecoverCorpse(owner)) continue;
                    if (AutoDiscordance.Profile(owner).Loot && Core.TickCount - owner.NextActionTime >= 0)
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

        private static bool IsAutoPackedReagent(Item item)
        {
            if (item == null || item.Deleted) return false;
            Type type = item.GetType();
            return Array.IndexOf(Loot.RegTypes, type) >= 0 || Array.IndexOf(NecroRegTypes, type) >= 0;
        }

        private static Bag FindReagentPouch(PlayerMobile owner)
        {
            if (owner?.Backpack == null) return null;
            foreach (Item item in owner.Backpack.Items)
                if (item is Bag bag && !bag.Deleted && bag.Name == "시약 주머니") return bag;
            return null;
        }

        // Keep ordinary and necromancy reagents together without changing their
        // native stack types. This runs after loot and also catches purchases
        // from the classic vendor window.
        internal static void PackBackpackReagents(PlayerMobile owner)
        {
            if (owner?.Backpack == null || owner.Backpack.Deleted) return;
            Bag pouch = FindReagentPouch(owner);
            List<Item> reagents = new List<Item>();
            foreach (Item item in new List<Item>(owner.Backpack.Items))
                if (item != null && item.Parent == owner.Backpack && IsAutoPackedReagent(item)) reagents.Add(item);
            if (reagents.Count == 0) return;
            if (pouch == null)
            {
                pouch = new Bag { Name = "시약 주머니", Hue = 0x48E };
                owner.Backpack.DropItem(pouch);
                if (pouch.Parent != owner.Backpack) { pouch.Delete(); return; }
            }
            foreach (Item reagent in reagents)
            {
                if (reagent.Deleted || reagent.Parent != owner.Backpack) continue;
                pouch.DropItem(reagent);
            }
        }

        // Mode 1 and 2 remain explicit choices. Mode 3 follows what is equipped.
        private static bool MagicMode(PlayerMobile p, int mode)
        {
            if (mode != 3) return mode == 2;
            if (p.Weapon is BaseWeapon w && w.Parent == p && !(w is Fists)) return false;
            bool book = p.FindItemOnLayer(Layer.OneHanded) is Spellbook ||
                p.FindItemOnLayer(Layer.TwoHanded) is Spellbook;
            double skill = p.Skills[SkillName.Magery].Value;
            return (book || (skill > 0 && skill > p.Skills[SkillName.Wrestling].Value)) && HasAttackSpell(p);
        }

        internal static string Style(PlayerMobile p, int mode)
        {
            if (MagicMode(p,mode)) return "마법";
            if (p.Weapon is BaseRanged ranged)
                return ranged.AmmoType == typeof(Bolt) ? "석궁" : ranged.AmmoType == typeof(Arrow) ? "활" : "원거리";
            return p.Weapon is BaseWeapon w && w.Parent == p && !(w is Fists) ? "근접" : "맨손";
        }

        private static void RefreshStyle(PlayerMobile p, AutoHuntSession h)
        {
            if (p.Spell != null || p.Holding != null || p.Backpack == null || !p.Alive) return;
            var preference = AutoDiscordance.Profile(p);
            var equipped = p.Weapon as BaseWeapon;
            long now = Core.TickCount;
            if (h.LastWeapon == equipped && h.Mode == preference.Mode && now < h.NextStyle) return;
            h.NextStyle = now + 1000;
            bool mage = MagicMode(p,preference.Mode);
            if (!preference.BardChosen && AutoDiscordance.HasBardSkill(p) &&
                !AutoDiscordance.BardOn(p)) AutoDiscordance.OnHuntStarted(p);
            if (h.LastWeapon == equipped && h.Mode == preference.Mode && mage == h.Mage) return;
            h.Mode = preference.Mode;
            h.LastWeapon = equipped;
            h.Mage = mage;
            if (p.Combatant == h.Focus && h.Focus != null) p.Combatant = null;
            h.Focus = null;
            h.Trip.NextCheck = h.ReagentCheck = 0;
            h.Trip.Warning = null;
            p.SendMessage("전투 방식 갱신: " + Style(p,h.Mode));
        }

        internal static bool UsesMagicSupplies(PlayerMobile owner)
        {
            if (owner.FindItemOnLayer(Layer.OneHanded) is Spellbook ||
                owner.FindItemOnLayer(Layer.TwoHanded) is Spellbook ||
                MagicMode(owner,AutoDiscordance.Profile(owner).Mode)) return true;
            lock (RateLimitLock)
                return Sessions.TryGetValue(owner.Serial, out var hunt) && hunt.ServerMode && hunt.Mage;
        }

        // During an active mage hunt, ordinary HP recovery is handled by
        // MageCare for both the owner and controlled pets. Bleeding remains a
        // bandage-only emergency, so the Discordance care tick must not start a
        // normal bandage first and steal the spell-heal opportunity.
        internal static bool MagicCareActive(PlayerMobile owner)
        {
            if (owner == null) return false;
            lock (RateLimitLock)
                return Sessions.TryGetValue(owner.Serial, out var hunt) && hunt.ServerMode && hunt.Mage;
        }

        internal static bool MagicCareAvailable(PlayerMobile owner, Mobile patient)
        {
            if (!MagicCareActive(owner) || patient == null || patient.Deleted || !patient.Alive)
                return false;
            int id = patient.Poisoned ? Cure : patient.HitsMax - patient.Hits >= 25 ? GreaterHeal : Heal;
            var spell = ReadySpell(owner, id);
            if (id != Cure && (spell == null || spell.PreviewHuntMana(spell.GetMana()) > owner.Mana))
            {
                id = id == GreaterHeal ? Heal : GreaterHeal;
                spell = ReadySpell(owner, id);
            }
            return spell != null && spell.PreviewHuntMana(spell.GetMana()) <= owner.Mana;
        }

        internal static bool NeedsHuntBandages(PlayerMobile p)
        {
            return (AutoDiscordance.Profile(p).Allows(7) && p.Skills[SkillName.Healing].Value > 0)
                || AutoDiscordance.NeedsBandages(p);
        }

        internal static bool NeedsMusic(PlayerMobile p)
        {
            return AutoDiscordance.BardOn(p) || (!AutoDiscordance.Profile(p).BardChosen &&
                AutoDiscordance.HasBardSkill(p));
        }

        // Protect useful upgrades in bulk disposal only. A manual sale is still possible.
        internal static bool KeepUpgrade(PlayerMobile p, Item item, bool mage)
        {
            if (!AutoDiscordance.Profile(p).Allows(10)) return false;
            AosAttributes a;
            if (item is BaseWeapon w) a = w.Attributes;
            else if (item is BaseArmor armor) a = armor.Attributes;
            else if (item is BaseJewel jewel) a = jewel.Attributes;
            else if (item is BaseClothing clothing) a = clothing.Attributes;
            else return false;
            if (a == null) return false;
            if (a.DefendChance >= 10 || a.LowerManaCost >= 7) return true;
            if (mage) return a.SpellDamage >= 10 || a.CastSpeed > 0 || a.CastRecovery >= 2 ||
                a.LowerRegCost >= 15 || a.RegenMana >= 2;
            if (item is BaseWeapon candidate && p.Weapon is BaseWeapon active &&
                active.Parent == p && candidate.Skill != active.Skill && candidate.WeaponAttributes.UseBestSkill <= 0)
                return false;
            return a.WeaponDamage >= 35 || a.WeaponSpeed >= 20 || a.AttackChance >= 10;
        }

        private static bool LowStamina(PlayerMobile p)
        {
            return p.StamMax > 0 && p.Stam * 100L <= p.StamMax * 20L;
        }

        private static double ResistanceCost(BaseCreature mob, bool magic, int phys, int fire, int cold, int poison, int energy)
        {
            if (magic) return Math.Min(mob.FireResistance,mob.EnergyResistance) / 5.0;
            return (phys * mob.PhysicalResistance + fire * mob.FireResistance + cold * mob.ColdResistance +
                poison * mob.PoisonResistance + energy * mob.EnergyResistance) / 500.0;
        }

        internal static bool SupplyingOrHunting(PlayerMobile owner)
        {
            lock (RateLimitLock)
                return Sessions.TryGetValue(owner.Serial, out var hunt) && hunt.ServerMode;
        }

        internal static bool Hunting(PlayerMobile owner)
        {
            lock (RateLimitLock)
                return Sessions.TryGetValue(owner.Serial, out var hunt) && hunt.ExpiresAt > DateTime.UtcNow &&
                    owner.Alive && owner.Map == hunt.Map && hunt.Contains(owner.Location);
        }

        private sealed class SupplyTrip
        {
            public bool InTown;
            public long NextCheck, ReturnAt, GatherUntil;
            public string Warning;
            public Point3D Origin, Plaza;
            public int Fare, Earned, InitialGold;
            public string Floor;
            public readonly HashSet<Serial> Looted = new HashSet<Serial>();
        }

        private static readonly Type[] NecroRegTypes =
        {
            typeof(BatWing), typeof(GraveDust), typeof(DaemonBlood), typeof(NoxCrystal), typeof(PigIron)
        };

        private sealed class OrderList
        {
            public int Arrows, Bolts, Bandages, Garlic, Lutes;
            public int BatWing, GraveDust, DaemonBlood, NoxCrystal, PigIron;
            public bool Heavy;
            public int Cost { get { return 2 * (Arrows + Bolts) + 5 * Bandages + 3 *
                (Garlic + BatWing + GraveDust + DaemonBlood + NoxCrystal + PigIron) + 21 * Lutes; } }
            public string Needed
            {
                get
                {
                    return (Arrows > 0 ? "화살 " : "") + (Bolts > 0 ? "볼트 " : "") +
                        (Bandages > 0 ? "붕대 " : "") + (Garlic > 0 ? "시약 " : "") +
                        (BatWing + GraveDust + DaemonBlood + NoxCrystal + PigIron > 0 ? "강령 시약 " : "") +
                        (Lutes > 0 ? "악기 " : "") + (Heavy ? "무게 90% " : "");
                }
            }
        }

        private static bool Heavy(PlayerMobile p, int extra = 0)
        {
            return (Mobile.BodyWeight + p.TotalWeight + extra) * 10L >= p.MaxWeight * 9L;
        }

        private static OrderList Needs(PlayerMobile p, AutoHuntSession h)
        {
            var list = new OrderList { Heavy = Heavy(p) };
            var pack = p.Backpack;
            if (!h.Mage && p.Weapon is BaseRanged bow && bow.AmmoType != null)
            {
                var quiver = p.FindItemOnLayer(Layer.Cloak) as BaseQuiver;
                int ammo = pack.GetAmount(bow.AmmoType) + (quiver == null ? 0 : quiver.GetAmount(bow.AmmoType));
                if (ammo <= 100)
                {
                    if (bow.AmmoType == typeof(Arrow)) list.Arrows = 1000 - ammo;
                    if (bow.AmmoType == typeof(Bolt)) list.Bolts = 1000 - ammo;
                }
            }
            if (NeedsHuntBandages(p))
            {
                int count = pack.GetAmount(typeof(Bandage));
                if (count <= 30) list.Bandages = 300 - count;
            }
            if (h.Mage)
            {
                int count = pack.GetAmount(Loot.RegTypes);
                if (count <= 50) list.Garlic = 500 - count;
                if (p.Skills[SkillName.Necromancy].Value >= 20)
                {
                    int amount = pack.GetAmount(typeof(BatWing));
                    if (amount <= 10) list.BatWing = 100 - amount;
                    amount = pack.GetAmount(typeof(GraveDust));
                    if (amount <= 10) list.GraveDust = 100 - amount;
                    amount = pack.GetAmount(typeof(DaemonBlood));
                    if (amount <= 10) list.DaemonBlood = 100 - amount;
                    amount = pack.GetAmount(typeof(NoxCrystal));
                    if (amount <= 10) list.NoxCrystal = 100 - amount;
                    amount = pack.GetAmount(typeof(PigIron));
                    if (amount <= 10) list.PigIron = 100 - amount;
                }
            }
            if (NeedsMusic(p))
            {
                list.Lutes = 3;
                foreach (BaseInstrument inst in pack.FindItemsByType<BaseInstrument>())
                    if (!inst.Deleted && inst.UsesRemaining > 0) { list.Lutes = 0; break; }
            }
            return list;
        }

        internal static void TrackDrop(PlayerMobile owner, Item item, int gold)
        {
            AutoHuntSession h;
            lock (RateLimitLock) Sessions.TryGetValue(owner.Serial, out h);
            if (h == null || !h.ServerMode || h.Trip.InTown || owner.Map != h.Map) return;
            if (gold > 0) h.Trip.Earned = (int)Math.Min(Int32.MaxValue, (long)h.Trip.Earned + gold);
            if (item != null && !item.Deleted && item.Parent == owner.Backpack &&
                !(item is Gold) && !(item is Container) && h.Trip.Looted.Count < 512)
                h.Trip.Looted.Add(item.Serial);
        }

        private static bool StoreDrops(PlayerMobile p, SupplyTrip trip)
        {
            var bank = p.BankBox;
            if (bank == null || bank.Deleted) return false;
            int gold = Math.Min(trip.Earned, Math.Max(0, p.Backpack.GetAmount(typeof(Gold)) - trip.InitialGold));
            if (gold > 0)
            {
                if (!p.Backpack.ConsumeTotal(typeof(Gold), gold)) return false;
                if (!Banker.Deposit(p, gold, false))
                {
                    Banker.Deposit(p.Backpack, gold);
                    return false;
                }
            }
            trip.Earned = 0;
            int stored = 0;
            foreach (Serial serial in trip.Looted)
            {
                Item item = World.FindItem(serial);
                if (item == null || item.Deleted || item.Parent != p.Backpack || !item.Movable ||
                    item.QuestItem || item.Insured || item.Nontransferable || item.BlessedFor != null ||
                    item is Gold || item is Container || item is BaseInstrument || item is Bandage ||
                    item is Arrow || item is Bolt || Array.IndexOf(Loot.RegTypes, item.GetType()) >= 0 ||
                    Array.IndexOf(NecroRegTypes, item.GetType()) >= 0) continue;
                if (!bank.TryDropItem(p, item, false)) return false;
                stored++;
            }
            trip.Looted.Clear();
            p.SendMessage("자동 입고: " + gold + " 골드 / 전리품 " + stored + "묶음");
            return true;
        }

        private static void Stock(List<Item> order, Type type, int count)
        {
            if (count <= 0) return;
            Item item = (Item)Activator.CreateInstance(type);
            order.Add(item);
            item.Amount = count;
        }

        // Plaza bulk orders use fixed shop base prices and do not consume retail NPC stock.
        private static string BuySupplies(PlayerMobile p, OrderList list, int fare)
        {
            var order = new List<Item>();
            try
            {
                Stock(order, typeof(Arrow), list.Arrows);
                Stock(order, typeof(Bolt), list.Bolts);
                Stock(order, typeof(Bandage), list.Bandages);
                Stock(order, typeof(Garlic), list.Garlic);
                Stock(order, typeof(BatWing), list.BatWing);
                Stock(order, typeof(GraveDust), list.GraveDust);
                Stock(order, typeof(DaemonBlood), list.DaemonBlood);
                Stock(order, typeof(NoxCrystal), list.NoxCrystal);
                Stock(order, typeof(PigIron), list.PigIron);
                for (int i = 0; i < list.Lutes; ++i) Stock(order, typeof(Lute), 1);
                int weight = 0, slots = 0;
                foreach (Item item in order)
                {
                    if (!p.Backpack.CheckHold(p, item, false, true, slots, weight)) return "가방 공간 부족";
                    weight += item.PileWeight;
                    slots++;
                }
                if (Heavy(p, weight)) return "보급 후 무게가 90% 이상입니다.";
                int cash = p.Backpack.GetAmount(typeof(Gold)), balance = Banker.GetBalance(p);
                int cost = list.Cost;
                bool payCash = cash >= cost && (cash - cost >= fare || balance >= fare);
                if (!payCash && !(balance >= cost && (balance - cost >= fare || cash >= fare)))
                    return "보급비 또는 복귀비 부족";
                if (cost > 0 && !(payCash ? p.Backpack.ConsumeTotal(typeof(Gold), cost) : Banker.Withdraw(p, cost, false)))
                    return "보급비 결제 실패";
                // Do not merge before the whole order is delivered, so a failed delivery can roll back.
                try
                {
                    foreach (Item item in order)
                    {
                        p.Backpack.DropItem(item);
                        if (item.Parent != p.Backpack) throw new InvalidOperationException("Supply delivery failed");
                    }
                }
                catch
                {
                    foreach (Item item in order) if (!item.Deleted) item.Delete();
                    if (payCash || !Banker.Deposit(p, cost, false)) Banker.Deposit(p.Backpack, cost);
                    throw;
                }
                order.Clear();
                if (cost > 0) p.SendMessage("대량 보급 " + cost + "골드: 화살 " + list.Arrows +
                    " / 볼트 " + list.Bolts + " / 붕대 " + list.Bandages + " / 마늘 " + list.Garlic +
                    " / 강령 시약 " + (list.BatWing + list.GraveDust + list.DaemonBlood + list.NoxCrystal + list.PigIron) +
                    " / 류트 " + list.Lutes);
                return null;
            }
            finally
            {
                foreach (Item item in order) if (!item.Deleted && item.Parent == null) item.Delete();
            }
        }

        private static bool Gather(PlayerMobile p, AutoHuntSession h)
        {
            bool ready = true;
            foreach (Mobile follower in p.AllFollowers)
            {
                if (!(follower is BaseCreature pet) || !OwnedCompanion(p, pet) || pet.Summoned) continue;
                if (pet is IMount mount && mount.Rider == p) continue;
                if (!h.Companions.Contains(pet) && (pet.Map != p.Map || !p.InRange(pet, QueryRange))) continue;
                if (pet.Map != p.Map || pet.IsDeadPet || !pet.Alive ||
                    pet.ControlOrder == OrderType.Stop || pet.ControlOrder == OrderType.Stay) return false;
                if (p.InRange(pet, 3) && (pet.ControlOrder == OrderType.Come ||
                    pet.ControlOrder == OrderType.Guard || pet.ControlOrder == OrderType.Follow)) continue;
                ready = false;
                if (pet.ControlOrder != OrderType.Follow || pet.ControlTarget != p)
                    TryApplyPetOrder(p, 6, unchecked((uint)(int)pet.Serial), 0);
            }
            return ready;
        }

        private static bool SupplyCheck(PlayerMobile p, AutoHuntSession h)
        {
            var trip = h.Trip;
            long now = Core.TickCount;
            if (p.Backpack == null || (now < trip.NextCheck && trip.GatherUntil == 0 &&
                (!AutoDiscordance.SupplyOn(p) || h.Mage || !OutOfAmmo(p)))) return false;
            trip.NextCheck = now + 2000;
            var list = Needs(p, h);
            string warning = list.Needed;
            if (warning != trip.Warning && warning.Length > 0) p.SendMessage("보급 알림: " + warning);
            trip.Warning = warning;
            if (warning.Length == 0 || !AutoDiscordance.SupplyOn(p))
            { trip.GatherUntil = 0; return false; }
            if (trip.GatherUntil == 0) trip.GatherUntil = now + 20000;
            if (now >= trip.GatherUntil)
            { EndHunt(p, h, "보급 대기 초과: 전투 상태와 펫 거리를 확인하세요."); return true; }
            if (!h.Mage && OutOfAmmo(p) && p.Combatant is BaseCreature victim && !victim.Controlled)
                p.Combatant = null;
            if (p.Hidden || p.Frozen || p.Paralyzed || p.Spell != null || p.Target != null ||
                p.Holding != null || p.HasTrade || BandageContext.GetContext(p) != null ||
                p.Combatant != null || Server.Spells.SpellHelper.CheckCombat(p)) return p.Combatant == null;
            if (!Gather(p, h)) return true;
            trip.Origin = p.Location;
            trip.Fare = Server.Custom.DungeonTravel.SupplyFare(h.Map, trip.Origin, out trip.Floor);
            if (trip.Fare < 0 || (trip.Floor == null &&
                !Server.Spells.SpellHelper.CheckTravel(p, h.Map, trip.Origin, Server.Spells.TravelCheckType.RecallTo)))
            { EndHunt(p, h, "이 지역은 자동 복귀를 지원하지 않습니다."); return true; }
            if ((long)p.Backpack.GetAmount(typeof(Gold)) + Banker.GetBalance(p) < 2000 + trip.Fare + list.Cost)
            { EndHunt(p, h, "왕복 이동비와 보급비가 부족합니다."); return true; }
            Server.Custom.DungeonTravel.TryTravelTown(p, 0);
            if (p.Map != Map.Trammel || !p.InRange(new Point3D(1601, 1568, 20), 8) ||
                (p.Map == h.Map && p.Location == trip.Origin))
            { EndHunt(p, h, "브리튼 이동 실패"); return true; }
            trip.InTown = true;
            trip.Plaza = p.Location;
            trip.ReturnAt = now + 3000;
            trip.GatherUntil = 0;
            return true;
        }

        private static void SupplyReturn(PlayerMobile p, AutoHuntSession h)
        {
            var trip = h.Trip;
            if (!AutoDiscordance.SupplyOn(p) || !p.Alive || p.Map != Map.Trammel || p.Location != trip.Plaza ||
                p.Backpack == null || p.Holding != null || p.HasTrade || p.Warmode || p.Combatant != null ||
                p.Spell != null || p.Target != null || p.Frozen || p.Paralyzed)
            { EndHunt(p, h, "보급 중단: 상태 또는 위치 변경"); return; }
            if (Core.TickCount < trip.ReturnAt) return;
            if (!Gather(p, h)) { EndHunt(p, h, "펫 동행 불가"); return; }
            if (BandageContext.GetContext(p) != null || AutoDiscordance.ShouldReturn(p))
            { EndHunt(p, h, "회복 상태 확인 필요"); return; }
            if (!StoreDrops(p, trip)) { EndHunt(p, h, "은행 공간 또는 입금 확인 필요"); return; }
            string failure = BuySupplies(p, Needs(p, h), trip.Fare);
            if (failure != null) { EndHunt(p, h, failure); return; }
            AutoDiscordance.OnHuntStarted(p);
            Server.Custom.DungeonTravel.ResumeHunt(p, h.Map, trip.Origin, trip.Fare, trip.Floor);
            if (p.Map != h.Map || !p.InRange(trip.Origin, 6) || !h.Contains(p.Location) ||
                (p.Map == Map.Trammel && p.Location == trip.Plaza))
            { EndHunt(p, h, "사냥터 복귀 실패: 브리튼에서 확인하세요."); return; }
            trip.InitialGold = p.Backpack.GetAmount(typeof(Gold));
            trip.InTown = false;
            trip.NextCheck = Core.TickCount + 2000;
            trip.Warning = null;
            h.Focus = null;
            h.Search.Fight();
            p.Warmode = true;
            p.SendMessage("자동 보급 완료: 원래 사냥을 재개합니다.");
        }

        private static bool OutOfAmmo(PlayerMobile owner)
        {
            if (!(owner.Weapon is BaseRanged bow) || bow.AmmoType == null) return false;
            var quiver = owner.FindItemOnLayer(Layer.Cloak) as BaseQuiver;
            return (quiver == null || quiver.GetAmount(bow.AmmoType) == 0) &&
                (owner.Backpack == null || owner.Backpack.GetAmount(bow.AmmoType) == 0);
        }

        private static void BeginRetreat(PlayerMobile owner, AutoHuntSession session, string reason)
        {
            if (session.Retreating) return;
            session.Retreating = true;
            session.Emergency = true;
            session.RetreatUntil = Core.TickCount + 20000;
            session.NextRetreatAttempt = 0;
            session.Focus = null;
            owner.Combatant = null;
            owner.Warmode = false;
            owner.SendMessage(reason);
        }

        // A state effect never competes with an offensive action. Poison and
        // bleeding are handed to native cure/bandage paths; immobilization and
        // healing-block effects hold combat until the player is safe again.
        private static bool RecoverFromStatus(PlayerMobile owner, AutoHuntSession session, long now)
        {
            bool poison=owner.Poisoned;
            bool bleeding=BleedAttack.IsBleeding(owner);
            bool immobilized=owner.Frozen || owner.Paralyzed;
            bool healingBlocked=MortalStrike.IsWounded(owner) && owner.HitsMax > 0 &&
                owner.Hits * 100L <= owner.HitsMax * Math.Max(50,AutoDiscordance.Profile(owner).Self + 10L);
            if (!poison && !bleeding && !immobilized && !healingBlocked)
            {
                session.StatusSince=0;
                return false;
            }
            if (session.StatusSince==0) session.StatusSince=now;
            session.Focus=null;
            if (owner.Combatant is BaseCreature) owner.Combatant=null;
            if (immobilized)
            {
                Diagnose(session,"마비·동결: 공격 중단",now);
                if (owner.HitsMax > 0 && owner.Hits * 100L <= owner.HitsMax *
                    (long)AutoDiscordance.Profile(owner).Return)
                    BeginRetreat(owner,session,"마비·동결 위험: 공격을 중단하고 후퇴합니다.");
                return true;
            }
            if (poison && session.Mage && MageCare(owner,session,now))
            {
                Diagnose(session,"중독: 해독 우선",now);
                return true;
            }
            if ((bleeding || !session.Mage) && AutoDiscordance.Stabilize(owner))
            {
                Diagnose(session,bleeding ? "출혈: 지혈 우선" : "상태 회복 우선",now);
                return true;
            }
            if (healingBlocked) Diagnose(session,"치유 차단: 공격 중단",now);
            else if (poison) Diagnose(session,"중독: 해독 대기",now);
            else Diagnose(session,"출혈: 지혈 대기",now);
            if (owner.HitsMax > 0 && owner.Hits * 100L <= owner.HitsMax *
                (long)AutoDiscordance.Profile(owner).Return && now-session.StatusSince >= 1500)
                BeginRetreat(owner,session,"상태이상 위기: 공격을 중단하고 후퇴합니다.");
            return true;
        }

        private static bool StopIfNeeded(NetState state, PlayerMobile owner, AutoHuntSession session, bool petDanger = false)
        {
            bool retreat = petDanger || AutoDiscordance.ShouldReturn(owner);
            if (!retreat && !session.Retreating && (session.Mage || !OutOfAmmo(owner))) return false;
            if (session.ServerMode && (retreat || session.Retreating))
            {
                if (!session.Retreating)
                    BeginRetreat(owner,session,petDanger ? "펫 위급: 안전한 곳으로 후퇴하고 귀환합니다." :
                        "체력 위급: 공격을 중단하고 안전한 곳으로 후퇴합니다.");
                RetreatTick(owner,session);
                return true;
            }
            lock (RateLimitLock)
            {
                if (!Sessions.TryGetValue(owner.Serial, out var active) || active != session) return true;
                Sessions.Remove(owner.Serial);
            }
            if (!session.ServerMode) state.Send(new AutoHuntSessionResultPacket(3,true,0));
            owner.Combatant = null;
            owner.Warmode = false;
            if (!retreat)
                owner.SendMessage("자동사냥 중지: 가방과 화살통에 맞는 화살 또는 볼트가 없습니다.");
            else
            {
                var map = owner.Map; var loc = owner.Location;
                Server.Custom.DungeonTravel.TryTravelTown(owner,0);
                if (owner.Map == map && owner.Location == loc) owner.SendMessage("귀환 실패: 자동사냥 중지");
            }
            return true;
        }

        private static bool HasPlayerCombat(PlayerMobile p)
        {
            if (p.Combatant is PlayerMobile || p.Combatant is BaseCreature fight && fight.GetMaster() is PlayerMobile)
                return true;
            DateTime recent=DateTime.UtcNow.AddSeconds(-30);
            foreach (var aggression in p.Aggressors)
                if (aggression.LastCombatTime >= recent && aggression.Attacker is PlayerMobile) return true;
            foreach (var aggression in p.Aggressed)
                if (aggression.LastCombatTime >= recent && aggression.Defender is PlayerMobile) return true;
            return false;
        }

        private static void RetreatTick(PlayerMobile p,AutoHuntSession h)
        {
            if (!ActiveOwner(p.NetState,p) || !p.Alive || p.Map != h.Map ||
                !h.Contains(p.Location) || Core.TickCount >= h.RetreatUntil)
            { EndHunt(p,h,"긴급 후퇴 종료: 안전한 위치와 이동비를 확인하세요."); return; }
            if (HasPlayerCombat(p) || p.Hidden || p.HasTrade || p.Holding != null)
            { EndHunt(p,h,"수동 조작 또는 플레이어 전투: 긴급 후퇴 종료"); return; }
            p.Combatant = null;
            p.Warmode = false;
            long now = Core.TickCount;
            bool petsReady = Gather(p,h);
            // Continue native healing, but never issue an attack during a retreat.
            if (!p.Frozen && !p.Paralyzed && p.Spell == null && p.Target == null &&
                BandageContext.GetContext(p) == null && now >= h.NextRetreatAttempt)
            {
                h.NextRetreatAttempt = now + 3500;
                if (petsReady || h.RetreatUntil - now <= 12000)
                {
                    Map before = p.Map; Point3D loc = p.Location;
                    Server.Custom.DungeonTravel.TryTravelTown(p,0);
                    if (p.Map != before || p.Location != loc)
                    { EndHunt(p,h,"긴급 귀환 완료"); return; }
                }
            }
            if (p.Frozen || p.Paralyzed || p.Spell != null || p.Target != null ||
                (BandageContext.GetContext(p) is BandageContext care && care.Patient != p)) return;
            // Prefer traversable tiles that increase separation from actual aggressors,
            // and avoid nearby idle hostiles rather than drawing another group.
            var threats = new List<BaseCreature>();
            var nearby = p.GetMobilesInRange(12);
            try
            {
                foreach (Mobile m in nearby)
                    if (m is BaseCreature mob && mob.Alive && !mob.Deleted && !mob.Controlled &&
                        !mob.Summoned && !mob.Blessed && mob.GetMaster() == null &&
                        (mob.Combatant == p || AttackingPet(p,mob) || mob.Karma < 0 && mob.IsEnemy(p)))
                        threats.Add(mob);
            }
            finally { nearby.Free(); }
            if (threats.Count == 0) return;
            int best = -1;
            double bestScore = RetreatDistance(p.Location, threats);
            for (int d=0;d<8;d++)
            {
                Direction dir=(Direction)d;
                if (!p.CheckMovement(dir,out int z)) continue;
                int x=p.X,y=p.Y;
                Server.Movement.Movement.Offset(dir,ref x,ref y);
                Point3D pos=new Point3D(x,y,z);
                if (!h.Contains(pos) || h.Avoids(p.Location,pos) || Portal(p.Map,pos)) continue;
                double score=RetreatDistance(pos,threats);
                if (score > bestScore) { bestScore=score; best=d; }
            }
            if (best>=0) Step(p,h.Center,h.Radius,(Direction)best);
        }

        private static double RetreatDistance(Point3D pos,List<BaseCreature> threats)
        {
            double min=100,sum=0;
            foreach (BaseCreature mob in threats)
            {
                double dx=pos.X-mob.X,dy=pos.Y-mob.Y;
                double distance=Math.Sqrt(dx*dx+dy*dy);
                min=Math.Min(min,distance); sum+=Math.Min(12,distance);
            }
            return min*10+sum/Math.Max(1,threats.Count);
        }

        private static bool Low(BaseCreature pet, int percent)
        {
            return pet.HitsMax > 0 && pet.Hits * 100L <= pet.HitsMax * (long)percent;
        }

        private static bool AttackingPet(PlayerMobile p, BaseCreature enemy)
        {
            return enemy.Combatant is BaseCreature pet && OwnedCompanion(p, pet) &&
                pet.Alive && !pet.Deleted && !pet.IsDeadPet && !pet.IsStabled;
        }

        private static void HuntKill(CreatureDeathEventArgs e)
        {
            if (!(e.Creature is BaseCreature mob) || mob.Controlled || mob.Summoned ||
                mob is BaseVendor || mob is BaseFactionGuard || mob.NoKillAwards) return;
            var owner = e.Killer as PlayerMobile;
            if (e.Killer is BaseCreature pet && (pet.Controlled || pet.Summoned))
                owner = (pet.ControlMaster ?? pet.SummonMaster) as PlayerMobile;
            if (owner == null || !Hunting(owner) || owner.Map != mob.Map || !owner.InRange(mob, QueryRange)) return;
            AutoHuntSession h;
            lock (RateLimitLock) Sessions.TryGetValue(owner.Serial, out h);
            if (h != null && h.Contains(mob.Location))
            {
                h.Search.RecordKill(mob.Location, owner.Location, Core.TickCount);
                if (h.ServerMode) { h.LootUntil = Core.TickCount + 12000; h.Drop = null; h.WaitLoot = false; }
            }
        }

        private static void PetDeath(CreatureDeathEventArgs e)
        {
            if (!(e.Creature is BaseCreature pet) || pet.Summoned ||
                !(pet.ControlMaster is PlayerMobile owner)) return;
            AutoHuntSession h;
            lock (RateLimitLock) Sessions.TryGetValue(owner.Serial, out h);
            if (h != null && h.ServerMode && AutoDiscordance.StopOnDeath(owner) &&
                (h.Companions.Contains(pet) || (pet.Map == owner.Map && owner.InRange(pet, QueryRange))))
                EndHunt(owner, h, "펫 사망: " + pet.Name);
        }

        private static bool ProtectPets(PlayerMobile p, AutoHuntSession h)
        {
            long now = Core.TickCount;
            BaseCreature worst = null;
            h.Lagging = null;
            h.Recovering.RemoveWhere(pet => pet.Deleted || pet.ControlMaster != p ||
                pet.IsStabled || pet.IsDeadPet ||
                (!Low(pet, 70) && !(BandageContext.GetContext(p) is BandageContext care && care.Patient == pet)));
            // Bonded ghosts stay in AllFollowers and skip the ordinary death event.
            foreach (Mobile m in p.AllFollowers)
            {
                if (!(m is BaseCreature pet) || !OwnedCompanion(p, pet) || pet.IsStabled ||
                    (pet is IMount mount && mount.Rider != null)) continue;
                bool summon = pet.Summoned && pet.SummonMaster == p;
                if (summon)
                {
                    if (pet.Alive && pet.Map == p.Map && h.Contains(pet.Location)) h.Companions.Add(pet);
                    continue;
                }
                if (!pet.Alive || pet.IsDeadPet)
                {
                    if (h.Companions.Remove(pet) && AutoDiscordance.StopOnDeath(p))
                    { EndHunt(p, h, "펫 사망: " + pet.Name); return true; }
                    continue;
                }
                if (pet.Map != p.Map || !h.Contains(pet.Location) || (!p.InRange(pet, QueryRange) && !h.Companions.Contains(pet))) continue;
                h.Companions.Add(pet);
                if (Low(pet, 40)) h.Recovering.Add(pet);
                // A pet is pulled back with Come while it is being treated. Once
                // treatment is finished and it is safely above the recovery
                // threshold, explicitly resume the current hunt target instead
                // of leaving it following the owner indefinitely.
                if (h.Recovering.Contains(pet) && !Low(pet, 70) &&
                    !(BandageContext.GetContext(p) is BandageContext activeCare && activeCare.Patient == pet))
                {
                    h.Recovering.Remove(pet);
                    if (!h.Emergency && h.Focus is BaseCreature resumed && resumed.Alive &&
                        !resumed.Deleted && NextEnemy(p, resumed, h))
                    {
                        TryApplyPetOrder(p, 1, unchecked((uint)(int)pet.Serial),
                            unchecked((uint)(int)resumed.Serial));
                    }
                }
                if (Low(pet, 40) && (worst == null || pet.Hits * (long)worst.HitsMax < worst.Hits * (long)pet.HitsMax))
                    worst = pet;
                bool following = pet.ControlOrder == OrderType.Follow && pet.ControlTarget == p;
                bool managed = following || pet.ControlOrder == OrderType.Attack || pet.ControlOrder == OrderType.Guard;
                if (managed && !p.InRange(pet, 10) && (following || h.Recovering.Contains(pet) ||
                    pet.Combatant == null || !pet.Combatant.Alive)) h.Lagging = pet;
                if (!managed || !h.Recovering.Contains(pet) || !p.InRange(pet, 14) ||
                    now < h.NextRecall || (following && pet.Combatant == null)) continue;
                if (TryApplyPetOrder(p, 6, unchecked((uint)(int)pet.Serial), 0))
                    pet.Combatant = null;
                h.NextRecall = now + 300;
            }
            h.Companions.RemoveWhere(pet => pet.Deleted || pet.ControlMaster != p || pet.IsStabled);
            if (worst == null || (!h.Emergency && !Low(worst, 20)))
            {
                if (h.Emergency) p.SendMessage("펫 위기 해제: 사냥을 재개합니다.");
                h.Emergency = false;
                return false;
            }
            if (!h.Emergency)
            {
                h.PetEscapeAt = now + 4500;
                h.RescueDeadline = now + 20000;
                p.SendMessage("펫 체력 20% 이하: 공격을 멈추고 치료합니다.");
            }
            h.Emergency = true;
            if (p.Combatant is BaseCreature foe && !foe.Controlled) p.Combatant = null;
            h.Focus = null;
            if (AutoDiscordance.EscapeEnabled(p) && Low(worst, 20) &&
                worst.ControlOrder != OrderType.Stop && worst.ControlOrder != OrderType.Stay &&
                (Low(worst, 10) || now >= h.PetEscapeAt || !AutoDiscordance.TreatPets(p) ||
                 p.Backpack == null || p.Backpack.GetAmount(typeof(Bandage)) == 0))
            {
                if (p.InRange(worst, 3) && (worst.ControlOrder == OrderType.Follow ||
                    worst.ControlOrder == OrderType.Come || worst.ControlOrder == OrderType.Guard))
                    return StopIfNeeded(p.NetState, p, h, true);
                if (now < h.PetEscapeAt + 4500 && !p.Paralyzed && !p.Frozen && !p.Hidden &&
                    p.Spell == null && p.Target == null && p.Holding == null && !p.HasTrade)
                {
                    if (!p.InRange(worst, 3) && BandageContext.GetContext(p) == null)
                        Walk(p, h, worst.Location, 3);
                    return true;
                }
            }
            if (BandageContext.GetContext(p) == null && (!AutoDiscordance.TreatPets(p) ||
                p.Backpack == null || p.Backpack.GetAmount(typeof(Bandage)) == 0))
            { EndHunt(p, h, "펫 위급: 자동 치료 설정과 붕대를 확인하세요."); return true; }
            if (BandageContext.GetContext(p) != null) h.RescueDeadline = now + 20000;
            if (now >= h.RescueDeadline)
            { EndHunt(p, h, "위급한 펫에게 접근하거나 치료할 수 없습니다."); return true; }
            if (p.Spell == null && p.Target == null && !p.Hidden && !p.Paralyzed && !p.Frozen &&
                !p.HasTrade && p.Holding == null && BandageContext.GetContext(p) == null &&
                (!p.InRange(worst, 8) || !p.InLOS(worst))) Walk(p, h, worst.Location);
            return true;
        }

        private sealed class Hazard
        {
            public Map Map;
            public Point3D Center;
            public long Until;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlayerMobile, List<Hazard>> DangerMemory =
            new System.Runtime.CompilerServices.ConditionalWeakTable<PlayerMobile, List<Hazard>>();

        private static bool Boss(BaseCreature mob)
        {
            return mob is BaseChampion || mob is BasePeerless || mob.IsParagon || mob.HitsMax >= 2000;
        }

        private static bool Closer(Point3D from, Point3D to, Point3D center, int radius)
        {
            if (Math.Abs(to.Z - center.Z) > 16) return false;
            int d = Gap(to,center);
            return d <= radius && (Math.Abs(from.Z - center.Z) > 16 || d < Gap(from,center));
        }

        private static bool Rival(PlayerMobile p, Mobile m)
        {
            if (m is BaseCreature pet) m = pet.GetMaster();
            if (!(m is PlayerMobile other) || other == p || other.Hidden || !other.Alive ||
                other.Map != p.Map || !p.InRange(other,QueryRange) || !p.CanSee(other)) return false;
            var party = Server.Engines.PartySystem.Party.Get(p);
            return party == null || !party.Contains(other);
        }

        private static bool Claimed(PlayerMobile p, AutoHuntSession h, BaseCreature mob)
        {
            if (!h.ServerMode || mob.Combatant == p || AttackingPet(p,mob)) return false;
            return h.Claims.Contains(mob.Serial) || Rival(p,mob.Combatant as Mobile);
        }

        // Bounded per-session observations; never change native damage or player skills.
        private sealed class CombatLearning
        {
            public double Value;
            public int Count;
            public long Until;
        }

        private static void Remember<TKey>(Dictionary<TKey,CombatLearning> table,TKey key,double value,long now)
        {
            if (value <= 0 || double.IsNaN(value) || double.IsInfinity(value)) return;
            if (!table.TryGetValue(key,out var row) || now >= row.Until)
            {
                if (table.Count >= 96) table.Clear();
                table[key] = row = new CombatLearning { Value = value };
            }
            else row.Value = row.Value * .75 + value * .25;
            row.Count = Math.Min(100,row.Count + 1);
            row.Until = now + 600000;
        }

        private static string SpellKey(BaseCreature foe,int id)
        { return foe.GetType().FullName + ":" + id; }

        // Direct spell results learn the exact spell; this second, smaller table
        // lets Fireball teach Flame Strike (and Lightning teach Energy Bolt) on
        // the same monster type without pretending that their base damage matches.
        private static int SpellElement(int id)
        {
            if (id == ArrowSpell || id == Fireball || id == FlameStrike || id == Explosion) return 1; // fire
            if (id == Lightning || id == EnergyBolt) return 2; // energy
            if (id == MindBlast) return 3; // cold
            return 0;
        }

        private static string ElementKey(BaseCreature foe,int id)
        { return foe.GetType().FullName + ":e" + SpellElement(id); }

        private static double LearnedScale(AutoHuntSession h,BaseCreature foe,int id,long now)
        {
            return h.LearnedSpells.TryGetValue(SpellKey(foe,id),out var row) && row.Count >= 2 && now < row.Until
                ? Math.Max(.35,Math.Min(2.5,row.Value)) : 1;
        }

        private static double LearnedElementScale(AutoHuntSession h,BaseCreature foe,int id,long now)
        {
            int element=SpellElement(id);
            return element != 0 && h.ElementSpells.TryGetValue(ElementKey(foe,id),out var row) &&
                row.Count >= 3 && now < row.Until ? Math.Max(.45,Math.Min(2.0,row.Value)) : 1;
        }

        private static void ObserveSpell(PlayerMobile p,AutoHuntSession h,BaseCreature foe,int id,double estimate,Mobile victim,int damage)
        {
            lock (RateLimitLock)
                if (!Sessions.TryGetValue(p.Serial,out var active) || active != h) return;
            // Fatal hits are capped by remaining HP; never train on that biased result.
            if (victim != foe || foe.Deleted || !foe.Alive || foe.Controlled || foe.Summoned ||
                foe.GetMaster() != null || !p.Alive || p.Map != foe.Map || h.Retreating ||
                !AutoDiscordance.Profile(p).Allows(27)) return;
            double scale=Math.Max(.2,Math.Min(3,damage/Math.Max(1,estimate)));
            long now=Core.TickCount;
            Remember(h.LearnedSpells,SpellKey(foe,id),scale,now);
            if (SpellElement(id) != 0) Remember(h.ElementSpells,ElementKey(foe,id),scale,now);
        }

        private static void LearnOutgoing(PlayerMobile p,AutoHuntSession h,long now)
        {
            BaseCreature foe=h.Focus;
            if (!AutoDiscordance.Profile(p).Allows(27) || foe==null || foe.Deleted || !foe.Alive ||
                foe.Controlled || foe.Summoned || foe.GetMaster()!=null || foe.Map!=p.Map)
            { h.LearnedTarget=null; return; }
            int total=0;
            foreach (var e in foe.DamageEntries)
                if (e.Damager==p || e.Damager is BaseCreature pet && pet.Controlled && pet.ControlMaster==p)
                    total += Math.Max(0,e.DamageGiven);
            long elapsed=now-h.LastDamageTime;
            if (h.LearnedTarget==foe && elapsed>=300 && elapsed<=2500 && total>h.LastOwnDamage)
                Remember(h.Outgoing,foe.GetType(),(total-h.LastOwnDamage)*1000.0/elapsed,now);
            h.LearnedTarget=foe; h.LastOwnDamage=total; h.LastDamageTime=now;
        }

        private static void Diagnose(AutoHuntSession h,string reason,long now)
        {
            h.Diagnostic=reason;
            h.DiagnosticUntil=now+2500;
        }

        internal static void PrintHuntDiagnosis(PlayerMobile p)
        {
            AutoHuntSession h;
            lock (RateLimitLock) Sessions.TryGetValue(p.Serial,out h);
            if (h==null) { p.SendMessage("자동사냥 중지 상태입니다."); return; }
            p.SendMessage("자동사냥: "+HuntStatus(p)+" / 마지막 진단: "+(h.Diagnostic ?? "없음"));
            p.SendMessage("학습 기록: 주문 "+h.LearnedSpells.Count+"종, 속성 "+h.ElementSpells.Count+
                "종, 받은 피해 "+h.Incoming.Count+"종, 가한 피해 "+h.Outgoing.Count+"종");
            p.SendMessage("전방 펫: "+(h.Tank?.Name ?? "없음")+" / 후방 지원: "+(h.Support?.Name ?? "없음"));
        }

        private static bool SafeMeditation(PlayerMobile p,AutoHuntSession h,long now)
        {
            if (!AutoDiscordance.Profile(p).Allows(22) || h.Emergency || h.Defending || h.Retreating ||
                h.Trip.GatherUntil!=0 || h.Recovering.Count!=0 || p.Combatant!=null || p.Poisoned ||
                p.Hits*100L<=Math.Max(1,p.HitsMax)*60L || p.ManaMax<=0 || p.Mana*100L>=p.ManaMax*85L ||
                p.Skills[SkillName.Meditation].Value<=0 || p.Spell!=null || p.Target!=null ||
                BandageContext.GetContext(p)!=null || AutoDiscordance.HasPendingPetCare(p) ||
                HasPlayerCombat(p) || !Meditation.CheckOkayHolding(p.FindItemOnLayer(Layer.OneHanded)) ||
                !Meditation.CheckOkayHolding(p.FindItemOnLayer(Layer.TwoHanded))) return false;
            // Skill handler may unequip held items; the checks above forbid that path.
            var nearby=p.GetMobilesInRange(10);
            try
            {
                foreach (Mobile m in nearby)
                    if (m is BaseCreature mob && mob.Alive && !mob.Deleted && !mob.Controlled &&
                        !mob.Summoned && mob.GetMaster()==null &&
                        (mob.Combatant==p || AttackingPet(p,mob) ||
                         mob.Karma<0 && mob.FightMode!=FightMode.None && mob.IsEnemy(p) && p.InRange(mob,8)))
                        return false;
            }
            finally { nearby.Free(); }
            if (p.Meditating && now<h.MeditationUntil) return true;
            if (now<h.MeditationRetry || now<p.NextSkillTime || p.Mana*100L>=p.ManaMax*65L) return false;
            h.MeditationRetry=now+15000;
            if (!p.UseSkill(SkillName.Meditation) || !p.Meditating)
            { Diagnose(h,"명상 실패: 기술·방어구 확인",now); return false; }
            h.MeditationUntil=now+12000;
            Diagnose(h,"명상 중",now);
            return true;
        }

        private static bool RolePet(PlayerMobile p,AutoHuntSession h,BaseCreature pet)
        {
            bool summon = pet != null && pet.Summoned && pet.SummonMaster == p;
            return pet!=null && !pet.Deleted && pet.Alive &&
                ((pet.Controlled && pet.ControlMaster==p) || summon) &&
                !pet.IsDeadPet && !pet.IsStabled && (summon || pet.Commandable) &&
                pet.AIObject!=null && pet.Map==p.Map && p.InRange(pet,14) && h.Contains(pet.Location) &&
                !(pet is IMount mount && mount.Rider!=null) && !h.Recovering.Contains(pet) &&
                !(pet.Combatant is PlayerMobile) &&
                !(pet.Combatant is BaseCreature rival && rival.GetMaster() is PlayerMobile && rival.GetMaster()!=p) &&
                !(pet.ControlTarget is PlayerMobile other && other!=p) &&
                (summon || pet.ControlOrder==OrderType.Guard || pet.ControlOrder==OrderType.Attack ||
                 pet.ControlOrder==OrderType.Follow && pet.ControlTarget==p);
        }

        private static bool OwnedCompanion(PlayerMobile owner, BaseCreature creature)
        {
            return creature != null && !creature.Deleted &&
                ((creature.Controlled && creature.ControlMaster == owner) ||
                 (creature.Summoned && creature.SummonMaster == owner));
        }

        private static double PetToughness(BaseCreature pet)
        {
            double resist=(pet.PhysicalResistance+pet.FireResistance+pet.ColdResistance+pet.PoisonResistance+pet.EnergyResistance)/5.0;
            return pet.HitsMax*(1+Math.Max(0,resist)/100.0)*Math.Max(.2,(double)pet.Hits/Math.Max(1,pet.HitsMax));
        }

        private static void RefreshRoles(PlayerMobile p,AutoHuntSession h,long now)
        {
            if (now<h.NextRole) return;
            h.NextRole=now+2000;
            BaseCreature tank=null,support=null;
            double best=0;
            int health=Math.Max(1,p.Hits), count=0;
            foreach (Mobile m in p.AllFollowers)
                if (m is BaseCreature pet && RolePet(p,h,pet))
                {
                    health+=Math.Max(0,pet.Hits);
                    if (Low(pet,40)) continue;
                    ++count;
                    double tough=PetToughness(pet);
                    if (tough>best) { tank=pet; best=tough; }
                }
            h.TeamHealth=health;
            if (count<2 || !AutoDiscordance.Profile(p).Allows(25)) { h.Tank=h.Support=null; return; }
            // Preserve the current assignment unless a substantially better tank is available.
            if (RolePet(p,h,h.Tank) && !Low(h.Tank,40) && PetToughness(h.Tank)>=best*.8) tank=h.Tank;
            double magic=60;
            foreach (Mobile m in p.AllFollowers)
                if (m is BaseCreature pet && pet!=tank && RolePet(p,h,pet) && !Low(pet,40) &&
                    pet.Skills[SkillName.Magery].Value>=magic && pet.ManaMax>=20)
                { support=pet; magic=pet.Skills[SkillName.Magery].Value; }
            h.Tank=tank; h.Support=support;
        }

        private static bool RearSupport(PlayerMobile p,AutoHuntSession h,BaseCreature pet)
        {
            return h!=null && h.ServerMode && AutoDiscordance.Profile(p).Allows(25) &&
                pet!=null && pet==h.Support && RolePet(p,h,pet) && RolePet(p,h,h.Tank) &&
                !Low(pet,40) && !Low(h.Tank,40);
        }

        private static void SupportTank(PlayerMobile p,AutoHuntSession h,long now)
        {
            var pet=h.Support; var tank=h.Tank;
            if (now<h.NextSupport || h.Emergency || h.Retreating || h.Trip.GatherUntil!=0 ||
                !p.Alive || !p.Warmode || p.Hidden || p.Frozen || p.Paralyzed || HasPlayerCombat(p) ||
                !AutoDiscordance.Profile(p).Allows(9) || !RearSupport(p,h,pet) ||
                !Low(tank,60) || p.Hits*100L<=Math.Max(1,p.HitsMax)*30L || tank.Poisoned || MortalStrike.IsWounded(tank) ||
                pet.Frozen || pet.Paralyzed || pet.Spell!=null || pet.Target!=null ||
                now<pet.NextSpellTime || pet.Mana<25 || !pet.InRange(tank,10) ||
                !pet.CanSee(tank) || !pet.InLOS(tank) || !pet.CanBeBeneficial(tank,false,false)) return;
            h.NextSupport=now+15000;
            var spell=new Server.Spells.Fourth.GreaterHealSpell(pet,null);
            spell.InstantTarget=tank;
            spell.HuntCastGuard=() =>
            {
                lock (RateLimitLock)
                    if (!Sessions.TryGetValue(p.Serial,out var active) || active!=h) return false;
                return p.Alive && p.Warmode && !p.Hidden && !HasPlayerCombat(p) &&
                    !h.Retreating && !h.Trip.InTown && !h.Emergency && RearSupport(p,h,pet) &&
                    tank==h.Tank && Low(tank,60) && !tank.Poisoned && !MortalStrike.IsWounded(tank) &&
                    pet.InRange(tank,10) && pet.CanSee(tank) && pet.InLOS(tank) &&
                    pet.CanBeBeneficial(tank,false,false) && pet.Mana>=spell.PreviewHuntMana(spell.GetMana());
            };
            if (spell.Cast()) p.SendMessage("지원 펫 "+pet.Name+"이(가) 전방 펫을 치유합니다.");
        }

        private static bool AvoidThreat(PlayerMobile p,AutoHuntSession h,BaseCreature mob,long now)
        {
            var profile=AutoDiscordance.Profile(p);
            if (!profile.Allows(26) || (Boss(mob) && profile.EngageBoss)) return false;
            double hp=Math.Max(1,p.Hits), team=Math.Max(hp,h.TeamHealth);
            double burst=Math.Max(0,mob.DamageMax);
            if (profile.Allows(27) && h.Incoming.TryGetValue(mob.GetType(),out var received) &&
                received.Count>=2 && now<received.Until) burst=Math.Max(burst,received.Value);
            bool avoid=burst>=hp*.75 && mob.HitsMax>=team*1.5 ||
                mob.HitsMax>team*4 && burst>=hp*.35;
            if (profile.Allows(27) && h.Outgoing.TryGetValue(mob.GetType(),out var dealt) &&
                dealt.Count>=3 && now<dealt.Until && burst>=hp*.35 && mob.Hits/Math.Max(1,dealt.Value)>60) avoid=true;
            if (avoid && h.Bosses.Count<8 && !h.Bosses.Contains(mob.Location)) h.Bosses.Add(mob.Location);
            return avoid;
        }

        private static int SlayerMatch(SlayerName name,Mobile enemy)
        {
            var entry=SlayerGroup.GetEntryByName(name);
            if (entry==null || !entry.Slays(enemy)) return 0;
            return entry==entry.Group.Super ? 2 : 3;
        }

        private static int SlayerMatch(Item item,Mobile enemy)
        {
            if (item is BaseWeapon w) return Math.Max(SlayerMatch(w.Slayer,enemy),SlayerMatch(w.Slayer2,enemy));
            if (item is Spellbook b) return Math.Max(SlayerMatch(b.Slayer,enemy),SlayerMatch(b.Slayer2,enemy));
            return 0;
        }

        internal static BaseInstrument BestHuntInstrument(PlayerMobile p,Mobile enemy,BaseInstrument fallback)
        {
            AutoHuntSession h;
            lock (RateLimitLock) Sessions.TryGetValue(p.Serial,out h);
            if (h==null || !h.ServerMode || enemy==null || p.Backpack==null ||
                !AutoDiscordance.Profile(p).Allows(24)) return fallback;
            BaseInstrument best=null;
            double score=double.MaxValue;
            foreach (var inst in p.Backpack.FindItemsByType<BaseInstrument>())
                if (!inst.Deleted && inst.UsesRemaining>0 && inst.IsChildOf(p.Backpack))
                {
                    double value=inst.GetDifficultyFor(enemy);
                    if (value<score || value==score && inst==fallback) { best=inst; score=value; }
                }
            return best ?? fallback;
        }

        private static bool SafeGearSwap(PlayerMobile p,Item old,Item next)
        {
            if (p.Backpack==null || old==null || next==null || old.Deleted || next.Deleted ||
                !old.Movable || !next.Movable || old.Parent!=p || next.Parent!=p.Backpack ||
                old.Layer!=next.Layer || !p.Backpack.CheckHold(p,old,false,true) ||
                !p.Backpack.TryDropItem(p,old,false)) return false;
            if (p.EquipItem(next)) return true;
            // Never drop either item onto the ground. Native restrictions still apply.
            p.EquipItem(old);
            return false;
        }

        private static void RestoreSlayer(PlayerMobile p,AutoHuntSession h)
        {
            if (h.AutoSlayer!=null && h.OriginalSlayer!=null &&
                SafeGearSwap(p,h.AutoSlayer,h.OriginalSlayer))
                h.AutoSlayer=h.OriginalSlayer=null;
        }

        private static void TrySlayerGear(PlayerMobile p,AutoHuntSession h,BaseCreature foe,long now)
        {
            if (now<h.NextSlayer || p.Combatant!=null || h.Defending || h.Emergency || h.Retreating ||
                HasPlayerCombat(p) || p.Spell!=null || p.Target!=null || p.Backpack==null ||
                foe.Combatant==p || AttackingPet(p,foe)) return;
            h.NextSlayer=now+3000;
            if (!AutoDiscordance.Profile(p).Allows(23)) { RestoreSlayer(p,h); return; }
            Item current=h.Mage ? p.FindItemOnLayer(Layer.OneHanded) : p.Weapon as BaseWeapon;
            if (h.Mage && !(current is Spellbook)) current=p.FindItemOnLayer(Layer.TwoHanded);
            if (h.Mage && !(current is Spellbook) || !h.Mage && !(current is BaseWeapon) ||
                current==null || current.Parent!=p || !current.Movable) return;
            if (h.AutoSlayer!=null && current!=h.AutoSlayer) h.OriginalSlayer=h.AutoSlayer=null; // manual equip
            Item best=current;
            int score=SlayerMatch(current,foe);
            foreach (Item item in p.Backpack.Items)
            {
                if (item.Deleted || !item.Movable || item.Layer!=current.Layer || item.GetType()!=current.GetType()) continue;
                int match=SlayerMatch(item,foe);
                if (match<=score) continue;
                // Same weapon type, no loss of base damage, speed or key offensive attributes.
                if (item is BaseWeapon w && current is BaseWeapon old &&
                    (w.HitPoints<=0 || w.MinDamage<old.MinDamage || w.MaxDamage<old.MaxDamage ||
                     w.Speed<old.Speed || w.Attributes.WeaponDamage<old.Attributes.WeaponDamage ||
                     w.Attributes.AttackChance<old.Attributes.AttackChance ||
                     w.Attributes.WeaponSpeed<old.Attributes.WeaponSpeed)) continue;
                if (item is Spellbook b && current is Spellbook book &&
                    (b.Attributes.SpellDamage<book.Attributes.SpellDamage || b.Attributes.CastSpeed<book.Attributes.CastSpeed ||
                     b.Attributes.CastRecovery<book.Attributes.CastRecovery || b.Attributes.LowerManaCost<book.Attributes.LowerManaCost ||
                     b.Attributes.LowerRegCost<book.Attributes.LowerRegCost)) continue;
                best=item; score=match;
            }
            if (best!=current && SafeGearSwap(p,current,best))
            {
                if (h.OriginalSlayer==null) h.OriginalSlayer=current;
                h.AutoSlayer=best;
                p.SendMessage("슬레이어 장비 교체 완료.");
            }
            else if (score==0 && h.AutoSlayer==current) RestoreSlayer(p,h);
        }

        private sealed class DamageSample
        {
            public DamageEntry Entry;
            public int Total, Peak;
            public long Until;
        }

        private static void SampleDamage(PlayerMobile p, AutoHuntSession h, long now, bool baseline = false)
        {
            DateTime cutoff = DateTime.UtcNow.AddSeconds(-8);
            foreach (var entry in p.DamageEntries)
            {
                if (!(entry.Damager is BaseCreature mob) || (!baseline && entry.LastDamage < cutoff)) continue;
                if (!h.Damage.TryGetValue(mob.Serial,out var sample))
                {
                    if (h.Damage.Count >= 64) h.Damage.Clear();
                    h.Damage[mob.Serial] = sample = new DamageSample();
                }
                // Baseline existing entries so pre-hunt damage never counts as a burst.
                int delta = baseline ? 0 : entry.DamageGiven - (sample.Entry == entry ? sample.Total : 0);
                sample.Entry = entry;
                sample.Total = entry.DamageGiven;
                if (delta > 0 && h.ServerMode && !mob.Controlled && !mob.Summoned && mob.GetMaster() == null)
                    Remember(h.Incoming,mob.GetType(),delta,now);
                if (delta > 0 && (now >= sample.Until || delta >= sample.Peak))
                { sample.Peak = delta; sample.Until = now + 8000; }
            }
        }

        private static int Danger(PlayerMobile p, AutoHuntSession h, BaseCreature mob, long now)
        {
            int burst = h.Damage.TryGetValue(mob.Serial,out var sample) && now < sample.Until ? sample.Peak : 0;
            return (int)Math.Min(100L,(Math.Max(0,mob.DamageMax) * 25L + burst * 100L) / Math.Max(1,p.HitsMax));
        }

        private static void ScanRisk(PlayerMobile p, AutoHuntSession h)
        {
            long now = Core.TickCount;
            h.Search.RecordPosition(p.Location, now);
            if (h.Dangers == null) h.Dangers = DangerMemory.GetValue(p, key => new List<Hazard>());
            h.Dangers.RemoveAll(r => now >= r.Until);
            int threshold = AutoDiscordance.EscapeEnabled(p) ? Math.Max(30, AutoDiscordance.Profile(p).Return) : 30;
            if (p.HitsMax > 0 && p.Hits * 100L <= p.HitsMax * (long)threshold && !h.Critical)
            {
                h.Critical = true;
                if (h.Dangers.Count >= 8) h.Dangers.RemoveAt(0);
                h.Dangers.Add(new Hazard { Map = p.Map, Center = p.Location, Until = now + 600000 });
                p.SendMessage("위험 지점 기록: 10분 동안 접근을 피합니다.");
            }
            if (p.Hits * 100L >= p.HitsMax * 60L) h.Critical = false;
            if (now < h.NextRiskScan) return;
            h.NextRiskScan = now + 600;
            SampleDamage(p,h,now);
            LearnOutgoing(p,h,now);
            bool skipBoss = !AutoDiscordance.Profile(p).EngageBoss;
            h.Claims.Clear();
            h.Busy.Clear();
            bool known = h.Bosses.Count > 0;
            h.Bosses.Clear();
            var nearby = p.GetMobilesInRange(QueryRange);
            try
            {
                foreach (Mobile m in nearby)
                {
                    if (m.Combatant is BaseCreature target && !target.Controlled && !target.Summoned &&
                        target.Alive && target.Map == p.Map && p.InRange(target,QueryRange) &&
                        p.CanSee(m) && p.CanSee(target) && Rival(p,m))
                    {
                        if (h.Claims.Add(target.Serial) && h.Busy.Count < 16) h.Busy.Add(target.Location);
                    }
                    if (m is BaseCreature engaged && !engaged.Controlled && !engaged.Summoned &&
                        p.CanSee(engaged) && Rival(p,engaged.Combatant as Mobile) &&
                        h.Claims.Add(engaged.Serial) && h.Busy.Count < 16) h.Busy.Add(engaged.Location);
                    if (!skipBoss || h.Bosses.Count >= 8 || !(m is BaseCreature mob) || !Boss(mob) || mob.Controlled || mob.Summoned ||
                        !h.Contains(mob.Location) || !p.CanSee(mob) || !NextEnemy(p,mob,h)) continue;
                    h.Bosses.Add(mob.Location);
                }
            }
            finally { nearby.Free(); }
            if (!known && h.Bosses.Count > 0 && now >= h.NextAlert)
            {
                h.NextAlert = now + 30000;
                p.SendMessage("보스급 적 발견: 접근을 피합니다.");
            }
        }

        private static bool CanShootAfterStep(PlayerMobile p, long now)
        {
            // Match BaseRanged.OnSwing's PlayerMobile gate plus one scheduling tick.
            long rest = Core.SE ? 250L : Core.AOS ? 500L : 1000L;
            long arrival = Math.Max(now, p.NextMovementTime) + p.ComputeMovementSpeed();
            return p.NextCombatTime >= arrival + rest + HuntIntervalMs;
        }

        private static bool WaitForPet(PlayerMobile owner, AutoHuntSession h, BaseCreature mob, long now)
        {
            if (!h.ServerMode || (!AutoDiscordance.Profile(owner).Allows(8) && !Boss(mob)) ||
                now >= h.LeadUntil || h.Defending || h.Threats.Count != 0 ||
                mob.Combatant != null || owner.Combatant != null || h.Lagging != null) return false;
            bool available = false;
            foreach (var pet in h.Companions)
            {
                if (RearSupport(owner,h,pet) || pet.Deleted || !pet.Alive || pet.IsDeadPet || !pet.Commandable ||
                    pet.ControlMaster != owner || pet.Map != owner.Map || !owner.InRange(pet,14) ||
                    h.Recovering.Contains(pet) || Low(pet,40) || pet.Spell != null ||
                    !(pet.ControlOrder == OrderType.Attack || pet.ControlOrder == OrderType.Guard ||
                        (pet.ControlOrder == OrderType.Follow && pet.ControlTarget == owner))) continue;
                if (pet.Combatant == mob && pet.InRange(mob,1)) return false;
                available = true;
            }
            return available;
        }

        private static void RecallPursuitPets(PlayerMobile owner, AutoHuntSession h)
        {
            foreach (BaseCreature pet in h.Companions)
            {
                if (pet == null || pet.Deleted || !pet.Alive || pet.ControlMaster != owner ||
                    pet.IsStabled || pet.IsDeadPet || pet.Summoned || pet is IMount mount && mount.Rider != null)
                    continue;
                if (pet.ControlOrder == OrderType.Attack || pet.Combatant != null || pet.ControlTarget is BaseCreature)
                {
                    pet.Combatant=null;
                    TryApplyPetOrder(owner,6,unchecked((uint)(int)pet.Serial),0);
                }
            }
        }

        private static bool FinishPursuitReturn(PlayerMobile owner, AutoHuntSession h, long now)
        {
            if (h.PursuitReturnUntil == 0) return false;
            if (now >= h.PursuitReturnUntil || owner.InRange(h.PursuitOrigin,2))
            {
                h.PursuitReturnUntil=0;
                h.PursuitTarget=Serial.Zero;
                return false;
            }
            if (owner.Combatant is BaseCreature current &&
                (current.Combatant == owner || AttackingPet(owner,current)))
            {
                h.PursuitReturnUntil=0;
                return false;
            }
            RecallPursuitPets(owner,h);
            Diagnose(h,"추격 제한: 전투 지점 복귀",now);
            Walk(owner,h,h.PursuitOrigin,2);
            return true;
        }

        private static bool EnforcePursuitLeash(PlayerMobile owner, AutoHuntSession h, BaseCreature target, long now)
        {
            if (!h.ServerMode || target == null || h.Trip.GatherUntil != 0 || target.Combatant == owner ||
                AttackingPet(owner,target) || h.Defending) return false;
            if (h.PursuitTarget != target.Serial)
            {
                h.PursuitTarget=target.Serial;
                h.PursuitOrigin=owner.Location;
                h.PursuitDeadline=now+8000;
            }
            // Do not let an idle monster lead the party indefinitely out of a cleared area.
            if (Gap(target.Location,h.PursuitOrigin) <= 18 && now < h.PursuitDeadline) return false;
            if (h.Ignored.Count >= 64) h.Ignored.Clear();
            h.Ignored[target.Serial]=now+15000;
            if (owner.Combatant == target) owner.Combatant=null;
            h.Focus=null;
            h.PursuitReturnUntil=now+8000;
            RecallPursuitPets(owner,h);
            Diagnose(h,"추격 제한: 몬스터 유인 방지",now);
            FinishPursuitReturn(owner,h,now);
            // Even if the hunter is already at the anchor, defer retargeting to
            // the next tick so the just-ignored monster cannot be reselected.
            return true;
        }

        private static bool BossFightStep(PlayerMobile owner, AutoHuntSession h, BaseCreature boss, long now)
        {
            if (!h.ServerMode || boss == null || !Boss(boss) || !AutoDiscordance.Profile(owner).EngageBoss)
                return false;
            if (h.BossTarget != boss.Serial)
            {
                h.BossTarget=boss.Serial;
                h.LeadUntil=Math.Max(h.LeadUntil,now+2500);
                h.NextOrder=now;
                Diagnose(h,"보스전: 전방 펫·약화 진입 대기",now);
            }
            int ownerPercent=owner.HitsMax <= 0 ? 0 : (int)(owner.Hits*100L/owner.HitsMax);
            bool tankRisk=RolePet(owner,h,h.Tank) && Low(h.Tank,25);
            bool supportRisk=RearSupport(owner,h,h.Support) && Low(h.Support,25);
            // Bosses never receive area magic, and the tank gets the lead window
            // below. Leaving early is safer than allowing a support pet to die.
            if (ownerPercent <= Math.Max(AutoDiscordance.Profile(owner).Return + 10,40) ||
                tankRisk || supportRisk || h.Threats.Count >= 4)
            {
                BeginRetreat(owner,h,"보스전 위험: 공격을 중단하고 후퇴합니다.");
                return true;
            }
            return false;
        }

        private static void ArcherStep(PlayerMobile p, AutoHuntSession h, BaseCreature enemy, BaseRanged bow, long now)
        {
            if (now < h.NextStride || h.Threats.Count >= 3 || now - p.LastMoveTime < HuntIntervalMs ||
                !CanShootAfterStep(p,now)) return;
            int range = Math.Max(Math.Abs(p.X - enemy.X), Math.Abs(p.Y - enemy.Y));
            int preferred = Math.Min(AutoDiscordance.Profile(p).Distance, bow.MaxRange);
            int high = Math.Min(preferred == 6 ? 9 : preferred + 1, bow.MaxRange);
            int low = preferred == 6 ? 6 : Math.Max(1, preferred - 1);
            if (range >= low && range <= high) return;
            bool away = range < low;
            int heading = (int)p.GetDirectionTo(enemy) + (away ? 4 : 0);
            for (int i = 0; i < 3; i++)
            {
                Direction dir = (Direction)((heading + (i == 0 ? 0 : i == 1 ? 1 : 7)) & 7);
                int x = p.X, y = p.Y;
                Server.Movement.Movement.Offset(dir, ref x, ref y);
                int after = Math.Max(Math.Abs(x - enemy.X), Math.Abs(y - enemy.Y));
                if (after > bow.MaxRange || (away ? after <= range : after >= range) ||
                    !p.CheckMovement(dir, out int z) ||
                    !p.Map.LineOfSight(new Point3D(x, y, z + 14), new Point3D(enemy.X, enemy.Y, enemy.Z + 10))) continue;
                if (Step(p, h.Center, h.Radius, dir))
                { h.NextStride = now + 450; return; }
            }
        }

        internal static string HuntStatus(PlayerMobile p)
        {
            AutoHuntSession h;
            lock (RateLimitLock) Sessions.TryGetValue(p.Serial,out h);
            if (h == null) return "중지";
            if (h.Retreating) return "긴급 후퇴";
            if (!h.ServerMode) return "앱 자동사냥";
            if (h.Trip.InTown || h.Trip.GatherUntil != 0) return "보급";
            if (h.MeditationUntil > Core.TickCount && p.Meditating) return "명상 중";
            if (h.DiagnosticUntil > Core.TickCount && h.Diagnostic != null) return h.Diagnostic;
            if (h.Emergency || h.Recovering.Count != 0 || h.RestStart != 0 ||
                BandageContext.GetContext(p) != null || AutoDiscordance.HasPendingPetCare(p)) return "회복";
            if (h.Focus != null && h.Focus.Alive && !h.Focus.Deleted)
            {
                int range = h.Mage ? 10 : p.Weapon is BaseWeapon w ? w.MaxRange : 1;
                if (!p.InRange(h.Focus,range) || !p.InLOS(h.Focus)) return "추적";
                return h.Dangerous != null ? "전투 (위험)" : "전투";
            }
            if (p.Combatant != null) return "전투";
            return "탐색  (" + p.X / 8 + ", " + p.Y / 8 + ")";
        }

        internal static bool InHuntArea(PlayerMobile player, BaseCreature foe)
        {
            lock (RateLimitLock)
                return Sessions.TryGetValue(player.Serial, out var h) && h.ServerMode &&
                    h.Map == foe.Map && h.Contains(foe.Location) && !Claimed(player,h,foe);
        }

        internal static BaseCreature FocusForBard(PlayerMobile p, out bool managed)
        {
            AutoHuntSession h;
            lock (RateLimitLock) Sessions.TryGetValue(p.Serial, out h);
            managed = h != null && h.ServerMode;
            return managed && !h.Emergency && h.Focus != null && !h.Focus.Deleted &&
                !Claimed(p,h,h.Focus) && !WaitForPet(p,h,h.Focus,Core.TickCount) ? h.Focus : null;
        }

        internal static bool TryCrowdBard(PlayerMobile p)
        {
            AutoHuntSession h;
            lock (RateLimitLock) Sessions.TryGetValue(p.Serial,out h);
            long now=Core.TickCount;
            if (h == null || !h.ServerMode || h.Retreating || h.Trip.InTown ||
                h.Trip.GatherUntil != 0 || now < h.NextCrowdBard || now < p.NextSkillTime ||
                !p.Alive || !p.Warmode || p.Hidden || p.Frozen || p.Paralyzed || p.Spell != null ||
                p.Target != null || p.HasTrade || p.Holding != null || HasPlayerCombat(p) || !ActiveOwner(p.NetState,p) ||
                p.Skills[SkillName.Musicianship].Value <= 0) return false;
            bool peace=AutoDiscordance.Profile(p).Allows(20) && p.Skills[SkillName.Peacemaking].Value >= 50;
            bool provo=AutoDiscordance.Profile(p).Allows(21) && p.Skills[SkillName.Provocation].Value >= 50;
            if (!peace && !provo) return false;
            var threats=new List<BaseCreature>();
            var nearby=p.GetMobilesInRange(10);
            try
            {
                foreach (Mobile m in nearby)
                    if (m is BaseCreature mob && !mob.BardImmune && !mob.BardPacified &&
                        !mob.BardProvoked && NextEnemy(p,mob,h) &&
                        (mob.Combatant==p || AttackingPet(p,mob))) threats.Add(mob);
            }
            finally { nearby.Free(); }
            if (threats.Count<2) return false;
            threats.Sort((a,b)=>Danger(p,h,b,now).CompareTo(Danger(p,h,a,now)));
            // Prefer a spare aggressor; never pacify the player's current kill target.
            BaseCreature first=null, second=null;
            foreach (var mob in threats)
                if (mob != h.Focus && mob != p.Combatant && first==null) first=mob;
            if (first==null) return false;
            foreach (var mob in threats)
                if (mob!=first && second==null) second=mob;
            BaseInstrument instrument=BestHuntInstrument(p,first,BaseInstrument.GetInstrument(p));
            if (instrument==null || instrument.Deleted || instrument.UsesRemaining<=0)
            {
                if (p.Backpack==null) return false;
                foreach (var inst in p.Backpack.FindItemsByType<BaseInstrument>())
                    if (!inst.Deleted && inst.UsesRemaining>0) { instrument=inst; break; }
            }
            if (instrument==null || instrument.Deleted || !instrument.IsChildOf(p.Backpack) || instrument.UsesRemaining<=0)
                return false;
            bool emergency=h.Emergency || p.Hits * 100L <= p.HitsMax * 55L;
            SkillName skill = peace && !first.Uncalmable && (emergency || !provo ||
                threats.Count==2 && p.Skills[SkillName.Peacemaking].Value >= p.Skills[SkillName.Provocation].Value)
                ? SkillName.Peacemaking : SkillName.Provocation;
            int range=BaseInstrument.GetBardRange(p,skill);
            if (skill==SkillName.Provocation && (!provo || first.Unprovokable || second==null ||
                second.Unprovokable || !p.InRange(second,range) || !first.InRange(second,range)))
            {
                if (!peace || first.Uncalmable) return false;
                skill=SkillName.Peacemaking; range=BaseInstrument.GetBardRange(p,skill);
            }
            if (!p.InRange(first,range) || !p.CheckAlive() || !p.Region.OnSkillUse(p,(int)skill) ||
                !p.AllowSkillUse(skill)) return false;
            h.NextCrowdBard=now+10000;
            p.DisruptiveAction(); p.NextSkillTime=now+1000;
            if (skill==SkillName.Peacemaking)
                new Peacemaking.InternalTarget(p,instrument).Invoke(p,first);
            else
                new Provocation.InternalSecondTarget(p,instrument,first).Invoke(p,second);
            return true;
        }

        private static bool NextEnemy(PlayerMobile owner, BaseCreature enemy, AutoHuntSession session)
        {
            return !enemy.IsDeadPet && !enemy.Blessed && !enemy.Summoned && !enemy.IsStabled &&
                (!session.ServerMode || (!enemy.BardPacified && !enemy.BardProvoked) ||
                    enemy.Combatant == owner || AttackingPet(owner,enemy)) &&
                enemy.GetMaster() == null && (enemy.Combatant == owner || AttackingPet(owner, enemy) ||
                    (enemy.Karma < 0 && enemy.IsEnemy(owner) && enemy.FightMode != FightMode.None)) &&
                IsSessionMobile(owner, session, enemy, true) && !Claimed(owner,session,enemy);
        }

        // Server-only sessions never accept client action tokens. APK sessions
        // retain their heartbeat, action whitelist and configured hunt radius.
        internal static void ServerHunt(PlayerMobile p, int mode)
        {
            if (!ActiveOwner(p.NetState, p)) return;
            AutoHuntSession old;
            lock (RateLimitLock) Sessions.TryGetValue(p.Serial, out old);
            if (mode == 0)
            {
                if (old != null) EndHunt(p, old, "직접 종료");
                else p.SendMessage("진행 중인 사냥이 없습니다.");
                return;
            }
            if (old != null && old.Trip.InTown) { p.SendMessage("보급 중입니다. 종료는 [HuntStop"); return; }
            if (old != null && Hunting(p) && !old.ServerMode)
            { p.SendMessage("앱 자동사냥을 먼저 꺼주세요."); return; }
            if (!p.Alive || p.Map == null || p.Map == Map.Internal || p.Backpack == null ||
                p.Hidden || p.Frozen || p.Paralyzed || p.HasTrade || p.Holding != null ||
                p.Target != null || p.Spell != null || p.Combatant is PlayerMobile)
            { p.SendMessage("현재 상태에서는 서버 사냥을 시작할 수 없습니다."); return; }
            if (mode == 2 && !HasAttackSpell(p))
            { p.SendMessage("마법 화살·파이어볼·번개·에너지 볼트 중 시전 가능한 주문이 필요합니다."); return; }
            if (old != null && old.ServerMode)
            { p.SendMessage("서버 사냥이 이미 진행 중입니다. 방식 변경은 종료 후 시작하세요."); return; }
            var hunt = new AutoHuntSession(0, p.Map, p.Location, 128, DateTime.MaxValue, true);
            SampleDamage(p,hunt,Core.TickCount,true);
            hunt.Mode = mode;
            hunt.Mage = MagicMode(p,mode);
            hunt.LastWeapon = p.Weapon as BaseWeapon;
            AutoDiscordance.OnHuntStarted(p);
            hunt.Trip.InitialGold = p.Backpack.GetAmount(typeof(Gold));
            lock (RateLimitLock) Sessions[p.Serial] = hunt;
            p.Warmode = true;
            p.SendMessage("서버 사냥 시작: " + Style(p,mode) +
                (hunt.Dungeon == null ? " · 야외 반경 128칸" : " · 던전 층 탐색") +
                " · 종료는 [HuntStop 또는 전투 모드 해제");
        }

        private static void EndHunt(PlayerMobile p, AutoHuntSession hunt, string reason)
        {
            lock (RateLimitLock)
            {
                if (!Sessions.TryGetValue(p.Serial, out var current) || current != hunt) return;
                Sessions.Remove(p.Serial);
            }
            if (!hunt.ServerMode && p.NetState != null)
                p.NetState.Send(new AutoHuntSessionResultPacket(3, true, 0));
            if (p.Combatant == hunt.Focus && hunt.Focus != null) p.Combatant = null;
            if (hunt.ServerMode && p.Alive && p.Combatant == null && !HasPlayerCombat(p) && p.Spell == null)
                RestoreSlayer(p,hunt);
            if (p.Combatant == null || (hunt.ServerMode && p.Combatant is BaseCreature)) p.Warmode = false;
            p.SendMessage("자동사냥 중지: " + reason);
        }

        private const int HuntIntervalMs = 300;
        private const int StallMs = 5000;
        private static long NextManualAssist;

        // Plan only through native walkable tiles. A wall keeps an adjacent
        // room unobserved until a sight line through its entrance is found.
        private sealed class Sweep
        {
            private readonly HashSet<Point3D> seen = new HashSet<Point3D>();
            private readonly Queue<Point3D> open = new Queue<Point3D>();
            private readonly Dictionary<Point3D, Point3D> parent = new Dictionary<Point3D, Point3D>();
            private readonly Stack<Point3D> route = new Stack<Point3D>();
            private Point3D origin;
            private Point3D? waypoint;
            private long resumeLimit;
            private const int SearchLimit = 98304;
            private readonly Dictionary<Point3D,long> visits = new Dictionary<Point3D,long>();
            private readonly Queue<Point3D> sectors = new Queue<Point3D>();
            private long relocateAt = Core.TickCount + 60000;
            private Point3D? fallback;
            private int fallbackRank;
            private readonly Dictionary<Point3D,long> deadEnds = new Dictionary<Point3D,long>();

            private void RememberExit(PlayerMobile p, Point3D goal, long now)
            {
                if (lastStep == 0 || goal != previous) return;
                int exits = 0;
                for (int i = 0; i < 8; ++i)
                    if (p.CheckMovement((Direction)i,out int height) && ++exits > 1) return;
                if (exits != 1) return;
                if (deadEnds.Count >= 128) deadEnds.Clear();
                deadEnds[p.Location] = now + 120000;
            }

            // Serpentine preference only among reachable goals. Corridors remain traversable.
            private int SectorRank(AutoHuntSession h, Point3D next, long now)
            {
                Point3D here = Sector(origin), there = Sector(next);
                int dx = there.X - here.X, dy = there.Y - here.Y;
                int forward = (here.Y & 1) == 0 ? 1 : -1;
                int rank = dy == 0 && dx == forward ? 0 : dy == 1 && dx == 0 ? 1 :
                    dy == 0 && dx == -forward ? 2 : 3;
                if (visits.TryGetValue(there,out long visited) && now - visited < 90000) rank += 8;
                if (relocating && Gap(origin,next) < 16) rank += 16;
                if (h.BusyArea(next)) rank += 32;
                return rank;
            }
            private int fallbackLimit;
            private bool relocating;
            private Point3D lastTile;
            private bool hasTile;

            private static Point3D Sector(Point3D pos)
            {
                return new Point3D(pos.X / 8, pos.Y / 8, pos.Z / 16);
            }

            public void RecordPosition(Point3D pos, long now)
            {
                if (hasTile && lastTile == pos) return;
                lastTile = pos;
                hasTile = true;
                var key = Sector(pos);
                if (!visits.ContainsKey(key))
                {
                    if (sectors.Count >= 512) visits.Remove(sectors.Dequeue());
                    sectors.Enqueue(key);
                }
                visits[key] = now;
                seen.Add(pos);
            }

            private bool RouteTo(Point3D next)
            {
                if (destination == null) waypoint = next;
                for (Point3D at = next; at != origin; at = parent[at]) route.Push(at);
                open.Clear();
                parent.Clear();
                fallback = null;
                relocating = false;
                return true;
            }

            public bool Behind(PlayerMobile p, BaseCreature mob, long now)
            {
                if (p.InRange(mob, 6) || mob.Combatant == p || AttackingPet(p, mob)) return false;
                var key = new Point3D(mob.X / 12, mob.Y / 12, mob.Z / 16);
                if (!areas.TryGetValue(key, out var area) || area.Kills == 0 ||
                    now - area.LastKill > 120000) return false;
                int dx = 0, dy = 0;
                Server.Movement.Movement.Offset((Direction)heading, ref dx, ref dy);
                return dx * (mob.X - p.X) + dy * (mob.Y - p.Y) < 0;
            }
            private int heading;
            // Only first sightings of visible enemies and kills by this hunter
            // or their pets count. All observations expire with the session.
            private sealed class Area
            {
                public Point3D Anchor;
                public int Density, Kills;
                public readonly Queue<long> RecentKills = new Queue<long>();
                public long FirstSeen;
                public long LastSeen, LastKill, NextVisit, Interval = 90000;
                public bool Awaiting;
            }
            private readonly Dictionary<Point3D, Area> areas = new Dictionary<Point3D, Area>();
            private readonly HashSet<Serial> observed = new HashSet<Serial>();
            private readonly Queue<Serial> recent = new Queue<Serial>();
            private readonly Dictionary<Point3D, long> blocked = new Dictionary<Point3D, long>();
            private Area destination;
            private long nextDetour, planLimit, lastStep;
            private int explorationSteps;
            private Point3D previous;
            private int reversals, stationary;

            private Area FindArea(Point3D location, long now)
            {
                var key = new Point3D(location.X / 12, location.Y / 12, location.Z / 16);
                if (areas.TryGetValue(key, out var area)) return area;
                if (areas.Count >= 96)
                {
                    Point3D oldest = key;
                    long stamp = long.MaxValue;
                    foreach (var pair in areas)
                        if (pair.Value != destination && pair.Value.LastSeen < stamp)
                        { oldest = pair.Key; stamp = pair.Value.LastSeen; }
                    areas.Remove(oldest);
                }
                area = new Area { LastSeen = now, FirstSeen = now };
                areas[key] = area;
                return area;
            }

            public void Observe(BaseCreature enemy, long now)
            {
                if (!observed.Add(enemy.Serial)) return;
                recent.Enqueue(enemy.Serial);
                if (recent.Count > 512) observed.Remove(recent.Dequeue());
                var area = FindArea(enemy.Location, now);
                if (now - area.LastSeen > 300000) area.Density = 0;
                area.Density = Math.Min(12, area.Density + 1);
                area.LastSeen = now;
                // This is a sighting interval, not the spawner's private timer.
                long sample = now - area.LastKill;
                if (area.Awaiting && sample >= 15000 && sample <= 300000)
                {
                    area.Interval = (area.Interval * 2 + sample) / 3;
                    area.Awaiting = false;
                }
            }

            public void RecordKill(Point3D location, Point3D hunter, long now)
            {
                relocateAt = now + 60000;
                relocating = false;
                var area = FindArea(location, now);
                if (now - area.LastKill > 600000) area.Kills = 0;
                area.RecentKills.Enqueue(now);
                if (area.RecentKills.Count > 256) area.RecentKills.Dequeue();
                area.Kills = Math.Min(12, area.Kills + 1);
                area.LastKill = area.LastSeen = now;
                area.Anchor = hunter; // Return to a proven firing position, even for flying enemies.
                area.Awaiting = true;
                area.NextVisit = now + area.Interval;
            }

            private void PickArea(PlayerMobile p, long now)
            {
                if (destination != null || now < nextDetour || explorationSteps < 12) return;
                nextDetour = now + 3000;
                double highest = double.MinValue;
                foreach (var area in areas.Values)
                {
                    if (area.Kills == 0 || now < area.NextVisit || now - area.LastKill > 600000 ||
                        p.InRange(area.Anchor, 3) || !p.InRange(area.Anchor, 48)) continue;
                    int distance = Math.Max(Math.Abs(p.X - area.Anchor.X), Math.Abs(p.Y - area.Anchor.Y));
                    while (area.RecentKills.Count > 0 && now - area.RecentKills.Peek() > 600000)
                        area.RecentKills.Dequeue();
                    double hourly = area.RecentKills.Count * 3600000.0 /
                        Math.Max(60000L, Math.Min(600000L, now - area.FirstSeen));
                    double score = Math.Min(90.0, hourly / 3.0) + area.Density * 3 - distance +
                        Math.Min(30L, (now - area.NextVisit) / 5000);
                    if (score > highest) { destination = area; highest = score; }
                }
                if (destination == null) return;
                destination.NextVisit = now + Math.Max(60000L, destination.Interval);
                explorationSteps = 0;
                nextDetour = now + 30000;
                planLimit = now + 3000;
            }

            private void Avoid(Point3D point, long now)
            {
                if (blocked.Count >= 32) blocked.Clear();
                blocked[point] = now + 8000;
                waypoint = null;
                heading = (heading + 2) & 7;
                destination = null;
                ResetPath();
            }



            private void ResetPath()
            {
                open.Clear();
                parent.Clear();
                route.Clear();
                fallback = null;
            }

            public void Fight()
            {
                // A stationary fight leaves the route intact. After a chase,
                // Advance replans from the new location to the same waypoint.
                reversals = stationary = 0;
                if (destination != null) { destination = null; ResetPath(); }
            }

            private bool Plan(PlayerMobile p, AutoHuntSession h, long now)
            {
                if (destination != null && (now >= planLimit || origin != p.Location))
                {
                    destination = null;
                    ResetPath();
                }
                if (open.Count == 0 || origin != p.Location)
                {
                    if (waypoint.HasValue) resumeLimit = now + 5000;
                    ResetPath();
                    origin = p.Location;
                    parent[origin] = origin;
                    open.Enqueue(origin);
                    seen.Add(origin);
                }
                if (waypoint.HasValue && now >= resumeLimit)
                {
                    waypoint = null;
                    ResetPath();
                    return false;
                }
                // Spread long searches over ticks. No movement or blocking wait
                // during planning, so each combat scan can pre-empt the search.
                long start = Core.TickCount;
                for (int count = 0; open.Count > 0 && count < 256; ++count)
                {
                    if (count > 0 && Core.TickCount - start >= 2) return false;
                    if (h.NodesLeft <= 0) return false;
                    --h.NodesLeft;
                    Point3D from = open.Dequeue();
                    for (int k = 0; k < 8; ++k)
                    {
                        Direction dir = (Direction)((heading + Turns[k]) & 7);
                        int x = from.X, y = from.Y;
                        Server.Movement.Movement.Offset(dir, ref x, ref y);
                        if (x < 0 || y < 0 || x >= h.Map.Width || y >= h.Map.Height ||
                            Math.Abs(x - h.Center.X) > h.Radius || Math.Abs(y - h.Center.Y) > h.Radius ||
                            !Server.Movement.Movement.CheckMovement(p, h.Map, from, dir, out int z)) continue;
                        var next = new Point3D(x, y, z);
                        if (parent.ContainsKey(next) || (blocked.TryGetValue(next, out long until) && now < until) ||
                            !h.Contains(next) || h.Avoids(from,next) || Portal(h.Map, next)) continue;
                        parent.Add(next, from);
                        bool goal = waypoint.HasValue ? next == waypoint.Value : destination != null && next == destination.Anchor;
                        if (!waypoint.HasValue && destination == null && !seen.Contains(next))
                        {
                            if (p.InRange(next, 5) && Math.Abs(z - p.Z) <= 12 &&
                                p.InLOS(new Point3D(x, y, z + 10))) seen.Add(next);
                            else if (h.ServerMode)
                            {
                                if (!deadEnds.TryGetValue(next,out long expires) || now >= expires)
                                {
                                    int rank = SectorRank(h,next,now);
                                    if (!fallback.HasValue) fallbackLimit = parent.Count + (relocating ? 1800 : 320);
                                    if (!fallback.HasValue || rank < fallbackRank)
                                    { fallback = next; fallbackRank = rank; }
                                    if (rank == 0) goal = true;
                                }
                            }
                            else goal = true;
                        }
                        if (goal) return RouteTo(next);
                        if (fallback.HasValue && parent.Count >= fallbackLimit)
                            return RouteTo(fallback.Value);
                        open.Enqueue(next);
                    }
                    if (parent.Count >= SearchLimit) break;
                }
                if (open.Count == 0 || parent.Count >= SearchLimit)
                {
                    if (fallback.HasValue) return RouteTo(fallback.Value);
                    relocating = false;
                    bool exhausted = open.Count == 0;
                    if (!exhausted && destination == null && !waypoint.HasValue)
                    {
                        // Large connected floors: move the search origin instead
                        // of forgetting every room on reaching the BFS budget.
                        Point3D edge = open.Dequeue();
                        for (Point3D at = edge; at != origin; at = parent[at]) route.Push(at);
                        waypoint = edge;
                        open.Clear();
                        parent.Clear();
                        return true;
                    }
                    ResetPath();
                    if (destination != null) { destination = null; return false; }
                    if (waypoint.HasValue) { waypoint = null; return false; }
                    // A temporarily blocked doorway is not the end of a sweep.
                    foreach (long until in blocked.Values)
                        if (now < until) { h.NextPatrol = now + 1000; return false; }
                    blocked.Clear();
                    if (exhausted) PickArea(p, now);
                    seen.Clear();
                    heading = (heading + 2) & 7;
                    h.NextPatrol = now + (destination == null ? 2000 : 300);
                }
                return false;
            }

            private static readonly int[] Turns = { 0, 2, 6, 4, 1, 7, 3, 5 };

            public void Advance(PlayerMobile p, AutoHuntSession h, long now)
            {
                if (now - p.LastMoveTime < HuntIntervalMs) return;
                if (h.ServerMode && now >= relocateAt && !relocating)
                {
                    relocateAt = now + 60000;
                    relocating = true;
                    waypoint = null;
                    destination = null;
                    ResetPath();
                    heading = (heading + 2) & 7;
                    p.SendMessage("60초간 처치 없음: 다른 구역을 탐색합니다.");
                }
                if (waypoint.HasValue && waypoint.Value == p.Location)
                {
                    seen.Add(p.Location);
                    waypoint = null;
                    ResetPath();
                }
                if (route.Count > 0 && origin != p.Location) { destination = null; ResetPath(); }
                if (route.Count == 0 && !Plan(p, h, now)) return;
                Point3D goal = route.Peek();
                Direction dir = p.GetDirectionTo(goal);
                if (h.ServerMode) RememberExit(p,goal,now);
                var before = p.Location;
                if (!Step(p, h.Center, h.Radius, dir))
                {
                    Avoid(goal, now);
                    return;
                }
                if (p.Location == before)
                {
                    // One turn is normal. Repeated turns without a step need a new path.
                    if (++stationary >= 5) { stationary = 0; Avoid(goal, now); }
                    return;
                }
                stationary = 0;
                if (p.Location != goal) { destination = null; ResetPath(); return; }
                reversals = now - lastStep < 3000 && goal == previous ? reversals + 1 : 0;
                previous = before;
                lastStep = now;
                if (reversals >= 3) { reversals = 0; Avoid(before, now); return; }
                origin = goal;
                route.Pop();
                if (route.Count == 0) waypoint = null;
                if (destination == null) explorationSteps = Math.Min(12, explorationSteps + 1);
                else if (route.Count == 0) destination = null;
                seen.Add(goal);
                heading = (int)dir;
                if (seen.Count >= 196608) { destination = null; waypoint = null; seen.Clear(); ResetPath(); }
            }
        }

        private static bool Portal(Map map, Point3D point)
        {
            var items = map.GetItemsInRange(point, 0);
            try
            {
                foreach (Item item in items)
                    if ((item is Teleporter || item is Moongate || item is PublicMoongate) &&
                        Math.Abs(item.Z - point.Z) <= 16) return true;
            }
            finally { items.Free(); }
            return false;
        }

        internal static bool Step(PlayerMobile p, Point3D center, int radius, Direction direction)
        {
            if (Core.TickCount - p.LastMoveTime < HuntIntervalMs || p.NetState == null) return false;
            int x = p.X, y = p.Y, d = (int)direction & 7;
            if (d >= 1 && d <= 3) x++;
            if (d >= 5) x--;
            if (d >= 3 && d <= 5) y++;
            if (d == 7 || d <= 1) y--;
            if (Math.Abs(x - center.X) > radius || Math.Abs(y - center.Y) > radius ||
                !p.CheckMovement(direction, out int z)) return false;
            AutoHuntSession active;
            lock (RateLimitLock) Sessions.TryGetValue(p.Serial, out active);
            var next = new Point3D(x, y, z);
            if (active != null && active.ServerMode && !active.Mage && !active.Emergency &&
                active.Lagging == null &&
                active.Focus != null && !active.Focus.Deleted && active.Focus.Alive &&
                p.Combatant == active.Focus && p.Weapon is BaseRanged ranged &&
                p.InRange(active.Focus,ranged.MaxRange) && p.InLOS(active.Focus) &&
                !CanShootAfterStep(p,Core.TickCount) && active.Recovering.Count == 0 &&
                !AutoDiscordance.HasPendingPetCare(p)) return true;
            if (active == null || active.Map != p.Map || !active.Contains(next) || active.Avoids(p.Location,next) || Portal(p.Map, next)) return false;
            var state = p.NetState;
            bool conserve = active.ServerMode && LowStamina(p) && !active.Defending && !active.Emergency;
            Direction stride = p.Stam > 0 && !conserve ? direction | Direction.Running : direction;
            if (Core.TickCount - p.LastMoveTime < p.ComputeMovementSpeed(stride)) return true;
            if (!p.Move(stride)) return false;
            // A server step has no client-predicted position.
            if (p.NetState == state)
            {
                if (state.StygianAbyss) state.Send(new MobileUpdate(p));
                else state.Send(new MobileUpdateOld(p));
            }
            return true;
        }

        private static int Gap(Point3D a, Point3D b)
        {
            return Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        // Local search is independent of the long sweep. Only Step moves a player.
        private sealed class LocalRoute
        {
            private readonly Queue<Point3D> queue = new Queue<Point3D>();
            private readonly Dictionary<Point3D, Point3D> prev = new Dictionary<Point3D, Point3D>();
            private readonly Stack<Point3D> path = new Stack<Point3D>();
            private Point3D start, goal, avoid, last;
            private int reach, loops, idle;
            private long avoidUntil, retry, lastMove;

            private void Reset()
            {
                path.Clear(); queue.Clear(); prev.Clear();
            }

            private void Block(Point3D tile, long now)
            {
                avoid = tile; avoidUntil = now + 4500;
                idle = loops = 0;
                Reset();
            }

            public bool Move(PlayerMobile p, AutoHuntSession h, Point3D target, int range)
            {
                long now = Core.TickCount;
                if (now - p.LastMoveTime < HuntIntervalMs) return true;
                if (goal != target || start != p.Location || reach != range)
                {
                    Reset(); retry = 0;
                    start = p.Location; goal = target; reach = range;
                }
                if (now < retry) return false;
                if (path.Count == 0 && queue.Count == 0)
                {
                    queue.Enqueue(start);
                    prev[start] = start;
                }
                for (int n = 0; path.Count == 0 && queue.Count > 0 && n < 96; ++n)
                {
                    if (n > 0 && Core.TickCount - now >= 2) return true;
                    if (h.NodesLeft <= 0) return true;
                    --h.NodesLeft;
                    Point3D from = queue.Dequeue();
                    int heading = (int)Utility.GetDirection(from, goal);
                    for (int k = 0; k < 8; ++k)
                    {
                        Direction dir = (Direction)((heading + ((k & 1) == 0 ? -k / 2 : (k + 1) / 2)) & 7);
                        int x = from.X, y = from.Y;
                        Server.Movement.Movement.Offset(dir, ref x, ref y);
                        if (x < 0 || y < 0 || x >= h.Map.Width || y >= h.Map.Height ||
                            Math.Abs(x - start.X) > 24 || Math.Abs(y - start.Y) > 24 ||
                            !Server.Movement.Movement.CheckMovement(p, h.Map, from, dir, out int z)) continue;
                        var next = new Point3D(x, y, z);
                        if (prev.ContainsKey(next) || (now < avoidUntil && next == avoid) ||
                            !h.Contains(next) || h.Avoids(from,next) || Portal(h.Map, next)) continue;
                        prev[next] = from;
                        if (Gap(next, goal) <= range && Math.Abs(z - goal.Z) <= 12 &&
                            (next == goal || h.Map.LineOfSight(new Point3D(x,y,z+14),
                                new Point3D(goal.X,goal.Y,goal.Z+10))))
                        {
                            for (var at = next; at != start; at = prev[at]) path.Push(at);
                            queue.Clear(); prev.Clear(); break;
                        }
                        queue.Enqueue(next);
                    }
                    if (prev.Count > 1200) { Reset(); break; }
                }
                if (path.Count == 0)
                {
                    if (queue.Count > 0) return true;
                    Reset(); retry = now + 900; return false;
                }
                var tile = path.Peek();
                if (!Step(p, h.Center, h.Radius, p.GetDirectionTo(tile)))
                { Block(tile, now); return false; }
                if (p.Location == start)
                {
                    if (++idle >= 4) Block(tile, now);
                    return true;
                }
                idle = 0;
                if (p.Location != tile) { Reset(); return false; }
                loops = now - lastMove < 3000 && tile == last ? loops + 1 : 0;
                last = start; lastMove = now;
                start = tile; path.Pop();
                if (loops >= 2) Block(last, now);
                return true;
            }
        }

        private static bool Walk(PlayerMobile p, AutoHuntSession h, Point3D point, int range = 1)
        {
            return h.Local.Move(p, h, point, range);
        }

        private static bool OpenNearbyDoor(PlayerMobile p)
        {
            var nearby = p.Map.GetItemsInRange(p.Location, 2);
            try
            {
                foreach (Item item in nearby)
                {
                    if (!(item is BaseDoor door) || door.Deleted || door.Open ||
                        !p.CanSee(door) || !p.InRange(door.GetWorldLocation(),2)) continue;
                    door.OnDoubleClick(p); // Native lock, key and inside checks remain authoritative.
                    if (door.Open) return true;
                }
            }
            finally { nearby.Free(); }
            return false;
        }

        private static bool SideStep(PlayerMobile p, AutoHuntSession h, BaseCreature target)
        {
            int heading = (int)p.GetDirectionTo(target) & 7;
            int before = Gap(p.Location,target.Location);
            foreach (int offset in new[] { -1, 1, -2, 2, 3, -3 })
            {
                Direction direction = (Direction)((heading + offset) & 7);
                int x = p.X, y = p.Y;
                Server.Movement.Movement.Offset(direction,ref x,ref y);
                var next = new Point3D(x,y,p.Z);
                if (Gap(next,target.Location) > before + 1 || h.Avoids(p.Location,next)) continue;
                if (Step(p,h.Center,h.Radius,direction)) return true;
            }
            return false;
        }

        private static bool RecoverStall(PlayerMobile p, AutoHuntSession h, BaseCreature target, long now)
        {
            if (h.StallTarget != target.Serial)
            {
                h.StallTarget = target.Serial;
                h.StallCount = 0;
            }
            ++h.StallCount;
            if (OpenNearbyDoor(p))
            {
                h.Deadline = now + 5000;
                Diagnose(h,"문을 열고 경로 재탐색",now);
                return true;
            }
            if (h.StallCount <= 2)
            {
                SideStep(p,h,target);
                h.Deadline = now + 3500;
                Diagnose(h,"우회 경로 재탐색 " + h.StallCount + "/2",now);
                return true;
            }
            return false;
        }

        private static bool CrowdStep(PlayerMobile p, AutoHuntSession h, BaseCreature focus, int range, long now)
        {
            if ((h.Threats.Count < 3 && h.Dangerous == null) || h.Lagging != null || now < h.NextStride || h.Recovering.Count != 0 ||
                now - p.LastMoveTime < HuntIntervalMs || now < h.RestUntil) return false;
            int safest = -1;
            double max = 0;
            for (int d = 0; d < 8; d++)
            {
                var dir = (Direction)d;
                int x = p.X, y = p.Y;
                Server.Movement.Movement.Offset(dir, ref x, ref y);
                if (!p.CheckMovement(dir, out int z)) continue;
                var next = new Point3D(x,y,z);
                if (!h.Contains(next) || h.Avoids(p.Location,next) || Portal(h.Map, next) ||
                    Gap(next, focus.Location) > Math.Max(range, Gap(p.Location, focus.Location)) ||
                    !p.Map.LineOfSight(new Point3D(x,y,z+14),new Point3D(focus.X,focus.Y,focus.Z+10))) continue;
                double score = 0;
                foreach (var mob in h.Threats)
                {
                    int before = Gap(p.Location, mob.Location), after = Gap(next, mob.Location);
                    score += (after - before) * (before <= 2 ? 4 : 1) * (mob == h.Dangerous ? 3 : 1);
                    if (after <= 1 && before > 1) score -= 12;
                }
                if (score > max) { safest = d; max = score; }
            }
            if (safest < 0 || !Step(p,h.Center,h.Radius,(Direction)safest)) return false;
            h.NextStride = now + 600;
            if (++h.Evades >= 2) { h.RestUntil = now + 2200; h.Evades = 0; }
            return true;
        }

        // Move into reach only. The normal loot timer performs all transfers.
        private static bool RecoverDrops(PlayerMobile p, AutoHuntSession h, long now)
        {
            if (!AutoDiscordance.Profile(p).Loot || p.TotalWeight >= p.MaxWeight ||
                now >= h.LootUntil || h.Trip.GatherUntil != 0 || h.Defending) return false;
            if (now < h.NextLootScan)
            {
                if (h.WaitLoot && h.Drop != null && !h.Drop.Deleted && h.Drop.Map == p.Map &&
                    h.Contains(h.Drop.Location) && HasMonsterLootRights(p,h.Drop) &&
                    !p.InRange(h.Drop.Location, AutoItemRange)) Walk(p,h,h.Drop.Location,AutoItemRange);
                return h.WaitLoot;
            }
            h.NextLootScan = now + 750;
            h.WaitLoot = false;
            Corpse closest = null;
            int distance = QueryRange + 1;
            var nearby = p.Map.GetItemsInRange(p.Location, QueryRange);
            try
            {
                foreach (Item item in nearby)
                {
                    if (!(item is Corpse c) || !h.Contains(c.Location) || !HasMonsterLootRights(p,c) ||
                        !p.CanSee(c) || !p.InLOS(c) || Gap(p.Location,c.Location) >= distance) continue;
                    foreach (Item it in c.Items)
                    {
                        if (it == null || it.Deleted || !it.Movable || it.Nontransferable || it.QuestItem ||
                            it.Insured || it.BlessedFor != null || it.IsLockedDown || it.IsSecure ||
                            !WorthHuntLoot(p,it,h.Mage) || !c.IsChildVisibleTo(p,it) || !c.CanLoot(p,it) ||
                            !p.Backpack.CheckHold(p,it,false,true)) continue;
                        closest = c; distance = Gap(p.Location,c.Location); break;
                    }
                }
            }
            finally { nearby.Free(); }
            if (closest == null) return false;
            if (h.Drop == closest && h.DropItemCount == closest.Items.Count &&
                now >= h.DropProgress && distance >= h.DropDistance)
            { h.LootUntil = 0; h.Drop = null; return false; }
            if (h.Drop != closest || h.DropItemCount != closest.Items.Count || distance < h.DropDistance)
                h.DropProgress = now + 3000;
            h.Drop = closest;
            h.DropDistance = distance;
            h.DropItemCount = closest.Items.Count;
            h.WaitLoot = true;
            if (distance > AutoItemRange) Walk(p,h,closest.Location,AutoItemRange);
            return true;
        }

        private const int ArrowSpell = 4, Fireball = 17, Lightning = 29, EnergyBolt = 41;
        private const int Heal = 3, Cure = 10, GreaterHeal = 28, ChainLightning = 48;
        private const int FlameStrike = 50, MindBlast = 36, Explosion = 42;
        private const int Bless = 16, Protection = 14, Reflect = 35, ReactiveArmor = 6;
        private const int EvilOmen = 104, PainSpike = 108, Strangle = 110;
        private static readonly int[] Offense = { ArrowSpell, Fireball, Lightning, EnergyBolt, FlameStrike, MindBlast, Explosion };

        private static bool Learned(PlayerMobile p, int id)
        {
            int bit = id == ArrowSpell ? 0 : id == Fireball ? 1 : id == Lightning ? 2 :
                id == EnergyBolt ? 3 : id == Cure ? 4 : id == Heal ? 5 : id == GreaterHeal ? 6 :
                id == FlameStrike ? 13 : id == MindBlast ? 14 : id == Explosion ? 15 :
                id == Bless ? 16 : id == Protection ? 17 : id == Reflect ? 18 : id == ReactiveArmor ? 19 : -1;
            if (bit >= 0 && !AutoDiscordance.Profile(p).Allows(bit)) return false;
            var book = Spellbook.Find(p,id);
            return book != null && !book.Deleted && book.HasSpell(id) &&
                (book.Parent == p || book.Parent == p.Backpack);
        }

        private static Server.Spells.Spell ReadySpell(PlayerMobile p, int id)
        {
            if (!Learned(p,id)) return null;
            var spell = Server.Spells.SpellRegistry.NewSpell(id,p,null);
            if (spell == null) return null;
            spell.GetCastSkills(out double min, out double max);
            if (p.Skills[spell.CastSkill].Value <= min) return null;
            return spell;
        }

        internal static bool HasAttackSpell(PlayerMobile p)
        {
            foreach (int id in Offense)
            {
                var spell = ReadySpell(p,id);
                if (spell != null && spell.PreviewHuntMana(spell.GetMana()) <= p.ManaMax) return true;
            }
            foreach (int id in new int[] { PainSpike, Strangle })
            {
                var spell = ReadySpell(p,id);
                if (spell != null && spell.PreviewHuntMana(spell.GetMana()) <= p.ManaMax) return true;
            }
            return false;
        }

        private static bool AreaEnemy(PlayerMobile p, AutoHuntSession h, BaseCreature mob)
        {
            return mob != null && !mob.Deleted && mob.Alive &&
                (mob == h.Focus || mob.Combatant == p || AttackingPet(p,mob)) &&
                (!Boss(mob) || AutoDiscordance.Profile(p).EngageBoss) && NextEnemy(p,mob,h);
        }

        private static bool Cluster(PlayerMobile p, AutoHuntSession h, BaseCreature center)
        {
            if (!AreaEnemy(p,h,center)) return false;
            int count = 0;
            var nearby = center.GetMobilesInRange(2);
            try
            {
                foreach (Mobile m in nearby)
                {
                    if (m == p || !m.Alive) continue;
                    if (!(m is BaseCreature mob) || !AreaEnemy(p,h,mob)) return false;
                    ++count;
                }
            }
            finally { nearby.Free(); }
            return count >= 3;
        }

        private static bool StartSpell(PlayerMobile p, AutoHuntSession h, Mobile target,
            Server.Spells.Spell spell, long now)
        {
            if (!Server.Multis.DesignContext.Check(p) || p.Spell != null || p.Target != null ||
                now < p.NextSpellTime || now < h.NextCast || !ActiveOwner(p.NetState,p)) return false;
            int id = Server.Spells.SpellRegistry.GetRegistryNumber(spell);
            bool buff = id == Bless || id == Protection || id == Reflect || id == ReactiveArmor;
            bool heal = id == Heal || id == GreaterHeal || id == Cure;
            Func<bool> guard = () =>
            {
                lock (RateLimitLock)
                    if (!Sessions.TryGetValue(p.Serial, out var active) || active != h) return false;
                if (!ActiveOwner(p.NetState,p) || !p.Alive || !p.Warmode || p.Hidden || p.Frozen ||
                    p.Paralyzed || p.Target != null || p.HasTrade || p.Holding != null || HasPlayerCombat(p) ||
                    h.Retreating || h.Trip.InTown || p.Map != h.Map || !h.Contains(p.Location) ||
                    !Learned(p,id)) return false;
                int cost = spell.PreviewHuntMana(spell.GetMana());
                if (cost > p.Mana || (!heal && p.Mana - cost < HuntManaReserve(p))) return false;
                if (buff) return target == p && !h.Emergency && !p.Poisoned &&
                    p.Hits * 100L > p.HitsMax * (long)AutoDiscordance.Profile(p).Self && BuffMissing(p,id);
                if (heal)
                {
                    if (target == null || target.Deleted || !target.Alive || target.Map != p.Map ||
                        !p.InRange(target,10) || !p.CanSee(target) || !p.InLOS(target) ||
                        !p.CanBeBeneficial(target,false,true)) return false;
                    if (target != p && (!(target is BaseCreature pet) || !pet.Controlled ||
                        pet.ControlMaster != p || pet.Summoned || pet.IsDeadPet || pet.IsStabled)) return false;
                    return id == Cure ? target.Poisoned : !target.Poisoned && !MortalStrike.IsWounded(target) &&
                        target.Hits < target.HitsMax;
                }
                if (h.Emergency || h.Trip.GatherUntil != 0 || CanSelfHealNow(p)) return false;
                return target is BaseCreature enemy && h.Focus == enemy && NextEnemy(p,enemy,h) &&
                    p.InRange(enemy,10) && (p.Combatant == null || p.Combatant == enemy ||
                        p.Combatant is BaseCreature fight && !fight.Controlled && !fight.Summoned) &&
                    (id != ChainLightning || AutoDiscordance.Profile(p).AreaMagic && Cluster(p,h,enemy));
            };
            if (!guard()) { Diagnose(h,"시전 조건 불충족",now); return false; }
            if (h.ServerMode && target is BaseCreature foe && Array.IndexOf(Offense,id)>=0 && AutoDiscordance.Profile(p).Allows(27))
            {
                double predicted = EstimateHuntDamage(p,foe,id,spell);
                spell.HuntDamageObserver = (victim,damage) => ObserveSpell(p,h,foe,id,predicted,victim,damage);
            }
            if (spell is Server.Spells.Seventh.ChainLightningSpell chain)
                chain.HuntFilter = victim =>
                {
                    lock (RateLimitLock)
                        if (!Sessions.TryGetValue(p.Serial,out var active) || active != h) return false;
                    return ActiveOwner(p.NetState,p) && p.Alive && !h.Retreating && !h.Emergency &&
                        !h.Trip.InTown && p.Map == h.Map && h.Contains(p.Location) &&
                        AutoDiscordance.Profile(p).AreaMagic && victim is BaseCreature mob && AreaEnemy(p,h,mob);
                };
            h.NextCast = now + 1200;
            spell.HuntFailureObserver = reason => Diagnose(h,reason,Core.TickCount);
            spell.HuntCastGuard = () => { bool ok = guard(); if (!ok) Diagnose(h,"시전 취소: 조건 변경",Core.TickCount); return ok; };
            // Native self-toggle spells have no target cursor. Bless, healing and damage do.
            spell.InstantTarget = buff && id != Bless ? null : target;
            bool started = spell.Cast();
            if (started) h.NextCast = now + HuntIntervalMs;
            else { spell.HuntCastGuard = null; spell.HuntDamageObserver = null; spell.HuntFailureObserver = null; Diagnose(h,"시전 실패: 주문 조건 확인",now); }
            return started;
        }

        private static bool HasCastingSupply(PlayerMobile p, AutoHuntSession h, long now)
        {
            if (now < h.ReagentCheck) return true;
            h.ReagentCheck = now + 2000;
            if (p.Backpack.GetAmount(Loot.RegTypes) > 0 || p.Backpack.GetAmount(NecroRegTypes) > 0 ||
                AosAttributes.GetValue(p,AosAttribute.LowerRegCost) > 0) return true;
            foreach (Item item in p.Items)
                if (item is IArcaneEquip eq && eq.IsArcane && eq.CurArcaneCharges > 0) return true;
            EndHunt(p,h,"시약이 없습니다. 일반 시약 또는 비전 충전 장비를 준비하세요.");
            return false;
        }

        private static bool CanSelfHealNow(PlayerMobile p)
        {
            if (!p.Poisoned && (MortalStrike.IsWounded(p) ||
                p.Hits * 100L > p.HitsMax * (long)AutoDiscordance.Profile(p).Self)) return false;
            var spell = p.Poisoned ? ReadySpell(p,Cure) : ReadySpell(p,Heal) ?? ReadySpell(p,GreaterHeal);
            return spell != null && p.Mana >= spell.PreviewHuntMana(spell.GetMana());
        }

        private static int HuntManaReserve(PlayerMobile p)
        {
            var cure = ReadySpell(p,Cure);
            var heal = ReadySpell(p,GreaterHeal) ?? ReadySpell(p,Heal);
            int c = cure == null ? 0 : cure.PreviewHuntMana(cure.GetMana());
            int h = heal == null ? 0 : heal.PreviewHuntMana(heal.GetMana());
            // Keep enough for both emergency casts, with a sensible ceiling for low-int builds.
            return Math.Min(Math.Max(0,p.ManaMax - 1),Math.Max(0,c) + Math.Max(0,h));
        }

        internal static int HealUrgency(Mobile patient)
        {
            if (patient == null || patient.HitsMax <= 0) return -1;
            int hp = (int)(patient.Hits * 100L / patient.HitsMax);
            return (hp <= 20 ? 1200 : hp <= 40 ? 500 : 0) + 100 - hp +
                (patient.Poisoned ? 120 : 0) + (BleedAttack.IsBleeding(patient) ? 100 : 0);
        }

        private static bool MageCare(PlayerMobile p, AutoHuntSession h, long now)
        {
            if (now < h.NextHeal || h.Retreating || h.Trip.InTown || HasPlayerCombat(p) || p.Spell != null ||
                p.Target != null || BandageContext.GetContext(p) != null || p.Frozen || p.Paralyzed || p.Hidden) return false;
            Mobile patient = p.Poisoned || p.Hits * 100L <= p.HitsMax *
                (long)AutoDiscordance.Profile(p).Self ? p : null;
            if (patient != null && !patient.Poisoned && MortalStrike.IsWounded(patient)) patient = null;
            if (AutoDiscordance.TreatPets(p))
            {
                foreach (Mobile m in p.AllFollowers)
                {
                    if (!(m is BaseCreature pet) || pet.Deleted || !pet.Alive || pet.IsDeadPet ||
                        pet.IsStabled || !pet.Controlled || pet.Summoned || pet.ControlMaster != p ||
                        (pet is IMount mount && mount.Rider != null) || pet.Map != p.Map ||
                        !p.InRange(pet,10) || !p.CanSee(pet) || !p.InLOS(pet) ||
                        !p.CanBeBeneficial(pet,false,true) || (!pet.Poisoned && MortalStrike.IsWounded(pet)) ||
                        (!pet.Poisoned && !Low(pet,AutoDiscordance.Profile(p).Pet))) continue;
                    // Let available veterinary care handle nonurgent pet injuries.
                    if (!Low(pet,40) && p.Skills[SkillName.Veterinary].Base >= 60 &&
                        p.Backpack != null && p.Backpack.GetAmount(typeof(Bandage)) > 0) continue;
                    if (patient == null || HealUrgency(pet) > HealUrgency(patient)) patient = pet;
                }
            }
            if (patient == null) return false;
            int id = patient.Poisoned ? Cure : patient.HitsMax - patient.Hits >= 25 ? GreaterHeal : Heal;
            var spell = ReadySpell(p,id);
            if (id != Cure && (spell == null || spell.PreviewHuntMana(spell.GetMana()) > p.Mana ||
                (id == GreaterHeal && p.Skills[SkillName.Magery].Value < 45 && Learned(p,Heal))))
            {
                id = id == GreaterHeal ? Heal : GreaterHeal;
                spell = ReadySpell(p,id);
            }
            if (spell == null || spell.PreviewHuntMana(spell.GetMana()) > p.Mana) return false;
            if (now < h.NextCast || now < p.NextSpellTime) return true;
            if (!StartSpell(p,h,patient,spell,now)) return false;
            h.NextHeal = now + (id == Cure ? 2000 : 3000);
            return true;
        }

        private static bool BuffMissing(PlayerMobile p,int id)
        {
            if (id == Bless) return !Server.Spells.Third.BlessSpell.IsBlessed(p);
            if (id == Protection) return !Server.Spells.Second.ProtectionSpell.HasProtection(p) &&
                !Server.Spells.Second.ProtectionSpell.Registry.ContainsKey(p);
            if (id == Reflect) return !Server.Spells.Fifth.MagicReflectSpell.HasReflect(p) &&
                !Server.Spells.First.ReactiveArmorSpell.HasArmor(p);
            if (id == ReactiveArmor) return !Server.Spells.First.ReactiveArmorSpell.HasArmor(p) &&
                !Server.Spells.Fifth.MagicReflectSpell.HasReflect(p);
            return false;
        }

        private static bool TryDefenseBuff(PlayerMobile p,AutoHuntSession h,BaseCreature foe,long now,int reserve)
        {
            if (!Core.AOS || h.Emergency || h.Trip.GatherUntil != 0 || p.Poisoned ||
                p.Hits * 100L <= p.HitsMax * (long)AutoDiscordance.Profile(p).Self ||
                now < h.NextDefenseBuff || p.Mana * 100L < p.ManaMax * 55L) return false;
            h.NextDefenseBuff = now + 3500;
            bool mageEnemy = foe.Skills[SkillName.Magery].Value >= 60;
            // Reflect and reactive armor trade resistances. Never automatically toggle
            // off manually cast armor; use the appropriate one if neither is active.
            int armor = mageEnemy ? Reflect : ReactiveArmor;
            int[] buffs = h.Threats.Count >= 2 ? new[] { Protection, armor, Bless } : new[] { armor, Bless };
            foreach (int id in buffs)
            {
                if (!BuffMissing(p,id)) continue;
                var spell = ReadySpell(p,id);
                if (spell != null && p.Mana - spell.PreviewHuntMana(spell.GetMana()) >= reserve &&
                    StartSpell(p,h,p,spell,now)) return true;
            }
            return false;
        }

        private static double EstimateHuntDamage(PlayerMobile p, BaseCreature foe,int id,Server.Spells.Spell spell)
        {
            int resist = id == MindBlast ? foe.ColdResistance :
                id == ArrowSpell || id == Fireball || id == FlameStrike || id == Explosion ?
                foe.FireResistance : foe.EnergyResistance;
            double damage;
            if (id == MindBlast)
                damage = Math.Min(60,(p.Skills[SkillName.Magery].Value + Math.Min(200,p.Int))/5 + 4) + 2;
            else
            {
                double avg = id == ArrowSpell ? 12.5 : id == Fireball ? 22 : id == Lightning ? 25.5 :
                    id == FlameStrike ? 51 : 43;
                double eval = (30 + 9 * spell.GetDamageFixed(p) / 100) / 100.0;
                int inscribe = spell.GetInscribeFixed(p);
                int scribe = inscribe >= 1000 ? 10 : inscribe/200;
                int bonus = scribe + p.Int/10 + Server.Spells.SpellHelper.GetSpellDamageBonus(p,foe,SkillName.Magery,false);
                damage = avg * eval * Math.Max(0,100+bonus)/100.0;
            }
            // The existing PvE patch doubles direct damage. This is an estimate,
            // not a second damage multiplier or a random damage roll.
            return Math.Max(1,damage * 2 * (100 - Math.Max(-25,Math.Min(100,resist))) / 100.0);
        }

        private static bool TrySummonNecroFamiliar(PlayerMobile p, AutoHuntSession h, long now, int reserve)
        {
            if (p.Skills[SkillName.Necromancy].Value < 30 ||
                p.Skills[SkillName.SpiritSpeak].Value < 30 || p.Spell != null ||
                p.Target != null || p.Mana < 17 || p.Mana - 17 < reserve ||
                now < h.NextNecro)
                return false;

            foreach (Mobile follower in p.AllFollowers)
                if (follower is BaseCreature existing && existing.Summoned && existing.SummonMaster == p &&
                    !existing.Deleted && existing.Alive)
                    return false;

            var spell = new Server.Spells.Necromancy.SummonFamiliarSpell(p, null);
            if (!spell.CheckCast())
                return false;

            // The native spell normally opens a selection gump. Automatic hunt
            // chooses the strongest familiar the character can legally use.
            Server.Spells.Necromancy.SummonFamiliarEntry selected = null;
            foreach (var entry in Server.Spells.Necromancy.SummonFamiliarSpell.Entries)
                if (p.Skills[SkillName.Necromancy].Value >= entry.ReqNecromancy &&
                    p.Skills[SkillName.SpiritSpeak].Value >= entry.ReqSpiritSpeak)
                    selected = entry;
            if (selected == null)
                return false;

            p.Spell = spell;
            spell.State = Server.Spells.SpellState.Sequencing;
            if (!spell.CheckSequence())
            {
                spell.FinishSequence();
                return false;
            }

            try
            {
                var familiar = Activator.CreateInstance(selected.Type) as BaseCreature;
                if (familiar == null || !BaseCreature.Summon(familiar, p, p.Location, -1, TimeSpan.FromDays(1.0)))
                {
                    familiar?.Delete();
                    spell.FinishSequence();
                    return false;
                }
                Server.Spells.Necromancy.SummonFamiliarSpell.Table[p] = familiar;
                spell.FinishSequence();
                h.NextNecro = now + 6000;
                Diagnose(h, "강령술 소환수 생성: " + familiar.Name, now);
                return true;
            }
            catch
            {
                spell.FinishSequence();
                return false;
            }
        }

        private static bool TryNecroAttack(PlayerMobile p, AutoHuntSession h, BaseCreature enemy, long now, int reserve)
        {
            if (p.Skills[SkillName.Necromancy].Value < 20 ||
                p.Skills[SkillName.SpiritSpeak].Value <= 0 || !NextEnemy(p,enemy,h) ||
                !p.InRange(enemy,10) || CanSelfHealNow(p)) return false;

            if (TrySummonNecroFamiliar(p, h, now, reserve))
                return true;

            if (h.NecroCombo != enemy.Serial || now >= h.NecroComboUntil)
            {
                h.NecroCombo = Serial.Zero;
                h.NecroComboUntil = 0;
            }
            // Evil Omen is consumed by the next harmful event. Hold ordinary
            // Magery for this short window so Strangle receives the amplification.
            if (now < h.NextNecro)
                return h.NecroCombo == enemy.Serial &&
                    Server.Spells.Necromancy.EvilOmenSpell.UnderEffects(enemy);

            Server.Spells.Spell spell = null;
            // Apply Evil Omen -> Strangle once to a durable target. Native effect
            // tables prevent duplicate curses; untargeted necro area spells remain disabled.
            if (enemy.Hits > 100 && p.Skills[SkillName.Necromancy].Value >= 65 &&
                !Server.Spells.Necromancy.StrangleSpell.UnderEffects(enemy))
            {
                if (Server.Spells.Necromancy.EvilOmenSpell.UnderEffects(enemy))
                    spell = NecroReagents(p,Strangle) ? ReadySpell(p,Strangle) : null;
                else if (NecroReagents(p,EvilOmen))
                    spell = ReadySpell(p,EvilOmen);
                if (spell == null && NecroReagents(p,Strangle)) spell = ReadySpell(p,Strangle);
            }
            // Pain Spike returns part of its damage after ten seconds, so reserve it
            // for a likely finishing hit instead of repeatedly casting it.
            if (spell == null && enemy.Hits <= 40 && NecroReagents(p,PainSpike))
                spell = ReadySpell(p,PainSpike);
            if (spell == null) return false;

            int cost = spell.PreviewHuntMana(spell.GetMana());
            if (cost > p.Mana || p.Mana - cost < reserve)
            {
                h.NextNecro = now + 1200;
                Diagnose(h,"강령술 마나 대기",now);
                return false;
            }
            if (!StartSpell(p,h,enemy,spell,now))
            {
                h.NextNecro = now + 1500;
                return false;
            }
            if (spell is Server.Spells.Necromancy.EvilOmenSpell)
            {
                h.NecroCombo = enemy.Serial;
                h.NecroComboUntil = now + 6000;
                h.NextNecro = now + 1600;
            }
            else
            {
                h.NecroCombo = Serial.Zero;
                h.NecroComboUntil = 0;
                h.NextNecro = now + (spell is Server.Spells.Necromancy.StrangleSpell ? 8000 : 12000);
            }
            return true;
        }

        private static bool NecroReagents(PlayerMobile p, int id)
        {
            if (AosAttributes.GetValue(p,AosAttribute.LowerRegCost) > 0) return true;
            var pack = p.Backpack;
            if (pack == null) return false;
            // Spell.cs applies the same pooled-necromancy rule at cast time:
            // one reagent from the necromancy pool is enough for every necro
            // spell. Keep the auto-hunt precheck identical so it never refuses
            // a cast merely because the native spell's old pair is missing.
            return pack.GetAmount(NecroRegTypes) > 0;
        }

        private static void MageAttack(PlayerMobile p, AutoHuntSession h, BaseCreature enemy, long now)
        {
            if (now < h.NextCast || now < p.NextSpellTime || h.Retreating) return;
            if (!NextEnemy(p,enemy,h) || !p.InRange(enemy,10)) return;
            if (CanSelfHealNow(p)) return;
            double skill = p.Skills[SkillName.Magery].Value;
            int reserve = HuntManaReserve(p);
            if (h.ServerMode && TryDefenseBuff(p,h,enemy,now,reserve)) return;
            if (h.ServerMode && TryNecroAttack(p,h,enemy,now,reserve)) return;
            Server.Spells.Spell chosen = null;
            int choice = -1;
            double score = double.MinValue;
            bool capable = false, reserveBlocked = false;
            foreach (int id in Offense)
            {
                var spell = ReadySpell(p,id);
                if (spell == null) continue;
                int cost = spell.PreviewHuntMana(spell.GetMana());
                if (cost + reserve > p.ManaMax) continue;
                capable = true;
                if (cost > p.Mana || p.Mana - cost < reserve)
                { reserveBlocked = true; continue; }
                if (id == Explosion && (now < h.NextExplosion || enemy.Hits <= 20)) continue;
                spell.GetCastSkills(out double minSkill,out double maxSkill);
                double success = Math.Max(0.05,Math.Min(1,(skill-minSkill)/Math.Max(1,maxSkill-minSkill)));
                double expected = EstimateHuntDamage(p,enemy,id,spell);
                if (h.ServerMode && AutoDiscordance.Profile(p).Allows(27))
                {
                    double direct=LearnedScale(h,enemy,id,now);
                    // Prefer the exact spell's evidence. Element evidence becomes
                    // the fallback until that spell has enough casts of its own.
                    expected *= direct != 1 ? direct : LearnedElementScale(h,enemy,id,now);
                }
                double secs = Math.Max(.25,spell.GetCastDelay().TotalSeconds + spell.GetCastRecovery().TotalSeconds);
                if (id == Explosion) secs += 2.5;
                double effective = Math.Min(enemy.Hits,expected);
                double rank = effective * success / secs;
                if (expected >= enemy.Hits) rank += 12 * success;
                // Under 35% mana, prefer efficient low-circle spells while keeping
                // the heal/cure reserve untouched.
                rank -= cost * (p.Mana * 100L < p.ManaMax * 35L ? 1.4 :
                    p.Mana * 2L < p.ManaMax ? .8 : .25);
                if (rank > score) { chosen=spell; choice=id; score=rank; }
            }
            if (!capable) { EndHunt(p,h,"공격 주문·마법서 또는 치유 마나를 포함한 최대 마나를 확인하세요."); return; }
            if (chosen == null)
            {
                Diagnose(h,reserveBlocked ? "마나 부족: 치유 우선" : "주문 재사용 대기",now);
                h.NextCast = now + 900;
                h.Deadline = Math.Max(h.Deadline,now + StallMs);
                if (now >= h.ManaNotice)
                {
                    h.ManaNotice = now + 15000;
                    p.SendMessage(reserveBlocked ? "치유·해독 마나를 확보할 때까지 회복합니다." : "공격 주문 재사용 대기 중입니다.");
                }
                return;
            }
            if (!Boss(enemy) && AutoDiscordance.Profile(p).AreaMagic && skill >= 85 && now >= h.NextArea &&
                enemy.Hits > 12 && Cluster(p,h,enemy))
            {
                var area = ReadySpell(p,ChainLightning);
                if (area != null && p.Mana >= area.PreviewHuntMana(area.GetMana()) + Math.Max(11,reserve))
                { chosen=area; choice=ChainLightning; }
            }
            if (StartSpell(p,h,enemy,chosen,now))
            {
                if (choice == ChainLightning) h.NextArea = now + 8000;
                if (choice == Explosion) h.NextExplosion = now + 5000;
            }
        }

        // Resolve only the current native swing. Never leave an AI ability queued
        // for the player's next target or the second strike of Double Strike.
        internal static WeaponAbility PrepareMelee(PlayerMobile p, BaseCreature foe, BaseWeapon weapon)
        {
            if (!Core.AOS || p == null || foe == null || weapon.Parent != p ||
                p.Weapon != weapon || p.Combatant != foe || !p.Alive || !p.Warmode || p.Hidden ||
                p.Spell != null || p.Target != null || p.Holding != null || p.HasTrade ||
                !ActiveOwner(p.NetState,p) || HasPlayerCombat(p)) return null;
            AutoHuntSession h;
            lock (RateLimitLock) Sessions.TryGetValue(p.Serial, out h);
            long now = Core.TickCount;
            if (h == null || !h.ServerMode || h.Mage || h.Focus != foe || h.Emergency || h.Retreating ||
                h.Trip.InTown || h.Trip.GatherUntil != 0 || now < h.NextMelee || h.Map != p.Map ||
                !h.Contains(p.Location) || !p.InRange(foe,weapon.MaxRange) || !NextEnemy(p,foe,h) ||
                !AutoDiscordance.Profile(p).Melee || BandageContext.GetContext(p) != null ||
                WeaponAbility.Table[p] != null || Server.Spells.SpecialMove.GetCurrentMove(p) != null ||
                SkillMasterySpell.HasSpell<ShieldBashSpell>(p)) return null;

            var first = weapon.PrimaryAbility;
            var second = weapon.SecondaryAbility;
            bool surrounded = false;
            if (first == WeaponAbility.WhirlwindAttack || second == WeaponAbility.WhirlwindAttack)
            {
                var nearby = p.GetMobilesInRange(1);
                try
                {
                    foreach (Mobile m in nearby)
                    {
                        if (m == p || m == foe || !m.Alive) continue;
                        // Do not start extra fights, hit players, or draw an idle boss.
                        if (!(m is BaseCreature mob) || !NextEnemy(p,mob,h) ||
                            (mob.Combatant != p && !AttackingPet(p,mob)))
                        { surrounded = false; break; }
                        surrounded = true;
                    }
                }
                finally { nearby.Free(); }
            }
            bool defend = h.Threats.Count >= 2 || p.Hits * 100L <= p.HitsMax * 50L;
            int a = AutoDiscordance.Profile(p).Allows(11) ? MeleeRank(p,weapon,foe,first,surrounded,defend) : 0;
            int b = AutoDiscordance.Profile(p).Allows(12) ? MeleeRank(p,weapon,foe,second,surrounded,defend) : 0;
            if (a == 0 && b == 0) return null;
            var choice = b > a ? second : first;
            h.NextMelee = now + 3200;
            if (!WeaponAbility.SetCurrentAbility(p,choice)) return null;
            if (choice.OnBeforeSwing(p,foe)) return choice;
            WeaponAbility.ClearCurrentAbility(p);
            return null;
        }

        private static int MeleeRank(PlayerMobile p, BaseWeapon weapon, BaseCreature foe,
            WeaponAbility ability, bool surrounded, bool defend)
        {
            if (ability == null || (ability.RequiresSE && !p.NetState.SupportsExpansion(Expansion.SE))) return 0;
            int rank;
            if (ability == WeaponAbility.WhirlwindAttack) rank = surrounded ? 95 : 0;
            else if (ability == WeaponAbility.Block || ability == WeaponAbility.Feint ||
                ability == WeaponAbility.DefenseMastery) rank = defend ? 100 : 0;
            else if (foe.Hits <= 10) return 0;
            else if (ability == WeaponAbility.ArmorIgnore) rank = 85;
            else if (ability == WeaponAbility.DoubleStrike) rank = 80;
            else if (ability == WeaponAbility.CrushingBlow) rank = 75;
            else if (ability == WeaponAbility.BleedAttack) rank = BleedAttack.IsBleeding(foe) || foe.BleedImmune ? 0 : 65;
            else if (ability == WeaponAbility.ConcussionBlow || ability == WeaponAbility.MortalStrike ||
                     ability == WeaponAbility.ParalyzingBlow) rank = 55;
            else return 0;
            if (rank == 0 || p.Mana < ability.CalculateMana(p) + Math.Max(10,HuntManaReserve(p))) return 0;
            double required = ability.GetRequiredSkill(p);
            if (p.Skills[weapon.Skill].Base < required && (weapon.WeaponAttributes.UseBestSkill <= 0 ||
                (p.Skills[SkillName.Swords].Base < required && p.Skills[SkillName.Macing].Base < required &&
                 p.Skills[SkillName.Fencing].Base < required))) return 0;
            if (Core.ML && p.Skills[Core.TOL ? ability.GetSecondarySkill(p) : SkillName.Tactics].Base <
                ability.GetRequiredSecondarySkill(p)) return 0;
            return rank;
        }

        private static void RunHunt(PlayerMobile p, AutoHuntSession h, BaseWeapon weapon)
        {
            var current = p.Combatant as Mobile;
            if (HasPlayerCombat(p) || p.Combatant != null && current == null) return;
            if (current != null && current.Alive && !current.Deleted &&
                (!(current is BaseCreature wild) || wild.Controlled || wild.Summoned ||
                wild is BaseVendor || wild is BaseFactionGuard)) return;
            long now = Core.TickCount;
            if (h.ServerMode && FinishPursuitReturn(p,h,now)) return;
            if (h.ServerMode && h.Mage && h.Trip.GatherUntil == 0 && !HasCastingSupply(p,h,now)) return;
            bool avoided = false;
            if (now >= h.NextPetStep && AutoDiscordance.ApproachPet(p, h.Center, h.Radius))
            {
                if (++h.PetSteps >= 8) { h.PetSteps = 0; h.NextPetStep = now + 4000; }
                return;
            }
            // Once a bandage has started, allow stationary weapon attacks without
            // restarting the treatment or walking the healer away from the patient.
            bool treating = BandageContext.GetContext(p) != null;
            bool melee = h.ServerMode && !h.Mage && !(weapon is BaseRanged);
            bool selfBandage = treating && melee && BandageContext.GetContext(p).Patient == p;
            if (treating ? h.Mage : AutoDiscordance.HasPendingPetCare(p)) return;
            if (!treating && h.ServerMode && p.HitsMax > 0 && (p.Poisoned ||
                p.Hits * 100L <= p.HitsMax * (long)AutoDiscordance.Profile(p).Self))
            {
                if (h.Mage && MageCare(p,h,now)) return;
                if (AutoDiscordance.Profile(p).Allows(7) && now >= h.NextBandage && p.Skills[SkillName.Healing].Value > 0)
                {
                    h.NextBandage = now + 5000;
                    foreach (var b in p.Backpack.FindItemsByType<Bandage>())
                    {
                        if (b.Deleted || b.Amount <= 0 || !b.IsChildOf(p.Backpack)) continue;
                        if (BandageContext.BeginHeal(p, p, b is EnhancedBandage) != null)
                        { b.Consume(); return; }
                        break;
                    }
                }
            }

            BaseCreature best = null;
            double score = double.MaxValue;
            int priority = AutoDiscordance.Profile(p).Priority;
            int phys = 0, fire = 0, cold = 0, poison = 0, energy = 0;
            if (h.ServerMode && !h.Mage)
                weapon.GetDamageTypes(p,out phys,out fire,out cold,out poison,out energy,out _,out _);
            BaseCreature finish = null;
            h.Dangerous = null;
            int highest = 19;
            h.Threats.Clear();
            var nearby = p.Map.GetMobilesInRange(p.Location, QueryRange);
            try
            {
                foreach (Mobile m in nearby)
                {
                    if (!(m is BaseCreature mob)) continue;
                    bool assist = OwnedCompanion(p, mob) && mob.Alive &&
                        !mob.IsDeadPet && !mob.IsStabled && h.Contains(mob.Location) &&
                        mob.ControlOrder != OrderType.Stop && mob.ControlOrder != OrderType.Stay &&
                        mob.ControlOrder != OrderType.Follow;
                    BaseCreature candidate = assist ? mob.Combatant as BaseCreature : mob;
                    if (candidate == null || (h.Ignored.TryGetValue(candidate.Serial, out long until) && now < until) ||
                        !NextEnemy(p, candidate, h)) continue;
                    if (h.ServerMode && candidate.Combatant != p && !AttackingPet(p,candidate) &&
                        ((!AutoDiscordance.Profile(p).EngageBoss && Boss(candidate)) ||
                         h.Avoids(p.Location,candidate.Location))) continue;
                    if (h.ServerMode && !assist && candidate != current && candidate != h.Focus &&
                        candidate.Combatant != p && !AttackingPet(p,candidate) && AvoidThreat(p,h,candidate,now))
                    { avoided = true; continue; }
                    if (h.ServerMode && !assist && candidate != current && candidate != h.Focus &&
                        h.Search.Behind(p, candidate, now)) continue;
                    if (h.ServerMode && !assist && candidate.Combatant == p && p.InRange(candidate, 8))
                    {
                        h.Threats.Add(candidate);
                        int danger = Danger(p,h,candidate,now);
                        if (danger > highest) { highest = danger; h.Dangerous = candidate; }
                    }
                    h.Search.Observe(candidate, now);
                    if (h.Trip.GatherUntil != 0 && candidate != current) continue;
                    if (h.ServerMode && candidate == h.Focus && Low(candidate,20) &&
                        p.InRange(candidate,h.Mage ? 10 : weapon.MaxRange)) finish = candidate;
                    // Keep bard focus and current target as secondary preferences.
                    bool discord = Discordance.UnderEffects(candidate) || Discordance.UnderPVPEffects(candidate);
                    double rank = p.GetDistanceToSqrt(candidate) +
                        (candidate.HitsMax > 0 ? 45.0 * candidate.Hits / candidate.HitsMax : 0) -
                        (candidate.Combatant == p ? 700 : 0) -
                        (AttackingPet(p, candidate) ? 500 : 0) - (Low(candidate, 25) ? 180 : 0) -
                        (discord ? 90 : 0) - (assist ? 30 : 0) -
                        (candidate == h.Focus ? 12 : candidate == current ? 6 : 0);
                    if (h.ServerMode) rank += ResistanceCost(candidate,h.Mage,phys,fire,cold,poison,energy);
                    if (h.ServerMode && candidate.Combatant != p && !AttackingPet(p,candidate) &&
                        h.BusyArea(candidate.Location)) rank += 1200;
                    if (priority == 0 && assist) rank -= 1000;
                    else if (priority == 2)
                        rank = (candidate.HitsMax > 0 ? 10000.0 * candidate.Hits / candidate.HitsMax : 10000) + rank / 1000;
                    else if (priority == 3)
                        rank = p.GetDistanceToSqrt(candidate) * 100 + rank / 1000;
                    // Avoid switching away from an enemy already in striking range.
                    if (melee && priority == 0 && !assist && p.InRange(candidate,weapon.MaxRange))
                        rank -= candidate == h.Focus ? 340 : 220;
                    if (rank < score) { best = candidate; score = rank; }
                }
            }
            finally { nearby.Free(); }
            if (h.ServerMode && h.Lagging != null && h.Threats.Count == 0 && !h.Defending &&
                current == null && best != null && !AttackingPet(p,best) &&
                (now >= h.NextWait || now < h.WaitUntil)) best = null;
            if (h.Threats.Count >= 3)
            {
                // All entries are attacking the owner. Finish the weakest one to
                // reduce incoming attacks quickly instead of spreading damage.
                best = h.Threats[0];
                foreach (var threat in h.Threats)
                    if (threat.HitsMax > 0 && best.HitsMax > 0 &&
                        threat.Hits * (long)best.HitsMax < best.Hits * (long)threat.HitsMax) best = threat;
            }
            if (h.Dangerous != null && h.Trip.GatherUntil == 0 && p.Hits * 2L <= p.HitsMax) best = h.Dangerous;
            else if (best != null && finish != null && !h.Emergency && !h.Critical && (!h.Defending || finish.Combatant == p)) best = finish;
            if (h.ServerMode && BossFightStep(p,h,best,now)) return;
            if (h.ServerMode && EnforcePursuitLeash(p,h,best,now)) return;
            if (current is BaseCreature occupied && Claimed(p,h,occupied)) p.Combatant = null;
            if (h.Focus != null && Claimed(p,h,h.Focus)) h.Focus = null;
            if (current != null && current != best && (current == h.Focus || current.Deleted ||
                !current.Alive || current.Map != p.Map || !p.CanSee(current) || !p.InLOS(current)))
                p.Combatant = null;
            if (best == null)
            {
                if (treating || p.Combatant != null) return;
                if (h.ServerMode && SafeMeditation(p,h,now)) return;
                if (avoided) Diagnose(h,"위험 몬스터 회피",now);
                if (now < h.NextPatrol) return;
                // A lost sight line permits travel to the last seen tile only.
                if (h.ServerMode && h.Lagging == null && h.Focus != null && !h.Focus.Deleted && h.Focus.Alive &&
                    (!Boss(h.Focus) || AutoDiscordance.Profile(p).EngageBoss) && !h.Avoids(p.Location,h.LastVisible) &&
                    !h.Focus.Controlled && !h.Focus.Summoned && h.Focus.Map == p.Map &&
                    now < h.PursueUntil && !p.InRange(h.LastVisible, 1) && h.Trip.GatherUntil == 0)
                { Walk(p, h, h.LastVisible); return; }
                h.Focus = null;
                if (h.Lagging != null && !p.InRange(h.Lagging, 10))
                {
                    if (now >= h.NextWait)
                    {
                        h.WaitUntil = now + 5000; h.NextWait = now + 12000;
                        if (h.ServerMode) p.SendMessage("뒤처진 펫을 잠시 기다립니다.");
                    }
                    if (now < h.WaitUntil)
                    {
                        if (h.ServerMode)
                        {
                            if (p.InRange(h.Lagging, 14) && now >= h.NextRecall &&
                                (h.Lagging.ControlOrder != OrderType.Follow || h.Lagging.ControlTarget != p))
                            {
                                TryApplyPetOrder(p, 6, unchecked((uint)(int)h.Lagging.Serial), 0);
                                h.NextRecall = now + 1000;
                            }
                            // Wait on cleared ground. Never chase a straggler across the map.
                            if (now + 2000 < h.WaitUntil || p.InRange(h.Lagging, 14) || h.Defending) return;
                        }
                        else if (now + 3500 < h.WaitUntil) return;
                        Walk(p, h, h.Lagging.Location, 3);
                        return;
                    }
                }
                if (h.ServerMode && RecoverDrops(p,h,now)) return;
                if (h.ServerMode && !h.Defending && now >= h.RestRetry && h.Trip.GatherUntil == 0 &&
                    (LowStamina(p) || (h.Mage && p.Mana * 5L < p.ManaMax) ||
                     (p.HitsMax > 0 && p.Hits * 100L <= p.HitsMax * 40L)))
                {
                    if (h.RestStart == 0) h.RestStart = now;
                    if (now - h.RestStart < 5000) return;
                    h.RestRetry = now + 20000;
                }
                h.RestStart = 0;
                h.Search.Advance(p, h, now);
                return;
            }
            h.RestStart = 0;
            h.MeditationUntil = 0;
            if (p.Meditating) p.DisruptiveAction();
            if (h.ServerMode && !treating && (h.Focus != best || h.AutoSlayer != null && !AutoDiscordance.Profile(p).Allows(23)))
                TrySlayerGear(p,h,best,now);
            if (!h.Mage && p.Weapon is BaseWeapon actualWeapon) weapon = actualWeapon;
            h.Search.Fight();
            h.NextPatrol = now + 500;
            h.LastVisible = best.Location;
            h.PursueUntil = now + 4000;
            if (h.Focus != best || h.LastHits != best.Hits)
            {
                h.NoDamageUntil = now + 60000;
                h.StallTarget = best.Serial;
                h.StallCount = 0;
            }
            if (h.Focus != best || h.LastHits != best.Hits ||
                (!h.Mage && p.Combatant == best && p.NextCombatTime > h.Swing && p.InRange(best, weapon.MaxRange)))
            {
                if (h.Focus != best)
                {
                    h.LeadUntil = now + 1800;
                    h.NextOrder = now;
                }
                h.Focus = best;
                h.LastHits = best.Hits;
                h.Swing = p.NextCombatTime;
                h.Deadline = now + StallMs;
                h.BestDistance = p.GetDistanceToSqrt(best);
            }
            double distance = p.GetDistanceToSqrt(best);
            if (distance < h.BestDistance) { h.BestDistance = distance; h.Deadline = now + StallMs; }
            // A slow weapon waiting for its native swing is not stuck.
            if (!h.Mage && p.Combatant == best && p.InRange(best, weapon.MaxRange))
                h.Deadline = Math.Max(h.Deadline, p.NextCombatTime + HuntIntervalMs);
            if (now >= h.Deadline || (h.ServerMode && now >= h.NoDamageUntil &&
                best.Combatant != p && !AttackingPet(p,best)))
            {
                if (h.ServerMode && RecoverStall(p,h,best,now)) return;
                if (p.Combatant == best) p.Combatant = null;
                if (h.Ignored.Count >= 64) h.Ignored.Clear();
                h.Ignored[best.Serial] = now + 15000; h.Focus = null;
                Diagnose(h,!p.InLOS(best) ? "시야 막힘" : !p.InRange(best,h.Mage ? 10 : weapon.MaxRange) ? "접근 실패" : "공격 진행 없음",now);
                p.SendMessage("공격 진행이 없어 다른 대상을 찾습니다.");
                return;
            }
            if (!treating && h.ServerMode && h.Trip.GatherUntil == 0 && !h.Defending && now >= h.NextOrder)
            {
                h.NextOrder = now + 600;
                int delay = 0;
                bool oneFront = RolePet(p,h,h.Tank) && (h.Threats.Count >= 3 || Boss(best));
                if (RolePet(p,h,h.Tank) && h.Tank.Combatant != best && h.Tank.ControlTarget != best)
                { SendHuntOrder(p,h,h.Tank,best); delay = 75; }
                var pets = p.GetMobilesInRange(14);
                try
                {
                    foreach (Mobile m in pets)
                    {
                        if (!(m is BaseCreature pet) || pet == h.Tank || RearSupport(p,h,pet) ||
                            !pet.Controlled || pet.ControlMaster != p || pet.IsStabled || pet.IsDeadPet ||
                            !h.Contains(pet.Location)) continue;
                        if (oneFront)
                        {
                            // A boss or a large pack gets one durable frontliner.
                            // Pull extra pets off the same tile to reduce area-damage losses.
                            if (pet.Combatant == best || pet.ControlTarget == best)
                            {
                                BaseCreature rear = pet;
                                int wait = delay;
                                Timer.DelayCall(TimeSpan.FromMilliseconds(wait), () =>
                                {
                                    if (rear.Alive && rear.Controlled && rear.ControlMaster == p)
                                    {
                                        rear.Combatant = null;
                                        TryApplyPetOrder(p,6,unchecked((uint)(int)rear.Serial),0);
                                    }
                                });
                                delay += 75;
                            }
                            continue;
                        }
                        if ((pet.ControlOrder == OrderType.Guard || pet.ControlOrder == OrderType.Attack ||
                            (pet.ControlOrder == OrderType.Follow && pet.ControlTarget == p)) &&
                            pet.Combatant != best && pet.ControlTarget != best)
                        {
                            // Owner-wide order throttle is 50 ms, including different pets.
                            BaseCreature follower = pet;
                            int wait = delay;
                            if (wait == 0) SendHuntOrder(p,h,follower,best);
                            else Timer.DelayCall(TimeSpan.FromMilliseconds(wait), () => SendHuntOrder(p,h,follower,best));
                            delay += 75;
                        }
                    }
                }
                finally { pets.Free(); }
            }
            if (!treating && WaitForPet(p,h,best,now)) return;
            int attackRange = h.Mage ? 10 : weapon.MaxRange;
            if (!treating && h.ServerMode && h.Threats.Count >= 4 &&
                p.Hits * 100L <= p.HitsMax * 65L && CrowdStep(p,h,best,attackRange,now)) return;
            if (!p.InRange(best, attackRange))
            {
                if (!treating || selfBandage)
                {
                    if (!Walk(p, h, best.Location, attackRange) && melee && h.Lagging == null &&
                        h.Recovering.Count == 0 && !h.Defending)
                        h.Deadline = Math.Min(h.Deadline, now + 2000);
                }
                return;
            }
            if (!treating && h.ServerMode && (h.Mage ? now < h.NextCast :
                weapon is BaseRanged ? CanShootAfterStep(p,now) : p.NextCombatTime - now >= 650) &&
                CrowdStep(p, h, best, attackRange, now)) return;
            if (h.Mage) MageAttack(p,h,best,now);
            else
            {
                if (p.Combatant != best) p.Attack(best);
                if (!treating && h.ServerMode && weapon is BaseRanged bow && p.Combatant == best &&
                    h.Lagging == null && h.Recovering.Count == 0) ArcherStep(p, h, best, bow, now);
            }
        }

        private static void SendHuntOrder(PlayerMobile owner, AutoHuntSession hunt, BaseCreature pet, BaseCreature enemy)
        {
            lock (RateLimitLock)
                if (!Sessions.TryGetValue(owner.Serial, out var active) || active != hunt) return;
            if (RearSupport(owner,hunt,pet)) return;
            if (!ActiveOwner(owner.NetState, owner) || !owner.Alive || !owner.Warmode ||
                owner.Hidden || owner.Frozen || owner.Paralyzed || owner.Map != hunt.Map ||
                !hunt.Contains(owner.Location) || hunt.Focus != enemy || enemy.Deleted || !enemy.Alive ||
                hunt.Emergency || hunt.Defending || pet.Spell is Server.Spells.Fourth.GreaterHealSpell ||
                hunt.Recovering.Contains(pet) || Low(pet, 40) ||
                pet.Deleted || pet.Map != hunt.Map || pet.IsStabled || pet.IsDeadPet ||
                pet.Combatant == enemy || pet.ControlTarget == enemy || !hunt.Contains(pet.Location) ||
                !(pet.ControlOrder == OrderType.Guard || pet.ControlOrder == OrderType.Attack ||
                  (pet.ControlOrder == OrderType.Follow && pet.ControlTarget == owner)) ||
                (!AutoDiscordance.Profile(owner).EngageBoss && Boss(enemy) &&
                    enemy.Combatant != owner && !AttackingPet(owner,enemy)) ||
                !NextEnemy(owner, enemy, hunt)) return;
            TryApplyPetOrder(owner, 1, unchecked((uint)(int)pet.Serial), unchecked((uint)(int)enemy.Serial));
        }

        // One shared rescue per owner, independent of pet swaps and hunt toggles.
        private sealed class RescueCast
        {
            public bool Used;
            public long Next;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlayerMobile, RescueCast> RescueCasts =
            new System.Runtime.CompilerServices.ConditionalWeakTable<PlayerMobile, RescueCast>();

        private static void TryPetGreaterHeal(PlayerMobile owner, AutoHuntSession hunt)
        {
            if (!owner.Alive || owner.HitsMax <= 0) return;
            if (owner.Hits * 100L >= owner.HitsMax * 60L)
            {
                if (RescueCasts.TryGetValue(owner, out var previous)) previous.Used = false;
                return;
            }
            if (!AutoDiscordance.Profile(owner).Allows(9) || owner.Hits * 100L > owner.HitsMax * 30L || owner.Followers <= 0 ||
                owner.Hidden || owner.Poisoned || Server.Items.MortalStrike.IsWounded(owner) ||
                owner.Map == null || owner.Map == Map.Internal || (hunt != null && hunt.Trip.InTown)) return;

            var rescue = RescueCasts.GetValue(owner, key => new RescueCast());
            long now = Core.TickCount;
            if (rescue.Used || now < rescue.Next) return;
            rescue.Next = now + 1000;
            BaseCreature healer = null;
            double best = 0;
            foreach (Mobile m in owner.AllFollowers)
            {
                if (!(m is BaseCreature pet) || pet.Deleted || !pet.Alive || pet.IsDeadPet ||
                    pet.IsStabled || pet.Summoned || !pet.Controlled || pet.ControlMaster != owner ||
                    !pet.Commandable || pet.Map != owner.Map || (pet is IMount mount && mount.Rider != null) ||
                    pet.ControlOrder == OrderType.Stay || pet.ControlOrder == OrderType.Stop ||
                    Low(pet, 40) || (hunt != null && hunt.Recovering.Contains(pet)) ||
                    pet.Frozen || pet.Paralyzed || pet.Spell != null || pet.Target != null ||
                    now < pet.NextSpellTime || pet.Mana < 11 || !pet.InRange(owner, 10) ||
                    !pet.CanSee(owner) || !pet.InLOS(owner) || !pet.CanBeBeneficial(owner, false, false)) continue;
                double skill = pet.Skills[SkillName.Magery].Value;
                if (skill > best) { healer = pet; best = skill; }
            }
            if (healer == null) return;
            var spell = new Server.Spells.Fourth.GreaterHealSpell(healer, null);
            spell.GetCastSkills(out double minimum, out _);
            if (best <= minimum) return;
            spell.InstantTarget = owner;
            if (!spell.Cast()) return;
            rescue.Used = true;
            rescue.Next = now + 60000;
            owner.SendMessage(0x44, "{0}이(가) 주인에게 상급 치유를 시전합니다.", healer.Name);
        }

        // React independently of the owner's weapon, spell, cursor and bandage timers.
        private static bool DefendOwner(PlayerMobile owner, AutoHuntSession hunt)
        {
            if (!owner.Alive || owner.Hidden || owner.Map == null || owner.Map == Map.Internal ||
                owner.Followers <= 0 || owner.Combatant is PlayerMobile ||
                (hunt != null && (hunt.Emergency || hunt.Trip.InTown || hunt.Trip.GatherUntil != 0)))
                return false;

            BaseCreature threat = null;
            double nearest = double.MaxValue;
            var nearby = owner.GetMobilesInRange(QueryRange);
            try
            {
                foreach (Mobile m in nearby)
                {
                    if (!(m is BaseCreature enemy) || enemy.Combatant != owner || enemy.Summoned ||
                        enemy.IsDeadPet || enemy.IsStabled || enemy.Blessed || enemy.GetMaster() != null ||
                        (hunt != null && !hunt.Contains(enemy.Location)) ||
                        !IsSafeAttackTarget(owner, enemy, null)) continue;
                    double distance = owner.GetDistanceToSqrt(enemy);
                    if (distance < nearest) { nearest = distance; threat = enemy; }
                }
            }
            finally { nearby.Free(); }
            if (threat == null) return false;

            // Issue one order per tick, rotating past pets that refused an order.
            BaseCreature selected = null;
            DateTime now = DateTime.UtcNow, oldest = DateTime.MaxValue;
            foreach (Mobile m in owner.AllFollowers)
            {
                if (!(m is BaseCreature pet) || pet.Deleted || !pet.Alive || !pet.Controlled ||
                    pet.ControlMaster != owner || !pet.Commandable || pet.AIObject == null ||
                    pet.IsDeadPet || pet.IsStabled || pet.Summoned || pet.Map != owner.Map ||
                    pet.Spell is Server.Spells.Fourth.GreaterHealSpell ||
                    (pet is IMount mount && mount.Rider != null) || !owner.InRange(pet, 14) ||
                    Low(pet, 40) || (hunt != null && (hunt.Recovering.Contains(pet) || !hunt.Contains(pet.Location))) ||
                    !(pet.ControlOrder == OrderType.None || pet.ControlOrder == OrderType.Attack ||
                      (pet.ControlOrder == OrderType.Guard && (pet.ControlTarget == null || pet.ControlTarget == owner)) ||
                      (pet.ControlOrder == OrderType.Follow && pet.ControlTarget == owner)) ||
                    (hunt != null && RearSupport(owner,hunt,pet)) ||
                    pet.Combatant == threat || (pet.ControlOrder == OrderType.Attack && pet.ControlTarget == threat) ||
                    pet.Combatant is PlayerMobile || pet.ControlTarget is PlayerMobile other && other != owner)
                    continue;
                DateTime last;
                lock (RateLimitLock)
                    last = LastPetOrders.TryGetValue(pet.Serial, out var stamp) ? stamp.Time : DateTime.MinValue;
                if (now - last < TimeSpan.FromSeconds(1)) continue;
                if (hunt != null && pet == hunt.Tank) { selected = pet; break; }
                if (last >= oldest) continue;
                selected = pet;
                oldest = last;
            }
            if (selected != null)
                TryApplyPetOrder(owner, 1, unchecked((uint)(int)selected.Serial), unchecked((uint)(int)threat.Serial));
            return true;
        }

        private static void TickPetAssist()
        {
            if (World.Saving || World.Loading || Core.Closing) return;
            int active;
            lock (RateLimitLock) active = Sessions.Count;
            int allowance = Math.Max(1,Math.Min(256,2048 / Math.Max(1,active)));
            bool manualDue = Core.TickCount >= NextManualAssist;
            if (manualDue) NextManualAssist = Core.TickCount + 1000;
            foreach (NetState state in NetState.Instances)
            {
                PlayerMobile owner = state.Mobile as PlayerMobile;
                if (!ActiveOwner(state, owner)) continue;
                AutoHuntSession hunt;
                lock (RateLimitLock) Sessions.TryGetValue(owner.Serial, out hunt);
                if (hunt == null && !manualDue && owner.Followers <= 0) continue;
                try
                {
                    TryPetGreaterHeal(owner, hunt);
                    if (hunt != null)
                    {
                        hunt.NodesLeft = allowance;
                        if (hunt.Retreating) { RetreatTick(owner,hunt); continue; }
                        if (hunt.ServerMode) RefreshStyle(owner,hunt);
                        if (hunt.Trip.InTown) { SupplyReturn(owner, hunt); continue; }
                        string reason = !owner.Alive ? "사망" : owner.Map != hunt.Map ? "지도 변경" :
                            !hunt.Contains(owner.Location) ? "사냥 범위 이탈" :
                            hunt.ExpiresAt <= DateTime.UtcNow ? "앱 연결 확인 시간 초과" :
                            hunt.ServerMode && !owner.Warmode ? "전투 모드 해제" : null;
                        if (reason != null) { EndHunt(owner, hunt, reason); continue; }
                        if (hunt.ServerMode)
                        {
                            RefreshRoles(owner,hunt,Core.TickCount);
                            ScanRisk(owner,hunt);
                            if (RecoverFromStatus(owner,hunt,Core.TickCount)) continue;
                            SupportTank(owner,hunt,Core.TickCount);
                        }
                        if (AutoDiscordance.ShouldReturn(owner) && StopIfNeeded(state, owner, hunt)) continue;
                        bool carePending = hunt.ServerMode && hunt.Mage && owner.Backpack != null &&
                            MageCare(owner,hunt,Core.TickCount);
                        if (hunt.ServerMode && ProtectPets(owner, hunt)) continue;
                        if (carePending) continue;
                        if (hunt.ServerMode && SupplyCheck(owner, hunt)) continue;
                        if (StopIfNeeded(state, owner, hunt)) continue;
                        if (hunt.Trip.GatherUntil != 0 && owner.Combatant == null) continue;
                    }
                    bool defending = DefendOwner(owner, hunt);
                    if (hunt != null) hunt.Defending = defending;
                    if (hunt == null && !manualDue) continue;
                    if (!owner.Alive || owner.Map == null || owner.Map == Map.Internal ||
                        !owner.Warmode || owner.Hidden || owner.Frozen || owner.Paralyzed ||
                        owner.Spell != null || owner.Target != null || owner.Holding != null || owner.HasTrade ||
                        owner.Backpack == null || !(owner.Weapon is BaseWeapon weapon)) continue;
                    if (hunt == null) AssistPetTarget(state, owner, weapon);
                    else RunHunt(owner, hunt, weapon);
                }
                catch (Exception ex)
                {
                    if (hunt != null) EndHunt(owner, hunt, "서버 처리 오류");
                    Console.WriteLine("PetAssist: {0}: {1}", owner.Serial, ex);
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

            if (BandageContext.GetContext(owner) != null || OutOfAmmo(owner)) return;
            BaseCreature chosen = null;
            IPooledEnumerable nearby = owner.Map.GetMobilesInRange(owner.Location, 14);
            try
            {
                foreach (Mobile mobile in nearby)
                {
                    if (!(mobile is BaseCreature pet) || pet.Deleted || !pet.Alive ||
                        !pet.Controlled || pet.ControlMaster != owner || pet.IsDeadPet ||
                        pet.IsStabled || pet.Map != owner.Map ||
                        pet.ControlOrder == OrderType.Stop || pet.ControlOrder == OrderType.Stay ||
                        pet.ControlOrder == OrderType.Follow ||
                        !(pet.Combatant is BaseCreature target) || target.IsDeadPet ||
                        target.IsInvulnerable || target.Blessed ||
                        !IsSafeAttackTarget(owner, target, pet) ||
                        !owner.InRange(target, weapon.MaxRange)) continue;
                    // Keep a shared target stable rather than switching between multiple pets.
                    if (target == current) return;
                    if (chosen == null || owner.GetDistanceToSqrt(target) < owner.GetDistanceToSqrt(chosen))
                        chosen = target;
                }
            }
            finally { nearby.Free(); }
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
            // Never auto-pick cursed equipment. It can become stuck on the
            // character until Remove Curse is used, so it must not enter the
            // normal upgrade/loot pipeline accidentally.
            if (item != null && item.LootType == LootType.Cursed)
                return false;
            if (item is Spellbook spellbook)
                return !spellbook.Attributes.IsEmpty || (int)spellbook.Slayer != 0 || (int)spellbook.Slayer2 != 0;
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

        private static AosAttributes GearAttributes(Item item)
        {
            if (item is Spellbook spellbook) return spellbook.Attributes;
            if (item is BaseWeapon weapon) return weapon.Attributes;
            if (item is BaseArmor armor) return armor.Attributes;
            if (item is BaseJewel jewel) return jewel.Attributes;
            if (item is BaseClothing clothing) return clothing.Attributes;
            return null;
        }

        private static bool RareHuntGear(Item item)
        {
            if (item is Spellbook spellbook)
                return (int)spellbook.Slayer != 0 || (int)spellbook.Slayer2 != 0;
            if (item is BaseWeapon weapon)
                return weapon.ArtifactRarity > 0 || weapon.IsSetItem || weapon.IsImbued ||
                    (int)weapon.Slayer != 0 || (int)weapon.Slayer2 != 0 || (int)weapon.Slayer3 != 0;
            if (item is BaseArmor armor) return armor.ArtifactRarity > 0 || armor.IsImbued;
            if (item is BaseJewel jewel) return jewel.ArtifactRarity > 0;
            if (item is BaseClothing clothing) return clothing.ArtifactRarity > 0;
            return false;
        }

        private static int HuntGearScore(Item item, bool mage)
        {
            AosAttributes a = GearAttributes(item);
            if (a == null) return Int32.MinValue;
            int score = a.DefendChance * 2 + a.LowerManaCost * 3 + a.RegenHits * 2 +
                a.BonusHits + a.BonusStam + a.RegenStam;
            if (mage)
                score += a.SpellDamage * 3 + a.CastSpeed * 18 + a.CastRecovery * 10 +
                    a.LowerRegCost + a.RegenMana * 8 + a.BonusMana * 2 + a.BonusInt;
            else
                score += a.WeaponDamage * 2 + a.WeaponSpeed * 2 + a.AttackChance * 2 +
                    a.BonusStr + a.BonusDex;
            if (item is BaseWeapon weapon && ((int)weapon.Slayer != 0 ||
                (int)weapon.Slayer2 != 0 || (int)weapon.Slayer3 != 0)) score += 1000;
            return score;
        }

        private static bool EssentialHuntLoot(Item item)
        {
            Type type = item.GetType();
            return item is Gold || item is Bandage || item is Arrow || item is Bolt ||
                item is SpellScroll || item is BaseInstrument ||
                Array.IndexOf(Loot.RegTypes,type) >= 0 || Array.IndexOf(NecroRegTypes,type) >= 0;
        }

        private static bool ResourceHuntLoot(Item item)
        {
            return item is BaseHides || item is BaseLeather || item is BaseOre || item is BaseIngot ||
                item is BaseGranite || item is BaseLog || item is BaseScales || item is BaseClothMaterial ||
                item is Feather || item is Wool;
        }

        private static bool SlayerHuntGear(Item item)
        {
            return item is BaseWeapon weapon && ((int)weapon.Slayer != 0 ||
                (int)weapon.Slayer2 != 0 || (int)weapon.Slayer3 != 0) ||
                item is Spellbook book && ((int)book.Slayer != 0 || (int)book.Slayer2 != 0);
        }

        private static bool WorthHuntLoot(PlayerMobile p, Item item, bool mage)
        {
            if (!AllowAutoLoot(item)) return false;
            bool gear = item is Spellbook || item is BaseWeapon || item is BaseArmor || item is BaseJewel || item is BaseClothing;
            int mode=AutoDiscordance.Profile(p).LootMode;
            if (gear)
            {
                if (mode == 0) return SlayerHuntGear(item);
                if (mode == 2) return true;
                if (RareHuntGear(item)) return true;
                int candidate = HuntGearScore(item,mage);
                if (candidate < 8) return false;
                Item equipped = item is BaseWeapon ? p.Weapon as Item :
                    item.Layer == Layer.Invalid ? null : p.FindItemOnLayer(item.Layer);
                int current = equipped == null ? 0 : HuntGearScore(equipped,mage);
                return candidate >= current + 5;
            }
            // Never delete carried items. Near the weight limit simply stop taking
            // low-priority loot; the existing supply trip banks the kept drops.
            return EssentialHuntLoot(item) || mode == 3 && ResourceHuntLoot(item) && !Heavy(p,item.PileWeight);
        }

        private static void TryCollectGold(Mobile owner)
        {
            // Keep the actual backpack and carry limits, not an artificial 90% cutoff.
            if (owner.Backpack == null || owner.TotalWeight >= owner.MaxWeight) return;
            PlayerMobile playerOwner = owner as PlayerMobile;
            if (playerOwner == null) return;
            bool mageLoot = UsesMagicSupplies(playerOwner);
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
                        if (!gold && (!near || !WorthHuntLoot(playerOwner,content,mageLoot))) continue;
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
                !HasMonsterLootRights(owner, source) || !source.CanLoot(owner, candidate) ||
                !WorthHuntLoot(playerOwner,candidate,mageLoot)) return;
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
                    TrackDrop(playerOwner,candidate,owner.Backpack.GetAmount(typeof(Gold)) - before);
                    Server.Custom.Convenience.RecordLoot(playerOwner,
                        (long)owner.Backpack.GetAmount(typeof(Gold)) - before,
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
            if (source.Owner != owner && owner is PlayerMobile looter && !AutoDiscordance.Profile(looter).Loot) return false;
            if ((source.Owner != owner && (!HasMonsterLootRights(owner, source) ||
                !(owner is PlayerMobile hunter) || !WorthHuntLoot(hunter,item,session.Mage))) ||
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
                Dungeon = Region.Find(center, map).GetRegion(typeof(Server.Regions.DungeonRegion));
                Radius = token == 0 && Dungeon != null ? Math.Max(map.Width, map.Height) : radius;
                ExpiresAt = expiresAt;
                ServerOwnsLoot = serverOwnsLoot;
            }
            public bool ServerMode { get { return Token == 0; } }
            public bool Mage;
            public int Mode;
            public BaseWeapon LastWeapon;
            public long NextStyle, RestStart, RestRetry, NextNecro, NecroComboUntil;
            public Serial NecroCombo;
            public long MeditationUntil, MeditationRetry, NextRole, NextSupport, NextSlayer, DiagnosticUntil;
            public string Diagnostic;
            public BaseCreature Tank, Support, LearnedTarget;
            public int TeamHealth, LastOwnDamage;
            public long LastDamageTime;
            public Item OriginalSlayer, AutoSlayer;
            public readonly Dictionary<string, CombatLearning> LearnedSpells = new Dictionary<string, CombatLearning>();
            public readonly Dictionary<string, CombatLearning> ElementSpells = new Dictionary<string, CombatLearning>();
            public readonly Dictionary<Type, CombatLearning> Incoming = new Dictionary<Type, CombatLearning>();
            public readonly Dictionary<Type, CombatLearning> Outgoing = new Dictionary<Type, CombatLearning>();
            public List<Hazard> Dangers;
            public readonly Dictionary<Serial,DamageSample> Damage = new Dictionary<Serial,DamageSample>();
            public readonly HashSet<Serial> Claims = new HashSet<Serial>();
            public readonly List<Point3D> Busy = new List<Point3D>();
            public bool BusyArea(Point3D pos)
            {
                foreach (var center in Busy)
                    if (Math.Abs(center.Z-pos.Z) <= 16 && Gap(center,pos) <= 6) return true;
                return false;
            }
            public int NodesLeft;
            public BaseCreature Dangerous;
            public bool Critical;
            public long NextMelee, LeadUntil, NextRiskScan, NextAlert, NoDamageUntil, NextDefenseBuff, NextExplosion, NextCrowdBard;
            public readonly List<Point3D> Bosses = new List<Point3D>();
            public bool Avoids(Point3D from, Point3D next)
            {
                if (!ServerMode) return false;
                if (Dangers != null)
                    foreach (var r in Dangers)
                        if (r.Map == Map && Closer(from,next,r.Center,6)) return true;
                foreach (var boss in Bosses)
                    if (Closer(from,next,boss,10)) return true;
                return false;
            }
            public BaseCreature Focus, Lagging;
            public Serial PursuitTarget, BossTarget;
            public Point3D PursuitOrigin;
            public bool Emergency, Retreating;
            public long RetreatUntil, NextRetreatAttempt, PursuitDeadline, PursuitReturnUntil, StatusSince;
            public long NextRecall, NextStride, WaitUntil, NextWait, RescueDeadline;
            public readonly HashSet<BaseCreature> Recovering = new HashSet<BaseCreature>();
            public readonly HashSet<BaseCreature> Companions = new HashSet<BaseCreature>();
            public readonly Dictionary<Serial, long> Ignored = new Dictionary<Serial, long>();
            public int PetSteps, LastHits, StallCount;
            public Serial StallTarget;
            public double BestDistance;
            public Corpse Drop;
            public long DropProgress;
            public int DropDistance, DropItemCount;
            public bool Defending, WaitLoot;
            public readonly LocalRoute Local = new LocalRoute();
            public readonly List<BaseCreature> Threats = new List<BaseCreature>();
            public Point3D LastVisible;
            public long PursueUntil, LootUntil, NextLootScan, RestUntil, PetEscapeAt;
            public int Evades;
            public long NextCast, NextHeal, NextArea, ManaNotice, ReagentCheck, NextBandage, NextPatrol, NextOrder, NextPetStep, Deadline, Swing;
            public bool ServerOwnsLoot { get; }
            public uint Token { get; }
            public Map Map { get; }
            public Point3D Center { get; }
            public int Radius { get; }
            public readonly Region Dungeon;
            public readonly Sweep Search = new Sweep();
            public readonly SupplyTrip Trip = new SupplyTrip();
            public bool Contains(Point3D point)
            {
                if (!Utility.InRange(point, Center, Radius)) return false;
                var region = Region.Find(point, Map);
                return region.GetRegion(typeof(Server.Regions.DungeonRegion)) == Dungeon;
            }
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
        internal sealed class Preferences
        {
            public int Mode = 3, Priority, Distance = 6, Pet = 70, Self = 60, Return = 30;
            public bool Loot = true;
            // 0: slayer only, 1: equipment upgrades, 2: all magical gear, 3: upgrades + resources
            public int LootMode = 1;
            public int Disabled = 1 << 23; // Equipment swaps require explicit opt-in.
            public bool Allows(int bit) { return (Disabled & (1 << bit)) == 0; }
            public bool BardChosen, EngageBoss;
            public bool Melee = true, AreaMagic = true;
        }

        private static readonly Dictionary<PlayerMobile, Preferences> Profiles = new Dictionary<PlayerMobile, Preferences>();
        internal static Preferences Profile(PlayerMobile p)
        {
            if (!Profiles.TryGetValue(p, out var profile)) Profiles[p] = profile = new Preferences();
            return profile;
        }

        private static string Key(PlayerMobile p) { return "HuntSettings1_" + (int)p.Serial; }

        internal static string LootLabel(int mode)
        {
            switch (mode)
            {
                case 0: return "슬레이어만";
                case 2: return "마법 장비 전부";
                case 3: return "상위 장비+재료";
                default: return "현재보다 좋은 장비";
            }
        }

        // Account tags follow normal account saves. Do not persist the hunt,
        // a pending trip, or permission to make repeated supply purchases.
        private static void SaveProfile(PlayerMobile p)
        {
            if (!(p.Account is Server.Accounting.Account account)) return;
            var f = Profile(p);
            int flags = (f.Loot ? 1 : 0) | (f.BardChosen && Enabled.Contains(p) ? 2 : 0) |
                (SelfCare.Contains(p) ? 4 : 0) | (PetCare.Contains(p) ? 8 : 0) |
                (Retreat.Contains(p) ? 16 : 0) | (ContinueAfterDeath.Contains(p) ? 32 : 0) |
                (CareConfigured.Contains(p) ? 64 : 0) | (f.BardChosen ? 128 : 0);
            account.SetTag(Key(p) + "_Disabled", f.Disabled.ToString());
            account.SetTag(Key(p) + "_AI3", "1");
            account.SetTag(Key(p) + "_Area", f.AreaMagic ? "1" : "0");
            account.SetTag(Key(p) + "_Melee", f.Melee ? "1" : "0");
            account.SetTag(Key(p) + "_Boss", f.EngageBoss ? "1" : "0");
            account.SetTag(Key(p) + "_LootMode", f.LootMode.ToString());
            account.SetTag(Key(p), String.Join(",", new int[] {
                f.Mode, f.Priority, f.Distance, f.Pet, f.Self, f.Return, flags }));
        }

        private static void LoadProfile(PlayerMobile p)
        {
            Disable(p);
            var f = Profile(p);
            if (p.Skills[SkillName.Veterinary].Value >= 60.0) PetCare.Add(p);
            if (!(p.Account is Server.Accounting.Account account)) return;
            if (Int32.TryParse(account.GetTag(Key(p) + "_Disabled"),out int disabled) && disabled >= 0 && disabled < (1 << 28))
                f.Disabled = disabled | (account.GetTag(Key(p) + "_AI3") == "1" ? 0 : 1 << 23);
            f.AreaMagic = account.GetTag(Key(p) + "_Area") != "0";
            f.Melee = account.GetTag(Key(p) + "_Melee") != "0";
            f.EngageBoss = account.GetTag(Key(p) + "_Boss") == "1";
            if (Int32.TryParse(account.GetTag(Key(p) + "_LootMode"),out int lootMode) && lootMode >= 0 && lootMode <= 3)
                f.LootMode=lootMode;
            string raw = account.GetTag(Key(p));
            if (String.IsNullOrEmpty(raw)) return;
            string[] fields = raw.Split(',');
            if (fields.Length != 7) return;
            int[] values = new int[7];
            for (int i = 0; i < fields.Length; i++)
                if (!Int32.TryParse(fields[i], out values[i])) return;
            if (values[0] < 1 || values[0] > 3 || values[1] < 0 || values[1] > 3 ||
                values[2] < 2 || values[2] > 10 || values[3] < 50 || values[3] > 95 ||
                values[4] < 30 || values[4] > 95 || values[5] < 10 || values[5] > 50 ||
                values[5] >= values[4] || values[6] < 0 || values[6] > 255) return;
            f.Mode = values[0]; f.Priority = values[1]; f.Distance = values[2];
            f.Pet = values[3]; f.Self = values[4]; f.Return = values[5];
            int flags = values[6];
            f.Loot = (flags & 1) != 0;
            f.BardChosen = (flags & 128) != 0;
            if ((flags & 2) != 0) Enabled.Add(p);
            if ((flags & 4) != 0) SelfCare.Add(p);
            if ((flags & 64) != 0)
            {
                CareConfigured.Add(p);
                if ((flags & 8) != 0) PetCare.Add(p);
                else PetCare.Remove(p);
            }
            if ((flags & 16) != 0) Retreat.Add(p);
            if ((flags & 32) != 0) ContinueAfterDeath.Add(p);
        }

        internal static bool HasBardSkill(PlayerMobile p)
        {
            return p.Skills[SkillName.Discordance].Value > 0 ||
                p.Skills[SkillName.Peacemaking].Value >= 50 || p.Skills[SkillName.Provocation].Value >= 50;
        }

        internal static void OnHuntStarted(PlayerMobile p)
        {
            if (Profile(p).BardChosen) return;
            Enabled.Remove(p);
            if (HasBardSkill(p) &&
                p.Backpack != null)
                foreach (BaseInstrument instrument in p.Backpack.FindItemsByType<BaseInstrument>())
                    if (!instrument.Deleted && instrument.UsesRemaining > 0) { Enabled.Add(p); break; }
        }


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
                if (e.Mobile is PlayerMobile player) LoadProfile(player);
            };
            EventSink.Disconnected += e =>
            {
                if (e.Mobile is PlayerMobile player) Disable(player);
            };
            Server.Commands.CommandSystem.Register("HuntDiag", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile player) AutoHuntPets.PrintHuntDiagnosis(player);
            });
            Server.Commands.CommandSystem.Register("HuntStatus", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile p) p.SendMessage("자동사냥 · " + AutoHuntPets.HuntStatus(p));
            });
            Server.Commands.CommandSystem.Register("Hunt", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile p) Open(p);
            });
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

        private static readonly HashSet<PlayerMobile> Supply = new HashSet<PlayerMobile>();
        internal static bool SupplyOn(PlayerMobile p) { return Supply.Contains(p); }
        internal static bool BardOn(PlayerMobile p) { return Enabled.Contains(p); }
        internal static bool NeedsBandages(PlayerMobile p)
        {
            if (SelfCare.Contains(p) || PetCare.Contains(p)) return true;
            if (TreatPets(p))
                foreach (Mobile m in p.AllFollowers)
                    if (m is BaseCreature pet && pet.ControlMaster == p && !pet.IsStabled && !pet.Summoned &&
                        !pet.IsDeadPet && pet.Alive && !(pet is IMount mount && mount.Rider != null)) return true;
            return false;
        }
        private static readonly HashSet<PlayerMobile> Retreat = new HashSet<PlayerMobile>();
        private static readonly HashSet<PlayerMobile> ContinueAfterDeath = new HashSet<PlayerMobile>();
        internal static bool StopOnDeath(PlayerMobile owner) { return !ContinueAfterDeath.Contains(owner); }
        internal static bool TreatPets(PlayerMobile owner)
        {
            return PetCare.Contains(owner) || (!CareConfigured.Contains(owner) && AutoHuntPets.Hunting(owner));
        }

        internal static bool EscapeEnabled(PlayerMobile owner) { return Retreat.Contains(owner); }

        internal static bool ShouldReturn(PlayerMobile owner)
        {
            return Retreat.Contains(owner) && owner.HitsMax > 0 && owner.Hits * 100L <= owner.HitsMax * (long)Profile(owner).Return;
        }

        private static void Disable(PlayerMobile player)
        {
            Enabled.Remove(player);
            SelfCare.Remove(player);
            PetCare.Remove(player);
            Profiles.Remove(player);
            Supply.Remove(player);
            Retreat.Remove(player);
            ContinueAfterDeath.Remove(player);
            CareConfigured.Remove(player);
            CareRetry.Remove(player);
            Retry.Remove(player);
        }

        private static void SetDiscord(PlayerMobile player, bool enabled)
        {
            Profile(player).BardChosen = true;
            if (enabled)
            {
                Enabled.Add(player);
            }
            else
            {
                Enabled.Remove(player);
                Retry.Remove(player);
            }
            SaveProfile(player);
            player.SendMessage(enabled ? "자동 바드 ON" : "자동 바드 OFF");
        }

        private static void ToggleCare(PlayerMobile player, bool pet)
        {
            if (!CareConfigured.Contains(player)) PetCare.Add(player);
            CareConfigured.Add(player);
            var set = pet ? PetCare : SelfCare;
            bool enabled = !set.Remove(player);
            if (enabled) set.Add(player);
            SaveProfile(player);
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

        private sealed class SupplyGump : Server.Gumps.Gump
        {
            private readonly PlayerMobile owner;
            public SupplyGump(PlayerMobile p) : base(20, 20)
            {
                owner = p;
                AddPage(0);
                AddBackground(0, 0, 360, 391, 5054);
                AddLabel(18, 14, 1153, "서버 사냥 자동 보급 (접속 중만 유지)");
                AddLabel(18, 44, 63, "남은 수량 → 보충 목표 / 개당 골드");
                AddLabel(18, 70, 1153, "화살·볼트 100 → 1000 / 2");
                AddLabel(18, 95, 1153, "붕대 30 → 300 / 5");
                AddLabel(18, 120, 1153, "일반 시약 합계 50 → 500 / 마늘 3");
                AddLabel(18, 145, 1153, "사용 가능 악기 0 → 류트 3 / 21");
                AddLabel(18, 177, 63, "무게 90% 또는 부족 시 브리튼 귀환");
                AddLabel(18, 202, 1153, "왕복: 야외 4천 / 던전 3천~1.2만");
                AddLabel(18, 227, 1153, "가방·은행 골드 자동 결제 (반복)");
                AddLabel(18, 252, 1153, "사냥 골드·전리품 은행 입고 후 복귀");
                AddLabel(18, 277, 1153, "보급 후 무게 90% 이상이면 중지");
                AddLabel(18, 302, 1153, "기존 묶음에 합쳐진 물품은 가방 유지");
                AddButton(20, 340, 4005, 4007, 1, Server.Gumps.GumpButtonType.Reply, 0);
                AddLabel(54, 340, 1153, "켜기");
                AddButton(176, 340, 4017, 4019, 2, Server.Gumps.GumpButtonType.Reply, 0);
                AddLabel(210, 340, 1153, "끄기");
            }
            public override void OnResponse(NetState sender, Server.Gumps.RelayInfo info)
            {
                if (sender == null || sender.Mobile != owner || owner.NetState != sender ||
                    !sender.Running || owner.Deleted) return;
                if (info.ButtonID == 1) Supply.Add(owner);
                else if (info.ButtonID == 2) Supply.Remove(owner);
                Open(owner);
            }
        }

        private sealed class CommonGump : Server.Gumps.Gump
        {
            private readonly PlayerMobile owner;
            private static readonly string[] Labels = {
                "마법 화살", "파이어볼", "번개", "에너지 볼트", "해독", "치유", "상급 치유",
                "본인 붕대", "펫 선공 대기", "펫 응급마법", "장비 보호", "주 특수기", "보조 특수기",
                "화염 강타", "마인드 블라스트", "폭발", "축복", "보호", "마법 반사", "반응 갑옷", "평화유지", "도발",
                "안전 명상", "슬레이어 장비", "슬레이어 악기", "펫 역할 분담", "위험 몬스터 회피", "전투 학습"
            };
            public CommonGump(PlayerMobile p) : base(12,12)
            {
                owner = p;
                var f = Profile(p);
                AddPage(0);
                AddBackground(0,0,366,566,5054);
                AddLabel(16,12,63,"공통 설정 / " + AutoHuntPets.Style(p,f.Mode));
                AddLabel(16,39,1153,"기술은 숙련도와 장비 조건이 맞을 때 사용");
                for (int i = 0; i < Labels.Length; i++)
                {
                    int x = 14 + 174 * (i % 2), y = 73 + 29 * (i / 2);
                    AddButton(x,y,4005,4007,100+i,Server.Gumps.GumpButtonType.Reply,0);
                    AddLabel(x+34,y,f.Allows(i) ? 63 : 1153,Labels[i]+(f.Allows(i) ? " ON" : " OFF"));
                }
                AddLabel(16,481,1153,"장비 보호: 일괄판매·자동판매·자동분해");
                AddLabel(16,501,1153,"슬레이어 장비: 직접 켤 때만 교체");
                AddButton(16,532,4017,4019,1,Server.Gumps.GumpButtonType.Reply,0);
                AddLabel(52,532,1153,"자동사냥 설정으로");
            }
            public override void OnResponse(NetState sender, Server.Gumps.RelayInfo info)
            {
                if (sender == null || !sender.Running || sender.Mobile != owner || owner.NetState != sender ||
                    owner.Deleted || info.ButtonID == 0) return;
                if (info.ButtonID == 1) { AutoDiscordance.Open(owner); return; }
                int bit = info.ButtonID - 100;
                if (bit < 0 || bit >= Labels.Length) return;
                var f = Profile(owner);
                int updated = f.Disabled ^ (1 << bit);
                const int attackMask = 15 | (7 << 13);
                bool attackBit = (attackMask & (1 << bit)) != 0;
                if (attackBit && (updated & attackMask) == attackMask && f.Mode != 1)
                    owner.SendMessage("마법 사용 시 단일 공격 주문을 하나 이상 켜세요.");
                else
                {
                    int old = f.Disabled;
                    f.Disabled = updated;
                    if (attackBit && f.Mode != 1 && AutoHuntPets.SupplyingOrHunting(owner) &&
                        !AutoHuntPets.HasAttackSpell(owner) && (updated & (1 << bit)) != 0)
                    {
                        f.Disabled = old;
                        owner.SendMessage("사냥 중에는 사용 가능한 공격 주문을 하나 남겨주세요.");
                    }
                    else SaveProfile(owner);
                }
                owner.SendGump(new CommonGump(owner));
            }
        }

        private sealed class SettingsGump : Server.Gumps.Gump
        {
            private readonly PlayerMobile owner;
            private readonly int page;
            private static readonly string[] Priorities = { "펫 공격 대상", "펫을 공격하는 적", "체력 비율 낮은 적", "가까운 적" };
            private void Button(int x, int y, int id, string label)
            {
                AddButton(x, y, 4005, 4007, id, Server.Gumps.GumpButtonType.Reply, 0);
                AddLabel(x + 35, y, 1153, label);
            }
            private void Adjust(int y, int id, string label)
            {
                AddLabel(18, y, 1153, label);
                Button(199, y, id, "−");
                Button(263, y, id + 1, "+");
            }
            private static string Status(bool on) { return on ? " ON" : " OFF"; }
            public SettingsGump(PlayerMobile p, int tab = 0) : base(12, 12)
            {
                owner = p; page = tab;
                var f = AutoDiscordance.Profile(p);
                AddPage(0);
                AddBackground(0, 0, 340, 450, 5054);
                AddLabel(18,414,63,"현재 상태  " + AutoHuntPets.HuntStatus(p));
                AddLabel(18, 12, 63, "서버 자동사냥  /  " + (tab == 0 ? "전투" : "회복") + (AutoHuntPets.SupplyingOrHunting(p) ? "  · 진행 중" : ""));
                Button(18, 43, 1, "전투");
                Button(122, 43, 2, "회복");
                Button(225, 43, 3, "보급");
                if (tab == 0)
                {
                    string style = AutoHuntPets.Style(p,f.Mode);
                    Button(18, 83, 4, f.Mode == 3 ? "자동 판단 / " + style :
                        f.Mode == 2 ? "마법 고정" : "무기 고정 / " + style);
                    Button(18, 118, 5, "공격 우선  " + Priorities[f.Priority]);
                    if (f.Mode == 2 || style == "마법") Button(18, 153, 24, "연쇄 번개 (3마리 이상)" + Status(f.AreaMagic));
                    else Adjust(153, 6, "활·석궁 거리  " + (f.Distance == 6 ? "6~9" : f.Distance.ToString()) + "칸");
                    Button(18, 188, 8, "바드 자동" + Status(BardOn(p)) + (!f.BardChosen ? " (자동)" : ""));
                    Button(18, 223, 9, "전리품" + Status(f.Loot));
                    Button(170, 223, 28, "기준 " + LootLabel(f.LootMode));
                    Button(18, 260, 3, "보급" + Status(SupplyOn(p)));
                    Button(170, 260, 22, "보스 접근" + Status(f.EngageBoss));
                    Button(18, 295, 23, "무기 특수기" + Status(f.Melee));
                }
                else
                {
                    Adjust(80, 10, "본인 치료  " + f.Self + "%");
                    Adjust(113, 12, "펫 치료  " + f.Pet + "%");
                    Adjust(146, 14, "주인 " + f.Return + "% / 펫 20%");
                    Button(18, 180, 16, "펫 치료" + Status(TreatPets(p) || !CareConfigured.Contains(p)));
                    Button(170, 180, 17, "지혈" + Status(SelfCare.Contains(p)));
                    Button(18, 216, 18, "주인·펫 귀환" + Status(Retreat.Contains(p)));
                    Button(174, 216, 19, "펫 사망 중지" + Status(StopOnDeath(p)));
                    AddLabel(18, 253, 63, "귀환 2천 골드 / 먼 펫은 남을 수 있음");
                }
                Button(18, 371, 25, "공통 설정 · 자동 기술 / 장비 보호");
                Button(18, 330, 20, "사냥 시작");
                AddButton(184, 330, 4017, 4019, 21, Server.Gumps.GumpButtonType.Reply, 0);
                AddLabel(219, 330, 1153, "사냥 종료");
            }

            public override void OnResponse(NetState sender, Server.Gumps.RelayInfo info)
            {
                if (sender == null || sender.Mobile != owner || owner.NetState != sender ||
                    !sender.Running || owner.Deleted) return;
                var f = AutoDiscordance.Profile(owner);
                int tab = page;
                switch (info.ButtonID)
                {
                    case 1: tab = 0; break;
                    case 2: tab = 1; break;
                    case 3:
                        owner.CloseGump(typeof(SupplyGump));
                        owner.SendGump(new SupplyGump(owner)); return;
                    case 4:
                        f.Mode = f.Mode % 3 + 1;
                        if (f.Mode == 2 && AutoHuntPets.SupplyingOrHunting(owner) && !AutoHuntPets.HasAttackSpell(owner))
                        {
                            f.Mode = 3;
                            owner.SendMessage("사용 가능한 공격 주문이 없어 자동 판단을 선택했습니다.");
                        }
                        break;
                    case 5: f.Priority = (f.Priority + 1) % Priorities.Length; break;
                    case 6: f.Distance = Math.Max(2, f.Distance - 1); break;
                    case 7: f.Distance = Math.Min(10, f.Distance + 1); break;
                    case 8: SetDiscord(owner, !BardOn(owner)); break;
                    case 9: f.Loot = !f.Loot; break;
                    case 10: f.Self = Math.Max(Math.Max(30, f.Return + 5), f.Self - 5); break;
                    case 11: f.Self = Math.Min(95, f.Self + 5); break;
                    case 12: f.Pet = Math.Max(50, f.Pet - 5); break;
                    case 13: f.Pet = Math.Min(95, f.Pet + 5); break;
                    case 14: f.Return = Math.Max(10, f.Return - 5); break;
                    case 15: f.Return = Math.Min(Math.Min(50, f.Self - 5), f.Return + 5); break;
                    case 16: ToggleCare(owner, true); break;
                    case 17: ToggleCare(owner, false); break;
                    case 18: if (!Retreat.Remove(owner)) Retreat.Add(owner); break;
                    case 19: if (!ContinueAfterDeath.Remove(owner)) ContinueAfterDeath.Add(owner); break;
                    case 20: AutoHuntPets.ServerHunt(owner, f.Mode); return;
                    case 21: AutoHuntPets.ServerHunt(owner, 0); return;
                    case 22: f.EngageBoss = !f.EngageBoss; break;
                    case 23: f.Melee = !f.Melee; break;
                    case 24: f.AreaMagic = !f.AreaMagic; break;
                    case 25: owner.SendGump(new CommonGump(owner)); return;
                    case 28: f.LootMode = (f.LootMode + 1) % 4; break;
                    default: return;
                }
                SaveProfile(owner);
                owner.SendGump(new SettingsGump(owner, tab));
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
                    else if (!pet.Poisoned && !BleedAttack.IsBleeding(pet) && (pet.HitsMax <= 0 ||
                        pet.Hits * 100L > pet.HitsMax * (long)Profile(owner).Pet)) continue;
                    if (pet.HitsMax <= 0) continue;
                    if (patient == null || CareScore(pet) > CareScore(patient))
                        patient = pet;
                }
            }
            finally { nearby.Free(); }
            if (patient == null || owner.InRange(patient, AutoBleedCareRange)) return false;
            // One normal step per tick, never teleport or walk outside the hunt area.
            return AutoHuntPets.Step(owner, center, radius, owner.GetDirectionTo(patient));
        }

        private static int CareScore(Mobile m)
        {
            return AutoHuntPets.HealUrgency(m);
        }

        private static bool NeedsCare(PlayerMobile healer, Mobile patient)
        {
            if (patient == null || patient.Deleted || !patient.Alive || patient.IsDeadBondedPet ||
                patient.Map != healer.Map || !healer.InRange(patient, AutoBleedCareRange) ||
                !healer.CanSee(patient) || !healer.InLOS(patient) ||
                !healer.CanBeBeneficial(patient, false, true)) return false;
            if (BleedAttack.IsBleeding(patient)) return true;
            if (patient==healer)
                return AutoHuntPets.Hunting(healer) && !AutoHuntPets.UsesMagicSupplies(healer) &&
                    Profile(healer).Allows(7) && healer.Skills[SkillName.Healing].Base>0 &&
                    (healer.Poisoned || healer.Hits * 100L <= healer.HitsMax * (long)Profile(healer).Self) &&
                    (healer.Poisoned || !MortalStrike.IsWounded(healer));
            return patient is BaseCreature pet && pet.Controlled && !pet.Summoned &&
                !pet.IsStabled && !pet.IsDeadPet && pet.ControlMaster == healer &&
                pet.HitsMax > 0 && (pet.Poisoned || pet.Hits * 100L <= pet.HitsMax * (long)Profile(healer).Pet);
        }

        // A pending veterinary treatment gets first chance to start before a new attack.
        // Missing bandages must not prevent the player from defending themselves.
        internal static bool HasPendingPetCare(PlayerMobile player)
        {
            if (CareRetry.TryGetValue(player, out DateTime retry) && DateTime.UtcNow < retry) return false;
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
                            (patient == null || CareScore(pet) > CareScore(patient)))
                            patient = pet;
                }
                finally { nearby.Free(); }
            }
            if ((BleedAttack.IsBleeding(player) || SelfCare.Contains(player) ||
                AutoHuntPets.Hunting(player) && !BleedAttack.IsBleeding(player)) &&
                NeedsCare(player,player) && (patient == null || CareScore(player) >= CareScore(patient)))
                patient=player;
            // Do not delay urgently needed owner magic for ordinary veterinary treatment.
            if (patient != player && AutoHuntPets.UsesMagicSupplies(player) &&
                (player.Poisoned || player.Hits * 100L <= player.HitsMax * (long)Profile(player).Self) &&
                (patient==null || CareScore(player) >= CareScore(patient))) return false;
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
            if (!BleedAttack.IsBleeding(patient) && AutoHuntPets.MagicCareAvailable(player, patient))
                return false;
            CareRetry[player] = DateTime.UtcNow.AddSeconds(1);
            if (!BleedAttack.IsBleeding(patient))
            {
                if (player.Spell != null || player.Target != null || BandageContext.GetContext(player) != null) return false;
                var context = BandageContext.BeginHeal(player, patient, bandage is EnhancedBandage);
                if (context == null)
                {
                    CareRetry[player] = DateTime.UtcNow.AddSeconds(3);
                    player.SendMessage("자동 치료 시작 실패: " + patient.Name);
                    return true;
                }
                context.TreatmentRange = AutoBleedCareRange;
                bandage.Consume();
                player.SendMessage("자동 붕대 치료 시작: " + patient.Name + " (" +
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

        // Used by the server hunt loop before it schedules another attack.
        // This preserves the same native bandage rules as the normal one-second
        // care tick while making bleeding response immediate.
        internal static bool Stabilize(PlayerMobile player)
        {
            return player != null && player.Alive && player.Backpack != null &&
                BandageContext.GetContext(player) == null && TryEmergencyCare(player);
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
            if (!Enabled.Contains(player) || (!Profile(player).BardChosen && !AutoHuntPets.Hunting(player))) return;
            if (AutoHuntPets.TryCrowdBard(player)) return;
            if (player.Skills[SkillName.Discordance].Value <= 0) return;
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
            var focus = AutoHuntPets.FocusForBard(player, out bool managed);
            if (managed)
            {
                if (focus == null) return;
                if (IsCandidate(player, focus, range)) target = focus;
                var engaged = player.GetMobilesInRange(range);
                try
                {
                    foreach (Mobile m in engaged)
                    {
                        if (!(m is BaseCreature foe) || (foe.Combatant != player &&
                            !(foe.Combatant is BaseCreature pet && pet.Controlled && pet.ControlMaster == player)) ||
                            !AutoHuntPets.InHuntArea(player,foe) || !IsCandidate(player,foe,range)) continue;
                        if (target == null || foe.Hits > target.Hits) target = foe;
                    }
                }
                finally { engaged.Free(); }
            }
            else if (player.Combatant is BaseCreature current && IsCandidate(player, current, range))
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

            BaseInstrument instrument = AutoHuntPets.BestHuntInstrument(player,target,BaseInstrument.GetInstrument(player));
            if (instrument == null || instrument.Deleted || instrument.UsesRemaining <= 0)
            {
                instrument = null;
                foreach (BaseInstrument inst in player.Backpack.FindItemsByType<BaseInstrument>())
                    if (!inst.Deleted && inst.UsesRemaining > 0 && inst.IsChildOf(player.Backpack))
                    { instrument = inst; break; }
            }
            if (instrument == null)
            {
                if (SupplyOn(player) && AutoHuntPets.SupplyingOrHunting(player))
                { Retry[player] = DateTime.UtcNow.AddSeconds(3); return; }
                Enabled.Remove(player);
                Retry.Remove(player);
                SaveProfile(player);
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
