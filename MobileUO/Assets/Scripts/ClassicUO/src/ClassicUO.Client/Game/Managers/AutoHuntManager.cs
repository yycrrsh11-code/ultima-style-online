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
        private long _startedAt;
        private uint _targetSerial;
        private uint _attackRequestedTarget;
        private uint _petSerial;
        private uint _petCommandTargetSerial;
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
            _petCommandTargetSerial = 0;
            _discordanceTargetSerial = 0;
            _petSerial = Settings.UsePets ? (FindOwnedPet()?.Serial ?? 0u) : 0u;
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
            return true;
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

            if (_petSerial != 0 && (!_world.Mobiles.TryGetValue(_petSerial, out Mobile activePet) || activePet.IsDead))
            {
                Stop("사냥용 펫이 사망했거나 월드에서 사라졌습니다");
                return;
            }

            if (Settings.UsePets && _petSerial == 0)
            {
                _petSerial = FindOwnedPet()?.Serial ?? 0u;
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
                _petCommandTargetSerial = 0;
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

            Mobile pet = Settings.UsePets ? FindOwnedPet() : null;
            if (pet != null)
            {
                if (pet.IsDead)
                {
                    Stop("사냥용 펫 사망");
                    return true;
                }

                int petHealth = Percent(pet.Hits, pet.HitsMax);
                if (petHealth <= Settings.PetStopAtPercent)
                {
                    Stop("펫 체력이 위험 기준 이하입니다");
                    return true;
                }

                if (Settings.UseBandages && petHealth <= Settings.PetHealAtPercent)
                {
                    return UseBandage(pet, AutoHuntState.Healing, "펫 수의학 회복");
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

            if (Settings.UsePets && _petSerial != 0 && FindOwnedPet() != null && target.Serial != _petCommandTargetSerial)
            {
                State = AutoHuntState.PetCommand;
                _action = "펫 공격 명령";
                _petCommandTargetSerial = target.Serial;
                BeginTargetedAction(TargetType.Harmful, target.Serial, () => GameActions.Say("All Kill"));
                return true;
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

        private Mobile FindOwnedPet()
        {
            if (_petSerial != 0 && _world.Mobiles.TryGetValue(_petSerial, out Mobile pet) && pet.IsRenamable && pet.NotorietyFlag == NotorietyFlag.Ally)
            {
                return pet;
            }

            return _world.Mobiles.Values.FirstOrDefault(mobile => mobile != _world.Player && mobile.IsRenamable && mobile.NotorietyFlag == NotorietyFlag.Ally && !IsPartyMember(mobile.Serial));
        }

        private bool CanUseCursorTarget(uint serial, TargetType type)
        {
            if (type == TargetType.Harmful)
            {
                return _world.Mobiles.TryGetValue(serial, out Mobile target) && IsAttackable(target);
            }

            if (type == TargetType.Beneficial)
            {
                return serial == _world.Player.Serial || FindOwnedPet()?.Serial == serial;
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
