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

    internal sealed class AutoHuntManager
    {
        private const int ScanIntervalMs = 750;
        private const int ActionIntervalMs = 900;
        private const int TargetTimeoutMs = 5000;
        private const int BlockedTargetTimeoutMs = 15000;
        private readonly World _world;
        private readonly AutomationCoordinator _coordinator;
        private readonly Dictionary<uint, long> _blockedTargets = new Dictionary<uint, long>();
        private readonly Dictionary<uint, long> _killedTargets = new Dictionary<uint, long>();
        private readonly HashSet<uint> _lootRequests = new HashSet<uint>();
        private readonly List<AutoHuntPetSnapshot> _petRoster = new List<AutoHuntPetSnapshot>();
        private readonly Dictionary<uint, uint> _petAttackTargets = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, long> _petBandageCureCooldown = new Dictionary<uint, long>();
        private readonly HashSet<uint> _retreatingPets = new HashSet<uint>();
        private readonly AutoHuntSettings _fallbackSettings = new AutoHuntSettings();
        private bool _performingAutomaticAction;
        private bool _awaitingTargetCursor;
        private TargetType _expectedTargetType;
        private uint _targetForCursor;
        private long _cursorDeadline;
        private long _nextTick;
        private long _nextScan;
        private long _nextAction;
        private long _nextPathAttempt;
        private long _nextBardAction;
        private long _nextPetRosterRequest;
        private long _startedAt;
        private uint _targetSerial;
        private uint _attackRequestedTarget;
        private uint _discordanceTargetSerial;
        private uint _abilityTargetSerial;
        private uint _openedCorpseSerial;
        private int _startX;
        private int _startY;
        private sbyte _startZ;
        private string _lastReason = "대기 중";
        private string _action = "대기";
        private int _kills;
        private uint _goldCollected;
        private uint _lastGoldAmount;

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

                settings.PetHealAtPercent = Clamp(settings.PetHealAtPercent, 10, 95);
                settings.PetStopAtPercent = Clamp(settings.PetStopAtPercent, 5, Math.Min(90, settings.PetHealAtPercent - 5));
                settings.PetResumeAtPercent = Clamp(settings.PetResumeAtPercent, settings.PetStopAtPercent + 5, 100);
                settings.HealAtPercent = Clamp(settings.HealAtPercent, 10, 95);
                settings.StopAtPercent = Clamp(settings.StopAtPercent, 5, Math.Min(90, settings.HealAtPercent - 5));

                return settings;
            }
        }
        public AutoHuntState State { get; private set; } = AutoHuntState.Idle;
        public bool IsActive => State != AutoHuntState.Idle && State != AutoHuntState.Stopped;
        public bool IsRunning => IsActive && State != AutoHuntState.Paused;
        public uint CurrentTargetSerial => _targetSerial;
        public int Kills => _kills;
        public uint GoldCollected => _goldCollected;
        public string LastReason => _lastReason;
        public bool IsPerformingAutomaticAction => _performingAutomaticAction;
        public IReadOnlyList<AutoHuntPetSnapshot> PetRoster => _petRoster;
        public bool HasPetRoster => _petRosterReceived;

        private bool _petRosterReceived;

        private static long Now => DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;

        public bool Start()
        {
            if (!_world.InGame || _world.Player == null || !NetClient.Socket.IsConnected)
            {
                _lastReason = "게임 연결 상태를 확인하세요";
                State = AutoHuntState.Stopped;
                return false;
            }

            if (!_coordinator.TryAcquire(AutomationMode.AutoHunt))
            {
                _lastReason = "다른 자동 기능이 실행 중입니다";
                return false;
            }

            AutoHuntSettings settings = Settings;
            settings.Radius = Clamp(settings.Radius, 5, 18);
            if (settings.UsePets && settings.Preset == AutoHuntPreset.Tamer && !_petRosterReceived)
            {
                RefreshPetRoster();
                _lastReason = "서버에서 펫 목록을 확인한 뒤 다시 시작하세요";
                State = AutoHuntState.Stopped;
                _coordinator.Release(AutomationMode.AutoHunt);
                return false;
            }

            if (settings.UsePets && settings.Preset == AutoHuntPreset.Tamer && !settings.SelectedPetSerials.Any(IsOwnedPetSerial))
            {
                _lastReason = "사냥에 참여할 펫을 먼저 선택하세요";
                State = AutoHuntState.Stopped;
                _coordinator.Release(AutomationMode.AutoHunt);
                return false;
            }

            if (!settings.HasCenter || settings.CenterMap != _world.MapIndex)
            {
                SetCenterToPlayer();
            }

            _startX = _world.Player.X;
            _startY = _world.Player.Y;
            _startZ = _world.Player.Z;
            _startedAt = Now;
            _nextScan = 0;
            _nextTick = 0;
            _nextAction = 0;
            _nextPathAttempt = 0;
            _targetSerial = 0;
            _attackRequestedTarget = 0;
            _nextBardAction = 0;
            _discordanceTargetSerial = 0;
            _petAttackTargets.Clear();
            _petBandageCureCooldown.Clear();
            _retreatingPets.Clear();
            _abilityTargetSerial = 0;
            _kills = 0;
            _goldCollected = 0;
            _lastGoldAmount = _world.Player.Gold;
            _blockedTargets.Clear();
            _killedTargets.Clear();
            _lootRequests.Clear();
            _openedCorpseSerial = 0;
            _lastReason = "사냥 중";
            State = AutoHuntState.Searching;
            RefreshPetRoster();
            return true;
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
            if (pets == null)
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

            _petRosterReceived = true;
            if (!settings.PetSelectionConfigured)
            {
                settings.SelectedPetSerials.Clear();
                settings.SelectedPetSerials.AddRange(_petRoster.Select(pet => pet.Serial));
                settings.PetSelectionConfigured = true;
            }

            if (IsActive && previouslyKnown.Count > 0 && settings.SelectedPetSerials.Any(serial => previouslyKnown.Contains(serial) && !IsOwnedPetSerial(serial)))
            {
                Stop("선택한 펫이 서버 소유 목록에서 사라졌습니다");
                return;
            }

            foreach (uint serial in _retreatingPets.ToArray())
            {
                if (!IsOwnedPetSerial(serial))
                {
                    _retreatingPets.Remove(serial);
                }
            }

            foreach (uint serial in _petAttackTargets.Keys.Where(serial => !IsOwnedPetSerial(serial)).ToArray())
            {
                _petAttackTargets.Remove(serial);
            }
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
            if (!IsOwnedPetSerial(serial))
            {
                _lastReason = "서버 소유 목록에서 펫을 찾을 수 없습니다";
                return;
            }

            NotifyManualInput();
            _petAttackTargets.Remove(serial);
            Settings.PetSelectionConfigured = true;
            if (!Settings.SelectedPetSerials.Remove(serial))
            {
                Settings.SelectedPetSerials.Add(serial);
            }
        }

        public void SendPetOrder(uint serial, AutoHuntPetOrder order)
        {
            if (!IsOwnedPetSerial(serial) || !NetClient.Socket.IsConnected)
            {
                _lastReason = "현재 조작할 수 있는 소유 펫이 아닙니다";
                return;
            }

            NotifyManualInput();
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

            if (!accepted)
            {
                if (_petAttackTargets.TryGetValue(serial, out uint requestedTarget) && requestedTarget == targetSerial)
                {
                    _petAttackTargets.Remove(serial);
                }

                _lastReason = "서버가 펫 명령을 거부했습니다. 거리, 시야, 소유권 또는 지역 제한을 확인하세요";
                return;
            }

            if (order == (byte)AutoHuntPetOrder.Attack + 1 && targetSerial != 0)
            {
                _petAttackTargets[serial] = targetSerial;
            }
            else
            {
                _petAttackTargets.Remove(serial);
            }

            _lastReason = "서버가 펫 명령을 처리했습니다";
        }

        private bool SendPetOrderRequest(uint serial, AutoHuntPetOrder order, uint targetSerial)
        {
            if (!IsOwnedPetSerial(serial) || !NetClient.Socket.IsConnected)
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
                default: return false;
            }

            if (order == AutoHuntPetOrder.Attack && targetSerial != 0)
            {
                _petAttackTargets[serial] = targetSerial;
            }
            else if (order != AutoHuntPetOrder.Attack)
            {
                _petAttackTargets.Remove(serial);
            }

            NetClient.Socket.Send_AutoHuntPetOrderRequest(orderCode, serial, targetSerial);
            return true;
        }

        public void SendSelectedPetOrder(AutoHuntPetOrder order)
        {
            AutoHuntPetSnapshot[] selected = _petRoster.Where(item => IsPetSelected(item.Serial)).ToArray();
            if (order == AutoHuntPetOrder.Attack && selected.Length != 1)
            {
                _lastReason = "수동 공격은 펫 한 마리만 선택한 뒤 실행하세요";
                return;
            }

            foreach (AutoHuntPetSnapshot pet in selected)
            {
                SendPetOrder(pet.Serial, order);
            }
        }

        public void ReturnAllPets()
        {
            if (!NetClient.Socket.IsConnected || !_world.InGame)
            {
                return;
            }

            NotifyManualInput();
            _petAttackTargets.Clear();
            PerformAutomaticAction(() => GameActions.Say("All Follow Me"));
            _lastReason = "전체 펫에게 따라오기 명령을 보냈습니다";
        }

        public void Pause(string reason)
        {
            if (!IsActive || State == AutoHuntState.Paused)
            {
                return;
            }

            _world.Player?.Pathfinder.StopAutoWalk();
            CancelPendingAutomaticTarget();
            ClearPendingTarget();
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

            if (!_coordinator.TryAcquire(AutomationMode.AutoHunt))
            {
                _lastReason = "다른 자동 기능이 실행 중입니다";
                return false;
            }

            State = AutoHuntState.Searching;
            _lastReason = "사냥 재개";
            return true;
        }

        public void Stop(string reason, bool returnToStart = false)
        {
            if (!IsActive && State != AutoHuntState.Paused)
            {
                State = AutoHuntState.Stopped;
                _lastReason = reason;
                return;
            }

            if (returnToStart && Settings.ReturnToStart && _world.InGame && _world.Player != null && NetClient.Socket.IsConnected)
            {
                _world.Player.Pathfinder.StopAutoWalk();
                CancelPendingAutomaticTarget();
                ClearPendingTarget();
                State = AutoHuntState.Returning;
                _lastReason = reason;
                _action = "시작 위치로 복귀";
                return;
            }

            _world.Player?.Pathfinder.StopAutoWalk();
            CancelPendingAutomaticTarget();
            ClearPendingTarget();
            _coordinator.Release(AutomationMode.AutoHunt);
            State = AutoHuntState.Stopped;
            _lastReason = reason;
            _action = "중단";
        }

        public void NotifyManualInput()
        {
            if (IsRunning && !_performingAutomaticAction)
            {
                Pause("수동 조작으로 일시정지");
            }
        }

        public void PerformAutomaticAction(Action action)
        {
            bool previous = _performingAutomaticAction;
            _performingAutomaticAction = true;
            try
            {
                action();
            }
            finally
            {
                _performingAutomaticAction = previous;
            }
        }

        public bool OnTargetCursorReceived(TargetType type)
        {
            if (!IsRunning || !_awaitingTargetCursor || type != _expectedTargetType || DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond > _cursorDeadline)
            {
                return false;
            }

            uint serial = _targetForCursor;
            AutoHuntState actionState = State;
            _awaitingTargetCursor = false;
            _targetForCursor = 0;

            if (!CanUseCursorTarget(serial, type))
            {
                State = AutoHuntState.Searching;
                _lastReason = "대상이 변경되어 행동을 취소했습니다";
                return false;
            }

            PerformAutomaticAction(() => _world.TargetManager.Target(serial));
            _action = "서버 대상 지정 완료";
            _nextAction = Now + (actionState == AutoHuntState.Healing ? 6000 : actionState == AutoHuntState.Casting ? 2500 : ActionIntervalMs);
            return true;
        }

        public void OnTargetCursorCancelled()
        {
            if (_awaitingTargetCursor)
            {
                ClearPendingTarget();
                State = AutoHuntState.Searching;
                _lastReason = "대상 지정이 취소되었습니다";
            }
        }

        public void SetCenterToPlayer()
        {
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

        public string GetStatusText()
        {
            string targetName = _world.Mobiles.Get(_targetSerial)?.Name ?? "없음";
            long elapsed = _startedAt == 0 ? 0 : Math.Max(0, (Now - _startedAt) / 60000);
            return $"상태: {StateText(State)}   대상: {targetName}\n행동: {_action}   경과: {elapsed}분\n처치: {_kills}   골드: {_goldCollected}   {_lastReason}";
        }

        public void Update()
        {
            if (!IsActive || State == AutoHuntState.Paused || !_world.InGame)
            {
                return;
            }

            long tick = Now;
            if (tick < _nextTick)
            {
                return;
            }
            _nextTick = tick + 200;

            if (!NetClient.Socket.IsConnected)
            {
                Stop("서버 연결 해제");
                _petRoster.Clear();
                _petRosterReceived = false;
                _petAttackTargets.Clear();
                _petBandageCureCooldown.Clear();
                _retreatingPets.Clear();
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

            if (Settings.UsePets)
            {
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
            }

            if (_world.Player.Gold > _lastGoldAmount)
            {
                _goldCollected += _world.Player.Gold - _lastGoldAmount;
            }
            _lastGoldAmount = _world.Player.Gold;

            if (Settings.StopAtPercent > 0 && Percent(_world.Player.Hits, _world.Player.HitsMax) <= Settings.StopAtPercent)
            {
                Stop("체력이 위험 기준 이하입니다");
                return;
            }

            if (_awaitingTargetCursor && Now > _cursorDeadline)
            {
                CancelPendingAutomaticTarget();
                ClearPendingTarget();
                State = AutoHuntState.Searching;
                _lastReason = "대상 지정 시간 초과";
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

            if (UpdateHealing())
            {
                return;
            }

            UpdateLoot();
            if (State == AutoHuntState.Looting)
            {
                return;
            }

            Mobile target = GetCurrentTarget();
            if (target == null && Now >= _nextScan)
            {
                _nextScan = Now + ScanIntervalMs;
                target = FindTarget();
                if (target != null)
                {
                    _targetSerial = target.Serial;
                    State = AutoHuntState.Moving;
                    _lastReason = "공격 가능한 대상을 찾았습니다";
                }
            }

            if (target == null)
            {
                State = AutoHuntState.Searching;
                _action = "주변 몬스터 탐색";
                if (Settings.ReturnToStart && _kills > 0)
                {
                    State = AutoHuntState.Returning;
                }
                return;
            }

            if (target.IsDead)
            {
                _kills++;
                _killedTargets[target.Serial] = Now + 12000;
                _targetSerial = 0;
                _attackRequestedTarget = 0;
                _discordanceTargetSerial = 0;
                _abilityTargetSerial = 0;
                State = AutoHuntState.Looting;
                return;
            }

            if (Settings.MoveToTarget && target.Distance > 1)
            {
                State = AutoHuntState.Moving;
                _action = "대상에게 이동";
                if (Now >= _nextPathAttempt)
                {
                    _nextPathAttempt = Now + 1500;
                    if (!_world.Player.Pathfinder.WalkTo(target.X, target.Y, target.Z, 1))
                    {
                        _blockedTargets[target.Serial] = Now + BlockedTargetTimeoutMs;
                        _targetSerial = 0;
                        _attackRequestedTarget = 0;
                        _lastReason = "경로를 찾지 못해 대상을 잠시 제외했습니다";
                        State = AutoHuntState.Searching;
                    }
                }
                return;
            }

            if (!Settings.MoveToTarget && target.Distance > 1)
            {
                _targetSerial = 0;
                _attackRequestedTarget = 0;
                State = AutoHuntState.Searching;
                _action = "제자리 사냥: 공격 거리 밖 대기";
                return;
            }

            if (Now < _nextAction || _awaitingTargetCursor)
            {
                return;
            }

            State = AutoHuntState.Combat;
            if (_attackRequestedTarget != target.Serial)
            {
                _attackRequestedTarget = target.Serial;
                _action = "일반 공격";
                PerformAutomaticAction(() => GameActions.Attack(_world, target.Serial));
                _nextAction = Now + ActionIntervalMs;
                return;
            }

            if (TryUseCombatAction(target))
            {
                return;
            }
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
                return UseBandage(_world.Player, AutoHuntState.Healing, "본체 회복");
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
                    if (petHealth <= Settings.PetStopAtPercent)
                    {
                        if (_retreatingPets.Add(pet.Serial))
                        {
                            SendAutomaticPetOrder(snapshot, AutoHuntPetOrder.Stop, 0);
                            SendAutomaticPetOrder(snapshot, AutoHuntPetOrder.Follow, 0);
                            _action = snapshot.Name + " 위험 대응: 공격 중단 및 복귀";
                            _lastReason = snapshot.Name + " 체력이 위험해 따라오기 명령을 보냈습니다";
                            _nextAction = Now + 900;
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
                    return UseBandage(poisoned.Value, AutoHuntState.Healing, poisoned.Key.Name + " 독 치료 붕대");
                }

                KeyValuePair<AutoHuntPetSnapshot, Mobile> injured = pets
                    .FirstOrDefault(pair => Percent(pair.Value.Hits, pair.Value.HitsMax) <= Settings.PetHealAtPercent);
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
                    if (_retreatingPets.Contains(entry.Value.Serial) && petHealth >= Settings.PetResumeAtPercent && !entry.Value.IsPoisoned)
                    {
                        _retreatingPets.Remove(entry.Value.Serial);
                        _petAttackTargets.Remove(entry.Value.Serial);
                        _lastReason = entry.Key.Name + " 회복 완료: 공격을 재개합니다";
                    }
                }
            }

            if (Settings.ManaRestAtPercent > 0 && Percent(_world.Player.Mana, _world.Player.ManaMax) <= Settings.ManaRestAtPercent)
            {
                int meditation = FindSkill("Meditation", "명상");
                if (meditation >= 0)
                {
                    State = AutoHuntState.Resting;
                    _action = "명상으로 마나 회복";
                    PerformAutomaticAction(() => GameActions.UseSkill(meditation));
                    _nextAction = Now + 5000;
                    return true;
                }
            }

            return false;
        }

        private bool TryUsePetSpell(AutoHuntPetSnapshot snapshot, Mobile pet, int[] spellIds, string action)
        {
            if (snapshot == null || pet == null || !IsPetSelected(snapshot.Serial) || !NetClient.Socket.IsConnected)
            {
                return false;
            }

            foreach (int spellId in spellIds)
            {
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(spellId);
                if (spell == null || spell.ID <= 0 || spell.TargetType != TargetType.Beneficial || _world.Player.Mana < spell.ManaCost || !HasMagerySpell(spellId))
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

        private bool HasMagerySpell(int spellId)
        {
            if (spellId < 1 || spellId > 64)
            {
                return false;
            }

            foreach (Item item in _world.Items.Values)
            {
                if (item.Graphic != 0x0EFA)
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
                    if (node is Item spell && spell.Amount == spellId)
                    {
                        return true;
                    }
                }
            }

            return false;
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
            if (Settings.UseDiscordance && _discordanceTargetSerial != target.Serial && Now >= _nextBardAction)
            {
                int discordance = FindSkill("Discordance", "불협화음");
                if (discordance >= 0)
                {
                    _nextBardAction = Now + 10000;
                    _discordanceTargetSerial = target.Serial;
                    State = AutoHuntState.Casting;
                    _action = "불협화음 사용";
                    BeginTargetedAction(TargetType.Harmful, target.Serial, () => GameActions.UseSkill(discordance));
                    return true;
                }
            }

            if (Settings.UsePets)
            {
                foreach (KeyValuePair<AutoHuntPetSnapshot, Mobile> entry in GetSelectedPetMobiles())
                {
                    AutoHuntPetSnapshot pet = entry.Key;
                    if (entry.Value == null || entry.Value.IsDead || _retreatingPets.Contains(pet.Serial))
                    {
                        continue;
                    }

                    if (!_petAttackTargets.TryGetValue(pet.Serial, out uint commandedTarget) || commandedTarget != target.Serial)
                    {
                        State = AutoHuntState.PetCommand;
                        _action = pet.Name + " 공격 명령";
                        SendAutomaticPetOrder(pet, AutoHuntPetOrder.Attack, target.Serial);
                        _nextAction = Now + ActionIntervalMs;
                        return true;
                    }
                }
            }

            if (Settings.UseMagery && Now >= _nextAction)
            {
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(Settings.SpellID);
                if (spell != null && spell.ID > 0 && spell.TargetType == TargetType.Harmful && _world.Player.Mana >= spell.ManaCost)
                {
                    State = AutoHuntState.Casting;
                    _action = "마법 시전: " + KoreanGameNames.Spell(spell.Name);
                    BeginTargetedAction(TargetType.Harmful, target.Serial, () => GameActions.CastSpell(spell.ID));
                    return true;
                }
            }

            if (Settings.UsePrimaryAbility && _abilityTargetSerial != target.Serial && _world.Player.PrimaryAbility != Ability.Invalid)
            {
                _abilityTargetSerial = target.Serial;
                _action = "무기 특수 기술";
                PerformAutomaticAction(() => GameActions.UsePrimaryAbility(_world));
                _nextAction = Now + ActionIntervalMs;
                return true;
            }

            return false;
        }

        private void BeginTargetedAction(TargetType type, uint serial, Action action)
        {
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
            foreach (uint serial in _killedTargets.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
            {
                _killedTargets.Remove(serial);
            }

            if (!Settings.LootGold)
            {
                if (State == AutoHuntState.Looting)
                {
                    State = AutoHuntState.Searching;
                }
                return;
            }

            if (_killedTargets.Count == 0 || now < _nextAction)
            {
                return;
            }

            foreach (uint killedSerial in _killedTargets.Keys.ToArray())
            {
                Item corpse = _world.CorpseManager.GetCorpseObject(killedSerial);
                if (corpse == null || !corpse.IsCorpse)
                {
                    continue;
                }

                if (corpse.Distance > 2)
                {
                    if (!Settings.MoveToTarget)
                    {
                        continue;
                    }

                    if (now >= _nextPathAttempt)
                    {
                        _nextPathAttempt = now + 1500;
                        if (!_world.Player.Pathfinder.WalkTo(corpse.X, corpse.Y, corpse.Z, 1))
                        {
                            _killedTargets[killedSerial] = now + BlockedTargetTimeoutMs;
                            State = AutoHuntState.Searching;
                            _lastReason = "시체까지 이동할 경로가 없습니다";
                            return;
                        }
                    }
                    State = AutoHuntState.Looting;
                    _action = "시체로 이동";
                    return;
                }

                if (!corpse.Opened && _openedCorpseSerial != corpse.Serial)
                {
                    _openedCorpseSerial = corpse.Serial;
                    _world.Player.AutoOpenedCorpses.Add(corpse.Serial);
                    State = AutoHuntState.Looting;
                    _action = "처치한 몬스터 시체 확인";
                    PerformAutomaticAction(() => GameActions.DoubleClick(_world, corpse.Serial));
                    _nextAction = now + ActionIntervalMs;
                    return;
                }

                Item gold = _world.Items.Values.FirstOrDefault(item => item.Container == corpse.Serial && item.Graphic == 0x0EED && !_lootRequests.Contains(item.Serial));
                if (gold != null)
                {
                    _lootRequests.Add(gold.Serial);
                    State = AutoHuntState.Looting;
                    _action = "골드 획득 요청";
                    PerformAutomaticAction(() => GameActions.GrabItem(_world, gold.Serial, gold.Amount));
                    _nextAction = now + ActionIntervalMs;
                    return;
                }
            }

            if (State == AutoHuntState.Looting)
            {
                State = AutoHuntState.Searching;
            }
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
                .Where(mobile => Settings.MoveToTarget || mobile.Distance <= 1)
                .Where(mobile => !_blockedTargets.ContainsKey(mobile.Serial))
                .OrderBy(mobile => mobile.Serial == _world.TargetManager.LastAttack ? 0 : 1)
                .ThenBy(mobile => mobile.Distance)
                .FirstOrDefault();
        }

        private Mobile GetCurrentTarget()
        {
            if (!_world.Mobiles.TryGetValue(_targetSerial, out Mobile target))
            {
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
                _targetSerial = 0;
                _attackRequestedTarget = 0;
                return null;
            }

            if (Distance(target.X, target.Y, Settings.CenterX, Settings.CenterY) > Settings.Radius)
            {
                _targetSerial = 0;
                _attackRequestedTarget = 0;
                return null;
            }

            return target;
        }

        private bool IsAttackable(Mobile mobile)
        {
            if (mobile == null || mobile == _world.Player || mobile.IsDead || mobile.IsHuman || mobile.IsRenamable || Settings.ExcludedGraphics.Contains(mobile.Graphic))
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

        private void SendAutomaticPetOrder(AutoHuntPetSnapshot snapshot, AutoHuntPetOrder order, uint targetSerial)
        {
            if (snapshot == null || !IsOwnedPetSerial(snapshot.Serial) || !NetClient.Socket.IsConnected)
            {
                return;
            }

            SendPetOrderRequest(snapshot.Serial, order, targetSerial);
        }

        private bool CanUseCursorTarget(uint serial, TargetType type)
        {
            if (type == TargetType.Harmful)
            {
                return _world.Mobiles.TryGetValue(serial, out Mobile target) && IsAttackable(target);
            }

            if (type == TargetType.Beneficial)
            {
                return serial == _world.Player.Serial || (Settings.UsePets && IsPetSelected(serial));
            }

            return false;
        }

        private void UpdateReturn()
        {
            if (_world.Player.X == _startX && _world.Player.Y == _startY)
            {
                Stop("사냥 종료 후 시작 위치로 복귀했습니다");
                return;
            }

            if (Now >= _nextPathAttempt)
            {
                _nextPathAttempt = Now + 1500;
                if (!_world.Player.Pathfinder.WalkTo(_startX, _startY, _startZ, 0))
                {
                    Stop("시작 위치로 돌아갈 경로가 없습니다");
                }
            }
        }

        private void ClearPendingTarget()
        {
            _awaitingTargetCursor = false;
            _targetForCursor = 0;
            _expectedTargetType = TargetType.Neutral;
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

        private int FindSkill(string english, string korean)
        {
            Skill skill = _world.Player.Skills.FirstOrDefault(item => item.Name == english || item.Name == korean || KoreanGameNames.Skill(item.Name) == korean);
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
