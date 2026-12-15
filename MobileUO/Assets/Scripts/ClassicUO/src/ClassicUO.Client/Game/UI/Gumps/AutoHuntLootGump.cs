using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;

namespace ClassicUO.Game.UI.Gumps
{
    internal sealed class AutoHuntLootGump : Gump
    {
        private const int PageSize = 12;
        private const int Previous = 1;
        private const int NextPage = 2;
        private const int ItemsTab = 3;
        private const int AttributesTab = 4;
        private const int HistoryTab = 17;
        private const int Equipment = 5;
        private const int Imbuing = 6;
        private const int Carve = 7;
        private const int Scissor = 8;
        private const int Weight = 9;
        private const int ItemCount = 10;
        private const int Condition = 11;
        private const int Required = 12;
        private const int Back = 13;
        private const int PropertyCount = 14;
        private const int AlwaysLootLastGraphic = 15;
        private const int NeverLootLastGraphic = 16;

        private static readonly AutoHuntLootCategory[] Categories = Enum.GetValues(typeof(AutoHuntLootCategory)).Cast<AutoHuntLootCategory>()
            .Where(category => category != AutoHuntLootCategory.Artifacts && category != AutoHuntLootCategory.OtherRareRewards).ToArray();
        private static readonly AutoHuntLootAttribute[] Attributes = Enum.GetValues(typeof(AutoHuntLootAttribute)).Cast<AutoHuntLootAttribute>().ToArray();
        private readonly int _tab;
        private readonly int _page;
        private readonly Profile _ownerProfile;
        protected override bool HasExplicitCloseButton => true;

        public AutoHuntLootGump(World world) : this(world, 0, 0) { }

        private AutoHuntLootGump(World world, int tab, int page) : base(world, 0, 0)
        {
            _ownerProfile = ProfileManager.CurrentProfile;
            CanMove = true;
            CanCloseWithRightClick = true;
            CanCloseWithEsc = true;
            Width = 370;
            Height = 600;
            X = 24;
            Y = 45;
            _tab = Math.Max(0, Math.Min(2, tab));
            int count = _tab == 0 ? Categories.Length : _tab == 1 ? Attributes.Length : World.AutoHuntManager.LootHistory.Count;
            _page = Math.Max(0, Math.Min(page, Math.Max(0, (count - 1) / PageSize)));
            Add(new ResizePic(0x0BB8) { Width = Width, Height = Height });
            Add(new Label("자동사냥 전리품 설정", true, 0x0481, 330, 1) { X = 14, Y = 10 });
            AddButton("종류", 12, 36, 86, 26, ItemsTab);
            AddButton("장비 속성", 104, 36, 106, 26, AttributesTab);
            AddButton("획득 기록", 214, 36, 66, 26, HistoryTab);
            AddButton("←", 282, 36, 32, 26, Previous);
            AddButton("→", 318, 36, 32, 26, NextPage);

            if (_tab == 0)
            {
                AddLootCategoryRows();
                if (_page > 0)
                {
                    AddButton("장비 전체", 12, 410, 158, 26, Equipment);
                    AddButton("임뷰잉 재료", 178, 410, 160, 26, Imbuing);
                    AddButton("시체 채집", 12, 442, 158, 26, Carve);
                    AddButton("원피 가공", 178, 442, 160, 26, Scissor);
                    AddButton("무게 기준", 12, 474, 158, 26, Weight);
                    AddButton("가방 수량", 178, 474, 160, 26, ItemCount);
                }
            }
            else if (_tab == 1)
            {
                AddAttributeRows();
                AddButton("조건 " + ModeText(World.AutoHuntManager.Settings.LootConditionMode), 12, 442, 158, 26, Condition);
                AddButton("필요 조건 수 " + World.AutoHuntManager.Settings.LootConditionsRequired, 178, 442, 160, 26, Required);
                AddButton("최소 마법 속성 수 " + World.AutoHuntManager.Settings.MinimumMagicPropertyCount, 12, 474, 326, 26, PropertyCount);
                AddLabel("속성값이 없으면 아이템 획득을 보류하고 속성을 요청합니다.", 14, 502);
            }
            else
            {
                IReadOnlyList<string> history = World.AutoHuntManager.LootHistory;
                int first = _page * PageSize;
                for (int i = 0; i < PageSize && first + i < history.Count; i++)
                {
                    AddLabel((first + i + 1) + ". " + history[first + i], 14, 68 + i * 28);
                }
                if (history.Count == 0) AddLabel("서버가 가방 이동을 확인한 전리품이 아직 없습니다.", 14, 68);
                AddLabel("최근 성공한 아이템 이동만 기록합니다. 기록은 자동사냥 시작 때 초기화됩니다.", 14, 432);
            }

            AddButton("닫기", 12, 566, 326, 26, Back);
            SetInScreen();
        }

