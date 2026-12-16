using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Network;
using ClassicUO.Utility;

namespace ClassicUO.Game.Managers
{
    internal enum AutoHuntBardAction
    {
        None,
        Discordance,
        PeacemakingSingle,
        PeacemakingArea,
        ProvocationFirst,
        ProvocationSecond,
        ProvocationResult,
        Mastery
    }

    internal enum AutoHuntState
    {
        Idle,
        Searching,
        Moving,
        Combat,
        Casting,
        PetCommand,
        Healing,
        Resting,
        Looting,
        Returning,
        Paused,
        Stopped
    }

    internal enum AutoHuntToolAction
    {
        None,
        CarveCorpse,
        CutHides
    }

    internal sealed class AutoHuntManager
    {
        private const int ScanIntervalMs = 750;
        private const int ActionIntervalMs = 900;
        private const int TargetTimeoutMs = 5000;
        private const int RegisteredSkillCursorWaitMs = 5000;
        private const int RegisteredSkillFollowUpWaitMs = 600;
        private const int BlockedTargetTimeoutMs = 15000;
        private readonly World _world;
        private readonly AutomationCoordinator _coordinator;
        private readonly Dictionary<uint, long> _blockedTargets = new Dictionary<uint, long>();
        private readonly Dictionary<uint, long> _killedTargets = new Dictionary<uint, long>();
        private readonly Dictionary<uint, uint> _deathCorpseSerials = new Dictionary<uint, uint>();
        private uint _approachTarget;
        private int _approachDistance;
        private int _approachPlayerX, _approachPlayerY;
        private int _approachGoalX, _approachGoalY, _approachGoalZ;
        private int _approachPathFailures;
        private int _patrolIndex;
        private bool _patrolActive;
        private int _patrolLastX, _patrolLastY;
        private long _patrolProgressAt, _nextPatrolAttempt;
        // Clockwise circuit around the fixed start, including diagonal sectors.
        private static readonly int[] PatrolX = { 0, 1, 1, 1, 0, -1, -1, -1, 0 };
        private static readonly int[] PatrolY = { -1, -1, 0, 1, 1, 1, 0, -1, 0 };
        private long _approachProgressAt;
        private long _retreatMoveUntil;
        private readonly Dictionary<uint, int> _corpseMoveFailures = new Dictionary<uint, int>();
        private readonly Dictionary<uint, int> _corpseLastDistance = new Dictionary<uint, int>();
        private readonly Dictionary<uint, long> _nextRetreatAttempt = new Dictionary<uint, long>();
        private readonly HashSet<uint> _lootRequests = new HashSet<uint>();
        private readonly Dictionary<uint, LootPending> _pendingLoot = new Dictionary<uint, LootPending>();
        private readonly Dictionary<uint, int> _lootAttemptCounts = new Dictionary<uint, int>();
        private readonly Dictionary<uint, long> _nextPropertyRequest = new Dictionary<uint, long>();
        private readonly Dictionary<uint, int> _propertyRequestAttempts = new Dictionary<uint, int>();
        private readonly HashSet<uint> _failedLoot = new HashSet<uint>();
        private readonly HashSet<uint> _carvedCorpses = new HashSet<uint>();
        private readonly HashSet<uint> _scissoredHides = new HashSet<uint>();
        private readonly Dictionary<uint, int> _toolAttemptCounts = new Dictionary<uint, int>();
        private readonly Dictionary<uint, ushort> _toolItemsBeforeAction = new Dictionary<uint, ushort>();
        private readonly List<string> _lootHistory = new List<string>();
        private readonly List<AutoHuntPetSnapshot> _petRoster = new List<AutoHuntPetSnapshot>();
        private readonly Dictionary<uint, uint> _petAttackTargets = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, long> _petAttackRetryAt = new Dictionary<uint, long>();
        private readonly Dictionary<uint, uint> _pendingAutomaticPetAttacks = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, long> _petBandageCureCooldown = new Dictionary<uint, long>();
        private readonly Dictionary<uint, RetreatProgress> _retreatingPets = new Dictionary<uint, RetreatProgress>();
        private readonly Dictionary<uint, BardTargetStatus> _bardTargetStatuses = new Dictionary<uint, BardTargetStatus>();
        private readonly Queue<uint> _bardStatusQueue = new Queue<uint>();
        private readonly HashSet<uint> _queuedBardStatusSerials = new HashSet<uint>();
        private readonly HashSet<uint> _pacificationStatusPending = new HashSet<uint>();
        private readonly Dictionary<uint, MasteryStatus> _masteryStatuses = new Dictionary<uint, MasteryStatus>();
        private readonly HashSet<uint> _incomingAttackerSerials = new HashSet<uint>();
        private readonly Dictionary<string, long> _actionCooldowns = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly AutoHuntSettings _fallbackSettings = new AutoHuntSettings();
        private bool _performingAutomaticAction;
        private bool _awaitingTargetCursor;
        private TargetType _expectedTargetType;
        private uint _targetForCursor;
        private long _cursorDeadline;
        private int _pendingAttackSpellId;
        private bool _attackSpellCursorReceived;
        private long _nextTick;
        private long _nextScan;
        private long _nextAction;
        private string _pendingRegisteredSkillRuleId;
        private uint _pendingRegisteredSkillTargetSerial;
        private int _registeredSkillTargetStage;
        private long _registeredSkillCursorDeadline;
        private long _nextPathAttempt;
        private long _nextBardAction;
        private long _nextPetRosterRequest;
        private long _nextBardStatusRequest;
        private long _bardStatusDeadline;
        private uint _pendingBardStatusSerial;
        private long _nextIncomingAttackersRequest;
        private long _nextMasteryStatusRequest;
        private long _masteryStatusDeadline;
        private long _serverSessionDeadline;
        private long _nextServerSessionHeartbeat;
        private long _serverHeartbeatDeadline;
        private uint _serverSessionToken;
        private bool _awaitingServerSession;
        private bool _awaitingServerStop;
        private uint _stoppingSessionToken;
        private long _stopRetryAt;
        private long _stopExpiresAt;
        private readonly Queue<KeyValuePair<uint, AutoHuntPetOrder>> _manualPetOrders = new Queue<KeyValuePair<uint, AutoHuntPetOrder>>();
        private long _nextManualPetOrderAt;
        private uint _pendingMasteryStatusSpellID;
        private long _instrumentRequestDeadline;
        private long _bardResultDeadline;
        private bool _awaitingInstrumentSelection;
        private bool _awaitingSlayerInstrumentSelection;
        private bool _instrumentFallbackTried;
        private bool _awaitingBardResult;
        private uint _pendingInstrumentSerial;
        private uint _pendingBardTargetSerial;
        private uint _provocationSecondTargetSerial;
        private int _pendingBardSkillIndex = -1;
        private TargetType _pendingBardTargetType;
        private AutoHuntBardAction _pendingBardAction;
        private string _pendingBardActionName;
        private long _startedAt;
        private long _stoppedAt;
        private uint _targetSerial;
        private uint _attackRequestedTarget;
        private bool _autoAttackInProgress;
        private long _nextBasicAttackRequest;
        private long _serverLootUntil;
        private uint _discordanceTargetSerial;
        private uint _abilityTargetSerial;
        private uint _openedCorpseSerial;
        private long _corpseOpenDeadline;
        private int _corpseOpenAttempts;
        private bool _awaitingToolTarget;
        private AutoHuntToolAction _pendingToolAction;
        private uint _pendingToolTargetSerial;
        private uint _pendingToolCorpseSerial;
        private long _toolTargetDeadline;
        private long _toolResultDeadline;
        private long _nextAnyPropertyRequest;
        private bool _awaitingToolResult;
        private int _startX;
        private int _startY;
        private sbyte _startZ;
        private bool _stopAfterReturn;
        private int _returnLastDistance;
        private long _returnProgressAt;
        private string _lastReason = "대기 중";
        private string _action = "대기";
        private int _kills;
        private uint _goldCollected;
        private uint _itemsCollected;
        private uint _leatherCollected;
        private uint _imbuingMaterialsCollected;

        public AutoHuntManager(World world, AutomationCoordinator coordinator)
        {
            _world = world;
            _coordinator = coordinator;
        }

        public AutoHuntSettings Settings
        {
            get
            {
                Profile profile = ProfileManager.CurrentProfile;
                AutoHuntSettings settings = profile?.AutoHunt ?? _fallbackSettings;
                if (profile != null && profile.AutoHunt == null)
                {
                    profile.AutoHunt = settings = new AutoHuntSettings();
                }

                if (settings.ExcludedGraphics == null)
                {
                    settings.ExcludedGraphics = new List<ushort>();
                }

                if (settings.AllowedGraphics == null)
                {
                    settings.AllowedGraphics = new List<ushort>();
                }

                if (settings.SelectedPetSerials == null)
                {
                    settings.SelectedPetSerials = new List<uint>();
                }

                if (settings.LootCategories == null)
                {
                    settings.LootCategories = new HashSet<AutoHuntLootCategory>();
                }

                if (settings.AlwaysLootGraphics == null) settings.AlwaysLootGraphics = new HashSet<ushort>();
                if (settings.NeverLootGraphics == null) settings.NeverLootGraphics = new HashSet<ushort>();
                if (settings.MinimumAttributes == null) settings.MinimumAttributes = new List<AutoHuntLootAttributeRule>();
                settings.MinimumAttributes.RemoveAll(rule => rule == null || !Enum.IsDefined(typeof(AutoHuntLootAttribute), rule.Attribute) || rule.Minimum <= 0);
                settings.LootConditionsRequired = Clamp(settings.LootConditionsRequired, 1, Math.Max(1, settings.MinimumAttributes.Count));

                settings.EnsureActionPriority();

                settings.PetHealAtPercent = Clamp(settings.PetHealAtPercent, 10, 95);
                settings.PetStopAtPercent = Clamp(settings.PetStopAtPercent, 5, Math.Min(90, settings.PetHealAtPercent - 5));
                settings.PetResumeAtPercent = Clamp(settings.PetResumeAtPercent, settings.PetStopAtPercent + 5, 100);
                settings.HealAtPercent = Clamp(settings.HealAtPercent, 10, 95);
                settings.StopAtPercent = Clamp(settings.StopAtPercent, 5, Math.Min(90, settings.HealAtPercent - 5));
                settings.PreferredCombatRange = Clamp(settings.PreferredCombatRange, 1, 10);
                settings.MaximumLootWeightPercent = Clamp(settings.MaximumLootWeightPercent, 50, 100);
                settings.MaximumLootItemCount = Clamp(settings.MaximumLootItemCount, 1, 250);

                return settings;
            }
        }
        public AutoHuntState State { get; private set; } = AutoHuntState.Idle;
        public bool IsActive => State != AutoHuntState.Idle && State != AutoHuntState.Stopped;
        public bool IsRunning => IsActive && State != AutoHuntState.Paused;
        public bool IsAwaitingServerSession => _awaitingServerSession;
        public bool IsAwaitingServerStop => _awaitingServerStop;
        public uint CurrentTargetSerial => _targetSerial;
        public int Kills => _kills;
        public uint GoldCollected => _goldCollected;
        public uint ItemsCollected => _itemsCollected;
        public uint LeatherCollected => _leatherCollected;
        public uint ImbuingMaterialsCollected => _imbuingMaterialsCollected;
        public IReadOnlyList<string> LootHistory => _lootHistory;
        public string LastReason => _lastReason;
        public bool IsPerformingAutomaticAction => _performingAutomaticAction;
        public IReadOnlyList<AutoHuntPetSnapshot> PetRoster => _petRoster;
        public bool HasPetRoster => _petRosterReceived;

        public void ToggleLastTargetLootGraphic(bool alwaysLoot)
        {
            uint serial = _world.TargetManager.LastTargetInfo.Serial;
            Item item = _world.Items.Get(serial);
            if (item == null)
            {
                _lastReason = "마지막 대상으로 선택된 아이템을 찾지 못했습니다";
                return;
            }

            AutoHuntSettings settings = Settings;
            HashSet<ushort> selected = alwaysLoot ? settings.AlwaysLootGraphics : settings.NeverLootGraphics;
            HashSet<ushort> opposite = alwaysLoot ? settings.NeverLootGraphics : settings.AlwaysLootGraphics;
            if (selected.Remove(item.Graphic))
            {
                _lastReason = "그래픽 0x" + item.Graphic.ToString("X4") + " 규칙을 해제했습니다";
                return;
            }

            opposite.Remove(item.Graphic);
            selected.Add(item.Graphic);
            _lastReason = "그래픽 0x" + item.Graphic.ToString("X4") + (alwaysLoot ? " 획득을 고정했습니다" : " 획득에서 제외했습니다");
        }

        public string GetLastTargetLootGraphicText()
        {
            Item item = _world.Items.Get(_world.TargetManager.LastTargetInfo.Serial);
            if (item == null) return "마지막 선택 아이템 없음";
            string rule = Settings.AlwaysLootGraphics.Contains(item.Graphic) ? "강제 획득"
                : Settings.NeverLootGraphics.Contains(item.Graphic) ? "제외" : "규칙 없음";
            return "마지막 아이템 그래픽 0x" + item.Graphic.ToString("X4") + " / " + rule;
        }

        private bool _petRosterReceived;
        private long _lastPetRosterAt;
        public bool IsPetRosterFresh => _petRosterReceived && Now - _lastPetRosterAt <= 10000 && NetClient.Socket.IsConnected;

        private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        private static long Now => Clock.ElapsedMilliseconds + 1;

        public bool Start()
        {
            if (ManualSpellBusy)
            {
                _lastReason = "수동 마법 시전이 끝난 뒤 자동사냥을 시작하세요";
                return false;
            }
            if (_manualPetOrders.Count != 0)
            {
                _lastReason = "선택 펫 명령 완료 후 사냥을 시작하세요";
                return false;
            }
            if (_awaitingServerStop)
            {
                _lastReason = "이전 서버 세션의 중지 확인 또는 만료를 기다리고 있습니다";
                return false;
            }
            if (IsActive)
            {
                _lastReason = "자동사냥이 이미 실행 중이거나 일시정지 상태입니다";
                return false;
            }
            if (!_world.InGame || _world.Player == null || !NetClient.Socket.IsConnected)
            {
                _lastReason = "게임 연결 상태를 확인하세요";
                State = AutoHuntState.Stopped;
                return false;
            }

            if (_world.Player.IsDead || _world.TargetManager.IsTargeting
                || (_world.Player.HitsMax > 0 && Percent(_world.Player.Hits, _world.Player.HitsMax) <= Settings.StopAtPercent))
            {
                _lastReason = "생존 상태, 위험 체력 및 현재 대상 지정을 확인한 뒤 시작하세요";
                return false;
            }

            if (!_coordinator.TryAcquire(AutomationMode.AutoHunt))
            {
                _lastReason = "다른 자동 기능이 실행 중입니다";
                return false;
            }

            AutoHuntSettings settings = Settings;
            settings.Radius = Clamp(settings.Radius, 5, 18);
            if (settings.UsePets && settings.Preset == AutoHuntPreset.Tamer && !IsPetRosterFresh)
            {
                RefreshPetRoster();
                _lastReason = "서버에서 펫 목록을 확인한 뒤 다시 시작하세요";
                State = AutoHuntState.Stopped;
                _coordinator.Release(AutomationMode.AutoHunt);
                return false;
            }

            if (settings.UsePets && settings.Preset == AutoHuntPreset.Tamer && !_petRoster.Any(pet => !pet.IsDead && IsPetSelected(pet.Serial)))
            {
                _lastReason = "사냥에 참여할 펫을 먼저 선택하세요";
                State = AutoHuntState.Stopped;
                _coordinator.Release(AutomationMode.AutoHunt);
                return false;
            }

            SetCenterToPlayer();

            _startX = _world.Player.X;
            _startY = _world.Player.Y;
            _startZ = _world.Player.Z;
            _stopAfterReturn = false;
            _returnLastDistance = int.MaxValue;
            _returnProgressAt = Now;
            _startedAt = Now;
            _stoppedAt = 0;
            _nextScan = 0;
            _nextTick = 0;
            _nextAction = 0;
            _nextPathAttempt = 0;
            _targetSerial = 0;
            _attackRequestedTarget = 0;
            _autoAttackInProgress = false;
            _nextBasicAttackRequest = 0;
            _serverLootUntil = 0;
            _nextBardAction = 0;
            _nextBardStatusRequest = 0;
            _nextIncomingAttackersRequest = 0;
            _incomingAttackerSerials.Clear();
            _masteryStatuses.Clear();
            _pendingMasteryStatusSpellID = 0;
            _masteryStatusDeadline = 0;
            ClearPendingBardStatus();
            _discordanceTargetSerial = 0;
            _petAttackTargets.Clear();
            _petAttackRetryAt.Clear();
            _pendingAutomaticPetAttacks.Clear();
            _petBandageCureCooldown.Clear();
            _retreatingPets.Clear();
            _bardTargetStatuses.Clear();
            _actionCooldowns.Clear();
            ClearPendingBardAction();
            _abilityTargetSerial = 0;
            _kills = 0;
            _goldCollected = 0;
            _blockedTargets.Clear();
            _killedTargets.Clear();
            _deathCorpseSerials.Clear();
            _approachTarget = 0;
            _approachProgressAt = 0;
            _retreatMoveUntil = 0;
            _patrolIndex = 0;
            _patrolActive = false;
            _nextPatrolAttempt = _patrolProgressAt = 0;
            _corpseMoveFailures.Clear();
            _corpseLastDistance.Clear();
            _nextRetreatAttempt.Clear();
            _lootRequests.Clear();
            _pendingLoot.Clear();
            _lootAttemptCounts.Clear();
            _nextPropertyRequest.Clear();
            _propertyRequestAttempts.Clear();
            _failedLoot.Clear();
            _carvedCorpses.Clear();
            _scissoredHides.Clear();
            _toolAttemptCounts.Clear();
            _toolItemsBeforeAction.Clear();
            _lootHistory.Clear();
            _nextAnyPropertyRequest = 0;
            _openedCorpseSerial = 0;
            _corpseOpenDeadline = 0;
            _corpseOpenAttempts = 0;
            ClearPendingToolAction();
            _itemsCollected = 0;
            _leatherCollected = 0;
            _imbuingMaterialsCollected = 0;
            _serverSessionToken = 0;
            _awaitingServerSession = true;
            _serverSessionDeadline = Now + 5000;
            _nextServerSessionHeartbeat = 0;
            _serverHeartbeatDeadline = 0;
            _lastReason = "서버 자동사냥 세션 승인 대기";
            _action = "서버 세션 확인";
            State = AutoHuntState.Paused;
            CancelManualAttackSpell();
            NetClient.Socket.Send_AutoHuntSessionRequest(5, (byte)settings.Radius, 0);
            RefreshPetRoster();
            return true;
        }

        public void ReceiveServerSessionResult(byte operation, bool accepted, uint token)
        {
            if (operation == 5)
            {
                if (!_awaitingServerSession || State == AutoHuntState.Stopped)
                {
                    // A delayed approval after cancellation must not leave an
                    // orphaned server session. Never stop a different live token.
                    if (accepted && token != 0 && _serverSessionToken == 0 && NetClient.Socket.IsConnected)
                        NetClient.Socket.Send_AutoHuntSessionRequest(3, (byte)Settings.Radius, token);
                    return;
                }
                if (_world.Player == null || _world.Player.IsDead || !_world.InGame || _world.TargetManager.IsTargeting
                    || Settings.CenterMap != _world.MapIndex
                    || _world.Player.X != _startX || _world.Player.Y != _startY
                    || (_world.Player.HitsMax > 0 && Percent(_world.Player.Hits, _world.Player.HitsMax) <= Settings.StopAtPercent))
                {
                    Stop("승인 도착 시 캐릭터 상태 또는 대상 지정이 바뀌어 취소했습니다");
                    return;
                }
                _awaitingServerSession = false;
                if (!accepted || token == 0)
                {
                    Stop("서버 자동사냥 세션이 거부되었습니다. 서버 패치를 적용했는지 확인하세요");
                    return;
                }
                _serverSessionToken = token;
                _nextServerSessionHeartbeat = Now + 5000;
                _serverHeartbeatDeadline = 0;
                State = AutoHuntState.Searching;
                _nextTick = 0;
                _lastReason = "서버 자동사냥 세션 승인됨";
                _action = "대상 탐색";
                return;
            }
            if (operation == 2)
            {
                if (_serverSessionToken == 0 || (token != _serverSessionToken && token != 0)) return;
                if (!accepted)
                {
                    if (_serverHeartbeatDeadline == 0) return; // Late duplicate denial, no heartbeat outstanding.
                    Stop("서버 자동사냥 세션이 만료되었거나 사냥 반경을 벗어났습니다");
                    return;
                }
                _nextServerSessionHeartbeat = Now + 5000;
                _serverHeartbeatDeadline = 0;
                return;
            }
            if (operation == 4)
            {
                if (!accepted && token != 0 && token == _serverSessionToken)
                    Stop("서버 자동사냥 행동 검증 실패로 중단했습니다");
                return;
            }
            if (operation == 3 && accepted && token == 0 && _awaitingServerStop)
            {
                _awaitingServerStop = false;
                _stoppingSessionToken = 0;
                _stopRetryAt = _stopExpiresAt = 0;
            }
        }

        public void RefreshPetRoster()
        {
            if (!_world.InGame || !NetClient.Socket.IsConnected || Now < _nextPetRosterRequest)
            {
                return;
            }

            _nextPetRosterRequest = Now + 2500;
            NetClient.Socket.Send_AutoHuntPetRosterRequest();
        }

        public void ReceivePetRoster(IReadOnlyList<AutoHuntPetSnapshot> pets)
        {
            if (pets == null || !_world.InGame || _world.Player == null || !NetClient.Socket.IsConnected)
            {
                return;
            }

            AutoHuntSettings settings = Settings;
            HashSet<uint> previouslyKnown = new HashSet<uint>(_petRoster.Select(pet => pet.Serial));
            _petRoster.Clear();
            foreach (AutoHuntPetSnapshot pet in pets)
            {
                if (pet != null && pet.Serial != 0 && pet.Serial != _world.Player?.Serial && pet.IsCommandable && !_petRoster.Any(known => known.Serial == pet.Serial))
                {
                    Mobile localMobile = _world.Mobiles.Get(pet.Serial);
                    string displayName = string.IsNullOrWhiteSpace(localMobile?.Name) ? pet.Name : localMobile.Name;
                    _petRoster.Add(new AutoHuntPetSnapshot(pet.Serial, pet.Graphic, pet.X, pet.Y, pet.Z, pet.MapIndex, pet.Hits, pet.HitsMax, pet.Flags, displayName));
                }
            }

            // Server enumeration order can change between polls. Stable serial
            // ordering prevents rows from jumping between otherwise identical rosters.
            _petRoster.Sort((a, b) => a.Serial.CompareTo(b.Serial));
            _petRosterReceived = true;
            _lastPetRosterAt = Now;
            if (!settings.PetSelectionConfigured && _petRoster.Count != 0)
            {
                settings.SelectedPetSerials.Clear();
                settings.SelectedPetSerials.AddRange(_petRoster.Where(pet => !pet.IsDead).Select(pet => pet.Serial));
                settings.PetSelectionConfigured = true;
            }

            if (IsActive && settings.UsePets && previouslyKnown.Count > 0 && settings.SelectedPetSerials.Any(serial => previouslyKnown.Contains(serial) && !IsOwnedPetSerial(serial)))
            {
                Stop("선택한 펫이 서버 소유 목록에서 사라졌습니다");
                return;
            }

            foreach (uint serial in _retreatingPets.Keys.ToArray())
            {
                if (!IsOwnedPetSerial(serial))
                {
                    _retreatingPets.Remove(serial);
                    _petAttackTargets.Remove(serial);
                    continue;
                }

                AutoHuntPetSnapshot pet = _petRoster.FirstOrDefault(item => item.Serial == serial);
                Mobile localPet = _world.Mobiles.Get(serial);
                _retreatingPets[serial].Arrived = pet != null && localPet != null && _world.Player != null
                    && !pet.IsDead && pet.MapIndex == _world.MapIndex
                    && Distance(pet.X, pet.Y, _world.Player.X, _world.Player.Y) <= 3;
            }

            foreach (uint serial in _petAttackTargets.Keys.Where(serial => !IsOwnedPetSerial(serial)).ToArray())
            {
                _petAttackTargets.Remove(serial);
            }
            foreach (uint serial in _petAttackRetryAt.Keys.Where(serial => !IsOwnedPetSerial(serial)).ToArray())
                _petAttackRetryAt.Remove(serial);
            foreach (uint serial in _pendingAutomaticPetAttacks.Keys.Where(serial => !IsOwnedPetSerial(serial)).ToArray())
                _pendingAutomaticPetAttacks.Remove(serial);
        }

