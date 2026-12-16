using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps
{
    internal sealed class AutoHuntSkillPickerGump : RememberedAutomationGump
    {
        private const int PageSize = 7;
        private const int PreviousPage = 1;
        private const int NextPage = 2;
        private const int SelectBase = 100;

        private readonly int _page;
        private readonly int _returnPage;
        private readonly string _ruleId;
        protected override bool HasExplicitCloseButton => true;
        private readonly Label _status;
        private readonly Profile _ownerProfile;
        private readonly List<int> _visibleSkillIds = new List<int>(PageSize);

        public AutoHuntSkillPickerGump(World world, string ruleId, int returnPage) : this(world, ruleId, returnPage, 0)
        {
        }

        private AutoHuntSkillPickerGump(World world, string ruleId, int returnPage, int page) : base(world, 0, 0)
        {
            _ownerProfile = ProfileManager.CurrentProfile;
            _ruleId = ruleId;
            _returnPage = Math.Max(0, returnPage);
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            Width = 360;
            Height = 410;
            X = 24;
            Y = 45;
            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height });
            Add(new Label("수련한 사용 기술 선택", true, 0x0481, 330, 1) { X = 14, Y = 10 });

            List<Skill> skills = GetAvailableSkills();
            int pages = Math.Max(1, (skills.Count + PageSize - 1) / PageSize);
            _page = Math.Max(0, Math.Min(page, pages - 1));
            int currentPage = _page;
            for (int row = 0; row < PageSize && currentPage * PageSize + row < skills.Count; row++)
            {
                Skill skill = skills[currentPage * PageSize + row];
                _visibleSkillIds.Add(skill.Index);
                int y = 42 + row * 36;
                Add(new Label(KoreanGameNames.Skill(skill.Name) + "  숙련 " + skill.Base.ToString("0.0"), true, 0x0481, 225, 1)
                {
                    X = 14,
                    Y = y + 5
                });
                AddButton("등록", 270, y + 2, 70, 30, SelectBase + row);
            }

            _status = new Label(skills.Count == 0
                ? "등록 가능한 숙련 기술이 없습니다"
                : "아이템·지면 대상은 안전상 자동 지정하지 않습니다. 추가 커서는 취소됩니다.", true, 0x0481, 330, 1)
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
                List<Skill> skills = GetAvailableSkills();
                int pages = Math.Max(1, (skills.Count + PageSize - 1) / PageSize);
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
            if (row < 0 || row >= _visibleSkillIds.Count) return;
            int skillId = _visibleSkillIds[row];
            if (!World.AutoHuntManager.CanRegisterSkill(skillId))
            {
                _status.Text = "기술 상태가 변경되었습니다. 다시 선택하세요";
                return;
            }
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            bool updated = string.IsNullOrEmpty(_ruleId)
                ? settings.AddRegisteredSkillAction(skillId)
                : settings.SetRegisteredSkillAction(_ruleId, skillId);
            if (!updated)
            {
                _status.Text = "이미 등록된 기술이거나 등록 가능한 슬롯이 없습니다";
                return;
            }

            ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
            Dispose();
            UIManager.Add(new AutoHuntPriorityGump(World, _returnPage));
        }

        private List<Skill> GetAvailableSkills()
        {
            return World.Player?.Skills == null
                ? new List<Skill>()
                : World.Player.Skills
                    .Where(skill => skill != null && skill.IsClickable && skill.BaseFixed > 0
                        && World.AutoHuntManager.CanRegisterSkill(skill.Index))
                    .OrderBy(skill => skill.Index)
                    .ToList();
        }

        private void ReplaceWith(int page)
        {
            Dispose();
            UIManager.Add(new AutoHuntSkillPickerGump(World, _ruleId, _returnPage, page));
        }

        private void AddButton(string text, int x, int y, int width, int height, int id)
        {
            Add(new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1) { ButtonParameter = id, IsSelectable = false, RequireReleaseInside = true });
        }
    }
}
