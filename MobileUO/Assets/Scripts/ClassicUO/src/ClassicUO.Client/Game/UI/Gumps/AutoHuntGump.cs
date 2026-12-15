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
    internal sealed class AutoHuntGump : Gump
    {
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
        private const int ButtonLootGold = 20;
        private const int ButtonExclude = 21;
        private const int ButtonPrimaryAbility = 22;
        private const int ButtonAllowTargetType = 23;
        private const int ButtonTargetFilter = 24;
        private const int ButtonBardSettings = 25;
        private const int ButtonBasicAttack = 26;
        private const int ButtonRangeDown = 27;
        private const int ButtonRangeUp = 28;
        private const int ButtonMaintainRange = 29;
        private const int ButtonLootSettings = 33;
        private const int ButtonMeleeAttack = 34;
        private const int ButtonRangedAttack = 35;
        private const int ButtonStartPause = 30;
        private const int ButtonStop = 31;
        private const int ButtonToggleSettings = 32;

        private readonly Label _status;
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
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            Width = 360;
            Height = 640;
            X = 24;
            Y = 45;

            Add(_background = new ResizePic(0x0BB8) { Width = Width, Height = Height });
            _title = AddLabel("자동사냥 설정", 16, 10, 0x0481, 1);
            _toggleSettingsButton = AddButton("간단히", 230, 8, 108, 24, ButtonToggleSettings);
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
            AddButton("골드 자동 획득", 178, 207, 160, 26, ButtonLootGold);
            AddButton("무기 특수 기술", 12, 240, 158, 26, ButtonPrimaryAbility);
            AddButton("선택 몬스터 제외", 178, 240, 160, 26, ButtonExclude);
            AddButton("선택 몬스터 종류 추가", 12, 273, 158, 26, ButtonAllowTargetType);
            AddButton("대상 목록 필터", 178, 273, 160, 26, ButtonTargetFilter);
            AddButton("바드·마스터리·우선순위", 12, 306, 326, 28, ButtonBardSettings);
            AddButton("일반 공격", 12, 340, 88, 27, ButtonBasicAttack);
            AddButton("거리 −", 106, 340, 50, 27, ButtonRangeDown);
            AddButton("거리 +", 162, 340, 50, 27, ButtonRangeUp);
            AddButton("거리 유지", 218, 340, 70, 27, ButtonMaintainRange);
            AddButton("전리품", 294, 340, 44, 27, ButtonLootSettings);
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
            _status = new Label(string.Empty, true, 0x03B2, 330, 1)
            {
                X = 15,
                Y = 548
            };
            Add(_status);

            UpdateText();
            SetInScreen();
        }

        public override void Update()
        {
            base.Update();
            long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
            if (now > _nextRefresh)
            {
                _nextRefresh = now + 500;
                UpdateText();
            }
        }

        public override void OnButtonClick(int buttonID)
        {
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            switch (buttonID)
            {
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
                case ButtonLootGold: settings.LootGold = !settings.LootGold; break;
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
                case ButtonLootSettings:
                {
                    AutoHuntLootGump loot = UIManager.GetGump<AutoHuntLootGump>();
                    if (loot == null) UIManager.Add(new AutoHuntLootGump(World));
                    else loot.BringOnTop();
                    break;
                }
                case ButtonToggleSettings:
                    _compactMode = !_compactMode;
                    ApplyCompactMode();
                    break;
                case ButtonStartPause:
                    if (World.AutoHuntManager.State == AutoHuntState.Paused)
                    {
                        World.AutoHuntManager.Resume();
                    }
                    else if (World.AutoHuntManager.IsRunning)
                    {
                        World.AutoHuntManager.Pause("사용자가 일시정지했습니다");
                    }
                    else
                    {
                        World.AutoHuntManager.Start();
                    }
                    break;
                case ButtonStop: World.AutoHuntManager.Stop("사용자가 중지했습니다"); break;
            }

            UpdateText();
        }

        public override void Dispose()
        {
            if (!IsDisposed && World.AutoHuntManager.IsRunning)
            {
                World.AutoHuntManager.Pause("자동사냥 창을 닫아 일시정지했습니다");
            }

            base.Dispose();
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
            }
            else if (!active)
            {
                _compactMode = false;
            }
            _wasActive = active;
            ApplyCompactMode();

            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            int registeredSpells = settings.ActionPriority.Count(rule => rule != null && rule.Action == AutoHuntActionId.AttackSpell && rule.SpellID > 0);
            int registeredSkills = settings.ActionPriority.Count(rule => rule != null && rule.Action == AutoHuntActionId.RegisteredSkill);
            _settings.Text = $"반경 {settings.Radius}타일 중심 ({settings.CenterX},{settings.CenterY}) / 이동 {OnOff(settings.MoveToTarget)} 복귀 {OnOff(settings.ReturnToStart)}\n일반 공격 {OnOff(settings.UseBasicAttack)} 근접 {OnOff(settings.UseMeleeAttack)} 원거리 {OnOff(settings.UseRangedAttack)}\n전투 거리 {settings.PreferredCombatRange}타일 유지 {OnOff(settings.MaintainCombatRange)} / 무기 기술 {OnOff(settings.UsePrimaryAbility)}\n주문 사용 {OnOff(settings.UseMagery)}: {registeredSpells}개 등록 / 기술 {registeredSkills}개 등록 / 펫 {OnOff(settings.UsePets)}\n바드 {OnOff(settings.UseDiscordance || settings.UsePeacemaking || settings.UseProvocation)} 붕대 {OnOff(settings.UseBandages)} 골드 {OnOff(settings.LootGold)} / 대상 목록 {OnOff(settings.UseAllowedGraphics)} ({settings.AllowedGraphics.Count}종)";
            _status.Text = World.AutoHuntManager.GetStatusText();
        }

        private Label AddLabel(string text, int x, int y, ushort hue, byte font)
        {
            var label = new Label(text, true, hue, 330, font) { X = x, Y = y };
            Add(label);
            return label;
        }

        private NiceButton AddButton(string text, int x, int y, int width, int height, int id)
        {
            var button = new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1)
            {
                ButtonParameter = id
            };
            Add(button);
            if (id != ButtonStartPause && id != ButtonStop && id != ButtonToggleSettings)
            {
                _configurationButtons.Add(button);
            }

            return button;
        }

        private void ApplyCompactMode()
        {
            foreach (NiceButton button in _configurationButtons)
            {
                button.IsVisible = !_compactMode;
            }

            _settings.IsVisible = !_compactMode;
            _background.Height = _compactMode ? 190 : 640;
            Height = _compactMode ? 190 : 640;
            _title.Text = _compactMode ? "자동사냥" : "자동사냥 설정";
            _toggleSettingsButton.TextLabel.Text = _compactMode ? "설정 열기" : "간단히";

            if (_compactMode)
            {
                _startPauseButton.X = 12;
                _startPauseButton.Y = 42;
                _startPauseButton.Width = 100;
                _startPauseButton.Height = 26;
                _stopButton.X = 120;
                _stopButton.Y = 42;
                _stopButton.Width = 100;
                _stopButton.Height = 26;
                _toggleSettingsButton.X = 228;
                _toggleSettingsButton.Y = 42;
                _toggleSettingsButton.Width = 110;
                _toggleSettingsButton.Height = 26;
                _status.X = 15;
                _status.Y = 78;
            }
            else
            {
                _startPauseButton.X = 12;
                _startPauseButton.Y = 412;
                _startPauseButton.Width = 158;
                _startPauseButton.Height = 30;
                _stopButton.X = 178;
                _stopButton.Y = 412;
                _stopButton.Width = 160;
                _stopButton.Height = 30;
                _toggleSettingsButton.X = 230;
                _toggleSettingsButton.Y = 8;
                _toggleSettingsButton.Width = 108;
                _toggleSettingsButton.Height = 24;
                _status.X = 15;
                _status.Y = 548;
            }

            SetInScreen();
        }

        private static string OnOff(bool enabled) => enabled ? "켜짐" : "꺼짐";

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