        public void ReceiveBardStatus(uint serial, bool discordanceActive, bool pacified)
        {
            if (serial == 0 || serial != _pendingBardStatusSerial || !_world.Mobiles.ContainsKey(serial))
            {
                return;
            }

            _pendingBardStatusSerial = 0;
            _bardStatusDeadline = 0;
            _queuedBardStatusSerials.Remove(serial);
            _pacificationStatusPending.Remove(serial);
            _bardTargetStatuses[serial] = new BardTargetStatus(discordanceActive, pacified, Now);
        }

        public void ReceiveIncomingAttackers(IReadOnlyList<uint> serials)
        {
            _incomingAttackerSerials.Clear();
            if (serials == null)
            {
                return;
            }

            foreach (uint serial in serials)
            {
                if (_world.Mobiles.TryGetValue(serial, out Mobile attacker) && IsAttackable(attacker))
                {
                    _incomingAttackerSerials.Add(serial);
                }
            }
        }

        public void ReceiveMasteryStatus(uint spellID, bool ready, bool active, bool passive)
        {
            if (_pendingMasteryStatusSpellID != 0 && spellID != _pendingMasteryStatusSpellID)
            {
                return;
            }

            _masteryStatuses[spellID] = new MasteryStatus(ready, active, passive, Now);
            if (spellID == _pendingMasteryStatusSpellID)
            {
                _pendingMasteryStatusSpellID = 0;
                _masteryStatusDeadline = 0;
            }
        }

        private void RefreshPacifiedTargets()
        {
            if (!NetClient.Socket.IsConnected)
            {
                return;
            }

            if (_pendingBardStatusSerial != 0 && Now >= _bardStatusDeadline)
            {
                uint expiredSerial = _pendingBardStatusSerial;
                _pendingBardStatusSerial = 0;
                _bardStatusDeadline = 0;
                _queuedBardStatusSerials.Remove(expiredSerial);
                _pacificationStatusPending.Remove(expiredSerial);
            }

            if (_pendingBardStatusSerial != 0 || Now < _nextBardStatusRequest)
            {
                return;
            }

            foreach (KeyValuePair<uint, BardTargetStatus> pair in _bardTargetStatuses)
            {
                if (pair.Value.Pacified && _world.Mobiles.ContainsKey(pair.Key) && Now - pair.Value.UpdatedAt >= 1500)
                {
                    QueueBardStatus(pair.Key, false);
                }
            }

            while (_bardStatusQueue.Count > 0)
            {
                uint serial = _bardStatusQueue.Dequeue();
                if (!_world.Mobiles.ContainsKey(serial))
                {
                    _queuedBardStatusSerials.Remove(serial);
                    _pacificationStatusPending.Remove(serial);
                    continue;
                }

                _pendingBardStatusSerial = serial;
                _bardStatusDeadline = Now + 2500;
                _nextBardStatusRequest = Now + 750;
                NetClient.Socket.Send_AutoHuntBardStatusRequest(serial);
                return;
            }
        }

        private void QueueBardStatus(uint serial, bool waitForPacificationCheck)
        {
            if (serial == 0 || !_world.Mobiles.ContainsKey(serial) || serial == _pendingBardStatusSerial || !_queuedBardStatusSerials.Add(serial))
            {
                return;
            }

            if (waitForPacificationCheck)
            {
                _pacificationStatusPending.Add(serial);
            }

            _bardStatusQueue.Enqueue(serial);
        }

        public void ReceiveInstrumentSelectionResult(uint serial, bool accepted)
        {
            if (!_awaitingInstrumentSelection || serial != _pendingInstrumentSerial)
            {
                return;
            }

            _awaitingInstrumentSelection = false;
            if (!accepted && !TrySendBackupInstrument(_pendingInstrumentSerial))
            {
                ClearPendingBardAction();
                _lastReason = "서버에서 선택한 악기를 확인하지 못했습니다. 보유 악기와 가방을 확인하세요";
                State = AutoHuntState.Searching;
                return;
            }

            if (accepted)
            {
                _pendingInstrumentSerial = 0;
                UsePendingBardSkill();
            }
        }

        public void ReceiveSlayerInstrumentSelectionResult(uint targetSerial, uint instrumentSerial, bool accepted)
        {
            if (!_awaitingInstrumentSelection || !_awaitingSlayerInstrumentSelection || targetSerial != _pendingBardTargetSerial)
            {
                return;
            }

            _awaitingInstrumentSelection = false;
            _awaitingSlayerInstrumentSelection = false;
            if (!accepted || instrumentSerial == 0)
            {
                if (!TrySendBackupInstrument(_pendingInstrumentSerial))
                {
                    ClearPendingBardAction();
                    _lastReason = "대상에 맞는 악기 또는 예비 악기를 확인하지 못했습니다";
                    State = AutoHuntState.Searching;
                }
                return;
            }

            _pendingInstrumentSerial = instrumentSerial;
            UsePendingBardSkill();
        }

        private void UsePendingBardSkill()
        {
            _world.Player.Pathfinder.StopAutoWalk();
            _action = "서버가 악기를 확인했습니다";
            _awaitingTargetCursor = true;
            _expectedTargetType = TargetType.Neutral;
            _targetForCursor = _pendingBardTargetSerial;
            _cursorDeadline = Now + TargetTimeoutMs;
            PerformAutomaticAction(() => GameActions.UseSkill(_pendingBardSkillIndex));
            _nextAction = Now + ActionIntervalMs;
        }

        public bool IsOwnedPetSerial(uint serial)
        {
            return serial != 0 && _petRoster.Any(pet => pet.Serial == serial && pet.IsCommandable);
        }

        public bool IsPetSelected(uint serial)
        {
            return IsOwnedPetSerial(serial) && Settings.SelectedPetSerials.Contains(serial);
        }

        public void TogglePetSelection(uint serial)
        {
            if (!IsPetRosterFresh || !IsOwnedPetSerial(serial))
            {
                _lastReason = "최신 서버 소유 목록에서 펫을 찾지 못했습니다";
                return;
            }

            NotifyManualInput();
            _pendingAutomaticPetAttacks.Remove(serial);
            _petAttackTargets.Remove(serial);
            Settings.PetSelectionConfigured = true;
            if (!Settings.SelectedPetSerials.Remove(serial))
            {
                Settings.SelectedPetSerials.Add(serial);
            }
        }

        public void SendPetOrder(uint serial, AutoHuntPetOrder order)
        {
            // A newer individual command supersedes the pending batch.
            _manualPetOrders.Clear();
            SendPetOrderNow(serial, order);
        }

        private void SendPetOrderNow(uint serial, AutoHuntPetOrder order)
        {
            if (!IsPetRosterFresh || !_petRoster.Any(pet => pet.Serial == serial && pet.IsCommandable && !pet.IsDead)
                || !NetClient.Socket.IsConnected)
            {
                _lastReason = "현재 조작할 수 있는 소유 펫이 아닙니다";
                return;
            }

            NotifyManualInput();
            _pendingAutomaticPetAttacks.Remove(serial);
            _petAttackTargets.Remove(serial);
            uint targetSerial = order == AutoHuntPetOrder.Attack
                && _world.Mobiles.TryGetValue(_targetSerial, out Mobile target)
                && IsAttackable(target)
                    ? _targetSerial
                    : 0;

            if (!SendPetOrderRequest(serial, order, targetSerial))
            {
                _lastReason = "펫 명령을 보낼 수 없습니다";
                return;
            }

            _lastReason = targetSerial != 0
                ? "선택한 펫에 현재 대상을 공격하도록 요청했습니다"
                : order == AutoHuntPetOrder.Attack
                    ? "펫 공격 대상 지정을 서버에 요청했습니다"
                    : "선택한 펫에 명령을 보냈습니다";
        }

        public void ReceivePetOrderResult(uint serial, byte order, uint targetSerial, bool accepted)
        {
            if (!IsOwnedPetSerial(serial))
            {
                return;
            }

            if (order == 6 && IsRunning && _retreatingPets.TryGetValue(serial, out RetreatProgress retreat)
                && retreat.AwaitingAcknowledgement)
            {
                retreat.AwaitingAcknowledgement = false;
                retreat.CommandAccepted = accepted;
                retreat.NextAttemptAt = accepted ? Now + 4500 : Now + 1200;
                if (!accepted)
                {
                    _lastReason = "서버가 펫 복귀 명령을 거부했습니다. 제한된 재시도를 진행합니다";
                }
                else
                {
                    _lastReason = "서버가 복귀 명령을 접수했습니다. 펫의 실제 위치를 확인 중입니다";
                }
                return;
            }

            if (!accepted)
            {
                if (_pendingAutomaticPetAttacks.TryGetValue(serial, out uint pendingTarget) && pendingTarget == targetSerial)
                    _pendingAutomaticPetAttacks.Remove(serial);
                if (_petAttackTargets.TryGetValue(serial, out uint requestedTarget) && requestedTarget == targetSerial)
                {
                    _petAttackTargets.Remove(serial);
                }

                _lastReason = "서버가 펫 명령을 거부했습니다. 거리, 시야, 소유권 또는 지역 제한을 확인하세요";
                return;
            }

            if (order == (byte)AutoHuntPetOrder.Attack + 1 && targetSerial != 0)
            {
                // Manual or late acknowledgements must not certify a new automatic order.
                if (IsRunning && _pendingAutomaticPetAttacks.TryGetValue(serial, out uint expected)
                    && expected == targetSerial)
                {
                    _pendingAutomaticPetAttacks.Remove(serial);
                    _petAttackTargets[serial] = targetSerial;
                    _petAttackRetryAt.Remove(serial);
                }
            }
            else
            {
                _pendingAutomaticPetAttacks.Remove(serial);
                _petAttackTargets.Remove(serial);
            }

            _lastReason = "서버가 펫 명령을 처리했습니다";
        }

        private bool SendPetOrderRequest(uint serial, AutoHuntPetOrder order, uint targetSerial)
        {
            return SendPetOrderRequest(serial, order, targetSerial, false);
        }

        private bool SendPetOrderRequest(uint serial, AutoHuntPetOrder order, uint targetSerial, bool requireSession)
        {
            if (!IsOwnedPetSerial(serial) || !NetClient.Socket.IsConnected || (requireSession && _serverSessionToken == 0))
            {
                return false;
            }

            byte orderCode;
            switch (order)
            {
                case AutoHuntPetOrder.Attack: orderCode = 1; break;
                case AutoHuntPetOrder.Follow: orderCode = 2; break;
                case AutoHuntPetOrder.Stay: orderCode = 3; break;
                case AutoHuntPetOrder.Guard: orderCode = 4; break;
                case AutoHuntPetOrder.Stop: orderCode = 5; break;
                case AutoHuntPetOrder.Retreat: orderCode = 6; break;
                default: return false;
            }

            if (order != AutoHuntPetOrder.Attack)
            {
                _pendingAutomaticPetAttacks.Remove(serial);
                _petAttackTargets.Remove(serial);
            }

            if (requireSession)
            {
                NetClient.Socket.Send_AutoHuntSessionPetOrderRequest(_serverSessionToken, orderCode, serial, targetSerial);
            }
            else
            {
                NetClient.Socket.Send_AutoHuntPetOrderRequest(orderCode, serial, targetSerial);
            }
            return true;
        }

        public void SendSelectedPetOrder(AutoHuntPetOrder order)
        {
            if (!IsPetRosterFresh)
            {
                RefreshPetRoster();
                _lastReason = "최신 펫 목록을 확인한 뒤 명령하세요";
                return;
            }
            AutoHuntPetSnapshot[] selected = _petRoster.Where(item => item.IsCommandable && !item.IsDead && IsPetSelected(item.Serial)).ToArray();
            if (order == AutoHuntPetOrder.Attack && selected.Length != 1)
            {
                _lastReason = "수동 공격은 펫 한 마리만 선택한 뒤 실행하세요";
                return;
            }

            _manualPetOrders.Clear();
            if (selected.Length == 0)
            {
                _lastReason = "명령할 살아 있는 펫을 선택하세요";
                return;
            }
            NotifyManualInput();
            foreach (AutoHuntPetSnapshot pet in selected)
                _manualPetOrders.Enqueue(new KeyValuePair<uint, AutoHuntPetOrder>(pet.Serial, order));
            _lastReason = "선택 펫 " + selected.Length + "마리 명령 대기";
        }

        private void UpdateManualPetOrders()
        {
            if (_manualPetOrders.Count == 0 || Now < _nextManualPetOrderAt) return;
            _nextManualPetOrderAt = Now + 350;
            var order = _manualPetOrders.Dequeue();
            SendPetOrderNow(order.Key, order.Value);
        }

        public void ReturnAllPets()
        {
            if (!NetClient.Socket.IsConnected || !_world.InGame)
            {
                return;
            }

            _manualPetOrders.Clear();
            NotifyManualInput();
            _petAttackTargets.Clear();
            PerformAutomaticAction(() => GameActions.Say("All Follow Me"));
            _lastReason = "전체 펫에게 따라오기 명령을 보냈습니다";
        }

        private void QueueAutomaticPetRecall()
        {
            if (!IsPetRosterFresh || !_world.InGame || _world.Player == null || _world.Player.IsDead) return;
            var activePets = new HashSet<uint>(_petAttackTargets.Keys);
            activePets.UnionWith(_pendingAutomaticPetAttacks.Keys);
            activePets.UnionWith(_retreatingPets.Keys);
            foreach (AutoHuntPetSnapshot pet in _petRoster)
                if (activePets.Contains(pet.Serial) && pet.IsCommandable && !pet.IsDead
                    && !_manualPetOrders.Any(order => order.Key == pet.Serial && order.Value == AutoHuntPetOrder.Retreat))
                    _manualPetOrders.Enqueue(new KeyValuePair<uint, AutoHuntPetOrder>(pet.Serial, AutoHuntPetOrder.Retreat));
        }

        public void Pause(string reason, bool recallPets = false)
        {
            if (!IsActive || State == AutoHuntState.Paused)
            {
                return;
            }

            _world.Player?.Pathfinder.StopAutoWalk();
            ClearAutomaticAttack();
            CancelPendingAutomaticTarget();
            ClearPendingTarget();
            ClearPendingToolAction();
            ClearPendingBardAction();
            ClearPendingBardStatus();
            if (recallPets)
            {
                _manualPetOrders.Clear();
                QueueAutomaticPetRecall();
            }
            _pendingAutomaticPetAttacks.Clear();
            _petAttackTargets.Clear();
            _petAttackRetryAt.Clear();
            State = AutoHuntState.Paused;
            _lastReason = reason;
            _action = "일시정지";
        }

        public bool Resume()
        {
            if (State != AutoHuntState.Paused || !_world.InGame || !NetClient.Socket.IsConnected)
            {
                return false;
            }
            if (ManualSpellBusy || _manualPetOrders.Count != 0 || _world.TargetManager.IsTargeting || _world.Player == null || _world.Player.IsDead
                || (_world.Player.HitsMax > 0 && Percent(_world.Player.Hits, _world.Player.HitsMax) <= Settings.StopAtPercent))
            {
                _lastReason = "펫 명령 또는 대상 지정 완료 후 재개하세요";
                return false;
            }
            if (_serverSessionToken == 0 || _awaitingServerSession)
            {
                _lastReason = "서버 자동사냥 세션을 확인할 수 없어 재개하지 않았습니다";
                return false;
            }

            if (!_coordinator.TryAcquire(AutomationMode.AutoHunt))
            {
                _lastReason = "다른 자동 기능이 실행 중입니다";
                return false;
            }

            State = AutoHuntState.Searching;
            _action = "대상 탐색";
            _nextScan = _nextTick = 0;
            _lastReason = "사냥 재개";
            return true;
        }

        public void Stop(string reason, bool returnToStart = false)
        {
            // A redundant stop callback must not discard already queued recalls.
            if (State == AutoHuntState.Paused)
            {
                var recalls = _manualPetOrders.Where(order => order.Value == AutoHuntPetOrder.Retreat).ToArray();
                _manualPetOrders.Clear();
                foreach (var recall in recalls) _manualPetOrders.Enqueue(recall);
            }
            else if (IsActive) _manualPetOrders.Clear();
            ClearAutomaticAttack();
            if (!IsActive && State != AutoHuntState.Paused)
            {
                ClearPendingBardAction();
                ClearPendingBardStatus();
                EndServerSession();
                State = AutoHuntState.Stopped;
                _lastReason = reason;
                return;
            }

            if (returnToStart && Settings.ReturnToStart && _world.InGame && _world.Player != null && NetClient.Socket.IsConnected)
            {
                _world.Player.Pathfinder.StopAutoWalk();
                CancelPendingAutomaticTarget();
                ClearPendingTarget();
                ClearPendingToolAction();
                ClearPendingBardAction();
                ClearPendingBardStatus();
                BeginReturn(true);
                _lastReason = reason;
                _action = "시작 위치로 복귀";
                return;
            }

            _world.Player?.Pathfinder.StopAutoWalk();
            CancelPendingAutomaticTarget();
            ClearPendingTarget();
            ClearPendingToolAction();
            ClearPendingBardAction();
            ClearPendingBardStatus();
            QueueAutomaticPetRecall();
            _pendingAutomaticPetAttacks.Clear();
            _petAttackTargets.Clear();
            _petAttackRetryAt.Clear();
            _retreatingPets.Clear();
            _coordinator.Release(AutomationMode.AutoHunt);
            EndServerSession();
            _targetSerial = 0;
            _attackRequestedTarget = 0;
            if (_startedAt != 0 && _stoppedAt == 0) _stoppedAt = Now;
            State = AutoHuntState.Stopped;
            _lastReason = reason;
            _action = "중단";
        }

        public void NotifyManualInput()
        {
            if (_performingAutomaticAction) return;
            CancelManualAttackSpell();
            if (_awaitingServerSession)
            {
                Stop("서버 승인 대기 중 수동 조작으로 자동사냥을 취소했습니다");
                return;
            }
            if (IsRunning)
            {
                // A late automatic cursor must not be assigned to a new manual spell.
                if (_awaitingTargetCursor || !string.IsNullOrEmpty(_pendingRegisteredSkillRuleId))
                    _manualSpellQuietUntil = Math.Max(_manualSpellQuietUntil, Now + 12000);
                Pause("수동 조작으로 일시정지");
            }
        }

        private void EndServerSession()
        {
            if (NetClient.Socket.IsConnected && (_serverSessionToken != 0 || _awaitingServerSession))
            {
                _stoppingSessionToken = _serverSessionToken;
                _awaitingServerStop = true;
                _stopRetryAt = Now + 2000;
                _stopExpiresAt = Now + 17000;
                NetClient.Socket.Send_AutoHuntSessionRequest(3, (byte)Settings.Radius, _stoppingSessionToken);
            }
            else if (!NetClient.Socket.IsConnected)
            {
                _awaitingServerStop = false;
            }
            _serverSessionToken = 0;
            _awaitingServerSession = false;
        }

        public void PerformAutomaticAction(Action action)
        {
            bool previous = _performingAutomaticAction;
            bool completed = false;
            if (!previous) NetClient.Socket.BeginAutoAction(_serverSessionToken);
            _performingAutomaticAction = true;
            try
            {
                action();
                completed = true;
            }
            finally
            {
                _performingAutomaticAction = previous;
                if (!previous) NetClient.Socket.EndAutoAction(completed);
            }
        }

        public bool OnTargetCursorReceived(TargetType type)
        {
            if (_manualSpellTarget != 0 && Now <= _manualSpellDeadline && !IsRunning)
            {
                // The next received cursor may be used only if it is the expected harmful object cursor.
                _manualSpellCursorReceived = type == TargetType.Harmful && _world.TargetManager.TargetingState == CursorTarget.Object;
                if (!_manualSpellCursorReceived) CancelManualAttackSpell();
            }
            // TargetManager is still processing the server packet. Do not send a
            // response from inside that callback; the update loop owns completion.
            return IsRunning && (_awaitingTargetCursor || !string.IsNullOrEmpty(_pendingRegisteredSkillRuleId));
        }

        private bool ProcessAutomaticCursor(TargetType type)
        {
            if (!IsRunning)
            {
                return false;
            }

            // A harmful attack spell owns its pending object cursor. Defer the
            // actual response to the update loop so cursor setup has completed.
            if (_pendingAttackSpellId != 0 && _awaitingTargetCursor && type == TargetType.Harmful &&
                _world.TargetManager.TargetingState == CursorTarget.Object)
            {
                _attackSpellCursorReceived = true;
                return true;
            }

            if (TryHandleRegisteredSkillCursor(_world.TargetManager.TargetingState, type))
            {
                return true;
            }

            if (!_awaitingTargetCursor || type != _expectedTargetType || Now > _cursorDeadline)
            {
                return false;
            }

            if (_world.TargetManager.TargetingState != CursorTarget.Object)
            {
                _world.TargetManager.CancelTarget();
                if (_awaitingToolTarget)
                {
                    RegisterToolAttemptFailure("도구 대상 커서가 생물 대상이 아니어서 작업을 취소했습니다");
                    ClearPendingTarget();
                    State = AutoHuntState.Looting;
                    _nextAction = Now + ActionIntervalMs;
                    return true;
                }

                string action = _pendingBardActionName;
                bool wasBardAction = _pendingBardAction != AutoHuntBardAction.None;
                ClearPendingTarget();
                if (wasBardAction)
                {
                    ClearPendingBardAction();
                }
                State = AutoHuntState.Combat;
                _nextAction = Now + ActionIntervalMs;
                _lastReason = wasBardAction
                    ? action + " 대상 커서가 생물 대상이 아니어서 취소했습니다"
                    : "대상 커서가 생물 대상이 아니어서 자동 지정을 취소했습니다";
                return true;
            }

            if (_awaitingToolTarget)
            {
                return HandleToolTargetCursor(type);
            }

            uint serial = _targetForCursor;
            AutoHuntState actionState = State;
            if (!CanUseCursorTarget(serial, type))
            {
                if (_pendingBardAction != AutoHuntBardAction.None)
                {
                    string action = _pendingBardActionName;
                    ClearPendingBardAction();
                    _lastReason = action + " 대상이 변경되어 취소했습니다";
                }
                if (_world.TargetManager.IsTargeting) _world.TargetManager.CancelTarget();
                ClearPendingTarget();
                State = AutoHuntState.Searching;
                _nextAction = Now + ActionIntervalMs;
                return true;
            }

            PerformAutomaticAction(() => _world.TargetManager.Target(serial));
            if (_world.TargetManager.IsTargeting) return true;
            _awaitingTargetCursor = false;
            _targetForCursor = 0;
            if (_pendingBardAction == AutoHuntBardAction.Mastery)
            {
                string masteryName = _pendingBardActionName;
                ClearPendingBardAction();
                State = AutoHuntState.Combat;
                _nextAction = Now + ActionIntervalMs;
                _lastReason = masteryName + " 대상 지정 요청을 서버에 전달했습니다";
                return true;
            }

            if (_pendingBardAction == AutoHuntBardAction.ProvocationFirst)
            {
                _pendingBardAction = AutoHuntBardAction.ProvocationSecond;
                _awaitingTargetCursor = true;
                _targetForCursor = _provocationSecondTargetSerial;
                _expectedTargetType = TargetType.Neutral;
                _cursorDeadline = Now + TargetTimeoutMs;
                _action = "도발 첫 대상 지정: 두 번째 서버 요청 대기";
                _lastReason = "서버의 두 번째 도발 대상 커서를 기다립니다";
                return true;
            }

            if (_pendingBardAction == AutoHuntBardAction.ProvocationSecond)
            {
                _pendingBardAction = AutoHuntBardAction.ProvocationResult;
                _awaitingBardResult = true;
                _bardResultDeadline = Now + TargetTimeoutMs;
                _action = "도발 두 대상 지정: 서버 결과 대기";
                _lastReason = "두 번째 대상까지 서버에 지정했습니다";
                return true;
            }

            if (_pendingBardAction != AutoHuntBardAction.None)
            {
                _awaitingBardResult = true;
                _bardResultDeadline = Now + TargetTimeoutMs;
                _action = _pendingBardActionName + " 서버 결과 대기";
            }
            else
            {
                _action = "서버 대상 지정 완료";
            }
            _nextAction = Now + (actionState == AutoHuntState.Healing ? 6000 : actionState == AutoHuntState.Casting ? 2500 : ActionIntervalMs);
            return true;
        }

