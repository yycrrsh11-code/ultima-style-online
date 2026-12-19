using System;
using System.Collections.Generic;
using System.Reflection;
using Server;
using Server.Gumps;
using Server.Items;
using Server.Network;

namespace Server.Mobiles
{
    // Bank-only equipment comparison. It never considers the backpack or
    // ground loot and only applies upgrades after a second validation pass.
    internal static class BankGearOptimizer
    {
        internal sealed class Candidate
        {
            internal Item Gear;
            internal int Score;
            internal Layer Slot;
        }

        private static readonly Dictionary<Layer, string> SlotNames = new Dictionary<Layer, string>
        {
            { Layer.OneHanded, "주무기·마법서" }, { Layer.TwoHanded, "양손 무기" },
            { Layer.Helm, "머리" }, { Layer.Neck, "목걸이" }, { Layer.Gloves, "장갑" },
            { Layer.Arms, "팔" }, { Layer.InnerTorso, "상의" }, { Layer.OuterTorso, "겉옷" },
            { Layer.InnerLegs, "하의" }, { Layer.OuterLegs, "겉바지" }, { Layer.Shoes, "신발" },
            { Layer.Waist, "허리" }, { Layer.Cloak, "망토" }, { Layer.Ring, "반지" },
            { Layer.Bracelet, "팔찌" }, { Layer.Earrings, "귀걸이" }
        };

        internal static void Open(PlayerMobile owner)
        {
            if (!Safe(owner))
            {
                owner?.SendMessage("트라멜 안전 지역에서 전투를 종료한 후 이용하세요.");
                return;
            }
            owner.CloseGump(typeof(BankGearGump));
            owner.SendGump(new BankGearGump(owner, Build(owner)));
        }

        private static bool Safe(PlayerMobile owner)
        {
            return owner != null && !owner.Deleted && owner.Alive && owner.NetState != null &&
                owner.Map == Map.Trammel && owner.BankBox != null && owner.Backpack != null &&
                owner.Combatant == null && !owner.Warmode && owner.Holding == null &&
                owner.HasTrade == false && owner.Spell == null && owner.Target == null;
        }

        internal static Dictionary<Layer, List<Candidate>> Build(PlayerMobile owner)
        {
            var result = new Dictionary<Layer, List<Candidate>>();
            bool books = owner.FindItemOnLayer(Layer.OneHanded) is Spellbook ||
                owner.FindItemOnLayer(Layer.TwoHanded) is Spellbook;
            foreach (Item item in Walk(owner.BankBox))
            {
                if (!Eligible(item, books) || !SlotNames.ContainsKey(item.Layer)) continue;
                if (item is BaseWeapon candidate && owner.Weapon is BaseWeapon active &&
                    active.Parent == owner && candidate.Skill != active.Skill &&
                    candidate.WeaponAttributes.UseBestSkill <= 0) continue;
                int score = Score(item, books);
                if (!result.TryGetValue(item.Layer, out List<Candidate> list))
                    result[item.Layer] = list = new List<Candidate>();
                list.Add(new Candidate { Gear = item, Score = score, Slot = item.Layer });
            }
            foreach (Layer slot in new List<Layer>(result.Keys))
            {
                Item current = owner.FindItemOnLayer(slot);
                int currentScore = current == null ? 0 : Score(current, books);
                result[slot].RemoveAll(c => c.Score < currentScore + 5);
                result[slot].Sort((a, b) => b.Score.CompareTo(a.Score));
                if (result[slot].Count > 3) result[slot].RemoveRange(3, result[slot].Count - 3);
                if (result[slot].Count == 0) result.Remove(slot);
            }
            return result;
        }

        private static IEnumerable<Item> Walk(Container container)
        {
            if (container == null) yield break;
            foreach (Item item in new List<Item>(container.Items))
            {
                yield return item;
                if (item is Container nested)
                    foreach (Item child in Walk(nested)) yield return child;
            }
        }

        private static bool Eligible(Item item, bool books)
        {
            if (item == null || item.Deleted || !item.Movable || item.LootType == LootType.Cursed ||
                item.Nontransferable || item.QuestItem || item.IsLockedDown || item.IsSecure ||
                item.Insured || item.BlessedFor != null || item.Layer == Layer.Invalid) return false;
            if (item is Spellbook) return books;
            if (item is BaseWeapon) return !books;
            return item is BaseArmor || item is BaseJewel || item is BaseClothing;
        }

        private static int Read(Item item, string property)
        {
            try
            {
                PropertyInfo info = item.GetType().GetProperty(property, BindingFlags.Instance | BindingFlags.Public);
                if (info != null && info.PropertyType == typeof(int)) return (int)info.GetValue(item, null);
            }
            catch { }
            return 0;
        }