        public override void OnButtonClick(int buttonID)
        {
            if (IsDisposed || _ownerProfile == null || _ownerProfile != ProfileManager.CurrentProfile) { Dispose(); return; }
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            if (buttonID == ItemsTab || buttonID == AttributesTab)
            {
                Replace(buttonID == ItemsTab ? 0 : 1, 0);
                return;
            }

            if (buttonID == Previous || buttonID == NextPage)
            {
                int itemCount = _tab == 0 ? Categories.Length : _tab == 1 ? Attributes.Length : World.AutoHuntManager.LootHistory.Count;
                int maxPage = Math.Max(0, (itemCount + PageSize - 1) / PageSize - 1);
                Replace(_tab, Math.Max(0, Math.Min(maxPage, _page + (buttonID == NextPage ? 1 : -1))));
                return;
            }

            if (buttonID == HistoryTab)
            {
                Replace(2, 0);
                return;
            }

            if (buttonID == Back)
            {
                Dispose();
                return;
            }

            if (_tab == 0 && buttonID >= 100 && buttonID < 100 + PageSize)
            {
                int index = _page * PageSize + buttonID - 100;
                if (index >= 0 && index < Categories.Length)
                {
                    AutoHuntLootCategory category = Categories[index];
                    if (!settings.LootCategories.Remove(category)) settings.LootCategories.Add(category);
                    Replace(_tab, _page);
                }
                return;
            }

            if (_tab == 1 && buttonID >= 200 && buttonID < 200 + PageSize)
            {
                int index = _page * PageSize + buttonID - 200;
                if (index >= 0 && index < Attributes.Length)
                {
                    AutoHuntLootAttribute attribute = Attributes[index];
                    if (settings.MinimumAttributes == null) settings.MinimumAttributes = new List<AutoHuntLootAttributeRule>();
                    AutoHuntLootAttributeRule rule = settings.MinimumAttributes.FirstOrDefault(item => item != null && item.Attribute == attribute);
                    int nextValue = NextThreshold(rule?.Minimum ?? 0);
                    settings.MinimumAttributes.RemoveAll(item => item != null && item.Attribute == attribute);
                    if (nextValue > 0) settings.MinimumAttributes.Add(new AutoHuntLootAttributeRule { Attribute = attribute, Minimum = nextValue });
                    Replace(_tab, _page);
                }
                return;
            }

            switch (buttonID)
            {
                case Equipment: settings.LootAllEquipment = !settings.LootAllEquipment; break;
                case Imbuing: settings.LootImbuingMaterials = !settings.LootImbuingMaterials; break;
                case Carve: settings.CarveCorpses = !settings.CarveCorpses; break;
                case Scissor: settings.CutHidesWithShears = !settings.CutHidesWithShears; break;
                case Weight: settings.MaximumLootWeightPercent = CycleSetting(settings.MaximumLootWeightPercent, 70, 80, 90, 95, 100); break;
                case ItemCount: settings.MaximumLootItemCount = CycleSetting(settings.MaximumLootItemCount, 50, 100, 120, 200, 250); break;
                case Condition:
                    settings.LootConditionMode = (AutoHuntLootConditionMode)(((int)settings.LootConditionMode + 1) % 3);
                    break;
                case Required:
                {
                    int activeRules = Math.Max(1, settings.MinimumAttributes?.Count(item => item != null && item.Minimum > 0) ?? 0);
                    settings.LootConditionsRequired = settings.LootConditionsRequired >= activeRules ? 1 : settings.LootConditionsRequired + 1;
                    break;
                }
                case PropertyCount: settings.MinimumMagicPropertyCount = (settings.MinimumMagicPropertyCount + 1) % 9; break;
                case AlwaysLootLastGraphic: World.AutoHuntManager.ToggleLastTargetLootGraphic(true); break;
                case NeverLootLastGraphic: World.AutoHuntManager.ToggleLastTargetLootGraphic(false); break;
            }
            Replace(_tab, _page);
        }