        public void OnTargetCursorCancelled()
        {
            CancelManualAttackSpell();
            if (!string.IsNullOrEmpty(_pendingRegisteredSkillRuleId))
            {
                ClearPendingRegisteredSkill();
                State = AutoHuntState.Combat;
                _nextAction = Now + ActionIntervalMs;
                _lastReason = "등록 기술의 대상 지정이 취소되었습니다";
                return;
            }

            if (_awaitingTargetCursor)
            {
                if (_awaitingToolTarget)
                {
                    RegisterToolAttemptFailure("도구 대상 지정이 취소되었습니다");
                    ClearPendingTarget();
                    State = AutoHuntState.Looting;
                    _nextAction = Now + ActionIntervalMs;
                    return;
                }

                ClearPendingTarget();
                if (_pendingBardAction != AutoHuntBardAction.None)
                {
                    string action = _pendingBardActionName;
                    ClearPendingBardAction();
                    _lastReason = action + " 대상 지정이 취소되었습니다";
                    State = AutoHuntState.Searching;
                    return;
                }
                State = AutoHuntState.Searching;
                _lastReason = "대상 지정이 취소되었습니다";
            }
        }

        public void RecordMonsterDeath(uint serial, uint corpseSerial)
        {
            if (!IsRunning || _world.Player == null || serial == 0 || serial != _targetSerial || _killedTargets.ContainsKey(serial)) return;
            _kills++;
            if (SerialHelper.IsValid(corpseSerial))
            {
                _killedTargets[serial] = Now + 120000;
                _deathCorpseSerials[serial] = corpseSerial;
            }
            ClearAutomaticAttack();
            _nextRetreatAttempt.Remove(serial);
            _targetSerial = 0;
            _attackRequestedTarget = 0;
            _abilityTargetSerial = 0;
            _discordanceTargetSerial = 0;
            _world.Player.Pathfinder.StopAutoWalk();
            if (_awaitingTargetCursor && _targetForCursor == serial)
            {
                CancelPendingAutomaticTarget();
                ClearPendingTarget();
                ClearPendingBardAction();
            }
            State = AutoHuntState.Looting;
            _serverLootUntil = Now + 3000;
            _nextScan = 0;
        }

        private Item GetTrackedCorpse(uint serial)
        {
            return _deathCorpseSerials.TryGetValue(serial, out uint corpse) ? _world.Items.Get(corpse) : _world.CorpseManager.GetCorpseObject(serial | 0x80000000);
        }

        public void SetCenterToPlayer()
        {
            if (IsActive)
            {
                _lastReason = "사냥을 중지한 뒤 중심 위치를 변경하세요";
                return;
            }
            if (_world.Player == null)
            {
                return;
            }

            AutoHuntSettings settings = Settings;
            settings.CenterX = _world.Player.X;
            settings.CenterY = _world.Player.Y;
            settings.CenterMap = _world.MapIndex;
            settings.HasCenter = true;
        }

        public void ExcludeCurrentTarget()
        {
            Mobile selected = _world.Mobiles.Get(_world.TargetManager.SelectedTarget);
            if (selected != null && !Settings.ExcludedGraphics.Contains(selected.Graphic))
            {
                Settings.ExcludedGraphics.Add(selected.Graphic);
                _lastReason = "선택한 몬스터 종류를 제외했습니다";
            }
        }

        public void AddCurrentTargetType()
        {
            Mobile selected = _world.Mobiles.Get(_world.TargetManager.SelectedTarget);
            if (selected == null || selected == _world.Player || selected.IsHuman || selected.IsRenamable)
            {
                _lastReason = "대상 목록에 추가할 몬스터를 먼저 선택하세요";
                return;
            }

            if (!Settings.AllowedGraphics.Contains(selected.Graphic))
            {
                Settings.AllowedGraphics.Add(selected.Graphic);
            }

            Settings.UseAllowedGraphics = true;
            _lastReason = "선택한 몬스터 종류만 대상으로 설정했습니다";
        }

        public void ToggleAllowedGraphics()
        {
            if (!Settings.UseAllowedGraphics && Settings.AllowedGraphics.Count == 0)
            {
                _lastReason = "먼저 몬스터 종류를 추가하세요";
                return;
            }

            Settings.UseAllowedGraphics = !Settings.UseAllowedGraphics;
            _lastReason = Settings.UseAllowedGraphics ? "대상 목록 필터를 켰습니다" : "대상 목록 필터를 껐습니다";
        }

        public string StatusTitle => _awaitingServerSession ? "서버 승인 대기" : StateText(State);

        public string StatusDetail
        {
            get
            {
                if (!IsRunning) return _awaitingServerSession ? "자동사냥 세션 요청 중" : StateText(State);
                if (_awaitingInstrumentSelection) return "악기 선택 응답 대기";
                if (_awaitingTargetCursor) return (_action ?? "기술 사용") + " / 대상 지정 대기";
                if (_awaitingBardResult) return (_pendingBardActionName ?? "바드 기술") + " / 결과 대기";
                if (!string.IsNullOrEmpty(_pendingRegisteredSkillRuleId)) return "등록 기술의 대상 요청 대기";
                if (_awaitingToolResult) return "채집·가공 결과 대기";
                if (_pendingLoot.Count > 0) return "전리품 획득 확인 중";
                return string.IsNullOrEmpty(_action) ? "대기" : _action;
            }
        }

        public string StatusTargetName => IsActive ? (_world.Mobiles.Get(_targetSerial)?.Name ?? "없음") : "없음";

