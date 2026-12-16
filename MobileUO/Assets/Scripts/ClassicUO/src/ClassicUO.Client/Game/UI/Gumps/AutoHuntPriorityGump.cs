using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps
{
    internal sealed class AutoHuntPriorityGump : RememberedAutomationGump
    {
        private const int PageSize = 4;
        private const int PreviousPage = 90;
        private const int NextPage = 91;
        private const int AddAction = 92;
        private const int RestoreDefaults = 93;
        private const int AddSpells = 94;
        private const int AddSkills = 95;
        private const int Skill = 10;
        private readonly int _page;
        private readonly Label _heading;
        private readonly Profile _ownerProfile;
        private readonly Dictionary<int, string> _visibleRuleIds = new Dictionary<int, string>();

        public AutoHuntPriorityGump(World world) : this(world, 0) { }

        internal AutoHuntPriorityGump(World world, int page) : base(world, 0, 0)
        {
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            Width = 370;
            Height = 380;
            X = 24;
            Y = 45;
            _ownerProfile = ProfileManager.CurrentProfile;
            int count = World.AutoHuntManager.Settings.ActionPriority.Count;
            _page = Math.Max(0, Math.Min(page, Math.Max(0, (count - 1) / PageSize)));
            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height });
            _heading = AddLabel("행동 우선순위 " + (_page + 1), 14, 10);

            List<AutoHuntActionPriority> actions = World.AutoHuntManager.Settings.ActionPriority;
            int first = _page * PageSize;
            for (int row = 0; row < PageSize && first + row < actions.Count; row++)
            {
                int index = first + row;
                AutoHuntActionPriority rule = actions[index];
                _visibleRuleIds[index] = rule.RuleId;
                int y = 42 + row * 63;
                string detail = rule.Action == AutoHuntActionId.AttackSpell
                    ? ": " + World.AutoHuntManager.GetActionSpellText(rule)
                    : rule.Action == AutoHuntActionId.RegisteredSkill
                        ? ": " + World.AutoHuntManager.GetActionSkillText(rule)
                        : string.Empty;
                AddLabel((index + 1) + ". " + ActionText(rule.Action) + detail, 12, y);
                AddButton(rule.Enabled ? "사용" : "끔", 12, y + 22, 64, 26, RowButton(index, 0));
                AddButton("↑", 80, y + 22, 38, 26, RowButton(index, 1));
                AddButton("↓", 122, y + 22, 38, 26, RowButton(index, 2));
                AddButton("조건", 164, y + 22, 72, 26, RowButton(index, 3));
                AddLabel(World.AutoHuntManager.GetActionTargetText(rule), 244, y + 4);
                AddButton("삭제", 244, y + 22, 88, 26, RowButton(index, 4));
            }

            AddButton("이전", 12, 306, 70, 26, PreviousPage);
            AddButton("다음", 88, 306, 70, 26, NextPage);
            AddButton("행동 추가", 164, 306, 84, 26, AddAction);
            AddButton("기본 복원", 254, 306, 92, 26, RestoreDefaults);
            AddButton("주문 아이콘 등록", 12, 338, 158, 26, AddSpells);
            AddButton("숙련 기술 등록", 178, 338, 160, 26, AddSkills);
            RestoreWindowPosition();
        }

        public override void OnButtonClick(int buttonID)
        {
            if (IsDisposed || _ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            settings.EnsureActionPriority();
            if (buttonID == PreviousPage || buttonID == NextPage)
            {
                int pages = Math.Max(1, (settings.ActionPriority.Count + PageSize - 1) / PageSize);
                int next = buttonID == PreviousPage ? Math.Max(0, _page - 1) : Math.Min(pages - 1, _page + 1);
                ReplaceWith(next);
                return;
            }

            if (buttonID == AddAction)
            {
                settings.AddNextAction();
                ReplaceWith(Math.Max(0, (settings.ActionPriority.Count - 1) / PageSize));
                return;
            }

            if (buttonID == RestoreDefaults)
            {
                settings.RestoreDefaultActionPriority();
                ReplaceWith(0);
                return;
            }

            if (buttonID == AddSpells)
            {
                Dispose();
                UIManager.Add(new AutoHuntSpellPickerGump(World, null, _page, true));
                return;
            }

            if (buttonID == AddSkills)
            {
                Dispose();
                UIManager.Add(new AutoHuntSkillPickerGump(World, null, _page));
                return;
            }

            if (buttonID < 100)
            {
                return;
            }

            int encoded = buttonID - 100;
            int displayedIndex = encoded / 10;
            int action = encoded % 10;
            if (!_visibleRuleIds.TryGetValue(displayedIndex, out string ruleId)) return;
            int index = settings.ActionPriority.FindIndex(item => item.RuleId == ruleId);
            if (index < 0) { ReplaceWith(_page); return; }

            if (action == 0)
            {
                settings.ActionPriority[index].Enabled = !settings.ActionPriority[index].Enabled;
                ReplaceWith(_page);
            }
            else if (action == 1 || action == 2)
            {
                int target = action == 1 ? index - 1 : index + 1;
                if (target >= 0 && target < settings.ActionPriority.Count)
                {
                    AutoHuntActionPriority item = settings.ActionPriority[index];
                    settings.ActionPriority.RemoveAt(index);
                    settings.ActionPriority.Insert(target, item);
                }
                ReplaceWith(Math.Min(_page, (settings.ActionPriority.Count - 1) / PageSize));
            }
            else if (action == 3)
            {
                AutoHuntActionConditionsGump conditions = new AutoHuntActionConditionsGump(World, index, _page);
                Dispose();
                UIManager.Add(conditions);
                conditions.BringOnTop();
            }
            else if (action == 4)
            {
                settings.ActionPriority.RemoveAt(index);
                ReplaceWith(Math.Min(_page, Math.Max(0, (settings.ActionPriority.Count - 1) / PageSize)));
            }
        }

        private void ReplaceWith(int page)
        {
            ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
            Dispose();
            UIManager.Add(new AutoHuntPriorityGump(World, page));
        }

        private static int RowButton(int index, int action) => 100 + index * 10 + action;

        private Label AddLabel(string text, int x, int y)
        {
            var label = new Label(text, true, 0x0481, 220, 1) { X = x, Y = y };
            Add(label);
            return label;
        }

        private NiceButton AddButton(string text, int x, int y, int width, int height, int id)
        {
            var button = new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1) { ButtonParameter = id, IsSelectable = false, RequireReleaseInside = true };
            Add(button);
            return button;
        }

        internal static string ActionText(AutoHuntActionId action)
        {
            switch (action)
            {
                case AutoHuntActionId.Discordance: return "불협화음";
                case AutoHuntActionId.PeacemakingSingle: return "단일 진정";
                case AutoHuntActionId.PeacemakingArea: return "광역 진정";
                case AutoHuntActionId.Provocation: return "도발";
                case AutoHuntActionId.Mastery: return "마스터리";
                case AutoHuntActionId.PetAttack: return "펫 공격";
                case AutoHuntActionId.AttackSpell: return "공격 마법";
                case AutoHuntActionId.WeaponAbility: return "무기 기술";
                case AutoHuntActionId.WeaponSecondaryAbility: return "보조 무기 기술";
                case AutoHuntActionId.Meditation: return "명상";
                case AutoHuntActionId.BasicAttack: return "일반 공격";
                case AutoHuntActionId.RegisteredSkill: return "수련 기술";
                default: return action.ToString();
            }
        }
    }

    internal sealed class AutoHuntActionConditionsGump : RememberedAutomationGump
    {
        private const int Mana = 1;
        private const int Health = 2;
        private const int Targets = 3;
        private const int Cooldown = 4;
        private const int SkipEffect = 5;
        private const int Retry = 6;
        private const int Target = 7;
        private const int Spell = 8;
        private const int Back = 9;
        private const int Skill = 10;
        private int _index;
        private readonly int _page;
        private readonly Profile _ownerProfile;
        private readonly string _ruleId;
        private readonly Label _values;

        public AutoHuntActionConditionsGump(World world, int index, int page) : base(world, 0, 0)
        {
            _ownerProfile = ProfileManager.CurrentProfile;
            _index = index;
            _page = page;
            var rules = World.AutoHuntManager.Settings.ActionPriority;
            _ruleId = index >= 0 && index < rules.Count ? rules[index].RuleId : null;
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            Width = 360;
            Height = 430;
            X = 24;
            Y = 45;
            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height });
            Add(new Label("행동 조건 편집", true, 0x0481, 330, 1) { X = 14, Y = 10 });
            _values = Add(new Label(string.Empty, true, 0x0481, 330, 1) { X = 14, Y = 48 });
            AddButton("최소 마나 기준 변경", 12, 132, 326, 28, Mana);
            AddButton("체력 발동 기준 변경", 12, 166, 326, 28, Health);
            AddButton("최소 대상 수 변경", 12, 200, 326, 28, Targets);
            AddButton("재사용 간격 변경", 12, 234, 326, 28, Cooldown);
            AddButton("효과 중복 방지", 12, 268, 158, 28, SkipEffect);
            AutoHuntSettings actionSettings = World.AutoHuntManager.Settings;
            actionSettings.EnsureActionPriority();
            bool isRegisteredSkill = _index >= 0 && _index < actionSettings.ActionPriority.Count
                && actionSettings.ActionPriority[_index].Action == AutoHuntActionId.RegisteredSkill;
            AddButton(isRegisteredSkill ? "대상 오류 재시도" : "실패 재시도", 178, 268, 160, 28, Retry);
            int backY = 302;
            if (World.AutoHuntManager.CanCycleActionTarget(index))
            {
                AddButton("대상 유형 변경", 12, backY, 326, 28, Target);
                backY += 34;
            }
            if (World.AutoHuntManager.CanCycleActionSpell(index))
            {
                AddButton("주문 선택 변경", 12, backY, 326, 28, Spell);
                backY += 34;
            }
            if (World.AutoHuntManager.CanCycleActionSkill(index))
            {
                AddButton("수련 기술 선택", 12, backY, 326, 28, Skill);
                backY += 34;
            }
            AddButton("우선순위로 돌아가기", 12, backY, 326, 28, Back);
            UpdateValues();
            RestoreWindowPosition();
        }

        public override void OnButtonClick(int buttonID)
        {
            if (IsDisposed || _ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            settings.EnsureActionPriority();
            _index = settings.ActionPriority.FindIndex(item => item.RuleId == _ruleId);
            if (_index < 0)
            {
                Dispose();
                UIManager.Add(new AutoHuntPriorityGump(World, _page));
                return;
            }
            AutoHuntActionPriority rule = settings.ActionPriority[_index];
            switch (buttonID)
            {
                case Mana: rule.MinimumMana = NextValue(rule.MinimumMana, 0, 20, 40, 60, 80); break;
                case Health: rule.HealthAtOrBelow = NextValue(rule.HealthAtOrBelow, 0, 30, 50, 70, 90); break;
                case Targets: rule.MinimumTargets = NextValue(rule.MinimumTargets, 1, 2, 3, 4, 5, 6); break;
                case Cooldown: rule.CooldownMilliseconds = NextValue(rule.CooldownMilliseconds, 1500, 3000, 5000, 10000, 20000); break;
                case SkipEffect: rule.SkipIfEffectActive = !rule.SkipIfEffectActive; break;
                case Retry: rule.RetryOnFailure = !rule.RetryOnFailure; break;
                case Target: World.AutoHuntManager.CycleActionTarget(_index); break;
                case Spell:
                    Dispose();
                    UIManager.Add(new AutoHuntSpellPickerGump(World, rule.RuleId, _page, true));
                    return;
                case Skill:
                    Dispose();
                    UIManager.Add(new AutoHuntSkillPickerGump(World, rule.RuleId, _page));
                    return;
                case Back:
                    Dispose();
                    UIManager.Add(new AutoHuntPriorityGump(World, _page));
                    return;
            }
            UpdateValues();
            ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
        }

        private void UpdateValues()
        {
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            if (_index < 0 || _index >= settings.ActionPriority.Count) { _values.Text = "행동이 삭제되었습니다"; return; }
            AutoHuntActionPriority rule = settings.ActionPriority[_index];
            string selected = rule.Action == AutoHuntActionId.RegisteredSkill
                ? "기술 " + World.AutoHuntManager.GetActionSkillText(rule)
                : "주문 " + World.AutoHuntManager.GetActionSpellText(rule);
            _values.Text = AutoHuntPriorityGump.ActionText(rule.Action) + "\n" + selected
                + " / 대상 " + World.AutoHuntManager.GetActionTargetText(rule)
                + "\n최소 마나 " + rule.MinimumMana + "% / 체력 " + rule.HealthAtOrBelow + "% 이하\n최소 대상 "
                + rule.MinimumTargets + "마리 / 재사용 " + (rule.CooldownMilliseconds / 1000.0).ToString("0.0")
                + "초\n효과 중복 방지 " + OnOff(rule.SkipIfEffectActive) + " / " + (rule.Action == AutoHuntActionId.RegisteredSkill ? "대상 오류 재시도 " : "실패 재시도 ") + OnOff(rule.RetryOnFailure);
        }

        private static int NextValue(int current, params int[] values)
        {
            int index = Array.IndexOf(values, current);
            return values[(index + 1) % values.Length];
        }

        private Label Add(Label control) { base.Add(control); return control; }
        private void AddButton(string text, int x, int y, int width, int height, int id)
        {
            Add(new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1) { ButtonParameter = id, IsSelectable = false, RequireReleaseInside = true });
        }
        private static string OnOff(bool value) => value ? "켜짐" : "꺼짐";
    }
}
