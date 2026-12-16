using System;
using System.Collections.Generic;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps
{
    // Per-character, per-window positions survive rebuilding and reopening UI.
    internal abstract class RememberedAutomationGump : Gump
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Profile,
            Dictionary<Type, Microsoft.Xna.Framework.Point>> Positions = new();
        private readonly Profile _positionProfile;

        protected RememberedAutomationGump(World world, uint local, uint server) : base(world, local, server)
        {
            _positionProfile = ProfileManager.CurrentProfile;
        }

        protected void RestoreWindowPosition()
        {
            if (_positionProfile != null &&
                Positions.GetOrCreateValue(_positionProfile).TryGetValue(GetType(), out var position))
                Location = position;
            SetInScreen();
        }

        protected override void OnDragEnd(int x, int y)
        {
            base.OnDragEnd(x, y);
            SetInScreen();
            RememberWindowPosition();
        }

        private void RememberWindowPosition()
        {
            if (_positionProfile != null && _positionProfile == ProfileManager.CurrentProfile)
                Positions.GetOrCreateValue(_positionProfile)[GetType()] = Location;
        }

        public override void Dispose()
        {
            if (!IsDisposed) RememberWindowPosition();
            base.Dispose();
        }
    }

    internal sealed class AutoHuntSpellPickerGump : RememberedAutomationGump
    {
        private const int PageSize = 6;
        private const int PreviousPage = 1;
        private const int NextPage = 2;
        private const int SelectBase = 100;

        private readonly int _page;
        private readonly int _returnPage;
        private readonly bool _returnToPriority;
        private readonly string _ruleId;
        protected override bool HasExplicitCloseButton => true;
        private readonly Label _status;
        private readonly List<int> _visibleSpellIds = new List<int>(PageSize);
        private readonly Profile _ownerProfile;

        public AutoHuntSpellPickerGump(World world, string ruleId, int returnPage, bool returnToPriority)
            : this(world, ruleId, returnPage, returnToPriority, 0)
        {
        }

        private AutoHuntSpellPickerGump(World world, string ruleId, int returnPage, bool returnToPriority, int page)
            : base(world, 0, 0)
        {
            _ownerProfile = ProfileManager.CurrentProfile;
            _ruleId = ruleId;
            _returnPage = Math.Max(0, returnPage);
            _returnToPriority = returnToPriority;
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            Width = 360;
            Height = 410;
            X = 24;
            Y = 45;
            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height });
            Add(new Label("보유한 주문 아이콘 선택", true, 0x0481, 330, 1) { X = 14, Y = 10 });

            List<SpellDefinition> spells = GetAvailableSpells();
            int pages = Math.Max(1, (spells.Count + PageSize - 1) / PageSize);
            _page = Math.Max(0, Math.Min(page, pages - 1));
            int currentPage = _page;
            for (int row = 0; row < PageSize && currentPage * PageSize + row < spells.Count; row++)
            {
                SpellDefinition spell = spells[currentPage * PageSize + row];
                _visibleSpellIds.Add(spell.ID);
                int y = 42 + row * 42;
                Add(new GumpPic(14, y, (ushort)spell.GumpIconID, 0));
                Add(new Label(KoreanGameNames.Spell(spell.Name) + "  마나 " + spell.ManaCost, true, 0x0481, 210, 1)
                {
                    X = 54,
                    Y = y + 5
                });
                AddButton("등록", 274, y + 3, 66, 30, SelectBase + row);
            }

            _status = new Label(spells.Count == 0 ? "보유한 마법책에서 사용할 주문을 찾지 못했습니다" : string.Empty, true, 0x0481, 330, 1)
            {
                X = 14,
                Y = 300
            };
            Add(_status);
            AddButton("이전", 12, 350, 76, 28, PreviousPage);
            AddButton("다음", 94, 350, 76, 28, NextPage);
            AddButton("닫기", 272, 350, 76, 28, 3);
            RestoreWindowPosition();
        }

        public override void OnButtonClick(int buttonID)
        {
            if (IsDisposed || _ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            if (buttonID == PreviousPage || buttonID == NextPage)
            {
                List<SpellDefinition> spells = GetAvailableSpells();
                int pages = Math.Max(1, (spells.Count + PageSize - 1) / PageSize);
                int page = buttonID == PreviousPage ? Math.Max(0, _page - 1) : Math.Min(pages - 1, _page + 1);
                ReplaceWith(page);
                return;
            }

            if (buttonID == 3)
            {
                Dispose();
                return;
            }

            int row = buttonID - SelectBase;
            if (row < 0 || row >= _visibleSpellIds.Count) return;
            int spellId = _visibleSpellIds[row];
            if (!World.AutoHuntManager.CanSelectSpell(spellId))
            {
                _status.Text = "주문 보유 상태가 바뀌었습니다. 다시 등록하세요";
                return;
            }
            SpellDefinition spell = SpellDefinition.FullIndexGetSpell(spellId);
            AutoHuntTargetSelection target = spell.TargetType == TargetType.Beneficial
                ? AutoHuntTargetSelection.Player
                : AutoHuntTargetSelection.CurrentTarget;
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            bool updated = string.IsNullOrEmpty(_ruleId)
                ? settings.AddSpellAction(spell.ID, target)
                : settings.SetSpellAction(_ruleId, spell.ID, target);
            if (!updated)
            {
                _status.Text = "이미 등록된 주문이거나 등록 가능한 슬롯이 없습니다";
                return;
            }

            settings.UseMagery = true;
            ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
            Dispose();
            if (_returnToPriority)
            {
                UIManager.Add(new AutoHuntPriorityGump(World, _returnPage));
            }
            else
            {
                AutoHuntGump autoHunt = UIManager.GetGump<AutoHuntGump>();
                autoHunt?.BringOnTop();
            }
        }

        private List<SpellDefinition> GetAvailableSpells()
        {
            List<SpellDefinition> result = new List<SpellDefinition>();
            for (int spellId = 1; spellId < 800; spellId++)
            {
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(spellId);
                if (spell != null && spell.ID == spellId && World.AutoHuntManager.CanSelectSpell(spellId))
                {
                    result.Add(spell);
                }
            }

            return result;
        }

        private void ReplaceWith(int page)
        {
            Dispose();
            UIManager.Add(new AutoHuntSpellPickerGump(World, _ruleId, _returnPage, _returnToPriority, page));
        }

        private void AddButton(string text, int x, int y, int width, int height, int id)
        {
            Add(new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1) { ButtonParameter = id, IsSelectable = false, RequireReleaseInside = true });
        }
    }

    // Manual shortcuts are deliberately independent of the auto-hunt action list.
    internal sealed class MobileQuickSlotsGump : Gump
    {
        protected override bool HasExplicitCloseButton => true;
        private const int SlotCount = 8;
        private readonly Label _notice;
        private bool _editing;
        private long _nextUseAt;
        private static readonly System.Diagnostics.Stopwatch ShortcutClock = System.Diagnostics.Stopwatch.StartNew();
        private readonly Profile _ownerProfile;
        internal bool IsEditing => _editing;
        private readonly NiceButton _edit;
        private readonly List<NiceButton> _slotButtons = new List<NiceButton>();

        internal static int[] Slots
        {
            get
            {
                var profile = ProfileManager.CurrentProfile;
                if (profile == null) return new int[SlotCount];
                if (profile.MobileQuickSlots == null || profile.MobileQuickSlots.Length != SlotCount)
                {
                    var slots = new int[SlotCount];
                    if (profile.MobileQuickSlots != null)
                        Array.Copy(profile.MobileQuickSlots, slots, Math.Min(SlotCount, profile.MobileQuickSlots.Length));
                    profile.MobileQuickSlots = slots;
                }
                return profile.MobileQuickSlots;
            }
        }

        public MobileQuickSlotsGump(World world, bool editing = false) : base(world, 0, 0)
        {
            _ownerProfile = ProfileManager.CurrentProfile;
            _editing = editing;
            CanMove = true;
            AcceptMouseInput = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            WantUpdateSize = false;
            Width = 328;
            Height = 210;
            var profile = ProfileManager.CurrentProfile;
            X = profile == null || profile.MobileQuickSlotsX < 0 ? Math.Max(0, Client.Game.Window.ClientBounds.Width - Width - 12) : profile.MobileQuickSlotsX;
            Y = profile == null || profile.MobileQuickSlotsY < 0 ? Math.Max(30, Client.Game.Window.ClientBounds.Height - Height - 112) : profile.MobileQuickSlotsY;
            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height });
            Add(new Label("마법·기술 단축키", true, 0x0481, 168, 1) { X = 12, Y = 10 });
            _edit = AddQuickButton(_editing ? "사용 모드" : "등록·변경", 176, 5, 102, 28, 20);
            AddQuickButton("닫기", 278, 5, 40, 28, 21);
            for (int i = 0; i < SlotCount; i++)
            {
                int x = 8 + (i % 4) * 78;
                int y = 38 + (i / 4) * 69;
                int code = Slots[i];
                Add(new ResizePic(0x13BE) { X = x, Y = y, Width = 76, Height = 66, AcceptMouseInput = false });
                SpellDefinition spell = code > 0 ? SpellDefinition.FullIndexGetSpell(code) : null;
                if (spell != null && spell.ID == code)
                    Add(new GumpPic(x + 15, y + 1, (ushort)spell.GumpIconID, 0) { AcceptMouseInput = false });
                string name = NameOf(world, code);
                Add(new Label(name, true, 0x0481, 70, 1, FontStyle.Cropped, TEXT_ALIGN_TYPE.TS_CENTER)
                    { X = x + 3, Y = y + 44, AcceptMouseInput = false });
                Add(new Label((i + 1).ToString(), true, 0x0481, 18, 1) { X = x + 4, Y = y + 2 });
                _slotButtons.Add(new NiceButton(x, y, 76, 66, ButtonAction.Activate, "", groupnumber: 100 + i, font: 1)
                    { ButtonParameter = 100 + i, IsSelectable = false, RequireReleaseInside = true });
                Add(_slotButtons[i]);
            }
            _notice = new Label(_editing ? "변경하거나 비울 슬롯을 선택하세요" : "빈 칸을 눌러 등록 / 등록·변경으로 편집", true, 0x0481, 302, 1)
                { X = 12, Y = 179 };
            Add(_notice);
            SetInScreen();
        }

        internal static Skill FindShortcutSkill(World world, int code)
        {
            if (code >= 0 || world.Player?.Skills == null) return null;
            long index = -(long)code - 1;
            if (index > int.MaxValue) return null;
            foreach (Skill skill in world.Player.Skills)
                if (skill != null && skill.Index == index) return skill;
            return null;
        }

        internal static string NameOf(World world, int code)
        {
            if (code == 0) return "등록";
            if (code > 0)
            {
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(code);
                return spell != null && spell.ID == code ? KoreanGameNames.Spell(spell.Name) : "없는 주문";
            }
            Skill skill = FindShortcutSkill(world, code);
            return skill != null ? KoreanGameNames.Skill(skill.Name) : "없는 기술";
        }

        private NiceButton AddQuickButton(string text, int x, int y, int w, int h, int id)
        {
            Add(new ResizePic(0x13BE) { X = x, Y = y, Width = w, Height = h, AcceptMouseInput = false });
            var button = new NiceButton(x, y, w, h, ButtonAction.Activate, text, hue: 0x0481, font: 1)
                { ButtonParameter = id, IsSelectable = false, RequireReleaseInside = true };
            Add(button);
            return button;
        }

        protected override void OnDragEnd(int x, int y)
        {
            base.OnDragEnd(x, y);
            SetInScreen();
            SavePosition();
            SaveSettings();
        }

        private void SavePosition()
        {
            if (_ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) return;
            _ownerProfile.MobileQuickSlotsX = X;
            _ownerProfile.MobileQuickSlotsY = Y;
        }

        internal static void SaveSettings()
        {
            ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
        }

        public override void OnButtonClick(int id)
        {
            if (IsDisposed || _ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            if (id == 21) { Dispose(); return; }
            if (id == 20)
            {
                _editing = !_editing;
                if (!_editing) UIManager.GetGump<MobileQuickPickerGump>()?.Dispose();
                _edit.TextLabel.Text = _editing ? "사용 모드" : "등록·변경";
                _notice.Text = _editing ? "변경하거나 비울 슬롯을 선택하세요" : "등록한 마법·기술을 한 번 눌러 사용";
                return;
            }
            int slot = id - 100;
            if (slot < 0 || slot >= SlotCount || World.Player == null) return;
            int code = Slots[slot];
            if (_editing || code == 0)
            {
                SavePosition();
                UIManager.GetGump<MobileQuickPickerGump>()?.Dispose();
                UIManager.Add(new MobileQuickPickerGump(World, slot, true, 0));
                return;
            }
            if (World.Player.IsDead || !ClassicUO.Network.NetClient.Socket.IsConnected)
            {
                _notice.Text = "캐릭터 상태·서버 연결을 확인하세요";
                return;
            }
            if (World.TargetManager.IsTargeting)
            {
                _notice.Text = "현재 대상 지정을 먼저 완료하세요";
                return;
            }
            long now = ShortcutClock.ElapsedMilliseconds;
            if (now < _nextUseAt) return;
            // A visible picker is a registration operation, not a combat input.
            if (UIManager.GetGump<MobileQuickPickerGump>() != null)
            {
                _notice.Text = "단축키 등록창을 닫은 뒤 사용하세요";
                return;
            }
            if (code > 0)
            {
                SpellDefinition spell = SpellDefinition.FullIndexGetSpell(code);
                if (spell == null || spell.ID != code)
                {
                    _notice.Text = "저장된 주문 번호가 올바르지 않습니다";
                    return;
                }
                // A registered manual shortcut is not invalidated by an unloaded book.
                // The native server casting request validates actual spell ownership.
                if (World.Player.Mana < spell.ManaCost)
                {
                    _notice.Text = "마나 부족: " + NameOf(World, code);
                    return;
                }
                GameActions.CastSpell(code);
            }
            else
            {
                Skill skill = FindShortcutSkill(World, code);
                if (skill == null || !skill.IsClickable)
                {
                    _notice.Text = "사용할 수 없는 기술입니다";
                    return;
                }
                GameActions.UseSkill(skill.Index);
            }
            _nextUseAt = now + 350;
            _notice.Text = "사용 요청: " + NameOf(World, code);
        }

        public override void Update()
        {
            if (IsDisposed) return;
            if (_ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            base.Update();
            if (!IsDisposed && UnityEngine.Application.isMobilePlatform) SetInScreen();
        }

        public override void Dispose()
        {
            if (!IsDisposed && _ownerProfile != null && _ownerProfile == ProfileManager.CurrentProfile)
            {
                SavePosition();
                SaveSettings();
                UIManager.GetGump<MobileQuickPickerGump>()?.Dispose();
            }
            base.Dispose();
        }
    }


    // Compact HUD uses the same NiceButton release-inside behavior as shortcuts.
    internal sealed class MobileAttackGump : Gump
    {
        private readonly Profile _profile;
        private readonly Label _notice;
        private readonly NiceButton _attack;
        private readonly NiceButton _mode;
        private long _nextRefresh;
        private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();

        public MobileAttackGump(World world) : base(world, 0, 0)
        {
            _profile = ProfileManager.CurrentProfile;
            // Let touches through the non-button gaps in the HUD.
            AcceptMouseInput = false;
            CanMove = false;
            CanCloseWithRightClick = false;
            CanCloseWithEsc = false;
            WantUpdateSize = false;
            Width = 194;
            Height = 92;
            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height, AcceptMouseInput = false, Alpha = 0.65f });
            AddButton("대상 변경", 4, 4, 86, 32, 1);
            _mode = AddButton("공격 설정", 94, 4, 96, 32, 2);
            _attack = AddButton("공격", 4, 40, 186, 33, 3);
            _notice = new Label("", true, 0x0481, 184, 1, FontStyle.Cropped, TEXT_ALIGN_TYPE.TS_CENTER)
                { X = 4, Y = 74, AcceptMouseInput = false };
            Add(_notice);
            RefreshMode();
            Layout();
        }

        private NiceButton AddButton(string text, int x, int y, int w, int h, int id)
        {
            Add(new ResizePic(0x13BE) { X = x, Y = y, Width = w, Height = h, AcceptMouseInput = false, Alpha = 0.65f });
            var button = new NiceButton(x, y, w, h, ButtonAction.Activate, text, hue: 0x0481, font: 1)
                { ButtonParameter = id, IsSelectable = false, RequireReleaseInside = true };
            Add(button);
            return button;
        }

        private void Layout()
        {
            var bounds = Client.Game.Window.ClientBounds;
            X = Math.Max(0, bounds.Width - Width - 12);
            Y = Math.Max(0, bounds.Height - Height - 12);
        }

        private List<int> Modes()
        {
            var modes = new List<int> { 0, -1, -2 };
            for (int slot = 0; slot < 8; slot++)
            {
                int code = MobileQuickSlotsGump.Slots[slot];
                SpellDefinition spell = code > 0 ? SpellDefinition.FullIndexGetSpell(code) : null;
                if (spell != null && spell.ID == code && spell.TargetType == TargetType.Harmful) modes.Add(slot + 1);
            }
            return modes;
        }

        private void RefreshMode()
        {
            int mode = _profile?.MobileAttackMode ?? 0;
            string name = mode == 0 ? "공격" : mode == -1 ? "무기 특수기" : mode == -2 ? "펫 공격" :
                mode > 0 && mode <= 8 ? MobileQuickSlotsGump.NameOf(World, MobileQuickSlotsGump.Slots[mode - 1]) : "공격 설정";
            if (_attack.TextLabel.Text != name) _attack.TextLabel.Text = name;
        }

        public override void OnButtonClick(int id)
        {
            if (IsDisposed || _profile == null || _profile != ProfileManager.CurrentProfile) return;
            if (id == 1) _notice.Text = World.AutoHuntManager.SelectManualAttackTarget(true);
            else if (id == 2)
            {
                var modes = Modes();
                int index = modes.IndexOf(_profile.MobileAttackMode);
                _profile.MobileAttackMode = modes[(index + 1) % modes.Count];
                ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
                RefreshMode();
                _notice.Text = "공격 방식 변경";
            }
            else if (id == 3) _notice.Text = World.AutoHuntManager.PressManualAttack(_profile.MobileAttackMode);
        }

        public override void Update()
        {
            if (IsDisposed) return;
            if (_profile == null || _profile != ProfileManager.CurrentProfile) { Dispose(); return; }
            base.Update();
            Layout();
            if (Clock.ElapsedMilliseconds < _nextRefresh) return;
            _nextRefresh = Clock.ElapsedMilliseconds + 500;
            RefreshMode();
        }
    }

    internal sealed class MobileQuickPickerGump : RememberedAutomationGump
    {
        protected override bool HasExplicitCloseButton => true;
        private const int PageSize = 5;
        private readonly int _slot;
        private readonly bool _spells;
        private readonly int _page;
        private readonly List<int> _entries = new List<int>();
        private readonly int _pages;
        private readonly Profile _ownerProfile;

        public MobileQuickPickerGump(World world, int slot, bool spells, int page) : base(world, 0, 0)
        {
            _ownerProfile = ProfileManager.CurrentProfile;
            _slot = slot;
            _spells = spells;
            CanMove = true;
            AcceptMouseInput = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            WantUpdateSize = false;
            Width = 328;
            Height = 320;
            X = 24;
            Y = 36;
            if (spells)
            {
                for (int id = 1; id < 800; id++)
                    if (world.AutoHuntManager.CanSelectSpell(id)) _entries.Add(id);
            }
            else if (world.Player?.Skills != null)
            {
                foreach (Skill skill in world.Player.Skills)
                    if (skill != null && skill.IsClickable && skill.Index >= 0 && skill.Index < int.MaxValue)
                    {
                        int code = -(skill.Index + 1);
                        if (!_entries.Contains(code)) _entries.Add(code);
                    }
            }
            _pages = Math.Max(1, (_entries.Count + PageSize - 1) / PageSize);
            _page = Math.Max(0, Math.Min(page, _pages - 1));
            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height });
            Add(new Label("단축키 " + (slot + 1) + "번 등록", true, 0x0481, 270, 1) { X = 12, Y = 10 });
            AddChoice(spells ? "[마법]" : "마법", 10, 37, 148, 28, 1);
            AddChoice(spells ? "기술" : "[기술]", 168, 37, 148, 28, 2);
            for (int row = 0; row < PageSize && _page * PageSize + row < _entries.Count; row++)
            {
                int code = _entries[_page * PageSize + row];
                int y = 70 + row * 41;
                int textX = 14;
                if (code > 0)
                {
                    SpellDefinition spell = SpellDefinition.FullIndexGetSpell(code);
                    Add(new GumpPic(12, y, (ushort)spell.GumpIconID, 0) { AcceptMouseInput = false });
                    textX = 60;
                }
                Add(new Label(MobileQuickSlotsGump.NameOf(world, code), true, 0x0481, 178, 1)
                    { X = textX, Y = y + 10 });
                AddChoice("등록", 242, y + 4, 72, 32, 100 + row);
            }
            if (_entries.Count == 0)
                Add(new Label(spells ? "주문책을 열고 다시 확인하세요." : "사용 가능한 기술이 없습니다.", true, 0x0481, 296, 1) { X = 12, Y = 100 });
            AddChoice("이전", 10, 280, 60, 28, 3);
            Add(new Label((_page + 1) + "/" + _pages, true, 0x0481, 58, 1) { X = 78, Y = 286 });
            AddChoice("다음", 126, 280, 60, 28, 4);
            AddChoice("비우기", 194, 280, 62, 28, 5);
            AddChoice("닫기", 260, 280, 56, 28, 6);
            RestoreWindowPosition();
        }

        private void AddChoice(string text, int x, int y, int w, int h, int id)
        {
            Add(new ResizePic(0x13BE) { X = x, Y = y, Width = w, Height = h, AcceptMouseInput = false });
            Add(new NiceButton(x, y, w, h, ButtonAction.Activate, text, hue: 0x0481, font: 1)
                { ButtonParameter = id, IsSelectable = false, RequireReleaseInside = true });
        }

        public override void OnButtonClick(int id)
        {
            if (IsDisposed || _ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            if (id == 6) { Dispose(); return; }
            if (UIManager.GetGump<MobileQuickSlotsGump>() == null) { Dispose(); return; }
            if (id >= 1 && id <= 4)
            {
                bool spells = id == 1 || id > 2 && _spells;
                int page = id == 3 ? Math.Max(0, _page - 1) : id == 4 ? Math.Min(_pages - 1, _page + 1) : 0;
                Dispose();
                UIManager.Add(new MobileQuickPickerGump(World, _slot, spells, page));
                return;
            }
            int index = _page * PageSize + id - 100;
            if (id != 5 && (id < 100 || id >= 100 + PageSize || index < 0 || index >= _entries.Count)) return;
            if (_slot < 0 || _slot >= MobileQuickSlotsGump.Slots.Length) return;
            if (id != 5)
            {
                int code = _entries[index];
                if (code > 0 && !World.AutoHuntManager.CanSelectSpell(code))
                {
                    Dispose();
                    UIManager.Add(new MobileQuickPickerGump(World, _slot, _spells, _page));
                    return;
                }
                if (code < 0)
                {
                    Skill skill = MobileQuickSlotsGump.FindShortcutSkill(World, code);
                    if (skill == null || !skill.IsClickable)
                    {
                        Dispose();
                        UIManager.Add(new MobileQuickPickerGump(World, _slot, _spells, _page));
                        return;
                    }
                }
            }
            int selectedCode = id == 5 ? 0 : _entries[index];
            MobileQuickSlotsGump.Slots[_slot] = selectedCode;
            // Never leave attack mode pointing at a removed or non-harmful shortcut.
            if (_ownerProfile.MobileAttackMode == _slot + 1)
            {
                SpellDefinition attackSpell = selectedCode > 0 ? SpellDefinition.FullIndexGetSpell(selectedCode) : null;
                if (attackSpell == null || attackSpell.ID != selectedCode || attackSpell.TargetType != TargetType.Harmful)
                    _ownerProfile.MobileAttackMode = 0;
            }
            MobileQuickSlotsGump.SaveSettings();
            var previous = UIManager.GetGump<MobileQuickSlotsGump>();
            Dispose();
            previous?.Dispose();
            // After a successful registration, the next tap executes the shortcut.
            UIManager.Add(new MobileQuickSlotsGump(World, false));
        }
    }
}
