using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Network;

namespace ClassicUO.Game.UI.Gumps
{
    internal sealed class AutoHuntGump : RememberedAutomationGump
    {
        protected override bool HasExplicitCloseButton => true;
        private const int ButtonWarrior = 1;
        private const int ButtonArcher = 6;
        private const int ButtonMage = 2;
        private const int ButtonTamer = 3;
        private const int ButtonBard = 4;
        private const int ButtonHybrid = 5;
        private const int ButtonRadiusDown = 10;
        private const int ButtonRadiusUp = 11;
        private const int ButtonCenter = 12;
        private const int ButtonMovement = 13;
        private const int ButtonReturn = 14;
        private const int ButtonMagery = 15;
        private const int ButtonSpell = 16;
        private const int ButtonPets = 17;
        private const int ButtonDiscordance = 18;
        private const int ButtonBandage = 19;
        private const int ButtonExclude = 21;
        private const int ButtonPrimaryAbility = 22;
        private const int ButtonAllowTargetType = 23;
        private const int ButtonTargetFilter = 24;
        private const int ButtonBardSettings = 25;
        private const int ButtonBasicAttack = 26;
        private const int ButtonRangeDown = 27;
        private const int ButtonRangeUp = 28;
        private const int ButtonMaintainRange = 29;
        private const int ButtonMeleeAttack = 34;
        private const int ButtonRangedAttack = 35;
        private const int ButtonStartPause = 30;
        private const int ButtonStop = 31;
        private const int ButtonToggleSettings = 32;
        private const int ButtonClose = 36;
        private const int TabCombat = 40, TabMagic = 41, TabRecovery = 42, TabLoot = 43;
        private int _tab = TabCombat;
        private readonly Dictionary<int, NiceButton> _buttons = new Dictionary<int, NiceButton>();
        private readonly Dictionary<int, ResizePic> _frames = new Dictionary<int, ResizePic>();
        private readonly Dictionary<int, string> _labels = new Dictionary<int, string>();

        private readonly Profile _ownerProfile;
        private readonly Label _status;
        private readonly Label _reason;
        private readonly Label _compactStatus;
        private bool MobileCompact => _compactMode && UnityEngine.Application.isMobilePlatform;
        private bool _layoutDirty = true;
        private readonly Label _settings;
        private readonly Label _title;
        private readonly ResizePic _background;
        private readonly List<NiceButton> _configurationButtons = new List<NiceButton>();
        private NiceButton _startPauseButton;
        private NiceButton _stopButton;
        private NiceButton _toggleSettingsButton;
        private bool _compactMode;
        private bool _wasActive;
        private long _nextRefresh;

