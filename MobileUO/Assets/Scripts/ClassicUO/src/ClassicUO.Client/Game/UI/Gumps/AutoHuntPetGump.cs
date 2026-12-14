using System;
using System.Collections.Generic;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps
{
    internal sealed class AutoHuntPetGump : Gump
    {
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
        private const int PetRowsPerPage = 4;

        private readonly Label _title;
        private readonly Label _options;
        private readonly Label _pets;
        private readonly Label _status;
        private readonly ResizePic _background;
        private readonly List<Label> _petRows = new List<Label>(PetRowsPerPage);
        private readonly List<NiceButton> _petSelectButtons = new List<NiceButton>(PetRowsPerPage);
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

        public AutoHuntPetGump(World world) : base(world, 0, 0)
        {
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            Width = 370;
            Height = 530;
            X = 24;
            Y = 45;

            Add(_background = new ResizePic(0x0BB8) { Width = Width, Height = Height });
            _title = AddLabel("테이머 펫 관리", 12, 8, 0x0481, 1);
            AddButton("새로고침", 260, 8, 96, 25, ButtonRefresh);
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
                _petRows.Add(new Label(string.Empty, true, 0x0481, 242, 1) { X = 14, Y = 224 + (i * 40) });
                Add(_petRows[i]);
                _petSelectButtons.Add(AddButton("선택", 266, 222 + (i * 40), 90, 25, ButtonSelectBase + i));
            }

            _previousPageButton = AddButton("이전", 14, 392, 70, 23, ButtonPreviousPage);
            _nextPageButton = AddButton("다음", 92, 392, 70, 23, ButtonNextPage);
            AddButton("선택 펫 명령", 168, 392, 188, 23, ButtonExecuteOrder);
            AddButton("선택 펫 복귀", 14, 420, 164, 25, ButtonReturnSelected);
            AddButton("전체 펫 귀환", 192, 420, 164, 25, ButtonReturnAll);
            _status = new Label(string.Empty, true, 0x03B2, 340, 1) { X = 14, Y = 452 };
            Add(_status);

            World.AutoHuntManager.RefreshPetRoster();
            UpdateText();
            SetInScreen();
        }

        public override void Update()
        {
            base.Update();
            long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
            if (now >= _nextRefresh)
            {
                _nextRefresh = now + 2500;
                World.AutoHuntManager.RefreshPetRoster();
                UpdateText();
            }
        }

        public override void OnButtonClick(int buttonID)
        {
            AutoHuntManager manager = World.AutoHuntManager;
            AutoHuntSettings settings = manager.Settings;
            if (buttonID >= ButtonSelectBase && buttonID < ButtonSelectBase + PetRowsPerPage)
            {
                int index = _page * PetRowsPerPage + buttonID - ButtonSelectBase;
                if (index >= 0 && index < manager.PetRoster.Count)
                {
                    manager.TogglePetSelection(manager.PetRoster[index].Serial);
                }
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
                    case ButtonRefresh: manager.RefreshPetRoster(); break;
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
                    case ButtonReturnSelected: manager.SendSelectedPetOrder(AutoHuntPetOrder.Follow); break;
                    case ButtonReturnAll: manager.ReturnAllPets(); break;
                    case ButtonPreviousPage: _page = Math.Max(0, _page - 1); break;
                    case ButtonNextPage: _page = Math.Min(MaxPage(manager.PetRoster.Count), _page + 1); break;
                }
            }

            UpdateText();
        }

        private void UpdateText()
        {
            AutoHuntManager manager = World.AutoHuntManager;
            AutoHuntSettings settings = manager.Settings;
            _usePetsButton.TextLabel.Text = "펫 사냥 " + OnOff(settings.UsePets);
            _stopOnDeathButton.TextLabel.Text = "사망 중단 " + OnOff(settings.StopOnPetDeath);
            _bandageButton.TextLabel.Text = "수의학 붕대 " + OnOff(settings.UsePetBandages);
            _healSpellsButton.TextLabel.Text = "회복 마법 " + OnOff(settings.UsePetHealingSpells);
            _cureSpellsButton.TextLabel.Text = "해독 마법 " + OnOff(settings.UsePetCureSpells);
            _orderButton.TextLabel.Text = OrderText(_order);
            _options.Text = $"펫 회복 {settings.PetHealAtPercent}% / 위험 {settings.PetStopAtPercent}% / 공격 재개 {settings.PetResumeAtPercent}%\n본체 회복 {settings.HealAtPercent}% / 위험 중단 {settings.StopAtPercent}%   선택 {settings.SelectedPetSerials.Count}/{manager.PetRoster.Count}";

            int start = _page * PetRowsPerPage;
            int end = Math.Min(manager.PetRoster.Count, start + PetRowsPerPage);
            for (int row = 0; row < PetRowsPerPage; row++)
            {
                int index = start + row;
                bool hasPet = index < end;
                _petRows[row].IsVisible = hasPet;
                _petSelectButtons[row].IsVisible = hasPet;
                if (!hasPet)
                {
                    continue;
                }

                AutoHuntPetSnapshot pet = manager.PetRoster[index];
                string state = pet.IsDead ? "사망" : pet.IsPoisoned ? "중독" : "정상";
                _petRows[row].Text = $"{pet.Name}\n체력 {pet.Hits}/{pet.HitsMax} ({pet.HealthPercent}%)  {state}";
                _petSelectButtons[row].TextLabel.Text = manager.IsPetSelected(pet.Serial) ? "선택 해제" : "선택";
            }

            if (manager.PetRoster.Count == 0)
            {
                _pets.Text = manager.HasPetRoster ? "현재 범위에 확인된 소유 펫이 없습니다" : "서버에서 소유 펫 목록을 확인하는 중입니다";
            }

            _title.Text = $"테이머 펫 관리  ({_page + 1}/{MaxPage(manager.PetRoster.Count) + 1})";
            _status.Text = manager.LastReason;
            _previousPageButton.IsEnabled = _page > 0;
            _nextPageButton.IsEnabled = _page < MaxPage(manager.PetRoster.Count);
        }

        private NiceButton AddButton(string text, int x, int y, int width, int height, int id)
        {
            NiceButton button = new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1)
            {
                ButtonParameter = id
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
