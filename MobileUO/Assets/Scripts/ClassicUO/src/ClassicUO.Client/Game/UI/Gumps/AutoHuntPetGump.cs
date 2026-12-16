using System;
using System.Collections.Generic;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps
{
    internal sealed class AutoHuntPetGump : RememberedAutomationGump
    {
        protected override bool HasExplicitCloseButton => true;
        private const int ButtonUsePets = 1;
        private const int ButtonStopOnDeath = 2;
        private const int ButtonRefresh = 3;
        private const int ButtonBandage = 4;
        private const int ButtonHealSpells = 5;
        private const int ButtonCureSpells = 6;
        private const int ButtonHealDown = 10;
        private const int ButtonHealUp = 11;
        private const int ButtonDangerDown = 12;
        private const int ButtonDangerUp = 13;
        private const int ButtonResumeDown = 14;
        private const int ButtonResumeUp = 15;
        private const int ButtonBodyHealDown = 16;
        private const int ButtonBodyHealUp = 17;
        private const int ButtonBodyDangerDown = 18;
        private const int ButtonBodyDangerUp = 19;
        private const int ButtonOrderCycle = 20;
        private const int ButtonExecuteOrder = 21;
        private const int ButtonReturnSelected = 22;
        private const int ButtonReturnAll = 23;
        private const int ButtonPreviousPage = 24;
        private const int ButtonNextPage = 25;
        private const int ButtonSelectBase = 100;
        private const int ButtonClose = 26;
        private const int ButtonAttackBase = 110;
        private const int ButtonFollowBase = 120;
        private const int ButtonReturnBase = 130;
        private const int PetRowsPerPage = 3;
        private const int HealthBarWidth = 92;

        private readonly Label _title;
        private readonly Label _options;
        private readonly Label _pets;
        private readonly Label _status;
        private readonly ResizePic _background;
        private readonly List<Label> _petRows = new List<Label>(PetRowsPerPage);
        private readonly List<NiceButton> _petSelectButtons = new List<NiceButton>(PetRowsPerPage);
        private readonly Label[] _petHealthLabels = new Label[PetRowsPerPage];
        private readonly ColorBox[] _petHealthTracks = new ColorBox[PetRowsPerPage];
        private readonly ColorBox[] _petHealthBars = new ColorBox[PetRowsPerPage];
        private readonly NiceButton[] _petAttackButtons = new NiceButton[PetRowsPerPage];
        private readonly NiceButton[] _petFollowButtons = new NiceButton[PetRowsPerPage];
        private readonly NiceButton[] _petReturnButtons = new NiceButton[PetRowsPerPage];
        private readonly uint[] _visiblePetSerials = new uint[PetRowsPerPage];
        private readonly Dictionary<int, uint> _pressedPetSerials = new Dictionary<int, uint>();
        private readonly Profile _ownerProfile;
        private readonly NiceButton _usePetsButton;
        private readonly NiceButton _stopOnDeathButton;
        private readonly NiceButton _bandageButton;
        private readonly NiceButton _healSpellsButton;
        private readonly NiceButton _cureSpellsButton;
        private readonly NiceButton _orderButton;
        private readonly NiceButton _previousPageButton;
        private readonly NiceButton _nextPageButton;
        private AutoHuntPetOrder _order = AutoHuntPetOrder.Follow;
        private int _page;
        private long _nextRefresh;
        private readonly List<Control> _mobileOptions = new List<Control>();
        private readonly List<Control> _mobileRoster = new List<Control>();
        private NiceButton _mobilePageButton;
        private bool _mobileSettings;

        public AutoHuntPetGump(World world) : base(world, 0, 0)
        {
            _ownerProfile = ProfileManager.CurrentProfile;
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            WantUpdateSize = false;
            Width = 370;
            Height = 530;
            X = 24;
            Y = 45;

            Add(_background = new ResizePic(0x0BB8) { Width = Width, Height = Height });
            _title = AddLabel("테이머 펫 관리", 12, 8, 0x0481, 1);
            _mobilePageButton = AddButton("갱신", 220, 8, 66, 25, ButtonRefresh);
            AddButton("닫기", 292, 8, 64, 25, ButtonClose);
            _usePetsButton = AddButton("펫 사냥", 12, 38, 108, 25, ButtonUsePets);
            _stopOnDeathButton = AddButton("사망 중단", 126, 38, 108, 25, ButtonStopOnDeath);
            _orderButton = AddButton("현재 명령", 240, 38, 116, 25, ButtonOrderCycle);
            _bandageButton = AddButton("수의학 붕대", 12, 68, 108, 25, ButtonBandage);
            _healSpellsButton = AddButton("회복 마법", 126, 68, 108, 25, ButtonHealSpells);
            _cureSpellsButton = AddButton("해독 마법", 240, 68, 116, 25, ButtonCureSpells);

            _options = new Label(string.Empty, true, 0x0481, 340, 1) { X = 14, Y = 98 };
            Add(_options);
            AddButton("회복 −", 14, 121, 78, 23, ButtonHealDown);
            AddButton("회복 +", 98, 121, 78, 23, ButtonHealUp);
            AddButton("위험 −", 184, 121, 78, 23, ButtonDangerDown);
            AddButton("위험 +", 268, 121, 88, 23, ButtonDangerUp);
            AddButton("재개 −", 14, 148, 78, 23, ButtonResumeDown);
            AddButton("재개 +", 98, 148, 78, 23, ButtonResumeUp);
            AddButton("본체 회복 −", 14, 176, 78, 23, ButtonBodyHealDown);
            AddButton("본체 회복 +", 98, 176, 78, 23, ButtonBodyHealUp);
            AddButton("본체 위험 −", 184, 176, 78, 23, ButtonBodyDangerDown);
            AddButton("본체 위험 +", 268, 176, 88, 23, ButtonBodyDangerUp);

            _pets = new Label("현재 범위의 서버 소유 펫", true, 0x0481, 342, 1) { X = 14, Y = 202 };
            Add(_pets);
            for (int i = 0; i < PetRowsPerPage; i++)
            {
                int y = 222 + i * 56;
                _petRows.Add(new Label(string.Empty, true, 0x0481, 340, 1) { X = 14, Y = y });
                Add(_petRows[i]);
                Add(_petHealthTracks[i] = new ColorBox(HealthBarWidth, 8, 0x0028) { X = 14, Y = y + 21, AcceptMouseInput = false });
                Add(_petHealthBars[i] = new ColorBox(HealthBarWidth, 8, 0x0044) { X = 14, Y = y + 21, AcceptMouseInput = false });
                Add(_petHealthLabels[i] = new Label(string.Empty, true, 0x0481, 242, 1) { X = 112, Y = y + 16 });
                _petSelectButtons.Add(AddButton("선택", 14, y + 32, 82, 22, ButtonSelectBase + i));
                _petAttackButtons[i] = AddButton("공격", 100, y + 32, 82, 22, ButtonAttackBase + i);
                _petFollowButtons[i] = AddButton("따라오기", 186, y + 32, 82, 22, ButtonFollowBase + i);
                _petReturnButtons[i] = AddButton("복귀", 272, y + 32, 84, 22, ButtonReturnBase + i);
                BindPetPress(_petSelectButtons[i], i);
                BindPetPress(_petAttackButtons[i], i);
                BindPetPress(_petFollowButtons[i], i);
                BindPetPress(_petReturnButtons[i], i);
            }

            _previousPageButton = AddButton("이전", 14, 392, 70, 23, ButtonPreviousPage);
            _nextPageButton = AddButton("다음", 92, 392, 70, 23, ButtonNextPage);
            AddButton("선택 펫 명령", 168, 392, 188, 23, ButtonExecuteOrder);
            AddButton("선택 펫 복귀", 14, 420, 164, 25, ButtonReturnSelected);
            AddButton("전체 펫 귀환", 192, 420, 164, 25, ButtonReturnAll);
            _status = new Label(string.Empty, true, 0x03B2, 340, 1) { X = 14, Y = 452 };
            Add(_status);

            if (UnityEngine.Application.isMobilePlatform) ConfigureMobilePages();
            World.AutoHuntManager.RefreshPetRoster();
            UpdateText();
            _nextRefresh = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond + 500;
            RestoreWindowPosition();
        }

        public override void Update()
        {
            base.Update();
            if (IsDisposed) return;
            if (_ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
            if (now >= _nextRefresh)
            {
                _nextRefresh = now + 500;
                World.AutoHuntManager.RefreshPetRoster();
                UpdateText();
            }
        }

        public override void OnButtonClick(int buttonID)
        {
            if (IsDisposed) return;
            if (_ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            AutoHuntManager manager = World.AutoHuntManager;
            AutoHuntSettings settings = manager.Settings;
            if (buttonID == ButtonClose)
            {
                Dispose();
                return;
            }

            if (TryHandlePetRowButton(manager, buttonID))
            {
                // Commands and selection use the serial rendered in the row,
                // never an index into a potentially refreshed server roster.
            }
            else
            {
                switch (buttonID)
                {
                    case ButtonUsePets: settings.UsePets = !settings.UsePets; break;
                    case ButtonStopOnDeath: settings.StopOnPetDeath = !settings.StopOnPetDeath; break;
                    case ButtonBandage: settings.UsePetBandages = !settings.UsePetBandages; break;
                    case ButtonHealSpells: settings.UsePetHealingSpells = !settings.UsePetHealingSpells; break;
                    case ButtonCureSpells: settings.UsePetCureSpells = !settings.UsePetCureSpells; break;
                    case ButtonRefresh:
                        if (UnityEngine.Application.isMobilePlatform)
                        {
                            _mobileSettings = !_mobileSettings;
                            ApplyMobilePage();
                        }
                        manager.RefreshPetRoster();
                        break;
                    case ButtonHealDown: SetPetHealAt(settings, settings.PetHealAtPercent - 5); break;
                    case ButtonHealUp: SetPetHealAt(settings, settings.PetHealAtPercent + 5); break;
                    case ButtonDangerDown: SetPetDangerAt(settings, settings.PetStopAtPercent - 5); break;
                    case ButtonDangerUp: SetPetDangerAt(settings, settings.PetStopAtPercent + 5); break;
                    case ButtonResumeDown: SetPetResumeAt(settings, settings.PetResumeAtPercent - 5); break;
                    case ButtonResumeUp: SetPetResumeAt(settings, settings.PetResumeAtPercent + 5); break;
                    case ButtonBodyHealDown: SetBodyHealAt(settings, settings.HealAtPercent - 5); break;
                    case ButtonBodyHealUp: SetBodyHealAt(settings, settings.HealAtPercent + 5); break;
                    case ButtonBodyDangerDown: SetBodyDangerAt(settings, settings.StopAtPercent - 5); break;
                    case ButtonBodyDangerUp: SetBodyDangerAt(settings, settings.StopAtPercent + 5); break;
                    case ButtonOrderCycle: _order = NextOrder(_order); break;
                    case ButtonExecuteOrder: manager.SendSelectedPetOrder(_order); break;
                    case ButtonReturnSelected: manager.SendSelectedPetOrder(AutoHuntPetOrder.Retreat); break;
                    case ButtonReturnAll: manager.ReturnAllPets(); break;
                    case ButtonPreviousPage: _page = Math.Max(0, _page - 1); break;
                    case ButtonNextPage: _page = Math.Min(MaxPage(manager.PetRoster.Count), _page + 1); break;
                }
            }

            UpdateText();
            ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
        }

        private void BindPetPress(NiceButton button, int row)
        {
            // Capture the identity at touch-down, not only at touch-up. A
            // server roster update between these events must not redirect an order.
            button.MouseDown += (sender, args) => _pressedPetSerials[button.ButtonParameter] = _visiblePetSerials[row];
            button.MouseUp += (sender, args) => _pressedPetSerials.Remove(button.ButtonParameter);
        }

        private bool PetPressMatches(int buttonId, uint serial)
        {
            return serial != 0 && _pressedPetSerials.TryGetValue(buttonId, out uint pressed) && pressed == serial;
        }

        private bool TryHandlePetRowButton(AutoHuntManager manager, int buttonID)
        {
            int row;
            AutoHuntPetOrder order;
            if (buttonID >= ButtonSelectBase && buttonID < ButtonSelectBase + PetRowsPerPage)
            {
                uint serial = _visiblePetSerials[buttonID - ButtonSelectBase];
                if (PetPressMatches(buttonID, serial)) manager.TogglePetSelection(serial);
                return true;
            }
            if (buttonID >= ButtonAttackBase && buttonID < ButtonAttackBase + PetRowsPerPage)
            {
                row = buttonID - ButtonAttackBase;
                order = AutoHuntPetOrder.Attack;
            }
            else if (buttonID >= ButtonFollowBase && buttonID < ButtonFollowBase + PetRowsPerPage)
            {
                row = buttonID - ButtonFollowBase;
                order = AutoHuntPetOrder.Follow;
            }
            else if (buttonID >= ButtonReturnBase && buttonID < ButtonReturnBase + PetRowsPerPage)
            {
                row = buttonID - ButtonReturnBase;
                order = AutoHuntPetOrder.Retreat;
            }
            else return false;

            uint petSerial = _visiblePetSerials[row];
            if (!PetPressMatches(buttonID, petSerial)) return true;
            foreach (AutoHuntPetSnapshot pet in manager.PetRoster)
            {
                if (pet.Serial == petSerial && pet.IsCommandable && !pet.IsDead)
                {
                    manager.SendPetOrder(petSerial, order);
                    break;
                }
            }
            return true;
        }

        private void ConfigureMobilePages()
        {
            foreach (Control control in Children)
            {
                if (control == _orderButton || control == _status) continue;
                if (control.Y >= 38 && control.Y < 202) _mobileOptions.Add(control);
                else if (control.Y >= 202)
                {
                    _mobileRoster.Add(control);
                    control.Y -= 166;
                }
            }
            _orderButton.X = 14;
            _orderButton.Y = 282;
            _mobileRoster.Add(_orderButton);
            ApplyMobilePage();
        }

        private void ApplyMobilePage()
        {
            foreach (Control control in _mobileOptions) control.IsVisible = _mobileSettings;
            foreach (Control control in _mobileRoster) control.IsVisible = !_mobileSettings;
            _status.Y = _mobileSettings ? 207 : 311;
            _background.Height = Height = _mobileSettings ? 252 : 354;
            SetText(_mobilePageButton.TextLabel, _mobileSettings ? "펫 목록" : "설정");
            SetInScreen();
        }

        private static void SetText(Label label, string text)
        {
            if (label.Text != text) label.Text = text;
        }

        private void UpdateText()
        {
            AutoHuntManager manager = World.AutoHuntManager;
            AutoHuntSettings settings = manager.Settings;
            SetText(_usePetsButton.TextLabel, "펫 사냥 " + OnOff(settings.UsePets));
            SetText(_stopOnDeathButton.TextLabel, "사망 중단 " + OnOff(settings.StopOnPetDeath));
            SetText(_bandageButton.TextLabel, "수의학 붕대 " + OnOff(settings.UsePetBandages));
            SetText(_healSpellsButton.TextLabel, "회복 마법 " + OnOff(settings.UsePetHealingSpells));
            SetText(_cureSpellsButton.TextLabel, "해독 마법 " + OnOff(settings.UsePetCureSpells));
            SetText(_orderButton.TextLabel, OrderText(_order));
            SetText(_options, $"펫 회복 {settings.PetHealAtPercent}% / 위험 {settings.PetStopAtPercent}% / 재개 {settings.PetResumeAtPercent}%");
            int selectedCount = 0;
            foreach (AutoHuntPetSnapshot pet in manager.PetRoster)
                if (manager.IsPetSelected(pet.Serial)) selectedCount++;

            _page = Clamp(_page, 0, MaxPage(manager.PetRoster.Count));
            int start = _page * PetRowsPerPage;
            int end = Math.Min(manager.PetRoster.Count, start + PetRowsPerPage);
            for (int row = 0; row < PetRowsPerPage; row++)
            {
                int index = start + row;
                bool hasPet = index < end;
                _petRows[row].IsVisible = hasPet;
                _petSelectButtons[row].IsVisible = hasPet;
                _petHealthLabels[row].IsVisible = hasPet;
                _petHealthTracks[row].IsVisible = hasPet;
                _petHealthBars[row].IsVisible = false;
                _petAttackButtons[row].IsVisible = hasPet;
                _petFollowButtons[row].IsVisible = hasPet;
                _petReturnButtons[row].IsVisible = hasPet;
                _visiblePetSerials[row] = 0;
                if (!hasPet)
                {
                    continue;
                }

                AutoHuntPetSnapshot pet = manager.PetRoster[index];
                _visiblePetSerials[row] = pet.Serial;
                bool selected = manager.IsPetSelected(pet.Serial);
                bool knownHealth = pet.HitsMax > 0;
                int percent = pet.IsDead ? 0 : knownHealth ? pet.HealthPercent : 0;
                bool danger = knownHealth && percent <= settings.PetStopAtPercent;
                string state = pet.IsDead ? "사망" : pet.IsPoisoned ? "중독" : !knownHealth ? "체력 미확인" : danger ? "위험" : percent <= settings.PetHealAtPercent ? "회복 필요" : "정상";
                string name = pet.Name.Length > 18 ? pet.Name.Substring(0, 18) + "…" : pet.Name;
                SetText(_petRows[row], $"{name} · {state}");
                _petRows[row].Hue = pet.IsDead || danger ? (ushort)0x0028 : pet.IsPoisoned ? (ushort)0x0044 : (ushort)0x0481;
                SetText(_petHealthLabels[row], knownHealth ? $"체력 {pet.Hits}/{pet.HitsMax} ({percent}%)" : "체력 확인 중");
                _petHealthTracks[row].Hue = 912;
                _petHealthBars[row].Width = Math.Max(1, HealthBarWidth * percent / 100);
                _petHealthBars[row].Hue = danger ? (ushort)0x0028 : pet.IsPoisoned ? (ushort)0x0044 : (ushort)0x005A;
                _petHealthBars[row].IsVisible = knownHealth && percent > 0;
                SetText(_petSelectButtons[row].TextLabel, selected ? "선택 해제" : "선택");
                _petSelectButtons[row].IsEnabled = manager.IsPetRosterFresh;
                bool commandable = manager.IsPetRosterFresh && pet.IsCommandable && !pet.IsDead;
                _petAttackButtons[row].IsEnabled = commandable;
                _petFollowButtons[row].IsEnabled = commandable;
                _petReturnButtons[row].IsEnabled = commandable;
            }

            SetText(_pets, !manager.IsPetRosterFresh && manager.PetRoster.Count > 0
                ? "펫 정보 갱신 지연: 최신 목록 대기 중"
                : manager.PetRoster.Count == 0
                ? manager.HasPetRoster ? "현재 범위에 확인된 소유 펫이 없습니다" : "서버에서 소유 펫 목록을 확인하는 중입니다"
                : $"선택 {selectedCount}/{manager.PetRoster.Count} · 본체 회복 {settings.HealAtPercent}% / 위험 {settings.StopAtPercent}%");

            SetText(_title, $"테이머 펫 관리  ({_page + 1}/{MaxPage(manager.PetRoster.Count) + 1})");
            SetText(_status, manager.LastReason);
            _previousPageButton.IsEnabled = _page > 0;
            _nextPageButton.IsEnabled = _page < MaxPage(manager.PetRoster.Count);
            if (UnityEngine.Application.isMobilePlatform && _mobileSettings)
                foreach (Control control in _mobileRoster) control.IsVisible = false;
        }

        private NiceButton AddButton(string text, int x, int y, int width, int height, int id)
        {
            NiceButton button = new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1)
            {
                ButtonParameter = id,
                IsSelectable = false,
                RequireReleaseInside = true
            };
            Add(button);
            return button;
        }

        private Label AddLabel(string text, int x, int y, ushort hue, byte font)
        {
            Label label = new Label(text, true, hue, 340, font) { X = x, Y = y };
            Add(label);
            return label;
        }

        private static int MaxPage(int count) => Math.Max(0, (count - 1) / PetRowsPerPage);

        private static AutoHuntPetOrder NextOrder(AutoHuntPetOrder current)
        {
            return current == AutoHuntPetOrder.Stop ? AutoHuntPetOrder.Attack : (AutoHuntPetOrder)((int)current + 1);
        }

        private static string OrderText(AutoHuntPetOrder order)
        {
            switch (order)
            {
                case AutoHuntPetOrder.Attack: return "명령: 공격";
                case AutoHuntPetOrder.Follow: return "명령: 따라오기";
                case AutoHuntPetOrder.Stay: return "명령: 대기";
                case AutoHuntPetOrder.Guard: return "명령: 보호";
                default: return "명령: 공격 중단";
            }
        }

        private static string OnOff(bool value) => value ? "켜짐" : "꺼짐";

        private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));

        private static void SetPetHealAt(AutoHuntSettings settings, int value)
        {
            settings.PetHealAtPercent = Clamp(value, 10, 95);
            if (settings.PetStopAtPercent >= settings.PetHealAtPercent)
            {
                settings.PetStopAtPercent = Math.Max(5, settings.PetHealAtPercent - 5);
            }

            if (settings.PetResumeAtPercent <= settings.PetStopAtPercent)
            {
                settings.PetResumeAtPercent = Math.Min(100, settings.PetStopAtPercent + 5);
            }
        }

        private static void SetPetDangerAt(AutoHuntSettings settings, int value)
        {
            settings.PetStopAtPercent = Clamp(value, 5, Math.Min(90, settings.PetHealAtPercent - 5));
            if (settings.PetResumeAtPercent <= settings.PetStopAtPercent)
            {
                settings.PetResumeAtPercent = Math.Min(100, settings.PetStopAtPercent + 5);
            }
        }

        private static void SetPetResumeAt(AutoHuntSettings settings, int value)
        {
            settings.PetResumeAtPercent = Clamp(value, Math.Min(100, settings.PetStopAtPercent + 5), 100);
        }

        private static void SetBodyHealAt(AutoHuntSettings settings, int value)
        {
            settings.HealAtPercent = Clamp(value, 10, 95);
            if (settings.StopAtPercent >= settings.HealAtPercent)
            {
                settings.StopAtPercent = Math.Max(5, settings.HealAtPercent - 5);
            }
        }

        private static void SetBodyDangerAt(AutoHuntSettings settings, int value)
        {
            settings.StopAtPercent = Clamp(value, 5, Math.Min(90, settings.HealAtPercent - 5));
        }
    }
}