        public string StatusElapsedText
        {
            get
            {
                long seconds = _startedAt == 0 ? 0 : Math.Max(0, ((_stoppedAt == 0 ? Now : _stoppedAt) - _startedAt) / 1000);
                return string.Format("{0:00}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60);
            }
        }

        public string GetStatusText()
        {
            string targetName = _world.Mobiles.Get(_targetSerial)?.Name ?? "없음";
            long elapsed = _startedAt == 0 ? 0 : Math.Max(0, ((_stoppedAt == 0 ? Now : _stoppedAt) - _startedAt) / 60000);
            int weight = _world.Player?.Weight ?? 0;
            int weightMax = _world.Player?.WeightMax ?? 0;
            return $"상태: {StateText(State)}   대상: {targetName}\n행동: {_action}   경과: {elapsed}분\n처치: {_kills}   전리품: 서버 자동 습득\n무게 {weight}/{weightMax}\n{_lastReason}";
        }


        private uint _manualSpellTarget;
        private long _manualSpellDeadline, _manualAttackNext;
        private int _manualSpellMap;
        private bool _manualSpellCursorReceived;
        private long _manualSpellQuietUntil;
        private bool ManualSpellBusy => _manualSpellTarget != 0 || Now < _manualSpellQuietUntil;

        public void CancelManualAttackSpell()
        {
            if (_manualSpellTarget != 0)
                _manualSpellQuietUntil = Math.Max(_manualSpellQuietUntil, _manualSpellDeadline);
            _manualSpellTarget = 0;
            _manualSpellCursorReceived = false;
        }

        // Independent of auto-hunt radius and graphic filters. Do not target
        // humanoids, friendly creatures, known pets, or party members.
        private bool ManualAttackable(Mobile mobile)
        {
            if (mobile == null || mobile == _world.Player || mobile.IsDead || mobile.IsHuman
                || mobile.IsRenamable || IsOwnedPetSerial(mobile.Serial) || IsPartyMember(mobile.Serial)
                || mobile.Distance > _world.ClientViewRange) return false;
            return mobile.NotorietyFlag == NotorietyFlag.Gray || mobile.NotorietyFlag == NotorietyFlag.Enemy
                || mobile.NotorietyFlag == NotorietyFlag.Murderer;
        }

        public string SelectManualAttackTarget(bool next)
        {
            if (!_world.InGame || _world.Player == null || _world.Player.IsDead
                || !NetClient.Socket.IsConnected || _world.TargetManager.IsTargeting || ManualSpellBusy)
                return "현재 대상 지정이나 시전을 완료하세요";
            var candidates = _world.Mobiles.Values.Where(ManualAttackable)
                .OrderBy(x => x.Distance).ThenBy(x => x.Serial).ToList();
            if (candidates.Count == 0) return "주변에 공격할 몬스터가 없습니다";
            int index = candidates.FindIndex(x => x.Serial == _world.TargetManager.SelectedTarget);
            var target = candidates[next && index >= 0 ? (index + 1) % candidates.Count : index >= 0 ? index : 0];
            // A selection is local; pause auto-hunt and select in the same press.
            // Pending cast cursors remain protected by NotifyManualInput.
            NotifyManualInput();
            _world.TargetManager.SelectedTarget = target.Serial;
            _world.TargetManager.NewTargetSystemSerial = target.Serial;
            _world.TargetManager.LastTargetInfo.SetEntity(target.Serial);
            return target.Name ?? "대상 선택";
        }

        // Modes: 0 basic, -1 primary ability, -2 selected pet,
        // 1..8 refer to the player's existing shortcut slots.
        public string PressManualAttack(int mode)
        {
            if (!_world.InGame || _world.Player == null || _world.Player.IsDead || !NetClient.Socket.IsConnected)
                return "캐릭터 상태 또는 연결을 확인하세요";
            if (ManualSpellBusy || Now < _manualAttackNext || _world.TargetManager.IsTargeting)
                return "시전 또는 대상 지정 대기 중";
            if (mode < -2 || mode > 8) return "공격 방식을 다시 설정하세요";
            if (IsRunning || _awaitingServerSession)
            {
                // An automatic spell may still be awaiting its server cursor.
                // Do not start a manual spell in the same transition.
                bool pending = _awaitingTargetCursor || !string.IsNullOrEmpty(_pendingRegisteredSkillRuleId);
                NotifyManualInput();
                _manualAttackNext = Now + (pending ? 12000 : 500);
                if (pending) _manualSpellQuietUntil = Math.Max(_manualSpellQuietUntil, _manualAttackNext);
                return "자동사냥 일시정지: 다시 눌러 공격하세요";
            }
            var target = _world.Mobiles.Get(_world.TargetManager.SelectedTarget);
            if (!ManualAttackable(target)) target = _world.Mobiles.Get(_world.TargetManager.LastTargetInfo.Serial);
            if (!ManualAttackable(target)) target = _world.Mobiles.Values.Where(ManualAttackable)
                .OrderBy(x => x.Distance).ThenBy(x => x.Serial).FirstOrDefault();
            if (target == null) return "주변에 공격할 몬스터가 없습니다";
            int spellId = mode > 0 && mode <= 8 ? MobileQuickSlotsGump.Slots[mode - 1] : 0;
            SpellDefinition spell = null;
            if (mode > 0)
            {
                spell = spellId > 0 ? SpellDefinition.FullIndexGetSpell(spellId) : null;
                if (spellId == 0) return "선택한 공격 단축키가 비어 있습니다";
                if (spell == null || spell.ID != spellId || spell.TargetType != TargetType.Harmful)
                    return "공격 설정에서 대상 지정 공격 마법을 선택하세요";
                // The registered slot survives login and unloaded spellbook contents.
                // Manual casts use the native server request; the server checks ownership,
                // reagents, skill and other casting requirements. Keep strict cursor guards.
                if (_world.Player.Mana < spell.ManaCost) return "마나 부족";
            }
            NotifyManualInput();
            if (_world.TargetManager.IsTargeting) return "대상 지정 중";
            _world.TargetManager.SelectedTarget = target.Serial;
            _world.TargetManager.NewTargetSystemSerial = target.Serial;
            _world.TargetManager.LastTargetInfo.SetEntity(target.Serial);
            _manualAttackNext = Now + 500;
            if (mode == -2)
            {
                if (!IsPetRosterFresh) { RefreshPetRoster(); return "펫 목록 갱신 후 다시 누르세요"; }
                var pets = _petRoster.Where(x => x.IsCommandable && !x.IsDead && IsPetSelected(x.Serial)).ToArray();
                if (pets.Length != 1) return "펫 관리에서 공격할 펫 한 마리만 선택하세요";
                _manualPetOrders.Clear();
                // A single native request per press respects server pet rate limits.
                var pet = pets[0];
                if (!SendPetOrderRequest(pet.Serial, AutoHuntPetOrder.Attack, target.Serial, false))
                    return "펫 공격 요청 실패";
                return "펫 공격: " + target.Name;
            }
            if (mode == -1)
            {
                if (_world.Player.PrimaryAbility == Ability.Invalid) return "사용할 무기 특수기가 없습니다";
                // The native call is a toggle; never turn off an armed ability.
                if (((byte)_world.Player.PrimaryAbility & 0x80) == 0)
                    GameActions.UsePrimaryAbility(_world);
                GameActions.Attack(_world, target.Serial);
                return "특수기: " + target.Name;
            }
            if (spell != null)
            {
                GameActions.CastSpell(spellId);
                _manualSpellTarget = target.Serial;
                _manualSpellCursorReceived = false;
                _manualSpellMap = _world.MapIndex;
                _manualSpellDeadline = Now + 12000;
                return KoreanGameNames.Spell(spell.Name) + ": " + target.Name;
            }
            GameActions.Attack(_world, target.Serial);
            return "공격: " + target.Name;
        }

        private void UpdateManualAttackSpell()
        {
            if (_manualSpellTarget == 0) return;
            if (!_world.InGame || _world.Player == null || _world.Player.IsDead || !NetClient.Socket.IsConnected
                || _manualSpellMap != _world.MapIndex || Now > _manualSpellDeadline || IsRunning)
            {
                CancelManualAttackSpell();
                return;
            }
            if (!_manualSpellCursorReceived || !_world.TargetManager.IsTargeting) return;
            uint serial = _manualSpellTarget;
            _manualSpellTarget = 0;
            _manualSpellCursorReceived = false;
            // Never consume a beneficial, neutral, item or ground cursor.
            if (_world.TargetManager.TargetingType != TargetType.Harmful
                || _world.TargetManager.TargetingState != CursorTarget.Object) return;
            if (ManualAttackable(_world.Mobiles.Get(serial)))
            {
                _world.TargetManager.Target(serial);
                _manualAttackNext = Now + 1000;
            }
            else _world.TargetManager.CancelTarget();
        }

        public void Update()
        {
            if (!_world.InGame || !NetClient.Socket.IsConnected)
            {
                _manualPetOrders.Clear();
                _awaitingServerStop = false;
                _stoppingSessionToken = 0;
                _petRoster.Clear();
                _petRosterReceived = false;
                _lastPetRosterAt = 0;
                _nextPetRosterRequest = 0;
            }
            else
            {
                if (_awaitingServerStop)
                {
                    if (Now >= _stopExpiresAt)
                    {
                        _awaitingServerStop = false;
                        _stoppingSessionToken = 0;
                        _lastReason = "이전 서버 세션 만료: 다시 시작할 수 있습니다";
                    }
                    else if (Now >= _stopRetryAt)
                    {
                        _stopRetryAt = Now + 2000;
                        NetClient.Socket.Send_AutoHuntSessionRequest(3, (byte)Settings.Radius, _stoppingSessionToken);
                    }
                }
                if (_world.Player != null && !_world.Player.IsDead) UpdateManualPetOrders();
                else _manualPetOrders.Clear();
            }
            UpdateManualAttackSpell();
            if (!IsActive) return;
            long tick = Now;
            if (!_world.InGame)
            {
                Stop("게임 세션 종료");
                return;
            }
            if (!NetClient.Socket.IsConnected)
            {
                Stop("서버 연결 해제");
                _petRoster.Clear();
                _petRosterReceived = false;
                _petAttackTargets.Clear();
                _petAttackRetryAt.Clear();
                _pendingAutomaticPetAttacks.Clear();
                _petBandageCureCooldown.Clear();
                _retreatingPets.Clear();
                _bardTargetStatuses.Clear();
                ClearPendingBardStatus();
                _masteryStatuses.Clear();
                _pendingMasteryStatusSpellID = 0;
                _incomingAttackerSerials.Clear();
                ClearPendingBardAction();
                return;
            }
            if (_world.Player == null)
            {
                Stop("캐릭터 정보가 없어 자동사냥을 중단했습니다");
                return;
            }
            if (_world.Player.IsDead)
            {
                Stop("캐릭터 사망");
                return;
            }
            if (Settings.HasCenter && Settings.CenterMap != _world.MapIndex)
            {
                Stop("사냥 중 월드 맵이 변경되었습니다");
                return;
            }
            if (_awaitingServerSession)
            {
                if (tick >= _serverSessionDeadline) Stop("서버 자동사냥 세션 응답 시간 초과");
                return;
            }
            if (Distance(_world.Player.X, _world.Player.Y, Settings.CenterX, Settings.CenterY) > Settings.Radius)
            {
                Stop("서버 승인 사냥 반경을 벗어났습니다");
                return;
            }
            if (_serverSessionToken == 0)
            {
                Stop("서버 자동사냥 세션이 없어 안전 중단했습니다");
                return;
            }
            if (_serverHeartbeatDeadline != 0 && tick >= _serverHeartbeatDeadline)
            {
                Stop("서버 자동사냥 세션 갱신 응답 시간 초과");
                return;
            }
            if (_serverHeartbeatDeadline == 0 && tick >= _nextServerSessionHeartbeat)
            {
                _serverHeartbeatDeadline = tick + 5000;
                NetClient.Socket.Send_AutoHuntSessionRequest(2, (byte)Settings.Radius, _serverSessionToken);
            }
            if (State == AutoHuntState.Paused) return;
            // Safety checks cannot wait for an instrument, bard result or cursor.
            if (_world.Player.HitsMax > 0 && Percent(_world.Player.Hits, _world.Player.HitsMax) <= Settings.StopAtPercent)
            {
                Stop("체력이 위험 기준 이하입니다");
                return;
            }
            if (tick < _nextTick)
            {
                return;
            }
            _nextTick = tick + 200;
            if (_nextRetreatAttempt.Count > 64)
            {
                foreach (uint serial in _nextRetreatAttempt.Where(pair => pair.Value <= tick).Select(pair => pair.Key).ToArray())
                    _nextRetreatAttempt.Remove(serial);
            }

            if (Settings.ActionPriority.Any(rule => rule != null && rule.Enabled && rule.TargetSelection == AutoHuntTargetSelection.IncomingAttacker)
                && tick >= _nextIncomingAttackersRequest)
            {
                _nextIncomingAttackersRequest = tick + 1200;
                NetClient.Socket.Send_AutoHuntAggressorRequest();
            }

            if (Settings.UsePets)
            {
                if (Settings.SelectedPetSerials.Count > 0 && !IsPetRosterFresh && tick - _startedAt > 10000)
                {
                    Stop("펫 소유 및 체력 정보 갱신이 지연되어 안전 중단했습니다");
                    return;
                }
                if (!_petRosterReceived || tick >= _nextPetRosterRequest)
                {
                    RefreshPetRoster();
                }

                AutoHuntPetSnapshot deadPet = _petRoster.FirstOrDefault(pet => IsPetSelected(pet.Serial) && (pet.IsDead || (_world.Mobiles.Get(pet.Serial)?.IsDead ?? false)));
                if (deadPet != null && Settings.StopOnPetDeath)
                {
                    Stop(deadPet.Name + " 사망: 자동사냥을 중단했습니다");
                    return;
                }
                // Server roster may include a pet outside the local mobile cache.
                // Do not silently continue when its confirmed health is critical.
                AutoHuntPetSnapshot unseenCritical = _petRoster.FirstOrDefault(pet =>
                    IsPetSelected(pet.Serial) && !pet.IsDead && pet.HitsMax > 0
                    && pet.HealthPercent <= Settings.PetStopAtPercent
                    && _world.Mobiles.Get(pet.Serial) == null);
                if (unseenCritical != null)
                {
                    Stop(unseenCritical.Name + " 위험 체력 및 위치 미확인: 자동사냥을 중단했습니다");
                    return;
                }
            }

            if (_awaitingInstrumentSelection)
            {
                if (Now >= _instrumentRequestDeadline)
                {
                    _awaitingInstrumentSelection = false;
                    if (!TrySendBackupInstrument())
                    {
                        ClearPendingBardAction();
                        _lastReason = "악기 선택 서버 응답 시간 초과";
                        State = AutoHuntState.Searching;
                    }
                }
                return;
            }

            if (_awaitingBardResult)
            {
                if (Now >= _bardResultDeadline)
                {
                    _awaitingBardResult = false;
                    _lastReason = _pendingBardActionName + " 결과 응답 시간 초과";
                    ClearPendingBardAction();
                    State = AutoHuntState.Combat;
                    _nextAction = Now + ActionIntervalMs;
                }
                else
                {
                    return;
                }
            }

            // Process all owned cursor types once setup is complete, including
            // bard, mastery, registered skill, bandage and harvesting requests.
            if (_world.TargetManager.IsTargeting && _pendingAttackSpellId == 0 &&
                (!string.IsNullOrEmpty(_pendingRegisteredSkillRuleId) ||
                 (_awaitingTargetCursor && _world.TargetManager.TargetingType == _expectedTargetType)))
            {
                if (ProcessAutomaticCursor(_world.TargetManager.TargetingType)) return;
            }

            if (!string.IsNullOrEmpty(_pendingRegisteredSkillRuleId) && tick > _registeredSkillCursorDeadline)
            {
                ExpirePendingRegisteredSkill();
            }

            // Recover a pending spell cursor even if the immediate notification was missed.
            if (_pendingAttackSpellId != 0 && _awaitingTargetCursor &&
                _world.TargetManager.IsTargeting && _world.TargetManager.TargetingType == TargetType.Harmful &&
                _world.TargetManager.TargetingState == CursorTarget.Object)
            {
                _attackSpellCursorReceived = true;
                if (TryCompleteAttackSpellTarget()) return;
            }

            if (_awaitingTargetCursor && Now > _cursorDeadline)
            {
                bool attackSpellTimedOut = _pendingAttackSpellId != 0;
                CancelPendingAutomaticTarget();
                if (_awaitingToolTarget)
                {
                    RegisterToolAttemptFailure("도구 대상 응답 시간 초과");
                    ClearPendingTarget();
                    State = AutoHuntState.Looting;
                    _nextAction = Now + ActionIntervalMs;
                    return;
                }
                ClearPendingTarget();
                if (_pendingBardAction != AutoHuntBardAction.None)
                {
                    string action = _pendingBardActionName;
                    ClearPendingBardAction();
                    _lastReason = action + " 대상 지정 시간 초과";
                }
                State = AutoHuntState.Searching;
                if (attackSpellTimedOut)
                {
                    _lastReason = "공격 마법 대상 응답 시간 초과 - 다시 시전합니다";
                    _nextAction = Now + ActionIntervalMs;
                }
                else _lastReason = "대상 지정 시간 초과 - 다시 시도합니다";
            }

            // Do not issue another skill/item/loot request while the server still owns
            // the target cursor from the previous automatic action.
            if (_awaitingTargetCursor)
            {
                return;
            }

            if (_world.TargetManager.IsTargeting)
            {
                Pause("다른 대상 지정 요청이 있어 자동사냥을 일시정지했습니다");
                return;
            }

            if (!string.IsNullOrEmpty(_pendingRegisteredSkillRuleId)) return;

            if (State == AutoHuntState.Returning)
            {
                UpdateReturn();
                return;
            }

            if (_world.Player.WeightMax > 0 && _world.Player.Weight >= _world.Player.WeightMax)
            {
                Stop("가방 무게 제한에 도달했습니다");
                return;
            }

            if ((State == AutoHuntState.Healing || State == AutoHuntState.Resting) && Now < _nextAction)
            {
                _world.Player.Pathfinder.StopAutoWalk();
                _patrolActive = false;
                return;
            }
            if (UpdateHealing())
            {
                _world.Player.Pathfinder.StopAutoWalk();
                _patrolActive = false;
                return;
            }

            RefreshPacifiedTargets();

            // Give server pickup time between kills; never lift items on the client.
            if (State == AutoHuntState.Looting)
            {
                if (Now < _serverLootUntil)
                {
                    _action = "서버 전리품 자동 습득 대기";
                    return;
                }
                State = AutoHuntState.Searching;
            }

            uint previousTarget = _targetSerial;
            Mobile target = GetCurrentTarget();
            if (target == null && (previousTarget != 0 || _approachTarget != 0 || _retreatMoveUntil != 0))
            {
                // A fleeing target can disappear or leave the approved radius.
                // Stop its stale approach/retreat path before choosing another.
                _world.Player.Pathfinder.StopAutoWalk();
                _approachTarget = 0;
                _retreatMoveUntil = 0;
                _nextPathAttempt = 0;
                _nextScan = 0;
            }
            if (target == null && Now >= _nextScan)
            {
                _nextScan = Now + ScanIntervalMs;
                target = FindTarget();
                if (target != null)
                {
                    if (_patrolActive) _world.Player.Pathfinder.StopAutoWalk();
                    _patrolActive = false;
                    _targetSerial = target.Serial;
                    _nextPathAttempt = 0;
                    _nextBasicAttackRequest = 0;
                    State = AutoHuntState.Moving;
                    _lastReason = "공격 가능한 대상을 찾았습니다";
                }
            }

            if (target == null)
            {
                if (State == AutoHuntState.Resting && Now < _nextAction)
                    return;
                State = AutoHuntState.Searching;
                _action = "주변 몬스터 탐색";
                if (TryUseMeditationPriority())
                {
                    _world.Player.Pathfinder.StopAutoWalk();
                    _patrolActive = false;
                    return;
                }
                if (Settings.MoveToTarget)
                    UpdatePatrol();
                else if (_patrolActive)
                {
                    _world.Player.Pathfinder.StopAutoWalk();
                    _patrolActive = false;
                }
                return;
            }

            if (target.IsDead)
            {
                ClearAutomaticAttack();
                _nextRetreatAttempt.Remove(target.Serial);
                _kills++;
                _killedTargets[target.Serial] = Now + 120000;
                _targetSerial = 0;
                _attackRequestedTarget = 0;
                _discordanceTargetSerial = 0;
                _abilityTargetSerial = 0;
                State = AutoHuntState.Looting;
                _serverLootUntil = Now + 3000;
                _world.Player.Pathfinder.StopAutoWalk();
                return;
            }

            int combatRange = Clamp(Settings.PreferredCombatRange, 1, 10);
            if (_retreatMoveUntil != 0)
            {
                if (_retreatMoveUntil > Now && _world.Player.Pathfinder.AutoWalking && target.Distance < combatRange)
                    return;

                // Do not continue moving away from a monster that has started fleeing.
                _world.Player.Pathfinder.StopAutoWalk();
                _retreatMoveUntil = 0;
                _nextPathAttempt = 0;
                _approachTarget = 0;
            }
            if (Settings.MoveToTarget && target.Distance > combatRange)
            {
                if (_approachTarget != target.Serial)
                {
                    _approachTarget = target.Serial;
                    _approachDistance = target.Distance;
                    _approachPlayerX = _world.Player.X;
                    _approachPlayerY = _world.Player.Y;
                    _approachGoalX = _approachGoalY = _approachGoalZ = -1;
                    _approachProgressAt = Now;
                    _approachPathFailures = 0;
                    _nextPathAttempt = 0;
                }
                // A moving monster may keep the same separation even while we
                // are successfully pursuing it. Count actual player movement.
                if (target.Distance < _approachDistance ||
                    _approachPlayerX != _world.Player.X || _approachPlayerY != _world.Player.Y)
                {
                    _approachDistance = target.Distance;
                    _approachPlayerX = _world.Player.X;
                    _approachPlayerY = _world.Player.Y;
                    _approachProgressAt = Now;
                    _approachPathFailures = 0;
                }
                if (Now - _approachProgressAt >= 10000 || _approachPathFailures >= 3)
                {
                    _world.Player.Pathfinder.StopAutoWalk();
                    ClearAutomaticAttack();
                    _blockedTargets[target.Serial] = Now + BlockedTargetTimeoutMs;
                    _targetSerial = _attackRequestedTarget = _approachTarget = 0;
                    _nextPathAttempt = _nextScan = 0;
                    State = AutoHuntState.Searching;
                    _lastReason = "추격 경로가 막혀 다른 몬스터를 탐색합니다";
                    return;
                }
                State = AutoHuntState.Moving;
                _action = "몬스터 추격 중";
                bool goalChanged = _approachGoalX != target.X ||
                    _approachGoalY != target.Y || _approachGoalZ != target.Z;
                if (Now >= _nextPathAttempt && (goalChanged || !_world.Player.Pathfinder.AutoWalking))
                {
                    _nextPathAttempt = Now + 750;
                    _approachGoalX = target.X;
                    _approachGoalY = target.Y;
                    _approachGoalZ = target.Z;
                    if (!_world.Player.Pathfinder.WalkTo(target.X, target.Y, target.Z, combatRange, true, Settings.CenterX, Settings.CenterY, Settings.Radius))
                    {
                        _approachPathFailures++;
                        _lastReason = "추격 경로 재탐색 (" + _approachPathFailures + "/3)";
                    }
                    else _approachPathFailures = 0;
                }
                return;
            }

            if (Settings.MoveToTarget && Settings.MaintainCombatRange && combatRange > 1 && target.Distance < combatRange - 1
                && (!_nextRetreatAttempt.TryGetValue(target.Serial, out long retreatAt) || Now >= retreatAt))
            {
                _nextRetreatAttempt[target.Serial] = Now + 4000;
                if (Now >= _nextPathAttempt)
                {
                    _nextPathAttempt = Now + 1500;
                    if (TryRetreatFromTarget(target, combatRange))
                    {
                        State = AutoHuntState.Moving;
                        _retreatMoveUntil = Now + 2500;
                        _action = "전투 거리 확보";
                        return;
                    }
                    _lastReason = "후퇴 경로가 없어 현재 위치에서 행동합니다";
                }
            }

            if (!Settings.MoveToTarget && target.Distance > combatRange)
            {
                ClearAutomaticAttack();
                _targetSerial = 0;
                _attackRequestedTarget = 0;
                State = AutoHuntState.Searching;
                _action = "제자리 사냥: 공격 거리 밖 대기";
                return;
            }

            // Stop queued approach/retreat movement before starting any cast or skill.
            _approachTarget = 0;
            _world.Player.Pathfinder.StopAutoWalk();
            if (Now < _nextAction || _awaitingTargetCursor)
            {
                return;
            }

            if (!CanUseBasicAttack() || !Settings.ActionPriority.Any(rule => rule != null
                && rule.Action == AutoHuntActionId.BasicAttack && rule.Enabled))
                ClearAutomaticAttack();

            if (TryUseCombatAction(target))
            {
                return;
            }

            if (_autoAttackInProgress && _attackRequestedTarget == target.Serial && CanUseBasicAttack())
            {
                State = AutoHuntState.Combat;
                _action = "일반 공격 진행 중";
            }
            else
            {
                State = AutoHuntState.Searching;
                _action = "설정된 공격 조건 / 재사용 시간 대기";
            }
            _nextAction = Now + ActionIntervalMs;
        }

        private bool CanUseBasicAttack()
        {
            if (!Settings.UseBasicAttack)
            {
                return false;
            }

            Item weapon = _world.Player.FindItemByLayer(Layer.OneHanded)
                ?? _world.Player.FindItemByLayer(Layer.TwoHanded);
            bool ranged = weapon != null && IsRangedWeaponGraphic(weapon.Graphic);
            return ranged ? Settings.UseRangedAttack : Settings.UseMeleeAttack;
        }

        private bool TryUseBasicAttack(Mobile target, AutoHuntActionPriority rule)
        {
            if (!CanUseBasicAttack() || target == null || Now < _nextBasicAttackRequest)
                return false;
            // Refresh the native attack request at a bounded interval if the first was lost.
            _nextBasicAttackRequest = Now + 3500;
            _attackRequestedTarget = target.Serial;
            _autoAttackInProgress = true;
            State = AutoHuntState.Combat;
            _action = "일반 공격";
            PerformAutomaticAction(() => GameActions.Attack(_world, target.Serial));
            _nextAction = Now + ActionIntervalMs;
            SetActionCooldown(rule);
            return true;
        }

        private void ClearAutomaticAttack()
        {
            if (!_autoAttackInProgress) return;
            _autoAttackInProgress = false;
            _nextBasicAttackRequest = 0;
            _attackRequestedTarget = 0;
            // Native attack persists on the server even after the local target
            // is cleared. Leave war mode to actually stop our automatic attack.
            if (_world.Player != null && !_world.Player.IsDead && NetClient.Socket.IsConnected)
            {
                PerformAutomaticAction(() => GameActions.RequestWarMode(_world.Player, false));
            }
        }

        private static bool IsRangedWeaponGraphic(ushort graphic)
        {
            switch (graphic)
            {
                case 0x13B1: case 0x13B2: // bow
                case 0x0F4F: case 0x0F50: case 0x13FC: case 0x13FD: // crossbows
                case 0x26C2: case 0x26C3: // composite and repeating bows
                case 0x27A5: case 0x27A6: // yumi
                case 0x2D1E: case 0x2D2A: // elven ranged weapons
                    return true;
                default:
                    return false;
            }
        }

        private bool TryRetreatFromTarget(Mobile target, int desiredRange)
        {
            int dx = _world.Player.X - target.X;
            int dy = _world.Player.Y - target.Y;
            int length = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
            int steps = Math.Max(2, desiredRange - target.Distance + 1);
            int x = _world.Player.X + dx * steps / length;
            int y = _world.Player.Y + dy * steps / length;

            if (x >= 0 && y >= 0 && x < 0x10000 && y < 0x10000
                && Distance(x, y, Settings.CenterX, Settings.CenterY) <= Settings.Radius
                && _world.Player.Pathfinder.WalkTo(x, y, _world.Player.Z, 0, true, Settings.CenterX, Settings.CenterY, Settings.Radius))
            {
                return true;
            }

            return false;
        }

        private bool UpdateHealing()
        {
            if (Now < _nextAction)
            {
                return false;
            }

            int health = Percent(_world.Player.Hits, _world.Player.HitsMax);
            if (Settings.UseBandages && health <= Settings.HealAtPercent)
            {
                _world.Player.Pathfinder.StopAutoWalk();
                if (UseBandage(_world.Player, AutoHuntState.Healing, "본체 회복")) return true;
            }

            if (Settings.UsePets)
            {
                List<KeyValuePair<AutoHuntPetSnapshot, Mobile>> pets = GetSelectedPetMobiles()
                    .Where(pair => pair.Value != null && !pair.Value.IsDead)
                    .OrderBy(pair => Percent(pair.Value.Hits, pair.Value.HitsMax))
                    .ToList();

                foreach (KeyValuePair<AutoHuntPetSnapshot, Mobile> entry in pets)
                {
                    AutoHuntPetSnapshot snapshot = entry.Key;
                    Mobile pet = entry.Value;
                    int petHealth = Percent(pet.Hits, pet.HitsMax);
                    if (petHealth <= Settings.PetStopAtPercent || _retreatingPets.ContainsKey(pet.Serial))
                    {
                        if (!_retreatingPets.ContainsKey(pet.Serial))
                        {
                            _retreatingPets.Add(pet.Serial, new RetreatProgress { NextAttemptAt = Now });
                            _petAttackTargets.Remove(pet.Serial);
                        }

                        // true means the retreat is still pending (or the hunt stopped).
                        // Only an acknowledged arrival permits healing to proceed.
                        if (EnsurePetRetreat(snapshot, pet))
                        {
                            return true;
                        }
                    }
                }

                KeyValuePair<AutoHuntPetSnapshot, Mobile> poisoned = pets
                    .FirstOrDefault(pair => pair.Value.IsPoisoned || pair.Key.IsPoisoned);
                if (poisoned.Key != null && Settings.UsePetCureSpells)
                {
                    bool areaCure = pets.Count(pair => pair.Value.IsPoisoned || pair.Key.IsPoisoned) > 1;
                    int[] cureSpells = areaCure ? new[] { 25, 11 } : new[] { 11, 25 };
                    if (TryUsePetSpell(poisoned.Key, poisoned.Value, cureSpells, "펫 해독"))
                    {
                        return true;
                    }
                }

                if (poisoned.Key != null && Settings.UsePetBandages
                    && (!_petBandageCureCooldown.TryGetValue(poisoned.Key.Serial, out long nextCureAttempt) || Now >= nextCureAttempt))
                {
                    _petBandageCureCooldown[poisoned.Key.Serial] = Now + 15000;
                    if (UseBandage(poisoned.Value, AutoHuntState.Healing, poisoned.Key.Name + " 독 치료 붕대")) return true;
                }

                KeyValuePair<AutoHuntPetSnapshot, Mobile> injured = pets
                    .FirstOrDefault(pair => Percent(pair.Value.Hits, pair.Value.HitsMax) <= Settings.PetHealAtPercent
                        || _retreatingPets.ContainsKey(pair.Value.Serial) && Percent(pair.Value.Hits, pair.Value.HitsMax) < Settings.PetResumeAtPercent);
                if (injured.Key != null)
                {
                    int injuryPercent = Percent(injured.Value.Hits, injured.Value.HitsMax);
                    int[] healSpells = injuryPercent <= 40 ? new[] { 29, 4 } : new[] { 4, 29 };
                    if (Settings.UsePetHealingSpells && TryUsePetSpell(injured.Key, injured.Value, healSpells, "펫 마법 회복"))
                    {
                        return true;
                    }

                    if (Settings.UsePetBandages && UseBandage(injured.Value, AutoHuntState.Healing, injured.Key.Name + " 수의학 붕대 회복"))
                    {
                        return true;
                    }

                    if (injuryPercent <= Settings.PetStopAtPercent)
                    {
                        Stop(injured.Key.Name + " 회복에 필요한 마나·마법서·붕대가 없습니다");
                        return true;
                    }

                    _lastReason = injured.Key.Name + " 회복 자원이 없어 체력 회복을 기다립니다";
                }

                foreach (KeyValuePair<AutoHuntPetSnapshot, Mobile> entry in pets)
                {
                    if (!entry.Value.IsPoisoned && !entry.Key.IsPoisoned)
                    {
                        _petBandageCureCooldown.Remove(entry.Key.Serial);
                    }

                    int petHealth = Percent(entry.Value.Hits, entry.Value.HitsMax);
                    if (_retreatingPets.TryGetValue(entry.Value.Serial, out RetreatProgress progress)
                        && progress.CommandAccepted && progress.Arrived && petHealth >= Settings.PetResumeAtPercent
                        && !entry.Value.IsPoisoned && !entry.Key.IsPoisoned)
                    {
                        _retreatingPets.Remove(entry.Value.Serial);
                        _petAttackTargets.Remove(entry.Value.Serial);
                        _lastReason = entry.Key.Name + " 회복 완료: 공격을 재개합니다";
                    }
                }
            }

            return false;
        }

        private bool TryUseMeditationPriority()
        {
            AutoHuntActionPriority rule = Settings.ActionPriority.FirstOrDefault(item => item != null && item.Action == AutoHuntActionId.Meditation);
            if (rule == null || !rule.Enabled || Settings.ManaRestAtPercent <= 0
                || Percent(_world.Player.Mana, _world.Player.ManaMax) > Settings.ManaRestAtPercent
                || CountNearbyAttackers() > 0 || _incomingAttackerSerials.Any(serial => _world.Mobiles.TryGetValue(serial, out Mobile attacker) && IsAttackable(attacker))
                || Now < GetActionCooldown(rule))
            {
                return false;
            }

            int meditation = FindSkill("Meditation", "명상");
            if (meditation < 0)
            {
                return false;
            }

            State = AutoHuntState.Resting;
            _action = "안전한 상태에서 명상으로 마나 회복";
            PerformAutomaticAction(() => GameActions.UseSkill(meditation));
            _nextAction = Now + 5000;
            SetActionCooldown(rule);
            return true;
        }

        private bool TryUsePetSpell(AutoHuntPetSnapshot snapshot, Mobile pet, int[] spellIds, string action)
        {
            if (!IsPetRosterFresh || snapshot == null || snapshot.IsDead || pet == null || pet.IsDead
                || !IsPetSelected(snapshot.Serial) || !NetClient.Socket.IsConnected)
            {
                return false;
            }

            foreach (int spellId in spellIds)
            {
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(spellId);
                if (spell == null || spell.ID != spellId || spell.TargetType != TargetType.Beneficial || _world.Player.Mana < spell.ManaCost || !HasKnownSpell(spellId))
                {
                    continue;
                }

                State = AutoHuntState.Healing;
                _action = action + ": " + snapshot.Name + " / " + KoreanGameNames.Spell(spell.Name);
                BeginTargetedAction(TargetType.Beneficial, pet.Serial, () => GameActions.CastSpell(spell.ID));
                return true;
            }

            return false;
        }

        private bool HasKnownSpell(int spellId)
        {
            if (_world.Player == null || !TryGetSpellbookLocation(spellId, out ushort bookGraphic, out ushort spellSlot))
            {
                return false;
            }

            foreach (Item item in _world.Items.Values)
            {
                if (item.Graphic != bookGraphic || item.RootContainer != _world.Player.Serial)
                {
                    continue;
                }

                SpellbookGump book = UIManager.GetGump<SpellbookGump>(item.Serial);
                if (book != null && book.HasSpell(spellId))
                {
                    return true;
                }

                for (LinkedObject node = item.Items; node != null; node = node.Next)
                {
                    if (node is Item spell && spell.Graphic == 0x1F2E && spell.Amount == spellSlot)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryGetSpellbookLocation(int spellId, out ushort bookGraphic, out ushort spellSlot)
        {
            bookGraphic = 0;
            spellSlot = 0;
            if (spellId >= 1 && spellId <= SpellsMagery.MaxSpellCount)
            {
                bookGraphic = 0x0EFA;
                spellSlot = (ushort)spellId;
            }
            else if (spellId >= 101 && spellId <= 100 + SpellsNecromancy.MaxSpellCount)
            {
                bookGraphic = 0x2253;
                spellSlot = (ushort)(spellId - 100);
            }
            else if (spellId >= 201 && spellId <= 200 + SpellsChivalry.MaxSpellCount)
            {
                bookGraphic = 0x2252;
                spellSlot = (ushort)(spellId - 200);
            }
            else if (spellId >= 401 && spellId <= 400 + SpellsBushido.MaxSpellCount)
            {
                bookGraphic = 0x238C;
                spellSlot = (ushort)(spellId - 400);
            }
            else if (spellId >= 501 && spellId <= 500 + SpellsNinjitsu.MaxSpellCount)
            {
                bookGraphic = 0x23A0;
                spellSlot = (ushort)(spellId - 500);
            }
            else if (spellId >= 601 && spellId <= 600 + SpellsSpellweaving.MaxSpellCount)
            {
                bookGraphic = 0x2D50;
                spellSlot = (ushort)(spellId - 600);
            }
            else if (spellId >= 678 && spellId <= 677 + SpellsMysticism.MaxSpellCount)
            {
                bookGraphic = 0x2D9D;
                spellSlot = (ushort)(spellId - 677);
            }
            else if (spellId >= 701 && spellId <= 700 + SpellsMastery.MaxSpellCount)
            {
                bookGraphic = 0x225A;
                spellSlot = (ushort)(spellId - 700);
            }

            return bookGraphic != 0;
        }

        private bool UseBandage(Mobile recipient, AutoHuntState state, string action)
        {
            Item bandage = _world.Player.FindBandage();
            if (bandage == null)
            {
                Stop("붕대가 부족합니다");
                return true;
            }

            State = state;
            _action = action;
            _targetForCursor = recipient.Serial;
            _expectedTargetType = TargetType.Beneficial;
            _awaitingTargetCursor = true;
            _cursorDeadline = Now + TargetTimeoutMs;
            PerformAutomaticAction(() => GameActions.DoubleClick(_world, bandage.Serial));
            _nextAction = Now + ActionIntervalMs;
            return true;
        }

        private bool TryUseCombatAction(Mobile target)
        {
            if (_pendingBardAction != AutoHuntBardAction.None || _awaitingInstrumentSelection || _awaitingBardResult)
            {
                return true;
            }

            if (!string.IsNullOrEmpty(_pendingRegisteredSkillRuleId))
            {
                if (Now <= _registeredSkillCursorDeadline)
                {
                    return true;
                }

                ExpirePendingRegisteredSkill();
                return true;
            }

            Settings.EnsureActionPriority();
            foreach (AutoHuntActionPriority rule in Settings.ActionPriority)
            {
                if (rule == null || !rule.Enabled || Now < GetActionCooldown(rule) || !PassesActionConditions(rule))
                {
                    continue;
                }

                switch (rule.Action)
                {
                    case AutoHuntActionId.Discordance:
                        if (TryUseDiscordance(target, rule)) return true;
                        break;
                    case AutoHuntActionId.PeacemakingSingle:
                        if (TryUsePeacemaking(target, rule, false)) return true;
                        break;
                    case AutoHuntActionId.PeacemakingArea:
                        if (TryUsePeacemaking(target, rule, true)) return true;
                        break;
                    case AutoHuntActionId.Provocation:
                        if (TryUseProvocation(rule)) return true;
                        break;
                    case AutoHuntActionId.Mastery:
                        if (TryUseMastery(target, rule)) return true;
                        break;
                    case AutoHuntActionId.PetAttack:
                        if (TryCommandPetsToAttack(target, rule)) return true;
                        break;
                    case AutoHuntActionId.AttackSpell:
                        if (TryUseAttackSpell(target, rule)) return true;
                        break;
                    case AutoHuntActionId.WeaponAbility:
                    case AutoHuntActionId.WeaponSecondaryAbility:
                        if (TryUseWeaponAbility(target, rule)) return true;
                        break;
                    case AutoHuntActionId.BasicAttack:
                        if (TryUseBasicAttack(target, rule)) return true;
                        break;
                    case AutoHuntActionId.RegisteredSkill:
                        if (TryUseRegisteredSkill(rule)) return true;
                        break;
                }
            }

            return false;
        }

        private bool TryUseRegisteredSkill(AutoHuntActionPriority rule)
        {
            if (rule == null || _world.Player == null || Now < _nextAction
                || !string.IsNullOrEmpty(_pendingRegisteredSkillRuleId))
            {
                return false;
            }

            Skill skill = _world.Player?.Skills?.FirstOrDefault(item => item != null && item.Index == rule.SkillIndex);
            if (skill == null || !CanRegisterSkill(rule.SkillIndex))
            {
                return false;
            }

            _world.Player.Pathfinder.StopAutoWalk();
            _pendingRegisteredSkillRuleId = rule.RuleId;
            _pendingRegisteredSkillTargetSerial = _targetSerial;
            _registeredSkillCursorDeadline = Now + RegisteredSkillCursorWaitMs;
            State = AutoHuntState.Casting;
            _action = "기술 사용: " + KoreanGameNames.Skill(skill.Name);
            PerformAutomaticAction(() => GameActions.UseSkill(skill.Index));
            SetActionCooldown(rule);
            _nextAction = Now + ActionIntervalMs;
            return true;
        }

        private bool TryHandleRegisteredSkillCursor(CursorTarget cursorTarget, TargetType type)
        {
            if (string.IsNullOrEmpty(_pendingRegisteredSkillRuleId))
            {
                return false;
            }

            if (Now > _registeredSkillCursorDeadline)
            {
                _world.TargetManager.CancelTarget();
                FailPendingRegisteredSkill("등록 기술 대상 커서가 늦게 도착해 취소했습니다");
                return true;
            }

            if (_registeredSkillTargetStage > 0)
            {
                _world.TargetManager.CancelTarget();
                FailPendingRegisteredSkill("등록 기술이 추가 대상 커서를 요청해 안전상 취소했습니다");
                return true;
            }

            if (cursorTarget != CursorTarget.Object)
            {
                _world.TargetManager.CancelTarget();
                FailPendingRegisteredSkill("등록 기술이 생물 외 대상을 요청해 자동 지정을 취소했습니다");
                return true;
            }

            AutoHuntActionPriority rule = Settings.ActionPriority.FirstOrDefault(item =>
                item != null && item.RuleId == _pendingRegisteredSkillRuleId && item.Enabled);
            Mobile target = rule == null || !CanRegisterSkill(rule.SkillIndex)
                ? null
                : ResolveRegisteredSkillTarget(rule, type);
            if (target == null)
            {
                _world.TargetManager.CancelTarget();
                FailPendingRegisteredSkill("등록 기술의 대상이 안전 조건과 맞지 않아 취소했습니다");
                return true;
            }

            string actionName = GetActionSkillText(rule);
            PerformAutomaticAction(() => _world.TargetManager.Target(target.Serial));
            if (_world.TargetManager.IsTargeting) return true;
            _registeredSkillTargetStage = 1;
            _registeredSkillCursorDeadline = Now + RegisteredSkillFollowUpWaitMs;
            State = AutoHuntState.Combat;
            _nextAction = Now + ActionIntervalMs;
            _action = "기술 대상 지정";
            _lastReason = actionName + " 단일 생물 대상을 서버에 지정했습니다";
            return true;
        }

        private Mobile ResolveRegisteredSkillTarget(AutoHuntActionPriority rule, TargetType type)
        {
            Mobile target = null;
            if (type == TargetType.Harmful || type == TargetType.Beneficial)
            {
                target = ResolveActionTarget(rule, type, _world.Mobiles.Get(_pendingRegisteredSkillTargetSerial));
            }
            else if (type == TargetType.Neutral)
            {
                switch (rule.TargetSelection)
                {
                    case AutoHuntTargetSelection.Player:
                        target = _world.Player;
                        break;
                    case AutoHuntTargetSelection.SelectedPet:
                        target = GetSelectedPetMobiles().FirstOrDefault(pair => pair.Value != null && !pair.Value.IsDead).Value;
                        break;
                    case AutoHuntTargetSelection.LowestHealthPet:
                        target = GetSelectedPetMobiles().Where(pair => pair.Value != null && !pair.Value.IsDead)
                            .OrderBy(pair => Percent(pair.Value.Hits, pair.Value.HitsMax)).Select(pair => pair.Value).FirstOrDefault();
                        break;
                    case AutoHuntTargetSelection.PoisonedPet:
                        target = GetSelectedPetMobiles().FirstOrDefault(pair => pair.Value != null && !pair.Value.IsDead
                            && (pair.Value.IsPoisoned || pair.Key.IsPoisoned)).Value;
                        break;
                    case AutoHuntTargetSelection.IncomingAttacker:
                        target = _incomingAttackerSerials.Select(serial => _world.Mobiles.Get(serial)).Where(IsAttackable)
                            .OrderBy(mobile => mobile.Distance).FirstOrDefault();
                        break;
                    case AutoHuntTargetSelection.NearbyAttackable:
                        target = _world.Mobiles.Values.Where(IsAttackable).Where(mobile => mobile.Distance <= Settings.Radius)
                            .OrderBy(mobile => mobile.Distance).FirstOrDefault();
                        break;
                    default:
                        target = _world.Mobiles.Get(_pendingRegisteredSkillTargetSerial);
                        break;
                }
            }

            if (target == null || !CanUseRegisteredSkillTarget(target, type))
            {
                return null;
            }

            return target;
        }

        private bool CanUseRegisteredSkillTarget(Mobile target, TargetType type)
        {
            if (target == null)
            {
                return false;
            }

            if (type == TargetType.Harmful || type == TargetType.Neutral && target != _world.Player && !IsPetSelected(target.Serial))
            {
                return IsAttackable(target);
            }

            if (type == TargetType.Beneficial || type == TargetType.Neutral)
            {
                return target == _world.Player || Settings.UsePets && IsPetSelected(target.Serial);
            }

            return false;
        }

        private void CancelPendingRegisteredSkillTarget()
        {
            if (!string.IsNullOrEmpty(_pendingRegisteredSkillRuleId)
                && _world.TargetManager.IsTargeting
                && NetClient.Socket.IsConnected)
            {
                _world.TargetManager.CancelTarget();
            }

            ClearPendingRegisteredSkill();
        }

        private void ExpirePendingRegisteredSkill()
        {
            if (_registeredSkillTargetStage > 0)
            {
                ClearPendingRegisteredSkill();
                if (State == AutoHuntState.Casting)
                {
                    State = AutoHuntState.Combat;
                }
                return;
            }

            CancelPendingRegisteredSkillTarget();
            if (State == AutoHuntState.Casting)
            {
                State = AutoHuntState.Combat;
            }

            _nextAction = Now + ActionIntervalMs;
            _lastReason = "등록 기술이 대상 커서를 열지 않아 대기 상태를 해제했습니다";
        }

        private void FailPendingRegisteredSkill(string reason)
        {
            AutoHuntActionPriority rule = Settings.ActionPriority.FirstOrDefault(item =>
                item != null && item.RuleId == _pendingRegisteredSkillRuleId);
            if (rule != null && !rule.RetryOnFailure)
            {
                SetActionCooldown(rule, 60000);
            }

            ClearPendingRegisteredSkill();
            if (State == AutoHuntState.Casting)
            {
                State = AutoHuntState.Combat;
            }

            _nextAction = Now + ActionIntervalMs;
            _lastReason = reason;
        }

        private void ClearPendingRegisteredSkill()
        {
            _pendingRegisteredSkillRuleId = null;
            _pendingRegisteredSkillTargetSerial = 0;
            _registeredSkillTargetStage = 0;
            _registeredSkillCursorDeadline = 0;
        }

        private bool TryUseDiscordance(Mobile target, AutoHuntActionPriority rule)
        {
            target = ResolveActionTarget(rule, TargetType.Harmful, target);
            if (!Settings.UseDiscordance || target == null)
            {
                return false;
            }

            if (rule.SkipIfEffectActive && !RequireFreshBardStatus(target.Serial))
            {
                return true;
            }

            if (rule.SkipIfEffectActive && _bardTargetStatuses.TryGetValue(target.Serial, out BardTargetStatus status) && status.DiscordanceActive)
            {
                return false;
            }

            int skill = FindSkill("Discordance", "불협화음");
            if (skill < 0)
            {
                return false;
            }

            return BeginBardSkill(AutoHuntBardAction.Discordance, "불협화음", skill, target.Serial, 0, TargetType.Neutral, rule);
        }

        private bool TryUsePeacemaking(Mobile target, AutoHuntActionPriority rule, bool area)
        {
            if (!Settings.UsePeacemaking || !IsPeaceDanger() || area && !Settings.UseAreaPeacemaking)
            {
                return false;
            }

            if (!area)
            {
                target = ResolveActionTarget(rule, TargetType.Harmful, target);
                if (target == null) return false;
            }

            if (!area && Settings.UseAreaPeacemaking && CountNearbyAttackers() >= Math.Max(Settings.PeaceAtIncomingMonsters, rule.MinimumTargets))
            {
                return false;
            }

            if (!area && rule.SkipIfEffectActive && !RequireFreshBardStatus(target.Serial))
            {
                return true;
            }

            if (!area && rule.SkipIfEffectActive && _bardTargetStatuses.TryGetValue(target.Serial, out BardTargetStatus status) && status.Pacified)
            {
                return false;
            }

            int skill = FindSkill("Peacemaking", "진정");
            if (skill < 0)
            {
                return false;
            }

            uint selected = area ? _world.Player.Serial : target.Serial;
            return BeginBardSkill(area ? AutoHuntBardAction.PeacemakingArea : AutoHuntBardAction.PeacemakingSingle,
                area ? "광역 진정" : "단일 대상 진정", skill, selected, 0, TargetType.Neutral, rule);
        }

        private bool TryUseProvocation(AutoHuntActionPriority rule)
        {
            if (!Settings.UseProvocation)
            {
                return false;
            }

            int skill = FindSkill("Provocation", "도발");
            if (skill < 0)
            {
                return false;
            }

            int bardRange = BardRange("Provocation", "도발");
            Mobile[] candidates = _world.Mobiles.Values.Where(IsAttackable)
                .Where(mobile => mobile.Distance <= bardRange)
                .OrderBy(mobile => mobile.Distance).Take(8).ToArray();
            if (candidates.Length < Math.Max(2, rule.MinimumTargets))
            {
                return false;
            }

            return BeginBardSkill(AutoHuntBardAction.ProvocationFirst, "도발 1단계", skill,
                candidates[0].Serial, candidates[1].Serial, TargetType.Neutral, rule);
        }

        private bool TryUseMastery(Mobile target, AutoHuntActionPriority rule)
        {
            int masterySpellId = rule.SpellID > 0 ? rule.SpellID : Settings.MasterySpellID;
            if (!Settings.UseMastery || masterySpellId < 701 || masterySpellId > 745 || IsPassiveMastery(masterySpellId))
            {
                return false;
            }

            SpellDefinition spell = SpellDefinition.FullIndexGetSpell(masterySpellId);
            if (spell == null || spell.ID != masterySpellId || _world.Player.Mana < spell.ManaCost || !HasMasterySpell(masterySpellId))
            {
                return false;
            }

            if (!RequireFreshMasteryStatus((uint)masterySpellId))
            {
                _lastReason = "서버에서 마스터리 습득·계열·효과 상태를 확인하고 있습니다";
                return true;
            }

            if (!_masteryStatuses.TryGetValue((uint)masterySpellId, out MasteryStatus masteryStatus) || masteryStatus.Passive || !masteryStatus.Ready)
            {
                _lastReason = "현재 활성 계열, 습득 상태 또는 기술 요구치를 충족하지 않아 마스터리를 건너뜁니다";
                SetActionCooldown(rule, 5000);
                return false;
            }

            if (rule.SkipIfEffectActive && masteryStatus.Active)
            {
                return false;
            }

            Mobile selectedTarget = spell.TargetType == TargetType.Neutral ? null : ResolveActionTarget(rule, spell.TargetType, target);
            if (spell.TargetType != TargetType.Neutral && selectedTarget == null)
            {
                return false;
            }

            uint serial = selectedTarget?.Serial ?? 0;
            _pendingBardAction = AutoHuntBardAction.Mastery;
            _pendingBardActionName = "마스터리: " + KoreanGameNames.Spell(spell.Name);
            _pendingBardTargetSerial = serial;
            _pendingBardTargetType = spell.TargetType;
            State = AutoHuntState.Casting;
            _action = _pendingBardActionName;
            _awaitingTargetCursor = spell.TargetType != TargetType.Neutral;
            if (_awaitingTargetCursor)
            {
                _expectedTargetType = spell.TargetType;
                _targetForCursor = serial;
                _cursorDeadline = Now + TargetTimeoutMs;
            }
            PerformAutomaticAction(() => GameActions.CastSpell(spell.ID));
            SetActionCooldown(rule);
            if (spell.TargetType == TargetType.Neutral)
            {
                string masteryName = _pendingBardActionName;
                ClearPendingBardAction();
                State = AutoHuntState.Combat;
                _nextAction = Now + ActionIntervalMs;
                _lastReason = masteryName + " 시전 요청을 서버에 전달했습니다";
            }
            return true;
        }

        private bool TryCommandPetsToAttack(Mobile target, AutoHuntActionPriority rule)
        {
            if (!Settings.UsePets)
            {
                return false;
            }

            target = ResolveActionTarget(rule, TargetType.Harmful, target);
            if (target == null) return false;

            foreach (KeyValuePair<AutoHuntPetSnapshot, Mobile> entry in GetSelectedPetMobiles())
            {
                AutoHuntPetSnapshot pet = entry.Key;
                if (entry.Value == null || entry.Value.IsDead || _retreatingPets.ContainsKey(pet.Serial))
                {
                    continue;
                }

                if (!_petAttackTargets.TryGetValue(pet.Serial, out uint commandedTarget) || commandedTarget != target.Serial)
                {
                    // Give the server time to acknowledge the previous order.
                    // Missing or rejected replies must not starve other actions.
                    if (_petAttackRetryAt.TryGetValue(pet.Serial, out long retryAt) && Now < retryAt)
                        continue;
                    _petAttackRetryAt[pet.Serial] = Now + 3000;
                    State = AutoHuntState.PetCommand;
                    _action = pet.Name + " 공격 명령";
                    if (SendAutomaticPetOrder(pet, AutoHuntPetOrder.Attack, target.Serial))
                        _pendingAutomaticPetAttacks[pet.Serial] = target.Serial;
                    else
                    {
                        _pendingAutomaticPetAttacks.Remove(pet.Serial);
                        _lastReason = pet.Name + " 공격 명령을 전송하지 못했습니다";
                    }
                    _nextAction = Now + ActionIntervalMs;
                    return true;
                }
            }

            return false;
        }

        private bool TryUseAttackSpell(Mobile target, AutoHuntActionPriority rule)
        {
            if (!Settings.UseMagery || Now < _nextAction)
            {
                return false;
            }

            int spellId = rule.SpellID > 0 ? rule.SpellID : Settings.SpellID;
            SpellDefinition spell = SpellDefinition.FullIndexGetSpell(spellId);
            if (spell == null || spell.ID != spellId)
            {
                _lastReason = "등록된 주문 번호가 올바르지 않습니다";
                return false;
            }
            if (_world.Player.Mana < spell.ManaCost)
            {
                _lastReason = "마나 부족: " + KoreanGameNames.Spell(spell.Name);
                return false;
            }
            // Registered attack spells use the native request. The server checks
            // learned spells, reagents and skill even when book data is not loaded.

            State = AutoHuntState.Casting;
            _action = "마법 시전: " + KoreanGameNames.Spell(spell.Name);
            if (spell.TargetType == TargetType.Neutral)
            {
                PerformAutomaticAction(() => GameActions.CastSpell(spell.ID));
                _nextAction = Now + ActionIntervalMs;
            }
            else
            {
                Mobile spellTarget = ResolveActionTarget(rule, spell.TargetType, target);
                if (spellTarget == null)
                {
                    _lastReason = "마법 대상 조건에 맞는 몬스터가 없습니다";
                    return false;
                }
                if (spell.TargetType == TargetType.Harmful)
                {
                    _pendingAttackSpellId = spell.ID;
                    _attackSpellCursorReceived = false;
                }
                BeginTargetedAction(spell.TargetType, spellTarget.Serial, () => GameActions.CastSpell(spell.ID));
                if (_pendingAttackSpellId != 0) _cursorDeadline = Now + 12000;
            }
            SetActionCooldown(rule);
            return true;
        }

        private bool TryUseWeaponAbility(Mobile target, AutoHuntActionPriority rule)
        {
            bool secondary = rule.Action == AutoHuntActionId.WeaponSecondaryAbility;
            Ability ability = secondary ? _world.Player.SecondaryAbility : _world.Player.PrimaryAbility;
            if ((!secondary && !Settings.UsePrimaryAbility) || !CanUseBasicAttack() || ability == Ability.Invalid ||
                ((byte)_world.Player.PrimaryAbility & 0x80) != 0 || ((byte)_world.Player.SecondaryAbility & 0x80) != 0 || Now < _nextAction)
            {
                return false;
            }

            _abilityTargetSerial = target.Serial;
            _action = secondary ? "보조 무기 특수 기술" : "무기 특수 기술";
            if (secondary)
            {
                PerformAutomaticAction(() => GameActions.UseSecondaryAbility(_world));
            }
            else
            {
                PerformAutomaticAction(() => GameActions.UsePrimaryAbility(_world));
            }
            _nextAction = Now + ActionIntervalMs;
            SetActionCooldown(rule);
            return true;
        }

        private bool BeginBardSkill(AutoHuntBardAction action, string label, int skillIndex, uint targetSerial, uint secondTargetSerial, TargetType targetType, AutoHuntActionPriority rule)
        {
            uint instrument = ResolveInstrumentSerial();
            if (instrument == 0 || !NetClient.Socket.IsConnected)
            {
                _lastReason = "사용할 악기를 찾지 못했습니다. 악기를 가방에 넣고 바드 설정을 확인하세요";
                return false;
            }

            _pendingBardAction = action;
            _pendingBardActionName = label;
            _pendingBardSkillIndex = skillIndex;
            _pendingBardTargetSerial = targetSerial;
            _provocationSecondTargetSerial = secondTargetSerial;
            _pendingBardTargetType = targetType;
            _instrumentFallbackTried = false;
            _pendingInstrumentSerial = instrument;
            _awaitingInstrumentSelection = true;
            _instrumentRequestDeadline = Now + 3000;
            State = AutoHuntState.Casting;
            _action = label + " / 악기 선택 확인";
            _lastReason = label + " 실행 조건을 서버에 요청했습니다";
            _awaitingSlayerInstrumentSelection = Settings.UseSlayerInstrumentByTarget
                && action != AutoHuntBardAction.PeacemakingArea && targetSerial != 0 && targetSerial != _world.Player.Serial;
            if (_awaitingSlayerInstrumentSelection)
            {
                NetClient.Socket.Send_AutoHuntSlayerInstrumentRequest(targetSerial, instrument, Settings.BackupInstrumentSerial);
            }
            else
            {
                NetClient.Socket.Send_AutoHuntInstrumentSelectRequest(instrument);
            }
            SetActionCooldown(rule);
            return true;
        }

        private bool TrySendBackupInstrument(uint excludedInstrumentSerial = 0)
        {
            if (_instrumentFallbackTried || !NetClient.Socket.IsConnected)
            {
                return false;
            }

            if (excludedInstrumentSerial == 0)
            {
                excludedInstrumentSerial = _pendingInstrumentSerial;
            }

            _instrumentFallbackTried = true;
            _awaitingSlayerInstrumentSelection = false;
            uint backup = Settings.BackupInstrumentSerial;
            if (backup == 0 || backup == excludedInstrumentSerial || !GetAvailableInstruments().Any(item => item.Serial == backup))
            {
                backup = GetAvailableInstruments().FirstOrDefault(item => item.Serial != excludedInstrumentSerial)?.Serial ?? 0;
            }

            if (backup == 0)
            {
                return false;
            }

            _pendingInstrumentSerial = backup;
            _awaitingInstrumentSelection = true;
            _instrumentRequestDeadline = Now + 3000;
            _action = _pendingBardActionName + " / 예비 악기 확인";
            NetClient.Socket.Send_AutoHuntInstrumentSelectRequest(backup);
            return true;
        }

        private uint ResolveInstrumentSerial()
        {
            List<Item> instruments = GetAvailableInstruments();
            if (instruments.Count == 0) return 0;
            if (Settings.InstrumentSerial != 0 && instruments.Any(item => item.Serial == Settings.InstrumentSerial)) return Settings.InstrumentSerial;
            if (Settings.BackupInstrumentSerial != 0 && instruments.Any(item => item.Serial == Settings.BackupInstrumentSerial)) return Settings.BackupInstrumentSerial;
            return instruments[0].Serial;
        }

        private List<Item> GetAvailableInstruments()
        {
            Item backpack = _world.Player?.FindItemByLayer(Layer.Backpack);
            if (backpack == null) return new List<Item>();
            return _world.Items.Values.Where(item => item != null && item.RootContainer == backpack.Serial && IsInstrumentGraphic(item.Graphic))
                .OrderBy(item => item.Name ?? string.Empty).ThenBy(item => item.Serial).ToList();
        }

        public void CycleInstrument(bool backup)
        {
            List<Item> items = GetAvailableInstruments();
            if (items.Count == 0)
            {
                _lastReason = "가방에서 악기를 찾지 못했습니다";
                return;
            }

            uint current = backup ? Settings.BackupInstrumentSerial : Settings.InstrumentSerial;
            int index = items.FindIndex(item => item.Serial == current);
            Item next = items[(index + 1 + items.Count) % items.Count];
            if (backup) Settings.BackupInstrumentSerial = next.Serial;
            else Settings.InstrumentSerial = next.Serial;
            _lastReason = (backup ? "예비 악기: " : "기본 악기: ") + (next.Name ?? next.Graphic.ToString("X4"));
        }

        public string GetInstrumentText(bool backup)
        {
            uint serial = backup ? Settings.BackupInstrumentSerial : Settings.InstrumentSerial;
            Item item = _world.Items.Get(serial);
            return item == null ? "자동 선택" : item.Name ?? item.Graphic.ToString("X4");
        }

        private static bool IsInstrumentGraphic(ushort graphic)
        {
            return graphic == 0x0E9C || graphic == 0x0E9D || graphic == 0x0E9E || graphic == 0x0E9F
                || graphic == 0x0EA0 || graphic == 0x0EA1 || graphic == 0x0EB1 || graphic == 0x0EB2
                || graphic == 0x0EB3 || graphic == 0x0EB4;
        }

        private bool HasMasterySpell(int spellId)
        {
            int index = spellId - 700;
            if (index < 1 || index > 45) return false;
            foreach (Item item in _world.Items.Values)
            {
                if (item.Graphic != 0x225A && item.Graphic != 0x225B) continue;
                SpellbookGump book = UIManager.GetGump<SpellbookGump>(item.Serial);
                if (book != null && book.HasSpell(spellId)) return true;
                for (LinkedObject node = item.Items; node != null; node = node.Next)
                {
                    if (node is Item mastery && mastery.Amount == index) return true;
                }
            }
            return false;
        }

        private static bool IsPassiveMastery(int spellId)
        {
            return SpellsMastery.SpellbookIndices[5].Any(bookIndex => SpellsMastery.GetSpell(bookIndex)?.ID == spellId);
        }

        private bool RequireFreshBardStatus(uint serial)
        {
            if (_bardTargetStatuses.TryGetValue(serial, out BardTargetStatus status) && Now - status.UpdatedAt <= 2500)
            {
                return true;
            }

            if (NetClient.Socket.IsConnected)
            {
                QueueBardStatus(serial, false);
                RefreshPacifiedTargets();
                _action = "서버 바드 효과 확인";
                _nextAction = Now + 300;
            }
            return false;
        }

        private bool RequireFreshMasteryStatus(uint spellID)
        {
            if (_masteryStatuses.TryGetValue(spellID, out MasteryStatus status) && Now - status.UpdatedAt <= 3000)
            {
                return true;
            }

            if (_pendingMasteryStatusSpellID != 0 && Now >= _masteryStatusDeadline)
            {
                _pendingMasteryStatusSpellID = 0;
                _masteryStatusDeadline = 0;
            }

            if (_pendingMasteryStatusSpellID == spellID)
            {
                return false;
            }

            if (NetClient.Socket.IsConnected && Now >= _nextMasteryStatusRequest)
            {
                _pendingMasteryStatusSpellID = spellID;
                _masteryStatusDeadline = Now + 2500;
                _nextMasteryStatusRequest = Now + 750;
                NetClient.Socket.Send_AutoHuntMasteryStatusRequest(spellID);
            }

            return false;
        }

        public void CycleMasterySpell()
        {
            int candidate = Settings.MasterySpellID;
            for (int i = 0; i < 45; i++)
            {
                candidate = candidate >= 745 ? 701 : candidate + 1;
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(candidate);
                if (spell != null && spell.ID == candidate && !IsPassiveMastery(candidate)
                    && (spell.TargetType == TargetType.Harmful || spell.TargetType == TargetType.Beneficial || spell.TargetType == TargetType.Neutral)
                    && HasMasterySpell(candidate))
                {
                    Settings.MasterySpellID = candidate;
                    _lastReason = "선택 마스터리: " + KoreanGameNames.Spell(spell.Name);
                    return;
                }
            }

            _lastReason = "가방에서 배운 마스터리를 찾지 못했습니다";
        }

        public bool CanSelectSpell(int spellId)
        {
            SpellDefinition spell = SpellDefinition.FullIndexGetSpell(spellId);
            return spell != null && spell.ID == spellId && HasKnownSpell(spellId);
        }

        public void CycleActionSpell(int index)
        {
            if (index < 0 || index >= Settings.ActionPriority.Count) return;
            AutoHuntActionPriority rule = Settings.ActionPriority[index];
            if (rule.Action == AutoHuntActionId.Mastery)
            {
                CycleMasterySpell();
                rule.SpellID = Settings.MasterySpellID;
                return;
            }

            if (rule.Action != AutoHuntActionId.AttackSpell) return;
            int candidate = rule.SpellID > 0 ? rule.SpellID : Settings.SpellID;
            for (int i = 0; i < 799; i++)
            {
                candidate = candidate >= 799 ? 1 : candidate + 1;
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(candidate);
                if (spell != null && spell.ID == candidate && HasKnownSpell(candidate))
                {
                    rule.SpellID = candidate;
                    rule.TargetSelection = spell.TargetType == TargetType.Beneficial
                        ? AutoHuntTargetSelection.Player
                        : AutoHuntTargetSelection.CurrentTarget;
                    _lastReason = "우선순위 주문: " + KoreanGameNames.Spell(spell.Name);
                    return;
                }
            }

            _lastReason = "가방에 선택할 수 있는 주문이 없습니다";
        }

        public void CycleActionTarget(int index)
        {
            if (index < 0 || index >= Settings.ActionPriority.Count) return;
            AutoHuntActionPriority rule = Settings.ActionPriority[index];
            AutoHuntTargetSelection[] choices;
            if (rule.Action == AutoHuntActionId.AttackSpell || rule.Action == AutoHuntActionId.Mastery)
            {
                int spellID = rule.SpellID > 0 ? rule.SpellID
                    : rule.Action == AutoHuntActionId.Mastery ? Settings.MasterySpellID : Settings.SpellID;
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(spellID);
                if (spell == null || spell.TargetType == TargetType.Neutral) return;
                choices = spell.TargetType == TargetType.Beneficial
                    ? new[] { AutoHuntTargetSelection.Player, AutoHuntTargetSelection.SelectedPet, AutoHuntTargetSelection.LowestHealthPet, AutoHuntTargetSelection.PoisonedPet }
                    : new[] { AutoHuntTargetSelection.CurrentTarget, AutoHuntTargetSelection.IncomingAttacker, AutoHuntTargetSelection.NearbyAttackable };
            }
            else if (rule.Action == AutoHuntActionId.Meditation || rule.Action == AutoHuntActionId.PeacemakingArea)
            {
                choices = new[] { AutoHuntTargetSelection.Player };
            }
            else if (rule.Action == AutoHuntActionId.RegisteredSkill)
            {
                choices = new[]
                {
                    AutoHuntTargetSelection.CurrentTarget,
                    AutoHuntTargetSelection.Player,
                    AutoHuntTargetSelection.SelectedPet,
                    AutoHuntTargetSelection.LowestHealthPet,
                    AutoHuntTargetSelection.PoisonedPet,
                    AutoHuntTargetSelection.IncomingAttacker,
                    AutoHuntTargetSelection.NearbyAttackable
                };
            }
            else if (rule.Action == AutoHuntActionId.PetAttack || rule.Action == AutoHuntActionId.Discordance
                || rule.Action == AutoHuntActionId.PeacemakingSingle || rule.Action == AutoHuntActionId.Provocation)
            {
                choices = new[] { AutoHuntTargetSelection.CurrentTarget, AutoHuntTargetSelection.IncomingAttacker, AutoHuntTargetSelection.NearbyAttackable };
            }
            else
            {
                return;
            }

            int current = Array.IndexOf(choices, rule.TargetSelection);
            rule.TargetSelection = choices[(current + 1 + choices.Length) % choices.Length];
            _lastReason = "행동 대상: " + GetActionTargetText(rule);
        }

        public bool CanCycleActionTarget(int index)
        {
            if (index < 0 || index >= Settings.ActionPriority.Count) return false;
            AutoHuntActionPriority rule = Settings.ActionPriority[index];
            if (rule.Action == AutoHuntActionId.AttackSpell || rule.Action == AutoHuntActionId.Mastery)
            {
                int spellID = rule.SpellID > 0 ? rule.SpellID
                    : rule.Action == AutoHuntActionId.Mastery ? Settings.MasterySpellID : Settings.SpellID;
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(spellID);
                return spell != null && spell.TargetType != TargetType.Neutral;
            }

            return rule.Action == AutoHuntActionId.RegisteredSkill || rule.Action == AutoHuntActionId.PetAttack
                || rule.Action == AutoHuntActionId.Discordance || rule.Action == AutoHuntActionId.PeacemakingSingle
                || rule.Action == AutoHuntActionId.Provocation;
        }

        public bool CanCycleActionSpell(int index)
        {
            return index >= 0 && index < Settings.ActionPriority.Count
                && (Settings.ActionPriority[index].Action == AutoHuntActionId.AttackSpell || Settings.ActionPriority[index].Action == AutoHuntActionId.Mastery);
        }

        private static bool HasUnsupportedAutomaticTargetMode(int skillIndex)
        {
            // Ultima Online skill indices: item, land, corpse, or multi-stage targets
            // cannot be represented by the mobile-only automatic target selector.
            switch (skillIndex)
            {
                case 3:  // Item Identification
                case 4:  // Arms Lore
                case 18: // Fishing
                case 19: // Forensic Evaluation
                case 20: // Herding (mobile, then ground)
                case 24: // Lockpicking
                case 28: // Snooping
                case 30: // Poisoning
                case 33: // Stealing
                case 44: // Lumberjacking
                case 45: // Mining
                case 48: // Remove Trap
                    return true;
                default:
                    return false;
            }
        }

        public bool CanRegisterSkill(int skillIndex)
        {
            if (_world.Player == null || skillIndex < 0 || HasUnsupportedAutomaticTargetMode(skillIndex))
            {
                return false;
            }

            Skill skill = _world.Player?.Skills?.FirstOrDefault(item => item != null && item.Index == skillIndex);
            if (skill == null || !skill.IsClickable || skill.BaseFixed <= 0)
            {
                return false;
            }

            int provocation = FindSkill("Provocation", "도발");
            if (skillIndex == provocation)
            {
                return false;
            }

            Settings.EnsureActionPriority();
            bool discordanceManaged = Settings.UseDiscordance
                && skillIndex == FindSkill("Discordance", "불협화음")
                && Settings.ActionPriority.Any(item => item != null && item.Enabled && item.Action == AutoHuntActionId.Discordance);
            bool peacemakingManaged = Settings.UsePeacemaking
                && skillIndex == FindSkill("Peacemaking", "진정")
                && Settings.ActionPriority.Any(item => item != null && item.Enabled
                    && (item.Action == AutoHuntActionId.PeacemakingSingle || item.Action == AutoHuntActionId.PeacemakingArea));
            return !discordanceManaged && !peacemakingManaged;
        }

        public bool CanCycleActionSkill(int index)
        {
            return index >= 0 && index < Settings.ActionPriority.Count
                && Settings.ActionPriority[index].Action == AutoHuntActionId.RegisteredSkill;
        }

        public string GetActionSkillText(AutoHuntActionPriority rule)
        {
            if (rule == null || rule.Action != AutoHuntActionId.RegisteredSkill)
            {
                return "선택 불필요";
            }

            Skill skill = _world.Player?.Skills.FirstOrDefault(item => item.Index == rule.SkillIndex);
            if (skill == null || !skill.IsClickable)
            {
                return "기술 다시 선택";
            }

            return KoreanGameNames.Skill(skill.Name) + " (" + skill.Base.ToString("0.0") + ")";
        }

        public string GetActionTargetText(AutoHuntActionPriority rule)
        {
            if (rule == null) return "없음";
            switch (rule.TargetSelection)
            {
                case AutoHuntTargetSelection.Player: return "본체";
                case AutoHuntTargetSelection.SelectedPet: return "선택 펫";
                case AutoHuntTargetSelection.LowestHealthPet: return "체력 낮은 펫";
                case AutoHuntTargetSelection.PoisonedPet: return "중독된 펫";
                case AutoHuntTargetSelection.IncomingAttacker: return "본체·펫 공격자";
                case AutoHuntTargetSelection.NearbyAttackable: return "주변 공격 가능 대상";
                default: return "현재 대상";
            }
        }

        public string GetActionSpellText(AutoHuntActionPriority rule)
        {
            if (rule == null || (rule.Action != AutoHuntActionId.AttackSpell && rule.Action != AutoHuntActionId.Mastery)) return "선택 불필요";
            int spellID = rule.SpellID > 0 ? rule.SpellID
                : rule.Action == AutoHuntActionId.Mastery ? Settings.MasterySpellID : Settings.SpellID;
            SpellDefinition spell = SpellDefinition.FullIndexGetSpell(spellID);
            return spell == null || spell.ID != spellID ? "없음" : KoreanGameNames.Spell(spell.Name);
        }

        public string GetMasteryText()
        {
            SpellDefinition spell = SpellDefinition.FullIndexGetSpell(Settings.MasterySpellID);
            return spell == null || spell.ID != Settings.MasterySpellID ? "선택 없음" : KoreanGameNames.Spell(spell.Name);
        }

        private int BardRange(string english, string korean)
        {
            Skill skill = _world.Player?.Skills?.FirstOrDefault(item => item != null && (item.Name == english || item.Name == korean || KoreanGameNames.Skill(item.Name) == korean));
            return skill == null ? 10 : 8 + (int)(skill.Value / 15);
        }

        private bool IsPeaceDanger()
        {
            if (Percent(_world.Player.Hits, _world.Player.HitsMax) <= Settings.PeaceAtPlayerHealthPercent)
            {
                return true;
            }

            if (GetSelectedPetMobiles().Any(pair => pair.Value != null && !pair.Value.IsDead && Percent(pair.Value.Hits, pair.Value.HitsMax) <= Settings.PeaceAtPetHealthPercent))
            {
                return true;
            }

            return CountNearbyAttackers() >= Settings.PeaceAtIncomingMonsters;
        }

        private int CountNearbyAttackers()
        {
            return _world.Mobiles.Values.Count(mobile => IsAttackable(mobile) && mobile.Distance <= 8);
        }

        private bool PassesActionConditions(AutoHuntActionPriority rule)
        {
            if (rule.Action != AutoHuntActionId.Meditation && rule.MinimumMana > 0 && Percent(_world.Player.Mana, _world.Player.ManaMax) < rule.MinimumMana)
            {
                return false;
            }
            if (rule.Action == AutoHuntActionId.Meditation)
            {
                return Settings.ManaRestAtPercent > 0 && Percent(_world.Player.Mana, _world.Player.ManaMax) <= Settings.ManaRestAtPercent;
            }
            if (rule.MinimumTargets > 1 && CountNearbyAttackers() < rule.MinimumTargets)
            {
                return false;
            }
            return rule.HealthAtOrBelow <= 0 || Percent(_world.Player.Hits, _world.Player.HitsMax) <= rule.HealthAtOrBelow;
        }

        private sealed class BardTargetStatus
        {
            public BardTargetStatus(bool discordanceActive, bool pacified, long updatedAt)
            {
                DiscordanceActive = discordanceActive;
                Pacified = pacified;
                UpdatedAt = updatedAt;
            }

            public bool DiscordanceActive { get; }
            public bool Pacified { get; }
            public long UpdatedAt { get; }
        }

        private sealed class MasteryStatus
        {
            public MasteryStatus(bool ready, bool active, bool passive, long updatedAt)
            {
                Ready = ready;
                Active = active;
                Passive = passive;
                UpdatedAt = updatedAt;
            }

            public bool Ready { get; }
            public bool Active { get; }
            public bool Passive { get; }
            public long UpdatedAt { get; }
        }

        private string GetActionCooldownKey(AutoHuntActionPriority rule)
        {
            if (rule == null) return string.Empty;
            if (rule.Action == AutoHuntActionId.AttackSpell || rule.Action == AutoHuntActionId.Mastery)
            {
                int spellId = rule.SpellID > 0 ? rule.SpellID
                    : rule.Action == AutoHuntActionId.Mastery ? Settings.MasterySpellID : Settings.SpellID;
                return rule.Action + ":spell:" + spellId;
            }

            if (rule.Action == AutoHuntActionId.RegisteredSkill)
            {
                return rule.Action + ":skill:" + rule.SkillIndex;
            }

            return rule.Action + ":rule:" + rule.RuleId;
        }

        private long GetActionCooldown(AutoHuntActionPriority rule)
        {
            return _actionCooldowns.TryGetValue(GetActionCooldownKey(rule), out long until) ? until : 0;
        }

        private void SetActionCooldown(AutoHuntActionPriority rule, int? milliseconds = null)
        {
            if (rule != null) _actionCooldowns[GetActionCooldownKey(rule)] = Now + (milliseconds ?? rule.CooldownMilliseconds);
        }

        public void ReceiveCliloc(uint sourceSerial, int cliloc)
        {
            // Native spell failures must release a pending cast even when sent as a system message.
            if (IsRunning && _pendingAttackSpellId != 0 && _awaitingTargetCursor &&
                (sourceSerial == _world.Player?.Serial || sourceSerial == 0 || sourceSerial == uint.MaxValue) &&
                (cliloc == 502632 || cliloc == 500641 || cliloc == 502644 || cliloc == 500015 || cliloc == 502642 || cliloc == 502643))
            {
                // Do not cancel an already-issued cursor on an already-casting response.
                if (_world.TargetManager.IsTargeting || cliloc == 502642) return;
                ClearPendingTarget();
                State = AutoHuntState.Combat;
                _nextAction = Now + 1500;
                _lastReason = cliloc == 500015 ? "주문이 주문책에 없습니다" : "마법 시전 실패 - 다음 시도 대기";
                return;
            }
            if ((sourceSerial != _world.Player?.Serial && sourceSerial != 0 && sourceSerial != uint.MaxValue) || _pendingBardAction == AutoHuntBardAction.None
                || State == AutoHuntState.Paused || State == AutoHuntState.Stopped)
            {
                return;
            }

            bool success = false;
            bool failure = false;
            switch (_pendingBardAction)
            {
                case AutoHuntBardAction.Discordance:
                    success = cliloc == 1049539 || cliloc == 1049537;
                    failure = cliloc == 1049540 || cliloc == 500612 || cliloc == 1049535;
                    if (success && _bardTargetStatuses.TryGetValue(_pendingBardTargetSerial, out BardTargetStatus discord))
                        _bardTargetStatuses[_pendingBardTargetSerial] = new BardTargetStatus(true, discord.Pacified, Now);
                    break;
                case AutoHuntBardAction.PeacemakingSingle:
                    success = cliloc == 1049532;
                    failure = cliloc == 1049531 || cliloc == 1049526 || cliloc == 1049527 || cliloc == 1049528 || cliloc == 500612;
                    break;
                case AutoHuntBardAction.PeacemakingArea:
                    success = cliloc == 500615;
                    failure = cliloc == 500613 || cliloc == 1049648 || cliloc == 500612;
                    break;
                case AutoHuntBardAction.ProvocationSecond:
                case AutoHuntBardAction.ProvocationResult:
                    success = cliloc == 501602;
                    failure = cliloc == 501599 || cliloc == 1049446 || cliloc == 501589 || cliloc == 501593 || cliloc == 500612;
                    break;
                case AutoHuntBardAction.ProvocationFirst:
                    failure = cliloc == 1049446 || cliloc == 501589 || cliloc == 500612;
                    break;
                case AutoHuntBardAction.Mastery:
                    failure = cliloc == 1115709 || cliloc == 1115664 || cliloc == 1060174 || cliloc == 502632;
                    break;
            }

            if (!success && !failure) return;
            string label = _pendingBardActionName;
            AutoHuntActionId actionId = _pendingBardAction == AutoHuntBardAction.Discordance ? AutoHuntActionId.Discordance
                : _pendingBardAction == AutoHuntBardAction.PeacemakingArea ? AutoHuntActionId.PeacemakingArea
                : _pendingBardAction == AutoHuntBardAction.PeacemakingSingle ? AutoHuntActionId.PeacemakingSingle
                : _pendingBardAction == AutoHuntBardAction.ProvocationFirst || _pendingBardAction == AutoHuntBardAction.ProvocationSecond || _pendingBardAction == AutoHuntBardAction.ProvocationResult ? AutoHuntActionId.Provocation
                : AutoHuntActionId.Mastery;
            AutoHuntActionPriority actionRule = Settings.ActionPriority.FirstOrDefault(rule => rule != null && rule.Action == actionId);
            if (failure && actionRule != null && !actionRule.RetryOnFailure)
            {
                SetActionCooldown(actionRule, 60000);
            }
            if (success && _pendingBardAction == AutoHuntBardAction.PeacemakingSingle
                && _bardTargetStatuses.TryGetValue(_pendingBardTargetSerial, out BardTargetStatus peace))
            {
                _bardTargetStatuses[_pendingBardTargetSerial] = new BardTargetStatus(peace.DiscordanceActive, true, Now);
            }
            else if (success && _pendingBardAction == AutoHuntBardAction.PeacemakingArea)
            {
                foreach (Mobile nearby in _world.Mobiles.Values.Where(IsAttackable).Where(mobile => mobile.Distance <= BardRange("Peacemaking", "진정")))
                {
                    QueueBardStatus(nearby.Serial, true);
                }
            }
            ClearPendingBardAction();
            if (_awaitingTargetCursor && !_world.TargetManager.IsTargeting) ClearPendingTarget();
            _awaitingBardResult = false;
            State = AutoHuntState.Combat;
            _lastReason = success ? label + " 서버 성공 응답" : label + " 서버 실패 응답";
            _action = success ? label + " 성공 확인" : label + " 실패 확인";
            _nextAction = Now + ActionIntervalMs;
        }

        private void ClearPendingBardAction()
        {
            _pendingBardAction = AutoHuntBardAction.None;
            _pendingBardActionName = null;
            _pendingBardSkillIndex = -1;
            _pendingBardTargetSerial = 0;
            _provocationSecondTargetSerial = 0;
            _pendingBardTargetType = TargetType.Neutral;
            _awaitingInstrumentSelection = false;
            _awaitingSlayerInstrumentSelection = false;
            _awaitingBardResult = false;
            _instrumentFallbackTried = false;
            _pendingInstrumentSerial = 0;
        }

        private void ClearPendingBardStatus()
        {
            _bardStatusQueue.Clear();
            _queuedBardStatusSerials.Clear();
            _pacificationStatusPending.Clear();
            _pendingBardStatusSerial = 0;
            _bardStatusDeadline = 0;
        }

        private bool TryCompleteAttackSpellTarget()
        {
            if (!_attackSpellCursorReceived || !IsRunning || _pendingAttackSpellId == 0 ||
                !_awaitingTargetCursor || !_world.TargetManager.IsTargeting ||
                _world.TargetManager.TargetingType != TargetType.Harmful ||
                _world.TargetManager.TargetingState != CursorTarget.Object) return false;

            uint serial = _targetForCursor;
            // Never replace a selected monster with a player or an unrelated entity.
            if (!CanUseCursorTarget(serial, TargetType.Harmful))
            {
                // The owned cursor is already here; a lost/invalid monster must
                // not keep hunting blocked until the full casting timeout.
                CancelPendingAutomaticTarget();
                ClearPendingTarget();
                State = AutoHuntState.Searching;
                _nextAction = Now + ActionIntervalMs;
                _lastReason = "공격 마법 대상이 사라져 다시 탐색합니다";
                return true;
            }

            PerformAutomaticAction(() => _world.TargetManager.Target(serial));
            // Do not mark the spell as targeted until the local cursor was consumed.
            if (_world.TargetManager.IsTargeting) return false;
            ClearPendingTarget();
            State = AutoHuntState.Combat;
            _action = "공격 마법 자동 대상 지정 완료";
            _lastReason = "선택한 몬스터에게 대상 요청을 보냈습니다";
            _nextAction = Now + 2500;
            return true;
        }

        private void BeginTargetedAction(TargetType type, uint serial, Action action)
        {
            _world.Player.Pathfinder.StopAutoWalk();
            _targetForCursor = serial;
            _expectedTargetType = type;
            _awaitingTargetCursor = true;
            _cursorDeadline = Now + TargetTimeoutMs;
            PerformAutomaticAction(action);
            _nextAction = Now + 2500;
        }

        private void UpdateLoot()
        {
            long now = Now;
            ProcessPendingToolResult(now);
            if (_awaitingToolResult)
            {
                return;
            }

            foreach (uint serial in _killedTargets.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
            {
                _killedTargets.Remove(serial);
                _deathCorpseSerials.Remove(serial);
            }
            foreach (uint serial in _deathCorpseSerials.Keys.Where(serial => !_killedTargets.ContainsKey(serial)).ToArray())
                _deathCorpseSerials.Remove(serial);

            ProcessPendingLoot(now);
            if (_pendingLoot.Count != 0)
            {
                Mobile threat = GetCurrentTarget();
                State = threat != null && !threat.IsDead || CountNearbyAttackers() > 0
                    ? AutoHuntState.Combat : AutoHuntState.Looting;
                _action = "전리품 이동 결과 대기";
                return;
            }
            if (!IsLootEnabled())
            {
                if (State == AutoHuntState.Looting)
                {
                    State = AutoHuntState.Searching;
                }
                return;
            }

            if (IsLootLimitReached())
            {
                if (State == AutoHuntState.Looting)
                {
                    State = AutoHuntState.Searching;
                }
                _lastReason = "가방 무게 또는 아이템 수 제한에 도달했습니다";
                return;
            }

            // Combat and healing have priority. Only resume corpse work when nearby
            // attackable creatures are gone; server loot-right checks still apply.
            Mobile activeTarget = GetCurrentTarget();
            if (activeTarget != null && !activeTarget.IsDead || CountNearbyAttackers() > 0)
            {
                if (State == AutoHuntState.Looting && _pendingLoot.Count == 0)
                {
                    State = AutoHuntState.Combat;
                }
                return;
            }

            // AOS requires raw hides to be in the player backpack before cutting.
            if (Settings.CutHidesWithShears && now >= _nextAction && FindScissors() != null)
            {
                Item raw = EnumerateContainerItems(_world.Player.FindItemByLayer(Layer.Backpack))
                    .FirstOrDefault(item => IsRawHides(item.Graphic) && !_scissoredHides.Contains(item.Serial));
                if (raw != null)
                {
                    BeginToolTarget(AutoHuntToolAction.CutHides, raw.Serial, 0, "가방 원피 가공");
                    return;
                }
            }

            if (_killedTargets.Count == 0)
            {
                if (State == AutoHuntState.Looting) State = AutoHuntState.Searching;
                return;
            }
            if (now < _nextAction) return;

            foreach (uint killedSerial in _killedTargets.Keys.ToArray())
            {
                Item corpse = GetTrackedCorpse(killedSerial);
                if (corpse == null || !corpse.IsCorpse)
                {
                    continue;
                }

                if (corpse.Distance > 2)
                {
                    if (!Settings.MoveToTarget || Distance(corpse.X, corpse.Y, Settings.CenterX, Settings.CenterY) > Settings.Radius)
                    {
                        _killedTargets.Remove(killedSerial);
                        continue;
                    }

                    if (now >= _nextPathAttempt)
                    {
                        _nextPathAttempt = now + 1500;
                        int failures = _corpseMoveFailures.TryGetValue(corpse.Serial, out int previous) ? previous : 0;
                        if (!_corpseLastDistance.TryGetValue(corpse.Serial, out int lastDistance) || corpse.Distance < lastDistance)
                            failures = 0;
                        else
                            failures++;
                        _corpseLastDistance[corpse.Serial] = corpse.Distance;
                        _corpseMoveFailures[corpse.Serial] = failures;
                        if (failures >= 5)
                        {
                            _killedTargets.Remove(killedSerial);
                            _lastReason = "시체 접근 진전이 없어 반복 이동을 중단했습니다";
                            continue;
                        }
                        if (!_world.Player.Pathfinder.WalkTo(corpse.X, corpse.Y, corpse.Z, 1))
                        {
                            _killedTargets.Remove(killedSerial);
                            State = AutoHuntState.Searching;
                            _lastReason = "시체까지 이동할 경로가 없습니다";
                            return;
                        }
                    }
                    State = AutoHuntState.Looting;
                    _action = "시체로 이동";
                    return;
                }

                _corpseMoveFailures.Remove(corpse.Serial);
                _corpseLastDistance.Remove(corpse.Serial);

                if (!corpse.Opened)
                {
                    if (_openedCorpseSerial == corpse.Serial && now < _corpseOpenDeadline)
                    {
                        State = AutoHuntState.Looting;
                        _action = "시체 열기 서버 응답 대기";
                        return;
                    }

                    if (_openedCorpseSerial == corpse.Serial && _corpseOpenAttempts >= 2)
                    {
                        _lastReason = "시체 열기 응답이 없어 다음 시체로 이동합니다";
                        _killedTargets.Remove(killedSerial);
                        continue;
                    }

                    if (_openedCorpseSerial != corpse.Serial)
                    {
                        _corpseOpenAttempts = 0;
                    }
                    _openedCorpseSerial = corpse.Serial;
                    _corpseOpenAttempts++;
                    _corpseOpenDeadline = now + 3000;
                    _world.Player.AutoOpenedCorpses.Add(corpse.Serial);
                    State = AutoHuntState.Looting;
                    _action = "시체 열기 요청";
                    PerformAutomaticAction(() => GameActions.DoubleClick(_world, corpse.Serial));
                    _nextAction = now + ActionIntervalMs;
                    return;
                }

                _openedCorpseSerial = corpse.Serial;
                _corpseOpenAttempts = 0;

                if (Settings.CarveCorpses && !_carvedCorpses.Contains(corpse.Serial))
                {
                    Item knife = FindCarvingTool();
                    if (knife != null)
                    {
                        BeginToolTarget(AutoHuntToolAction.CarveCorpse, corpse.Serial, corpse.Serial, "시체 채집");
                        return;
                    }
                    _lastReason = "시체 채집용 칼이 가방에 없습니다";
                }

                Item loot = GetDirectContents(corpse).FirstOrDefault(item => item.IsLootable
                    && !_lootRequests.Contains(item.Serial) && !_failedLoot.Contains(item.Serial)
                    && ShouldLootItem(item));
                if (loot != null)
                {
                    int attempts = _lootAttemptCounts.TryGetValue(loot.Serial, out int count) ? count + 1 : 1;
                    _lootAttemptCounts[loot.Serial] = attempts;
                    _lootRequests.Add(loot.Serial);
                    Item backpack = _world.Player.FindItemByLayer(Layer.Backpack);
                    uint bagAmountBefore = GetContainerItemAmount(backpack, loot.Graphic, loot.Hue);
                    _pendingLoot[loot.Serial] = new LootPending(corpse.Serial, now, attempts, loot.Graphic, loot.Hue, loot.Amount, bagAmountBefore);
                    State = AutoHuntState.Looting;
                    _action = loot.Graphic == 0x0EED ? "골드 획득 요청" : "전리품 획득 요청";
                    PerformAutomaticAction(() => GameActions.GrabItem(_world, loot.Serial, loot.Amount, backpack.Serial));
                    _nextAction = now + ActionIntervalMs;
                    return;
                }
                if (!GetDirectContents(corpse).Any(item => _nextPropertyRequest.ContainsKey(item.Serial) && !_failedLoot.Contains(item.Serial)
                    && !_world.OPL.TryGetRaw(item.Serial, out _)))
                {
                    foreach (Item remaining in GetDirectContents(corpse))
                    {
                        _failedLoot.Remove(remaining.Serial);
                        _nextPropertyRequest.Remove(remaining.Serial);
                        _propertyRequestAttempts.Remove(remaining.Serial);
                    }
                    _killedTargets.Remove(killedSerial);
                }
            }

            if (State == AutoHuntState.Looting)
            {
                State = AutoHuntState.Searching;
            }
        }

        private bool IsLootEnabled()
        {
            return Settings.LootGold || Settings.LootAllEquipment || Settings.LootImbuingMaterials
                || Settings.CarveCorpses || Settings.CutHidesWithShears
                || Settings.AlwaysLootGraphics != null && Settings.AlwaysLootGraphics.Count > 0
                || Settings.LootCategories != null && Settings.LootCategories.Count > 0
                || Settings.MinimumAttributes != null && Settings.MinimumAttributes.Any(rule => rule != null && rule.Minimum > 0)
                || Settings.MinimumMagicPropertyCount > 0;
        }

        private bool IsLootLimitReached()
        {
            if (_world.Player.WeightMax > 0
                && _world.Player.Weight * 100 >= _world.Player.WeightMax * Settings.MaximumLootWeightPercent)
            {
                return true;
            }

            Item backpack = _world.Player.FindItemByLayer(Layer.Backpack);
            return backpack != null && CountContainedItems(backpack) >= Settings.MaximumLootItemCount;
        }

        private static int CountContainedItems(Item container)
        {
            int count = 0;
            foreach (Item item in EnumerateContainerItems(container))
            {
                if (++count >= 1000) break;
            }
            return count;
        }

        private static IEnumerable<Item> GetDirectContents(Item container)
        {
            if (container == null) yield break;

            for (LinkedObject node = container.Items; node != null; node = node.Next)
            {
                if (node is Item item)
                {
                    yield return item;
                }
            }
        }

        private static IEnumerable<Item> EnumerateContainerItems(Item container)
        {
            if (container == null) yield break;

            Stack<Item> pending = new Stack<Item>();
            pending.Push(container);
            while (pending.Count > 0)
            {
                Item current = pending.Pop();
                foreach (Item item in GetDirectContents(current))
                {
                    yield return item;
                    if (item.Items != null)
                    {
                        pending.Push(item);
                    }
                }
            }
        }

        private static uint GetContainerItemAmount(Item container, ushort graphic, ushort hue)
        {
            uint amount = 0;
            foreach (Item item in EnumerateContainerItems(container))
            {
                if (item.Graphic == graphic && item.Hue == hue)
                {
                    amount += Math.Max((ushort)1, item.Amount);
                }
            }

            return amount;
        }

        private void ProcessPendingLoot(long now)
        {
            foreach (KeyValuePair<uint, LootPending> entry in _pendingLoot.ToArray())
            {
                if (entry.Value.Denied)
                {
                    _pendingLoot.Remove(entry.Key);
                    _failedLoot.Add(entry.Key);
                    _lootRequests.Remove(entry.Key);
                    _lootAttemptCounts.Remove(entry.Key);
                    _lastReason = "서버가 전리품 이동을 거부했습니다";
                    continue;
                }
                Item item = _world.Items.Get(entry.Key);
                Item backpack = _world.Player.FindItemByLayer(Layer.Backpack);
                uint bagAmountAfter = GetContainerItemAmount(backpack, entry.Value.Graphic, entry.Value.Hue);
                uint amountDelta = bagAmountAfter > entry.Value.BagAmountBefore ? bagAmountAfter - entry.Value.BagAmountBefore : 0;
                uint movedAmount = Math.Min((uint)Math.Max((ushort)1, entry.Value.Amount), amountDelta);
                bool itemIsInBackpack = item != null && item.RootContainer == _world.Player.Serial && item.Container != entry.Value.CorpseSerial;
                bool itemStackMerged = item == null && movedAmount > 0;
                if (entry.Value.DropAccepted && movedAmount > 0 && (itemIsInBackpack || itemStackMerged))
                {
                    _itemsCollected++;
                    if (IsLeatherGraphic(entry.Value.Graphic) || IsRawHides(entry.Value.Graphic)) _leatherCollected += movedAmount;
                    if (IsImbuingMaterialGraphic(entry.Value.Graphic)) _imbuingMaterialsCollected += movedAmount;
                    if (entry.Value.Graphic == 0x0EED) _goldCollected += movedAmount;
                    string name = item != null && _world.OPL.TryGetNameAndData(item.Serial, out string itemName, out _) && !string.IsNullOrWhiteSpace(itemName)
                        ? itemName : "아이템 0x" + entry.Value.Graphic.ToString("X4");
                    _lootHistory.Insert(0, name + (movedAmount > 1 ? " x" + movedAmount : string.Empty));
                    if (_lootHistory.Count > 20) _lootHistory.RemoveAt(_lootHistory.Count - 1);
                    _pendingLoot.Remove(entry.Key);
                    _lootRequests.Remove(entry.Key);
                    _lootAttemptCounts.Remove(entry.Key);
                    _nextPropertyRequest.Remove(entry.Key);
                    _propertyRequestAttempts.Remove(entry.Key);
                    _lastReason = "서버가 아이템 이동을 확인했습니다";
                    continue;
                }

                if (now - entry.Value.RequestedAt < 4000) continue;
                _pendingLoot.Remove(entry.Key);
                if (entry.Value.Attempts >= 2 || item == null || item.Container != entry.Value.CorpseSerial)
                {
                    _failedLoot.Add(entry.Key);
                    _lootRequests.Remove(entry.Key);
                    _lootAttemptCounts.Remove(entry.Key);
                    _lastReason = "전리품 이동이 확인되지 않아 해당 아이템을 건너뜁니다";
                }
                else
                {
                    _lootRequests.Remove(entry.Key);
                    _lastReason = "전리품 응답이 없어 한 번 더 요청합니다";
                }
            }
        }

        public void OnAutoLootDropAccepted(uint serial)
        {
            if (_pendingLoot.TryGetValue(serial, out LootPending pending))
                pending.DropAccepted = true;
        }

        public void OnAutoLootMoveDenied(uint serial)
        {
            if (_pendingLoot.TryGetValue(serial, out LootPending pending))
                pending.Denied = true;
        }

        private bool ShouldLootItem(Item item)
        {
            if (item == null || item.IsCorpse || item.IsMulti || item.IsLocked) return false;
            if (Settings.NeverLootGraphics.Contains(item.Graphic)) return false;
            if (Settings.AlwaysLootGraphics.Contains(item.Graphic)) return true;
            if (Settings.CutHidesWithShears && IsRawHides(item.Graphic)) return true;
            if (Settings.LootGold && item.Graphic == 0x0EED) return true;
            bool isEquipment = item.ItemData.IsWearable;
            if (Settings.LootAllEquipment && isEquipment && PassesLootAttributeFilters(item)) return true;

            if (isEquipment && HasEquipmentLootSelection() && !EnsureRawItemProperties(item))
            {
                return false;
            }

            AutoHuntLootCategory? category = ClassifyLoot(item);
            if (category == null) return false;
            bool enabled = Settings.LootCategories != null && Settings.LootCategories.Contains(category.Value)
                || category == AutoHuntLootCategory.ImbuingMaterials && Settings.LootImbuingMaterials;
            return enabled && (!isEquipment || PassesLootAttributeFilters(item));
        }

        private bool HasEquipmentLootSelection()
        {
            return Settings.LootAllEquipment
                || Settings.LootCategories != null && (Settings.LootCategories.Contains(AutoHuntLootCategory.Weapons)
                    || Settings.LootCategories.Contains(AutoHuntLootCategory.MagicWeapons)
                    || Settings.LootCategories.Contains(AutoHuntLootCategory.Armor)
                    || Settings.LootCategories.Contains(AutoHuntLootCategory.MagicArmor)
                    || Settings.LootCategories.Contains(AutoHuntLootCategory.Shields)
                    || Settings.LootCategories.Contains(AutoHuntLootCategory.Jewelry)
                    || Settings.LootCategories.Contains(AutoHuntLootCategory.Spellbooks)
                    || Settings.LootCategories.Contains(AutoHuntLootCategory.Instruments))
                || Settings.MinimumMagicPropertyCount > 0
                || Settings.MinimumAttributes != null && Settings.MinimumAttributes.Any(rule => rule != null && rule.Minimum > 0);
        }

        private bool EnsureRawItemProperties(Item item)
        {
            if (_world.OPL.TryGetRaw(item.Serial, out _)) return true;
            if (_propertyRequestAttempts.TryGetValue(item.Serial, out int attempts) && attempts >= 3)
            {
                _failedLoot.Add(item.Serial);
                _lastReason = "장비 속성 응답이 없어 획득을 건너뜁니다";
                return false;
            }

            if (!_nextPropertyRequest.TryGetValue(item.Serial, out long nextRequest) || Now >= nextRequest)
            {
                _nextPropertyRequest[item.Serial] = Now + 3000;
                if (Now >= _nextAnyPropertyRequest)
                {
                    _nextAnyPropertyRequest = Now + 250;
                    _propertyRequestAttempts[item.Serial] = attempts + 1;
                    PacketHandlers.AddMegaClilocRequest(item.Serial);
                    _lastReason = "장비 속성을 서버에 요청했습니다";
                }
            }

            return false;
        }

        private AutoHuntLootCategory? ClassifyLoot(Item item)
        {
            ushort graphic = item.Graphic;
            if (IsGemGraphic(graphic)) return AutoHuntLootCategory.Gems;
            if (graphic == 0x14F0 || _world.OPL.GetNameCliloc(item.Serial) == 1061086) return AutoHuntLootCategory.PowerScrolls;
            if (graphic == 0x225A || graphic == 0x225B) return AutoHuntLootCategory.MasteryBooks;
            if (graphic == 0x0EFA || graphic == 0x2252 || graphic == 0x2253 || graphic == 0x238C || graphic == 0x23A0
                || graphic == 0x2D50 || graphic == 0x2D9D) return AutoHuntLootCategory.Spellbooks;
            if (IsInstrumentGraphic(graphic)) return AutoHuntLootCategory.Instruments;
            if (IsImbuingMaterialGraphic(graphic)) return AutoHuntLootCategory.ImbuingMaterials;
            if (IsRawHides(graphic) || IsLeatherGraphic(graphic)) return AutoHuntLootCategory.Leather;
            if (graphic == 0x1BDD || graphic == 0x1BE0 || graphic == 0x1BD7 || graphic == 0x1BD8) return AutoHuntLootCategory.Wood;
            if (graphic >= 0x19B7 && graphic <= 0x19BA || graphic >= 0x1BF2 && graphic <= 0x1BF5) return AutoHuntLootCategory.OreAndIngots;
            if (graphic >= 0x26B8 && graphic <= 0x26BC) return AutoHuntLootCategory.Scales;
            if (graphic == 0x1BD1) return AutoHuntLootCategory.Feathers;
            if (graphic >= 0x09F1 && graphic <= 0x09F5) return AutoHuntLootCategory.Meat;
            if (graphic == 0x0DF8 || graphic == 0x0DF9) return AutoHuntLootCategory.Wool;
            if (IsReagentGraphic(graphic)) return AutoHuntLootCategory.Reagents;
            if (graphic >= 0x0F0B && graphic <= 0x0F0E) return AutoHuntLootCategory.Alchemy;

            Layer layer = (Layer)item.ItemData.Layer;
            bool jewelry = layer == Layer.Ring || layer == Layer.Bracelet || layer == Layer.Necklace
                || layer == Layer.Earrings || layer == Layer.Talisman;
            if (jewelry) return AutoHuntLootCategory.Jewelry;
            if (IsShieldGraphic(graphic)) return AutoHuntLootCategory.Shields;
            bool weapon = layer == Layer.OneHanded || layer == Layer.TwoHanded;
            int propertyCount = CountMagicProperties(item);
            if (weapon) return propertyCount > 0 ? AutoHuntLootCategory.MagicWeapons : AutoHuntLootCategory.Weapons;
            if (item.ItemData.IsWearable) return propertyCount > 0 ? AutoHuntLootCategory.MagicArmor : AutoHuntLootCategory.Armor;

            // Artifact and other reward classes are not reliably distinguishable by the
            // existing OPL payload. The Gump offers an explicit Graphic-ID allowlist instead.
            return null;
        }

        private bool PassesLootAttributeFilters(Item item)
        {
            List<AutoHuntLootAttributeRule> active = Settings.MinimumAttributes?.Where(rule => rule != null && rule.Minimum > 0).ToList();
            if ((active == null || active.Count == 0) && Settings.MinimumMagicPropertyCount <= 0) return true;
            if (!EnsureRawItemProperties(item) || !_world.OPL.TryGetRaw(item.Serial, out IReadOnlyList<RawItemProperty> raw))
            {
                return false;
            }

            if (Settings.MinimumMagicPropertyCount > 0 && CountMagicProperties(raw) < Settings.MinimumMagicPropertyCount)
            {
                return false;
            }
            if (active == null || active.Count == 0) return true;

            int matched = 0;
            foreach (AutoHuntLootAttributeRule rule in active)
            {
                if (TryGetAttributeValue(raw, rule.Attribute, out int value) && value >= rule.Minimum) matched++;
            }

            switch (Settings.LootConditionMode)
            {
                case AutoHuntLootConditionMode.All: return matched == active.Count;
                case AutoHuntLootConditionMode.AtLeast: return matched >= Clamp(Settings.LootConditionsRequired, 1, active.Count);
                default: return matched > 0;
            }
        }

        private int CountMagicProperties(Item item)
        {
            if (!_world.OPL.TryGetRaw(item.Serial, out IReadOnlyList<RawItemProperty> raw))
            {
                _world.OPL.Contains(item.Serial);
                return 0;
            }
            return CountMagicProperties(raw);
        }

        private static int CountMagicProperties(IReadOnlyList<RawItemProperty> raw)
        {
            if (raw == null) return 0;
            return raw.Select(entry => entry.ClilocId).Where(IsAttributeCliloc).Distinct().Count();
        }

        private static bool IsAttributeCliloc(int cliloc)
        {
            return cliloc == 1060401 || cliloc == 1060408 || cliloc == 1060411 || cliloc == 1060412 || cliloc == 1060413
                || cliloc == 1060415 || cliloc == 1060431 || cliloc == 1060432 || cliloc == 1060433 || cliloc == 1060434
                || cliloc == 1060436 || cliloc == 1060439 || cliloc == 1060440 || cliloc == 1060443 || cliloc == 1060444
                || cliloc == 1060445 || cliloc == 1060446 || cliloc == 1060447 || cliloc == 1060448 || cliloc == 1060449
                || cliloc == 1060450 || cliloc == 1060482 || cliloc == 1060483 || cliloc == 1060484 || cliloc == 1060485
                || cliloc == 1060486 || cliloc == 1060636 || cliloc == 1060639 || cliloc >= 1072503 && cliloc <= 1072540
                || cliloc >= 1060416 && cliloc <= 1060430;
        }

        private static bool TryGetAttributeValue(IReadOnlyList<RawItemProperty> raw, AutoHuntLootAttribute attribute, out int value)
        {
            int cliloc = AttributeCliloc(attribute);
            foreach (RawItemProperty entry in raw)
            {
                if (attribute == AutoHuntLootAttribute.Slayer && entry.ClilocId >= 1072503 && entry.ClilocId <= 1072540)
                {
                    value = 1;
                    return true;
                }
                if (attribute == AutoHuntLootAttribute.Exceptional && entry.ClilocId == 1060636)
                {
                    value = 1;
                    return true;
                }
                if (entry.ClilocId != cliloc) continue;
                List<int> values = ParsePropertyIntegers(entry.Arguments);
                if (values.Count == 0 && (attribute == AutoHuntLootAttribute.Slayer || attribute == AutoHuntLootAttribute.Exceptional))
                {
                    value = 1;
                    return true;
                }
                if (values.Count > 0)
                {
                    value = attribute == AutoHuntLootAttribute.Durability ? values[values.Count - 1] : values[0];
                    return true;
                }
            }
            value = 0;
            return false;
        }

        private static int AttributeCliloc(AutoHuntLootAttribute attribute)
        {
            switch (attribute)
            {
                case AutoHuntLootAttribute.HitChance: return 1060415;
                case AutoHuntLootAttribute.DefenseChance: return 1060408;
                case AutoHuntLootAttribute.SwingSpeed: return 1060486;
                case AutoHuntLootAttribute.DamageIncrease: return 1060401;
                case AutoHuntLootAttribute.LowerManaCost: return 1060433;
                case AutoHuntLootAttribute.LowerReagentCost: return 1060434;
                case AutoHuntLootAttribute.ManaRegeneration: return 1060440;
                case AutoHuntLootAttribute.ManaIncrease: return 1060439;
                case AutoHuntLootAttribute.Intelligence: return 1060432;
                case AutoHuntLootAttribute.SpellDamage: return 1060483;
                case AutoHuntLootAttribute.FasterCastRecovery: return 1060412;
                case AutoHuntLootAttribute.FasterCasting: return 1060413;
                case AutoHuntLootAttribute.Luck: return 1060436;
                case AutoHuntLootAttribute.HitPoints: return 1060431;
                case AutoHuntLootAttribute.Stamina: return 1060484;
                case AutoHuntLootAttribute.HitRegeneration: return 1060444;
                case AutoHuntLootAttribute.StaminaRegeneration: return 1060443;
                case AutoHuntLootAttribute.PhysicalResistance: return 1060448;
                case AutoHuntLootAttribute.FireResistance: return 1060447;
                case AutoHuntLootAttribute.ColdResistance: return 1060445;
                case AutoHuntLootAttribute.PoisonResistance: return 1060449;
                case AutoHuntLootAttribute.EnergyResistance: return 1060446;
                case AutoHuntLootAttribute.Durability: return 1060639;
                case AutoHuntLootAttribute.HitLifeLeech: return 1060422;
                case AutoHuntLootAttribute.HitManaLeech: return 1060427;
                case AutoHuntLootAttribute.HitStaminaLeech: return 1060430;
                case AutoHuntLootAttribute.Exceptional: return 1060636;
                default: return 0;
            }
        }

        private static List<int> ParsePropertyIntegers(string arguments)
        {
            List<int> values = new List<int>();
            if (string.IsNullOrEmpty(arguments)) return values;
            string token = string.Empty;
            foreach (char c in arguments)
            {
                if (char.IsDigit(c) || c == '-' || c == '+')
                {
                    token += c;
                }
                else if (token.Length > 0)
                {
                    if (int.TryParse(token, out int parsed)) values.Add(parsed);
                    token = string.Empty;
                }
            }
            if (token.Length > 0 && int.TryParse(token, out int last)) values.Add(last);
            return values;
        }

        private Item FindCarvingTool()
        {
            Item backpack = _world.Player.FindItemByLayer(Layer.Backpack);
            return EnumerateContainerItems(backpack).FirstOrDefault(item => item.Graphic == 0x0F51 || item.Graphic == 0x0F52 || item.Graphic == 0x0EC4 || item.Graphic == 0x0EC5
                    || item.Graphic == 0x13F6 || item.Graphic == 0x13F7);
        }

        private Item FindScissors()
        {
            Item backpack = _world.Player.FindItemByLayer(Layer.Backpack);
            return EnumerateContainerItems(backpack).FirstOrDefault(item => item.Graphic == 0x0F9E || item.Graphic == 0x0F9F);
        }

        private bool HandleToolTargetCursor(TargetType type)
        {
            uint targetSerial = _pendingToolTargetSerial;
            Item target = _world.Items.Get(targetSerial);
            Item corpse = _world.Items.Get(_pendingToolCorpseSerial);
            bool valid = type == TargetType.Neutral;
            if (valid && _pendingToolAction == AutoHuntToolAction.CarveCorpse)
            {
                valid = corpse != null && corpse.IsCorpse && corpse.Distance <= 2 &&
                    target != null && target.Serial == corpse.Serial && FindCarvingTool() != null
                    && !_carvedCorpses.Contains(corpse.Serial);
            }
            else if (valid && _pendingToolAction == AutoHuntToolAction.CutHides)
            {
                Item backpack = _world.Player.FindItemByLayer(Layer.Backpack);
                valid = target != null && backpack != null && IsRawHides(target.Graphic)
                    && EnumerateContainerItems(backpack).Any(item => item.Serial == target.Serial)
                    && FindScissors() != null && !_scissoredHides.Contains(target.Serial);
            }
            else
            {
                valid = false;
            }

            if (!valid)
            {
                if (_world.TargetManager.IsTargeting) _world.TargetManager.CancelTarget();
                RegisterToolAttemptFailure("시체 또는 도구 대상이 변경되어 작업을 취소했습니다");
                ClearPendingTarget();
                State = AutoHuntState.Looting;
                return false;
            }

            _toolItemsBeforeAction.Clear();
            foreach (Item item in GetDirectContents(corpse).Concat(EnumerateContainerItems(_world.Player.FindItemByLayer(Layer.Backpack))))
            {
                _toolItemsBeforeAction[item.Serial] = item.Amount;
            }

            PerformAutomaticAction(() => _world.TargetManager.Target(targetSerial));
            if (_world.TargetManager.IsTargeting) return true;
            _toolAttemptCounts[targetSerial] = _toolAttemptCounts.TryGetValue(targetSerial, out int attempts) ? attempts + 1 : 1;
            _awaitingToolTarget = false;
            _awaitingTargetCursor = false;
            _targetForCursor = 0;
            _expectedTargetType = TargetType.Neutral;
            _awaitingToolResult = true;
            _toolResultDeadline = Now + 3500;
            _action = _pendingToolAction == AutoHuntToolAction.CarveCorpse ? "시체 채집 결과 확인" : "원피 가공 결과 확인";
            _lastReason = "서버 도구 요청을 보냈습니다. 실제 시체·아이템 변경을 확인합니다";
            _nextAction = Now + ActionIntervalMs;
            return true;
        }

        private void ProcessPendingToolResult(long now)
        {
            if (!_awaitingToolResult) return;

            bool changed = false;
            if (_pendingToolAction == AutoHuntToolAction.CarveCorpse)
            {
                Item corpse = _world.Items.Get(_pendingToolCorpseSerial);
                Item backpack = _world.Player.FindItemByLayer(Layer.Backpack);
                changed = GetDirectContents(corpse).Concat(EnumerateContainerItems(backpack)).Any(item =>
                    IsCarveOutput(item.Graphic) && HasToolOutputChanged(item));
            }
            else if (_pendingToolAction == AutoHuntToolAction.CutHides)
            {
                Item hides = _world.Items.Get(_pendingToolTargetSerial);
                changed = hides == null || !IsRawHides(hides.Graphic)
                    || (_toolItemsBeforeAction.TryGetValue(_pendingToolTargetSerial, out ushort previous) && hides.Amount < previous)
                    || EnumerateContainerItems(_world.Player.FindItemByLayer(Layer.Backpack)).Any(item =>
                        IsLeatherGraphic(item.Graphic) && HasToolOutputChanged(item));
            }

            if (changed)
            {
                if (_pendingToolAction == AutoHuntToolAction.CarveCorpse)
                {
                    _carvedCorpses.Add(_pendingToolCorpseSerial);
                    _lastReason = "서버가 시체 채집으로 생성된 재료를 확인했습니다";
                }
                else
                {
                    _scissoredHides.Add(_pendingToolTargetSerial);
                    _lastReason = "서버가 원피 아이템 변경을 확인했습니다";
                }

                ClearPendingToolAction();
                _nextAction = now + ActionIntervalMs;
                return;
            }

            if (now < _toolResultDeadline) return;

            uint attemptKey = _pendingToolTargetSerial;
            int attempts = _toolAttemptCounts.TryGetValue(attemptKey, out int count) ? count : 1;
            if (attempts >= 2)
            {
                if (_pendingToolAction == AutoHuntToolAction.CarveCorpse) _carvedCorpses.Add(_pendingToolCorpseSerial);
                if (_pendingToolAction == AutoHuntToolAction.CutHides) _scissoredHides.Add(_pendingToolTargetSerial);
                _lastReason = "도구 요청 후 서버 아이템 변경을 확인하지 못해 반복을 중단했습니다";
            }
            else
            {
                _lastReason = "도구 결과를 확인하지 못했습니다. 한 번 더 시도합니다";
            }

            ClearPendingToolAction();
            _nextAction = now + ActionIntervalMs;
        }

        private bool HasToolOutputChanged(Item item)
        {
            return !_toolItemsBeforeAction.TryGetValue(item.Serial, out ushort previousAmount) || item.Amount > previousAmount;
        }

        private void RegisterToolAttemptFailure(string reason)
        {
            uint attemptKey = _pendingToolTargetSerial;
            int attempts = _toolAttemptCounts.TryGetValue(attemptKey, out int count) ? count + 1 : 1;
            _toolAttemptCounts[attemptKey] = attempts;
            if (attempts >= 2)
            {
                if (_pendingToolAction == AutoHuntToolAction.CarveCorpse) _carvedCorpses.Add(_pendingToolCorpseSerial);
                if (_pendingToolAction == AutoHuntToolAction.CutHides) _scissoredHides.Add(_pendingToolTargetSerial);
            }
            _lastReason = reason + (attempts >= 2 ? " 반복 시도를 제한했습니다" : " 다시 시도할 수 있습니다");
            ClearPendingToolAction();
        }

        private static bool IsCarveOutput(ushort graphic)
        {
            return IsRawHides(graphic) || graphic >= 0x26B8 && graphic <= 0x26BC
                || graphic >= 0x09F1 && graphic <= 0x09F5 || graphic == 0x1BD1
                || graphic == 0x0DF8 || graphic == 0x0DF9;
        }

        private void BeginToolTarget(AutoHuntToolAction action, uint toolTargetSerial, uint corpseSerial, string label)
        {
            if (_toolAttemptCounts.TryGetValue(toolTargetSerial, out int attempts) && attempts >= 2)
            {
                if (action == AutoHuntToolAction.CarveCorpse) _carvedCorpses.Add(corpseSerial);
                else _scissoredHides.Add(toolTargetSerial);
                return;
            }
            Item tool = action == AutoHuntToolAction.CarveCorpse ? FindCarvingTool() : FindScissors();
            if (tool == null) return;
            _pendingToolAction = action;
            _pendingToolTargetSerial = toolTargetSerial;
            _pendingToolCorpseSerial = corpseSerial;
            _awaitingToolTarget = true;
            _awaitingTargetCursor = true;
            _expectedTargetType = TargetType.Neutral;
            _targetForCursor = toolTargetSerial;
            _toolTargetDeadline = _cursorDeadline = Now + TargetTimeoutMs;
            State = AutoHuntState.Looting;
            _action = label + " 대상 지정 요청";
            PerformAutomaticAction(() => GameActions.DoubleClick(_world, tool.Serial));
        }

        private void ClearPendingToolAction()
        {
            _awaitingToolTarget = false;
            _awaitingToolResult = false;
            _pendingToolAction = AutoHuntToolAction.None;
            _pendingToolTargetSerial = 0;
            _pendingToolCorpseSerial = 0;
            _toolTargetDeadline = 0;
            _toolResultDeadline = 0;
            _toolItemsBeforeAction.Clear();
        }

        private static bool IsRawHides(ushort graphic) => graphic >= 0x1078 && graphic <= 0x107F;
        private static bool IsLeatherGraphic(ushort graphic) => graphic >= 0x1081 && graphic <= 0x1085;
        private static bool IsImbuingMaterialGraphic(ushort graphic) => graphic >= 0x2DB1 && graphic <= 0x2DB3;
        private static bool IsGemGraphic(ushort graphic) => graphic == 0x0F0F || graphic == 0x0F10 || graphic == 0x0F11
            || graphic >= 0x0F13 && graphic <= 0x0F30;
        private static bool IsReagentGraphic(ushort graphic) => graphic == 0x0F7A || graphic == 0x0F7B || graphic == 0x0F84
            || graphic == 0x0F85 || graphic == 0x0F86 || graphic == 0x0F88 || graphic == 0x0F8C || graphic == 0x0F8D;
        private static bool IsShieldGraphic(ushort graphic) => graphic >= 0x1B72 && graphic <= 0x1B7B || graphic >= 0x1BC3 && graphic <= 0x1BC5;

        private sealed class LootPending
        {
            public LootPending(uint corpseSerial, long requestedAt, int attempts, ushort graphic, ushort hue, ushort amount, uint bagAmountBefore)
            {
                CorpseSerial = corpseSerial;
                RequestedAt = requestedAt;
                Attempts = attempts;
                Graphic = graphic;
                Hue = hue;
                Amount = amount;
                BagAmountBefore = bagAmountBefore;
            }
            public uint CorpseSerial { get; }
            public long RequestedAt { get; }
            public int Attempts { get; }
            public ushort Graphic { get; }
            public ushort Hue { get; }
            public ushort Amount { get; }
            public uint BagAmountBefore { get; }
            public bool DropAccepted { get; set; }
            public bool Denied { get; set; }
        }

        private void UpdatePatrol()
        {
            long now = Now;
            var player = _world.Player;
            if (_patrolActive)
            {
                if (_patrolLastX != player.X || _patrolLastY != player.Y)
                {
                    _patrolLastX = player.X;
                    _patrolLastY = player.Y;
                    _patrolProgressAt = now;
                }
                if (player.Pathfinder.AutoWalking && now - _patrolProgressAt < 5000)
                {
                    State = AutoHuntState.Moving;
                    _action = "시작 지점 주변 순찰 중";
                    return;
                }
                player.Pathfinder.StopAutoWalk();
                _patrolActive = false;
            }
            if (now < _nextPatrolAttempt) return;
            _nextPatrolAttempt = now + 750;

            int radius = Settings.Radius;
            // Alternate outer and inner circuits; include the center each round.
            int index = _patrolIndex % PatrolX.Length;
            int ring = (_patrolIndex / PatrolX.Length) % 2;
            _patrolIndex = (_patrolIndex + 1) % (PatrolX.Length * 2);
            int reach = ring == 0 ? Math.Max(1, radius - 1) : Math.Max(1, radius / 2);
            int x = Settings.CenterX + PatrolX[index] * reach;
            int y = Settings.CenterY + PatrolY[index] * reach;
            if (x < 0 || y < 0 || x >= 0x10000 || y >= 0x10000 ||
                Distance(player.X, player.Y, x, y) <= 1) return;

            if (!player.Pathfinder.WalkTo(x, y, _startZ, 1, true,
                Settings.CenterX, Settings.CenterY, radius))
            {
                _lastReason = "순찰 경로가 막혀 다음 지점을 탐색합니다";
                return;
            }

            _patrolActive = true;
            _patrolLastX = player.X;
            _patrolLastY = player.Y;
            _patrolProgressAt = now;
            State = AutoHuntState.Moving;
            _action = "시작 지점 주변 순찰 중";
        }

        private Mobile FindTarget()
        {
            AutoHuntSettings settings = Settings;
            long now = Now;
            foreach (uint serial in _blockedTargets.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
            {
                _blockedTargets.Remove(serial);
            }

            return _world.Mobiles.Values
                .Where(IsAttackable)
                .Where(mobile => Distance(mobile.X, mobile.Y, settings.CenterX, settings.CenterY) <= settings.Radius)
                .Where(mobile => mobile.Distance <= _world.ClientViewRange)
                .Where(mobile => Settings.MoveToTarget || mobile.Distance <= Clamp(Settings.PreferredCombatRange, 1, 10))
                .Where(mobile => !_blockedTargets.ContainsKey(mobile.Serial))
                .OrderBy(mobile => mobile.Serial == _world.TargetManager.LastAttack ? 0 : 1)
                .ThenBy(mobile => mobile.Distance)
                .FirstOrDefault();
        }

        private Mobile GetCurrentTarget()
        {
            if (!_world.Mobiles.TryGetValue(_targetSerial, out Mobile target))
            {
                ClearAutomaticAttack();
                _targetSerial = 0;
                _attackRequestedTarget = 0;
                return null;
            }

            // Keep a dead current target long enough for the state machine to record its death and inspect its corpse.
            if (target.IsDead)
            {
                return target;
            }

            if (!IsAttackable(target))
            {
                ClearAutomaticAttack();
                _targetSerial = 0;
                _attackRequestedTarget = 0;
                return null;
            }

            if (Distance(target.X, target.Y, Settings.CenterX, Settings.CenterY) > Settings.Radius)
            {
                ClearAutomaticAttack();
                _targetSerial = 0;
                _attackRequestedTarget = 0;
                return null;
            }

            return target;
        }

        private bool IsAttackable(Mobile mobile)
        {
            if (mobile == null || mobile == _world.Player || mobile.IsDead || mobile.IsHuman || mobile.IsRenamable || IsOwnedPetSerial(mobile.Serial) || Settings.ExcludedGraphics.Contains(mobile.Graphic)
                || (Settings.HasCenter && Distance(mobile.X, mobile.Y, Settings.CenterX, Settings.CenterY) > Settings.Radius)
                || mobile.Distance > _world.ClientViewRange)
            {
                return false;
            }

            if (Settings.UseAllowedGraphics && !Settings.AllowedGraphics.Contains(mobile.Graphic))
            {
                return false;
            }

            if (IsPartyMember(mobile.Serial))
            {
                return false;
            }

            if (_bardTargetStatuses.TryGetValue(mobile.Serial, out BardTargetStatus bardStatus) && bardStatus.Pacified)
            {
                return false;
            }

            if (_pacificationStatusPending.Contains(mobile.Serial))
            {
                return false;
            }

            return mobile.NotorietyFlag == NotorietyFlag.Gray
                || mobile.NotorietyFlag == NotorietyFlag.Criminal
                || mobile.NotorietyFlag == NotorietyFlag.Murderer
                || mobile.NotorietyFlag == NotorietyFlag.Enemy;
        }

        private bool IsPartyMember(uint serial)
        {
            return _world.Party.Members.Any(member => member != null && member.Serial == serial);
        }

        private List<KeyValuePair<AutoHuntPetSnapshot, Mobile>> GetSelectedPetMobiles()
        {
            List<KeyValuePair<AutoHuntPetSnapshot, Mobile>> pets = new List<KeyValuePair<AutoHuntPetSnapshot, Mobile>>();
            foreach (AutoHuntPetSnapshot snapshot in _petRoster)
            {
                if (!IsPetSelected(snapshot.Serial))
                {
                    continue;
                }

                _world.Mobiles.TryGetValue(snapshot.Serial, out Mobile pet);
                pets.Add(new KeyValuePair<AutoHuntPetSnapshot, Mobile>(snapshot, pet));
            }

            return pets;
        }

        private bool SendAutomaticPetOrder(AutoHuntPetSnapshot snapshot, AutoHuntPetOrder order, uint targetSerial)
        {
            if (!IsPetRosterFresh || snapshot == null || snapshot.IsDead || !IsPetSelected(snapshot.Serial)
                || !IsOwnedPetSerial(snapshot.Serial) || !NetClient.Socket.IsConnected)
            {
                return false;
            }

            return SendPetOrderRequest(snapshot.Serial, order, targetSerial, true);
        }

        private bool EnsurePetRetreat(AutoHuntPetSnapshot snapshot, Mobile pet)
        {
            if (!_retreatingPets.TryGetValue(snapshot.Serial, out RetreatProgress progress))
            {
                return true;
            }

            if (progress.AwaitingAcknowledgement && Now >= progress.AcknowledgementDeadline)
            {
                progress.AwaitingAcknowledgement = false;
                progress.CommandAccepted = false;
                progress.NextAttemptAt = Now + 1000;
            }

            if (progress.AwaitingAcknowledgement)
            {
                _action = snapshot.Name + " 복귀 명령 확인 대기";
                return true;
            }

            if (progress.Arrived && progress.CommandAccepted)
            {
                _action = snapshot.Name + " 복귀 위치 확인 / 회복 중";
                return false;
            }

            if (Now >= progress.NextAttemptAt && progress.Attempts < 3)
            {
                progress.Attempts++;
                progress.AwaitingAcknowledgement = true;
                progress.AcknowledgementDeadline = Now + 3000;
                if (!SendAutomaticPetOrder(snapshot, AutoHuntPetOrder.Retreat, 0))
                {
                    progress.AwaitingAcknowledgement = false;
                    progress.NextAttemptAt = Now + 1000;
                }
                _action = snapshot.Name + " 복귀 요청 " + progress.Attempts + "/3";
                _lastReason = snapshot.Name + " 복귀 응답과 실제 이동을 확인하고 있습니다";
                _nextAction = Now + 500;
                return true;
            }

            if (progress.Attempts >= 3 && Now >= progress.NextAttemptAt)
            {
                Stop(snapshot.Name + " 복귀가 확인되지 않아 자동사냥을 안전 중단했습니다");
                return true;
            }

            _action = snapshot.Name + " 실제 복귀 확인 대기";
            return true;
        }

        private bool CanUseCursorTarget(uint serial, TargetType type)
        {
            if (_pendingBardAction == AutoHuntBardAction.PeacemakingArea)
            {
                return type == TargetType.Neutral && serial == _world.Player?.Serial;
            }

            if (_pendingBardAction == AutoHuntBardAction.Discordance || _pendingBardAction == AutoHuntBardAction.PeacemakingSingle)
            {
                return type == TargetType.Neutral && _world.Mobiles.TryGetValue(serial, out Mobile bardTarget) && IsAttackable(bardTarget);
            }

            if (_pendingBardAction == AutoHuntBardAction.ProvocationFirst)
            {
                return type == TargetType.Neutral && serial == _pendingBardTargetSerial
                    && _world.Mobiles.TryGetValue(serial, out Mobile first) && IsAttackable(first);
            }

            if (_pendingBardAction == AutoHuntBardAction.ProvocationSecond)
            {
                return type == TargetType.Neutral && serial == _provocationSecondTargetSerial && serial != _pendingBardTargetSerial
                    && _world.Mobiles.TryGetValue(serial, out Mobile second) && IsAttackable(second);
            }

            if (type == TargetType.Harmful)
            {
                return _world.Mobiles.TryGetValue(serial, out Mobile target) && IsAttackable(target);
            }

            if (type == TargetType.Beneficial)
            {
                return serial == _world.Player.Serial || (Settings.UsePets && IsPetSelected(serial));
            }

            if (_pendingBardAction == AutoHuntBardAction.Mastery && type == _pendingBardTargetType)
            {
                return type == TargetType.Harmful
                    ? _world.Mobiles.TryGetValue(serial, out Mobile masteryTarget) && IsAttackable(masteryTarget)
                    : serial == _world.Player.Serial || Settings.UsePets && IsPetSelected(serial);
            }

            return false;
        }

        private void BeginReturn(bool stopAfterReturn)
        {
            ClearAutomaticAttack();
            _stopAfterReturn = stopAfterReturn;
            _returnLastDistance = int.MaxValue;
            _returnProgressAt = Now;
            _nextPathAttempt = 0;
            State = AutoHuntState.Returning;
            _action = "시작 위치로 복귀";
        }

        private void UpdateReturn()
        {
            int distance = Distance(_world.Player.X, _world.Player.Y, _startX, _startY);
            if (distance == 0)
            {
                _world.Player.Pathfinder.StopAutoWalk();
                if (_stopAfterReturn)
                    Stop("사냥 종료 후 시작 위치로 복귀했습니다");
                else
                {
                    State = AutoHuntState.Searching;
                    _nextScan = 0;
                    _lastReason = "시작 위치 복귀 완료: 몬스터를 다시 탐색합니다";
                }
                return;
            }

            // An automatic idle return is not a stop request. Resume hunting
            // if a new valid target appears while walking back.
            if (!_stopAfterReturn && Now >= _nextScan)
            {
                _nextScan = Now + ScanIntervalMs;
                Mobile target = FindTarget();
                if (target != null)
                {
                    _world.Player.Pathfinder.StopAutoWalk();
                    _targetSerial = target.Serial;
                    State = AutoHuntState.Searching;
                    return;
                }
            }

            if (distance < _returnLastDistance)
            {
                _returnLastDistance = distance;
                _returnProgressAt = Now;
            }
            if (Now - _returnProgressAt >= 10000)
            {
                Stop("시작 위치 복귀 이동이 막혀 자동사냥을 중단했습니다");
                return;
            }
            if (Now >= _nextPathAttempt)
            {
                _nextPathAttempt = Now + 1500;
                if (!_world.Player.Pathfinder.WalkTo(_startX, _startY, _startZ, 0))
                    Stop("시작 위치로 돌아갈 경로가 없습니다");
            }
        }

        private void ClearPendingTarget()
        {
            _pendingAttackSpellId = 0;
            _attackSpellCursorReceived = false;
            _awaitingTargetCursor = false;
            _targetForCursor = 0;
            _expectedTargetType = TargetType.Neutral;
            CancelPendingRegisteredSkillTarget();
        }

        private void CancelPendingAutomaticTarget()
        {
            if (_awaitingTargetCursor
                && _world.TargetManager.IsTargeting
                && _world.TargetManager.TargetingType == _expectedTargetType
                && NetClient.Socket.IsConnected)
            {
                _world.TargetManager.CancelTarget();
            }
        }

        private Mobile ResolveActionTarget(AutoHuntActionPriority rule, TargetType targetType, Mobile currentTarget)
        {
            if (rule == null || targetType == TargetType.Neutral)
            {
                return null;
            }

            switch (rule.TargetSelection)
            {
                case AutoHuntTargetSelection.Player:
                    return targetType == TargetType.Beneficial ? _world.Player : null;
                case AutoHuntTargetSelection.SelectedPet:
                    return targetType == TargetType.Beneficial
                        ? GetSelectedPetMobiles().FirstOrDefault(pair => pair.Value != null && !pair.Value.IsDead).Value
                        : null;
                case AutoHuntTargetSelection.LowestHealthPet:
                    return targetType == TargetType.Beneficial
                        ? GetSelectedPetMobiles().Where(pair => pair.Value != null && !pair.Value.IsDead)
                            .OrderBy(pair => Percent(pair.Value.Hits, pair.Value.HitsMax)).Select(pair => pair.Value).FirstOrDefault()
                        : null;
                case AutoHuntTargetSelection.PoisonedPet:
                    return targetType == TargetType.Beneficial
                        ? GetSelectedPetMobiles().FirstOrDefault(pair => pair.Value != null && !pair.Value.IsDead && (pair.Value.IsPoisoned || pair.Key.IsPoisoned)).Value
                        : null;
                case AutoHuntTargetSelection.CurrentTarget:
                    if (targetType == TargetType.Harmful)
                    {
                        return IsAttackable(currentTarget) ? currentTarget : null;
                    }
                    return targetType == TargetType.Beneficial && currentTarget == _world.Player ? currentTarget : null;
                case AutoHuntTargetSelection.IncomingAttacker:
                    return targetType == TargetType.Harmful
                        ? _incomingAttackerSerials.Select(serial => _world.Mobiles.Get(serial)).Where(IsAttackable)
                            .OrderBy(mobile => mobile.Distance).FirstOrDefault()
                        : null;
                case AutoHuntTargetSelection.NearbyAttackable:
                    return targetType == TargetType.Harmful
                        ? _world.Mobiles.Values.Where(IsAttackable).Where(mobile => mobile.Distance <= Settings.Radius)
                            .OrderBy(mobile => mobile.Distance).FirstOrDefault()
                        : null;
                default:
                    return null;
            }
        }

        private int FindSkill(string english, string korean)
        {
            Skill skill = _world.Player?.Skills?.FirstOrDefault(item => item != null && (item.Name == english || item.Name == korean || KoreanGameNames.Skill(item.Name) == korean));
            return skill != null && skill.IsClickable ? skill.Index : -1;
        }

        private static int Percent(int value, int maximum)
        {
            return maximum <= 0 ? 100 : Clamp(value * 100 / maximum, 0, 100);
        }

        private static int Distance(int x1, int y1, int x2, int y2)
        {
            return Math.Max(Math.Abs(x1 - x2), Math.Abs(y1 - y2));
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private sealed class RetreatProgress
        {
            public int Attempts;
            public long AcknowledgementDeadline;
            public bool AwaitingAcknowledgement;
            public bool CommandAccepted;
            public bool Arrived;
            public long NextAttemptAt;
        }

        private static string StateText(AutoHuntState state)
        {
            switch (state)
            {
                case AutoHuntState.Searching: return "탐색";
                case AutoHuntState.Moving: return "이동";
                case AutoHuntState.Combat: return "전투";
                case AutoHuntState.Casting: return "시전";
                case AutoHuntState.PetCommand: return "펫 명령";
                case AutoHuntState.Healing: return "회복";
                case AutoHuntState.Resting: return "휴식";
                case AutoHuntState.Looting: return "전리품";
                case AutoHuntState.Returning: return "복귀";
                case AutoHuntState.Paused: return "일시정지";
                case AutoHuntState.Stopped: return "중단";
                default: return "대기";
            }
        }
    }
}
