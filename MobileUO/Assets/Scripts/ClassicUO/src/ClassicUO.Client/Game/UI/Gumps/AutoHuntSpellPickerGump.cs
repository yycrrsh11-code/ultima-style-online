using System;
using System.Collections.Generic;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps
{
    internal sealed class AutoHuntSpellPickerGump : Gump
    {
        private const int PageSize = 6;
        private const int PreviousPage = 1;
        private const int NextPage = 2;
        private const int SelectBase = 100;

        private readonly int _page;
        private readonly int _returnPage;
        private readonly bool _returnToPriority;
        private readonly string _ruleId;
        private readonly Label _status;

        public AutoHuntSpellPickerGump(World world, string ruleId, int returnPage, bool returnToPriority)
            : this(world, ruleId, returnPage, returnToPriority, 0)
        {
        }

        private AutoHuntSpellPickerGump(World world, string ruleId, int returnPage, bool returnToPriority, int page)
            : base(world, 0, 0)
        {
            _ruleId = ruleId;
            _returnPage = Math.Max(0, returnPage);
            _returnToPriority = returnToPriority;
            _page = Math.Max(0, page);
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
            int currentPage = Math.Min(_page, pages - 1);
            for (int row = 0; row < PageSize && currentPage * PageSize + row < spells.Count; row++)
            {
                SpellDefinition spell = spells[currentPage * PageSize + row];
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
            SetInScreen();
        }

        public override void OnButtonClick(int buttonID)
        {
            List<SpellDefinition> spells = GetAvailableSpells();
            int pages = Math.Max(1, (spells.Count + PageSize - 1) / PageSize);
            if (buttonID == PreviousPage || buttonID == NextPage)
            {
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
            int selectedIndex = _page * PageSize + row;
            if (row < 0 || row >= PageSize || selectedIndex < 0 || selectedIndex >= spells.Count)
            {
                return;
            }

            SpellDefinition spell = spells[selectedIndex];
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
            Add(new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1) { ButtonParameter = id });
        }
    }
}