        private void AddLootCategoryRows()
        {
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            int first = _page * PageSize;
            for (int i = 0; i < PageSize && first + i < Categories.Length; i++)
            {
                AutoHuntLootCategory category = Categories[first + i];
                AddButton((settings.LootCategories.Contains(category) ? "✓  " : "□  ") + CategoryText(category), 12, 68 + i * 28, 326, 24, 100 + i);
            }
            if (_page == 0)
            {
                AddLabel("골드는 메인 창에서 설정합니다. 아티팩트는 아래 그래픽 ID로 직접 지정하세요.", 14, 410);
                AddLabel("다음 페이지에서 장비·임뷰잉·채집·가방 제한을 설정합니다.", 14, 438);
            }
            else
            {
                AddLabel("장비 전체 " + OnOff(settings.LootAllEquipment) + " / 임뷰잉 재료 " + OnOff(settings.LootImbuingMaterials) + " / " + World.AutoHuntManager.GetLastTargetLootGraphicText(), 14, 502);
                AddButton("마지막 아이템 강제 획득", 12, 526, 158, 24, AlwaysLootLastGraphic);
                AddButton("마지막 아이템 제외", 178, 526, 160, 24, NeverLootLastGraphic);
            }
        }

        private void AddAttributeRows()
        {
            AutoHuntSettings settings = World.AutoHuntManager.Settings;
            int first = _page * PageSize;
            for (int i = 0; i < PageSize && first + i < Attributes.Length; i++)
            {
                AutoHuntLootAttribute attribute = Attributes[first + i];
                int value = settings.MinimumAttributes?.FirstOrDefault(item => item != null && item.Attribute == attribute)?.Minimum ?? 0;
                AddButton((value > 0 ? "✓  " : "□  ") + AttributeText(attribute) + " ≥ " + value, 12, 68 + i * 28, 326, 24, 200 + i);
            }
        }

        private static int NextThreshold(int current)
        {
            int[] values = { 0, 1, 2, 4, 5, 8, 10, 12, 15, 20, 30, 40, 60, 100 };
            int index = Array.IndexOf(values, current);
            return values[(index + 1 + values.Length) % values.Length];
        }

        private static int CycleSetting(int current, params int[] values)
        {
            int index = Array.IndexOf(values, current);
            return values[(index + 1 + values.Length) % values.Length];
        }

        private void Replace(int tab, int page)
        {
            ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
            Dispose();
            UIManager.Add(new AutoHuntLootGump(World, tab, page));
        }

        private void AddLabel(string text, int x, int y) => Add(new Label(text, true, 0x0481, 330, 1) { X = x, Y = y });

        private void AddButton(string text, int x, int y, int width, int height, int id)
        {
            Add(new NiceButton(x, y, width, height, ButtonAction.Activate, text, hue: 0x0481, font: 1) { ButtonParameter = id, IsSelectable = false, RequireReleaseInside = true });
        }