        public AutoHuntGump(World world) : base(world, 0, 0)
        {
            _ownerProfile = ProfileManager.CurrentProfile;
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            WantUpdateSize = false;
            Width = 360;
            Height = 340;
            X = 24;
            Y = 45;

            Add(_background = new ResizePic(0x0BB8) { Width = Width, Height = Height });
            _title = AddLabel("자동사냥 설정", 16, 10, 0x0481, 1);
            _toggleSettingsButton = AddButton("접기", 188, 8, 64, 26, ButtonToggleSettings);
            AddButton("닫기", 258, 8, 65, 26, ButtonClose);
            AddButton("전투", 12, 42, 79, 28, TabCombat);
            AddButton("마법·기술", 97, 42, 79, 28, TabMagic);
            AddButton("회복·펫", 182, 42, 79, 28, TabRecovery);
            AddButton("대상", 267, 42, 79, 28, TabLoot);
            AddButton("전사", 12, 42, 50, 25, ButtonWarrior);
            AddButton("궁수", 67, 42, 50, 25, ButtonArcher);
            AddButton("마법사", 122, 42, 50, 25, ButtonMage);
            AddButton("테이머", 177, 42, 50, 25, ButtonTamer);
            AddButton("바드", 232, 42, 50, 25, ButtonBard);
            AddButton("혼합", 287, 42, 50, 25, ButtonHybrid);

            AddButton("반경 −", 12, 75, 70, 26, ButtonRadiusDown);
            AddButton("반경 +", 88, 75, 70, 26, ButtonRadiusUp);
            AddButton("중심 위치 설정", 166, 75, 172, 26, ButtonCenter);
            AddButton("이동 사냥", 12, 108, 158, 26, ButtonMovement);
            AddButton("시작 위치 복귀", 178, 108, 160, 26, ButtonReturn);
            AddButton("주문 사용", 12, 141, 158, 26, ButtonMagery);
            AddButton("주문 아이콘 등록", 178, 141, 160, 26, ButtonSpell);
            AddButton("펫 관리", 12, 174, 158, 26, ButtonPets);
            AddButton("불협화음", 178, 174, 160, 26, ButtonDiscordance);
            AddButton("붕대 회복", 12, 207, 158, 26, ButtonBandage);
            AddButton("무기 특수 기술", 12, 240, 158, 26, ButtonPrimaryAbility);
            AddButton("대상 제외", 178, 240, 158, 26, ButtonExclude);
            AddButton("대상 종류 추가", 12, 273, 158, 26, ButtonAllowTargetType);
            AddButton("대상 목록 필터", 178, 273, 160, 26, ButtonTargetFilter);
            AddButton("바드·마스터리·우선순위", 12, 306, 326, 28, ButtonBardSettings);
            AddButton("일반 공격", 12, 340, 158, 27, ButtonBasicAttack);
            AddButton("거리 −", 106, 340, 50, 27, ButtonRangeDown);
            AddButton("거리 +", 162, 340, 50, 27, ButtonRangeUp);
            AddButton("거리 유지", 218, 340, 160, 27, ButtonMaintainRange);
            AddButton("근접 공격", 12, 376, 158, 27, ButtonMeleeAttack);
            AddButton("원거리 공격", 178, 376, 160, 27, ButtonRangedAttack);
            _startPauseButton = AddButton("시작 / 일시정지", 12, 412, 158, 30, ButtonStartPause);
            _stopButton = AddButton("중지", 178, 412, 160, 30, ButtonStop);

            _settings = new Label(string.Empty, true, 0x0481, 330, 1)
            {
                X = 15,
                Y = 448
            };
            Add(_settings);
            _status = new Label(string.Empty, true, 0x0481, 330, 1)
            {
                X = 15,
                Y = 548
            };
            Add(_status);
            _reason = AddLabel(string.Empty, 15, 170, 0x0481, 1);
            _compactStatus = new Label(string.Empty, true, 0x0481, 228, 1, FontStyle.Cropped)
                { X = 8, Y = 70, IsVisible = false, AcceptMouseInput = false };
            Add(_compactStatus);

            UpdateText();
            RestoreWindowPosition();
        }