        private static AosAttributes Attributes(Item item)
        {
            if (item is Spellbook book) return book.Attributes;
            if (item is BaseWeapon weapon) return weapon.Attributes;
            if (item is BaseArmor armor) return armor.Attributes;
            if (item is BaseJewel jewel) return jewel.Attributes;
            if (item is BaseClothing clothing) return clothing.Attributes;
            return null;
        }

        private static int Score(Item item, bool books)
        {
            AosAttributes a = Attributes(item);
            if (a == null) return 0;
            int score = a.DefendChance * 3 + a.BonusHits * 3 + a.BonusStam + a.RegenHits * 2;
            score += a.BonusStr + a.BonusDex + a.BonusInt + a.BonusMana * 2;
            score += a.LowerManaCost * 4 + a.LowerRegCost * 3 + a.RegenMana * 5;
            if (item is Spellbook)
                return score + a.SpellDamage * 6 + a.CastSpeed * 24 + a.CastRecovery * 14;
            if (item is BaseWeapon weapon)
                return score + a.WeaponDamage * 4 + a.WeaponSpeed * 4 + a.AttackChance * 4 +
                    Read(weapon, "MinDamage") + Read(weapon, "MaxDamage") + Read(weapon, "DurabilityLevel") * 5;
            if (item is BaseArmor)
                return score + Read(item, "PhysicalResistance") * 5 + Read(item, "FireResistance") * 5 +
                    Read(item, "ColdResistance") * 5 + Read(item, "PoisonResistance") * 5 +
                    Read(item, "EnergyResistance") * 5 + Read(item, "ArmorRating") * 2;
            if (item is BaseJewel || item is BaseClothing)
                return score + Read(item, "PhysicalResistance") * 5 + Read(item, "FireResistance") * 5 +
                    Read(item, "ColdResistance") * 5 + Read(item, "PoisonResistance") * 5 +
                    Read(item, "EnergyResistance") * 5;
            return score;
        }

        private static string Name(Item item)
        {
            return String.IsNullOrWhiteSpace(item.Name) ? item.GetType().Name : item.Name;
        }

        private static bool Apply(PlayerMobile owner, Dictionary<Layer, List<Candidate>> plan)
        {
            if (!Safe(owner)) return false;
            foreach (KeyValuePair<Layer, List<Candidate>> pair in plan)
            {
                if (pair.Value.Count == 0) continue;
                Candidate chosen = pair.Value[0];
                if (chosen.Gear == null || chosen.Gear.Deleted || !chosen.Gear.IsChildOf(owner.BankBox)) continue;
                Item old = owner.FindItemOnLayer(pair.Key);
                owner.Backpack.DropItem(chosen.Gear);
                if (chosen.Gear.Parent != owner.Backpack) return false;
                if (old != null)
                {
                    owner.BankBox.DropItem(old);
                    if (old.Parent != owner.BankBox) return false;
                }
                if (!owner.EquipItem(chosen.Gear))
                {
                    if (old != null) { owner.Backpack.DropItem(old); owner.EquipItem(old); }
                    return false;
                }
            }
            return true;
        }

        internal sealed class BankGearGump : Gump
        {
            private readonly PlayerMobile _owner;
            private readonly Dictionary<Layer, List<Candidate>> _plan;
            internal BankGearGump(PlayerMobile owner, Dictionary<Layer, List<Candidate>> plan) : base(20, 20)
            {
                _owner = owner; _plan = plan;
                AddPage(0); AddBackground(0, 0, 430, 520, 5054);
                AddLabel(18, 12, 1153, "은행 장비 최적화");
                AddLabel(18, 36, 63, "현재 장비보다 점수 5 이상 높은 은행 장비만 표시");
                int y = 68;
                if (plan.Count == 0) AddLabel(18, y, 1153, "교체할 만큼 더 좋은 장비가 없습니다.");
                foreach (KeyValuePair<Layer, List<Candidate>> pair in plan)
                {
                    AddLabel(18, y, 63, SlotNames[pair.Key]); y += 22;
                    foreach (Candidate candidate in pair.Value)
                    {
                        AddLabel(32, y, 1153, candidate.Score + "점  " + Name(candidate.Gear)); y += 20;
                    }
                    y += 6;
                    if (y > 420) break;
                }
                AddButton(18, 470, 4005, 4007, 1, GumpButtonType.Reply, 0);
                AddLabel(53, 470, 1153, "최고점 장비 전체 교체");
                AddButton(260, 470, 4017, 4019, 0, GumpButtonType.Reply, 0);
                AddLabel(295, 470, 1153, "닫기");
            }
            public override void OnResponse(NetState sender, RelayInfo info)
            {
                if (sender == null || sender.Mobile != _owner || _owner.NetState != sender || info.ButtonID != 1) return;
                if (Apply(_owner, _plan)) _owner.SendMessage("은행 장비 최적화 완료. 기존 장비는 은행에 보관했습니다.");
                else _owner.SendMessage("장비 교체를 완료하지 못했습니다. 장비 상태를 확인하세요.");
            }
        }
    }
}