        private static string CategoryText(AutoHuntLootCategory category)
        {
            switch (category)
            {
                case AutoHuntLootCategory.Gems: return "보석";
                case AutoHuntLootCategory.PowerScrolls: return "파워스크롤";
                case AutoHuntLootCategory.MasteryBooks: return "마스터리 교본";
                case AutoHuntLootCategory.Weapons: return "일반 무기";
                case AutoHuntLootCategory.MagicWeapons: return "속성 무기";
                case AutoHuntLootCategory.Armor: return "일반 방어구";
                case AutoHuntLootCategory.MagicArmor: return "속성 방어구";
                case AutoHuntLootCategory.Shields: return "방패";
                case AutoHuntLootCategory.Jewelry: return "장신구";
                case AutoHuntLootCategory.Spellbooks: return "마법서";
                case AutoHuntLootCategory.Instruments: return "악기";
                case AutoHuntLootCategory.Leather: return "가죽 및 원피";
                case AutoHuntLootCategory.Wood: return "목재";
                case AutoHuntLootCategory.OreAndIngots: return "광석·주괴";
                case AutoHuntLootCategory.Scales: return "비늘";
                case AutoHuntLootCategory.Feathers: return "깃털";
                case AutoHuntLootCategory.Meat: return "고기";
                case AutoHuntLootCategory.Wool: return "양털";
                case AutoHuntLootCategory.Alchemy: return "물약";
                case AutoHuntLootCategory.Reagents: return "마법 시약";
                case AutoHuntLootCategory.ImbuingMaterials: return "임뷰잉 재료";
                default: return "기타 희귀 보상";
            }
        }

        private static string AttributeText(AutoHuntLootAttribute attribute)
        {
            switch (attribute)
            {
                case AutoHuntLootAttribute.HitChance: return "명중률 증가";
                case AutoHuntLootAttribute.DefenseChance: return "방어확률 증가";
                case AutoHuntLootAttribute.SwingSpeed: return "공격속도 증가";
                case AutoHuntLootAttribute.DamageIncrease: return "무기 피해 증가";
                case AutoHuntLootAttribute.LowerManaCost: return "마나 소모 감소";
                case AutoHuntLootAttribute.LowerReagentCost: return "마법 재료 소모 감소";
                case AutoHuntLootAttribute.ManaRegeneration: return "마나 재생";
                case AutoHuntLootAttribute.ManaIncrease: return "마나 증가";
                case AutoHuntLootAttribute.Intelligence: return "지능 증가";
                case AutoHuntLootAttribute.SpellDamage: return "마법 피해 증가";
                case AutoHuntLootAttribute.FasterCastRecovery: return "시전 회복";
                case AutoHuntLootAttribute.FasterCasting: return "빠른 시전";
                case AutoHuntLootAttribute.Luck: return "행운";
                case AutoHuntLootAttribute.HitPoints: return "체력 증가";
                case AutoHuntLootAttribute.Stamina: return "스태미나 증가";
                case AutoHuntLootAttribute.HitRegeneration: return "체력 재생";
                case AutoHuntLootAttribute.StaminaRegeneration: return "스태미나 재생";
                case AutoHuntLootAttribute.PhysicalResistance: return "물리 저항";
                case AutoHuntLootAttribute.FireResistance: return "화염 저항";
                case AutoHuntLootAttribute.ColdResistance: return "냉기 저항";
                case AutoHuntLootAttribute.PoisonResistance: return "독 저항";
                case AutoHuntLootAttribute.EnergyResistance: return "에너지 저항";
                case AutoHuntLootAttribute.HitLifeLeech: return "체력 흡수";
                case AutoHuntLootAttribute.HitManaLeech: return "마나 흡수";
                case AutoHuntLootAttribute.HitStaminaLeech: return "스태미나 흡수";
                case AutoHuntLootAttribute.Slayer: return "슬레이어";
                case AutoHuntLootAttribute.Exceptional: return "예외 품질";
                case AutoHuntLootAttribute.Durability: return "내구도";
                default: return "내구도";
            }
        }

        private static string ModeText(AutoHuntLootConditionMode mode)
        {
            switch (mode)
            {
                case AutoHuntLootConditionMode.All: return "모두 만족";
                case AutoHuntLootConditionMode.AtLeast: return "지정 수 이상";
                default: return "하나 이상";
            }
        }

        private static string OnOff(bool value) => value ? "켜짐" : "꺼짐";
    }
}