        public override void Update()
        {
            base.Update();
            if (IsDisposed) return;
            if (_ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
            if (now > _nextRefresh)
            {
                _nextRefresh = now + 500;
                UpdateText();
            }
        }

        public override void OnButtonClick(int buttonID)
        {
            if (_ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            if (IsDisposed || !_buttons.TryGetValue(buttonID, out NiceButton pressed)
                || !pressed.IsVisible || !pressed.IsEnabled) return;
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            if (World.AutoHuntManager.IsActive && IsSessionLockedButton(buttonID)) return;
            _layoutDirty = true;
            switch (buttonID)
            {
                case ButtonClose: Dispose(); return;
                case TabCombat: case TabMagic: case TabRecovery: case TabLoot: _tab = buttonID; break;
                case ButtonWarrior: settings.ApplyPreset(AutoHuntPreset.Warrior); break;
                case ButtonArcher: settings.ApplyPreset(AutoHuntPreset.Archer); break;
                case ButtonMage: settings.ApplyPreset(AutoHuntPreset.Mage); break;
                case ButtonTamer: settings.ApplyPreset(AutoHuntPreset.Tamer); break;
                case ButtonBard: settings.ApplyPreset(AutoHuntPreset.Bard); break;
                case ButtonHybrid: settings.ApplyPreset(AutoHuntPreset.Hybrid); break;
                case ButtonRadiusDown: settings.Radius = Clamp(settings.Radius - 1, 5, 18); break;
                case ButtonRadiusUp: settings.Radius = Clamp(settings.Radius + 1, 5, 18); break;
                case ButtonCenter: World.AutoHuntManager.SetCenterToPlayer(); break;
                case ButtonMovement: settings.MoveToTarget = !settings.MoveToTarget; break;
                case ButtonReturn: settings.ReturnToStart = !settings.ReturnToStart; break;
                case ButtonMagery: settings.UseMagery = !settings.UseMagery; break;
                case ButtonSpell:
                {
                    AutoHuntSpellPickerGump spellPicker = UIManager.GetGump<AutoHuntSpellPickerGump>();
                    if (spellPicker == null) UIManager.Add(new AutoHuntSpellPickerGump(World, null, 0, false));
                    else spellPicker.BringOnTop();
                    break;
                }
                case ButtonPets:
                {
                    World.AutoHuntManager.RefreshPetRoster();
                    AutoHuntPetGump petGump = UIManager.GetGump<AutoHuntPetGump>();
                    if (petGump == null)
                    {
                        UIManager.Add(new AutoHuntPetGump(World));
                    }
                    else
                    {
                        petGump.BringOnTop();
                    }
                    break;
                }
                case ButtonDiscordance: settings.UseDiscordance = !settings.UseDiscordance; break;
                case ButtonBandage: settings.UseBandages = !settings.UseBandages; break;
                case ButtonPrimaryAbility: settings.UsePrimaryAbility = !settings.UsePrimaryAbility; break;
                case ButtonExclude: World.AutoHuntManager.ExcludeCurrentTarget(); break;
                case ButtonAllowTargetType: World.AutoHuntManager.AddCurrentTargetType(); break;
                case ButtonTargetFilter: World.AutoHuntManager.ToggleAllowedGraphics(); break;
                case ButtonBardSettings:
                {
                    AutoHuntBardGump bard = UIManager.GetGump<AutoHuntBardGump>();
                    if (bard == null) UIManager.Add(new AutoHuntBardGump(World));
                    else bard.BringOnTop();
                    break;
                }
                case ButtonBasicAttack: settings.UseBasicAttack = !settings.UseBasicAttack; break;
                case ButtonRangeDown: settings.PreferredCombatRange = Clamp(settings.PreferredCombatRange - 1, 1, 10); break;
                case ButtonRangeUp: settings.PreferredCombatRange = Clamp(settings.PreferredCombatRange + 1, 1, 10); break;
                case ButtonMaintainRange: settings.MaintainCombatRange = !settings.MaintainCombatRange; break;
                case ButtonMeleeAttack: settings.UseMeleeAttack = !settings.UseMeleeAttack; break;
                case ButtonRangedAttack: settings.UseRangedAttack = !settings.UseRangedAttack; break;
                case ButtonToggleSettings:
                    _compactMode = !_compactMode;
                    break;
                case ButtonStartPause:
                    if (World.AutoHuntManager.State == AutoHuntState.Paused)
                    {
                        World.AutoHuntManager.Resume();
                    }
                    else if (World.AutoHuntManager.IsRunning)
                    {
                        World.AutoHuntManager.Pause("사용자가 일시정지했습니다", recallPets: true);
                    }
                    else
                    {
                        World.AutoHuntManager.Start();
                    }
                    break;
                case ButtonStop: World.AutoHuntManager.Stop("사용자가 중지했습니다"); break;
            }

            UpdateText();
            ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
        }

        private static bool IsSessionLockedButton(int id)
        {
            return id == ButtonRadiusDown || id == ButtonRadiusUp || id == ButtonCenter
                || id == ButtonWarrior || id == ButtonArcher || id == ButtonMage
                || id == ButtonTamer || id == ButtonBard || id == ButtonHybrid;
        }

        private void CycleSpell(AutoHuntSettings settings)
        {
            int candidate = settings.SpellID;
            for (int i = 0; i < 799; i++)
            {
                candidate = candidate >= 799 ? 1 : candidate + 1;
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(candidate);
                if (spell != null && spell.ID > 0 && spell.TargetType == TargetType.Harmful)
                {
                    if (spell.ID == candidate && World.AutoHuntManager.CanSelectSpell(candidate))
                    {
                        settings.SpellID = spell.ID;
                        return;
                    }
                }
            }
        }

        private void UpdateText()
        {
            bool active = World.AutoHuntManager.IsActive;
            if (active && !_wasActive)
            {
                _compactMode = true;
                _layoutDirty = true;
            }
            else if (!active && _wasActive)
            {
                _compactMode = false;
                _layoutDirty = true;
            }
            _wasActive = active;
            if (_layoutDirty)
            {
                ApplyCompactMode();
                _layoutDirty = false;
            }

            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            int registeredSpells = settings.ActionPriority.Count(rule => rule != null && rule.Action == AutoHuntActionId.AttackSpell && rule.SpellID > 0);
            int registeredSkills = settings.ActionPriority.Count(rule => rule != null && rule.Action == AutoHuntActionId.RegisteredSkill);
            var hunt = World.AutoHuntManager;
            if (MobileCompact)
            {
                SetText(_compactStatus, $"{hunt.StatusTitle} · {hunt.Kills:N0}마리 · {hunt.StatusDetail}");
            }
            else if (_compactMode)
            {
                var player = World.Player;
                SetText(_status, $"상태: {hunt.StatusTitle}  /  {hunt.StatusElapsedText}\n대상: {hunt.StatusTargetName}\n행동: {hunt.StatusDetail}\n처치 {hunt.Kills:N0}  /  전리품 서버 자동 습득\n체력 {player?.Hits ?? 0}/{player?.HitsMax ?? 0}  마나 {player?.Mana ?? 0}/{player?.ManaMax ?? 0}  무게 {player?.Weight ?? 0}/{player?.WeightMax ?? 0}");
            }
            else
            {
                SetText(_status, $"반경 {settings.Radius} / 거리 {settings.PreferredCombatRange} / 주문 {registeredSpells} / 기술 {registeredSkills}\n상태: {hunt.StatusTitle}");
            }
            SetText(_reason, "최근 안내: " + (string.IsNullOrEmpty(hunt.LastReason) ? "없음" : hunt.LastReason));
            _reason.Y = _status.Y + _status.Height + 6;
            int requiredHeight = MobileCompact ? 94 : Math.Max(_compactMode ? 200 : 340, _reason.Y + _reason.Height + 12);
            if (Height != requiredHeight)
            {
                Height = _background.Height = requiredHeight;
                SetInScreen();
            }
            SetToggle(ButtonMovement, settings.MoveToTarget);
            SetToggle(ButtonReturn, settings.ReturnToStart);
            SetToggle(ButtonMagery, settings.UseMagery);
            SetToggle(ButtonDiscordance, settings.UseDiscordance);
            SetToggle(ButtonBandage, settings.UseBandages);
            SetToggle(ButtonPrimaryAbility, settings.UsePrimaryAbility);
            SetToggle(ButtonTargetFilter, settings.UseAllowedGraphics);
            SetToggle(ButtonBasicAttack, settings.UseBasicAttack);
            SetToggle(ButtonMeleeAttack, settings.UseMeleeAttack);
            SetToggle(ButtonRangedAttack, settings.UseRangedAttack);
            SetToggle(ButtonMaintainRange, settings.MaintainCombatRange);
            int[] presets = { ButtonWarrior, ButtonArcher, ButtonMage, ButtonTamer, ButtonBard, ButtonHybrid };
            AutoHuntPreset[] values = { AutoHuntPreset.Warrior, AutoHuntPreset.Archer, AutoHuntPreset.Mage, AutoHuntPreset.Tamer, AutoHuntPreset.Bard, AutoHuntPreset.Hybrid };
            for (int i = 0; i < presets.Length; i++) SetToggle(presets[i], settings.Preset == values[i], false);
            bool awaitingApproval = hunt.IsAwaitingServerSession;
            _startPauseButton.IsEnabled = !awaitingApproval && !hunt.IsAwaitingServerStop;
            _stopButton.IsEnabled = active;
            foreach (NiceButton button in _configurationButtons)
                if (IsSessionLockedButton(button.ButtonParameter)) button.IsEnabled = !active;
            SetText(_startPauseButton.TextLabel, hunt.IsAwaitingServerStop ? "중지 확인 중" : awaitingApproval ? "승인 대기" : hunt.State == AutoHuntState.Paused ? "재개" : hunt.IsRunning ? "일시정지" : "사냥 시작");
        }

        private static void SetText(Label label, string value)
        {
            if (label.Text != value) label.Text = value;
        }

        private Label AddLabel(string text, int x, int y, ushort hue, byte font)
        {
            var label = new Label(text, true, hue, 330, font) { X = x, Y = y };
            Add(label);
            return label;
        }

        private NiceButton AddButton(string text, int x, int y, int width, int height, int id)
        {
            var frame = new ResizePic(0x13BE) { X = x, Y = y, Width = width, Height = height, AcceptMouseInput = false };
            Add(frame);
            var button = new NiceButton(x, y, width, height, ButtonAction.Activate, text, groupnumber: id, hue: 0x0481, font: 1)
            {
                ButtonParameter = id,
                RequireReleaseInside = true
            };
            Add(button);
            _buttons[id] = button;
            _frames[id] = frame;
            _labels[id] = text;
            if (id != ButtonStartPause && id != ButtonStop && id != ButtonToggleSettings && id != ButtonClose && id < TabCombat)
            {
                _configurationButtons.Add(button);
            }

            return button;
        }

        private void SetToggle(int id, bool enabled, bool showText = true)
        {
            NiceButton button = _buttons[id];
            button.IsSelected = enabled;
            if (showText) SetText(button.TextLabel, _labels[id] + (enabled ? " 켜짐" : " 꺼짐"));
        }

        private void Place(int id, int x, int y, int w, int h, bool visible = true)
        {
            NiceButton button = _buttons[id];
            ResizePic frame = _frames[id];
            button.X = frame.X = x;
            button.Y = frame.Y = y;
            button.Width = frame.Width = w;
            button.Height = frame.Height = h;
            button.IsVisible = frame.IsVisible = visible;
            button.WantUpdateSize = false;
            button.TextLabel.Y = Math.Max(0, (h - button.TextLabel.Height) / 2);
        }

        private void ApplyCompactMode()
        {
            foreach (NiceButton button in _configurationButtons)
                Place(button.ButtonParameter, button.X, button.Y, button.Width, button.Height, false);
            for (int id = TabCombat; id <= TabLoot; id++)
            {
                Place(id, 12 + (id - TabCombat) * 85, 42, 79, 28, !_compactMode);
                _buttons[id].IsSelected = id == _tab;
            }

            _settings.IsVisible = false;
            _background.Height = Height = _compactMode ? 200 : 340;
            _background.Width = Width = MobileCompact ? 244 : 360;
            _status.IsVisible = _reason.IsVisible = !MobileCompact;
            _compactStatus.IsVisible = MobileCompact;
            SetText(_title, _compactMode ? "자동사냥" : "자동사냥 설정");
            SetText(_toggleSettingsButton.TextLabel, _compactMode ? "설정" : "접기");
            Place(ButtonToggleSettings, 188, 8, 64, 26);
            Place(ButtonClose, 258, 8, 65, 26);
            if (MobileCompact)
            {
                Place(ButtonToggleSettings, 112, 5, 64, 29);
                Place(ButtonClose, 180, 5, 58, 29);
                Place(ButtonStartPause, 6, 37, 112, 30);
                Place(ButtonStop, 124, 37, 114, 30);
            }
            else if (_compactMode)
            {
                Place(ButtonStartPause, 12, 40, 158, 30);
                Place(ButtonStop, 178, 40, 160, 30);
                _status.Y = 76;
            }
            else
            {
                if (_tab == TabCombat)
                {
                    int[] presets = { ButtonWarrior, ButtonArcher, ButtonMage, ButtonTamer, ButtonBard, ButtonHybrid };
                    for (int i = 0; i < presets.Length; i++) Place(presets[i], 12 + i * 55, 76, 50, 25);
                    Place(ButtonRadiusDown, 12, 107, 70, 26);
                    Place(ButtonRadiusUp, 88, 107, 70, 26);
                    Place(ButtonCenter, 166, 107, 172, 26);
                    Place(ButtonMovement, 12, 139, 158, 26);
                    Place(ButtonReturn, 178, 139, 160, 26);
                    Place(ButtonBasicAttack, 12, 171, 158, 26);
                    Place(ButtonMaintainRange, 178, 171, 160, 26);
                    Place(ButtonMeleeAttack, 12, 203, 158, 26);
                    Place(ButtonRangedAttack, 178, 203, 160, 26);
                    Place(ButtonRangeDown, 12, 235, 70, 26);
                    Place(ButtonRangeUp, 88, 235, 70, 26);
                }
                else if (_tab == TabMagic)
                {
                    Place(ButtonMagery, 12, 80, 158, 30);
                    Place(ButtonSpell, 178, 80, 160, 30);
                    Place(ButtonPrimaryAbility, 12, 116, 326, 30);
                    Place(ButtonBardSettings, 12, 152, 326, 30);
                    Place(ButtonDiscordance, 12, 188, 326, 30);
                }
                else if (_tab == TabRecovery)
                {
                    Place(ButtonPets, 12, 80, 326, 30);
                    Place(ButtonBandage, 12, 116, 326, 30);
                    Place(ButtonBardSettings, 12, 152, 326, 30);
                }
                else
                {
                    Place(ButtonExclude, 12, 80, 158, 30);
                    Place(ButtonAllowTargetType, 178, 80, 160, 30);
                    Place(ButtonTargetFilter, 12, 116, 326, 30);
                }
                Place(ButtonStartPause, 12, 266, 158, 30);
                Place(ButtonStop, 178, 266, 160, 30);
                _status.Y = 300;
            }
            SetInScreen();
        }

        private static string OnOff(bool enabled) => enabled ? "켜짐" : "꺼짐";

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
