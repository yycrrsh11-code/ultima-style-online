using System;
using System.Collections.Generic;
using Server.Gumps;
using Server.Items;
using Server.Network;

namespace Server.Mobiles
{
    // Presentation only. The server creates every row and rebuilds the quote
    // before the existing vendor transaction handlers receive any response.
    public sealed class MobileTradeWindow : Gump
    {
        private const string Key = "MobileShopSize1";
        private const int Limit = 99;
        private static readonly int[] Widths = { 360, 530, 650 };
        private static readonly int[] Heights = { 348, 364, 424 };
        private static readonly string[] Sizes = { "소", "중", "대" };

        public static void Initialize()
        {
            Server.Commands.CommandSystem.Register("ShopUI", AccessLevel.Player, e =>
            {
                if (!(e.Mobile is PlayerMobile p) || !(p.Account is Server.Accounting.Account account)) return;
                bool enable = !Use(p);
                p.CloseGump(typeof(MobileTradeWindow));
                account.SetTag(Key, enable ? "1" : "classic");
                p.SendMessage(enable ? "모바일 상점 ON. 상인을 다시 선택하세요." : "기본 상점으로 변경했습니다. 복원은 [ShopUI");
            });
        }

        public static bool Use(Mobile m)
        {
            return m is PlayerMobile && (!(m.Account is Server.Accounting.Account a) || a.GetTag(Key) != "classic");
        }

        private sealed class Row
        {
            public Server.Serial Id;
            public string Name;
            public int Art, Hue, Price, Stock, Quantity;
        }

        // Snapshot once per preview and again at submission. A different
        // equipped weapon or a new hunt profile can only remove sale candidates.
        private sealed class Keep
        {
            private readonly Type ammo;
            private readonly bool reagents, bandages, instruments;

            public Keep(PlayerMobile p)
            {
                if (p.Weapon is BaseRanged ranged) ammo = ranged.AmmoType;
                reagents = AutoHuntPets.UsesMagicSupplies(p);
                bandages = p.Skills[SkillName.Healing].Value > 0 || AutoDiscordance.NeedsBandages(p);
                instruments = AutoDiscordance.BardOn(p) ||
                    (!AutoDiscordance.Profile(p).BardChosen && p.Skills[SkillName.Discordance].Value > 0);
            }

            public bool Protected(Item item)
            {
                if (item == null || item.Deleted || item.IsArtifact || item.QuestItem || item.Insured ||
                    item.Nontransferable || item.BlessedFor != null || !item.Movable || !item.IsStandardLoot() ||
                    item.LootType != LootType.Regular || item is Container || item is Spellbook ||
                    item is BaseTalisman || item is BaseDecorationArtifact || item is Gold ||
                    item is BankCheck || item is PowerScroll || item is ScrollOfAlacrity) return true;
                if (item is BaseWeapon w && (w.IsSetItem || w.IsImbued || w.PlayerConstructed || w.Crafter != null)) return true;
                if (item is BaseArmor a && (a.IsImbued || a.PlayerConstructed || a.Crafter != null)) return true;
                if (ammo != null && ammo.IsInstanceOfType(item)) return true;
                if (bandages && item is Bandage) return true;
                if (instruments && item is BaseInstrument) return true;
                Type t = item.GetType();
                return reagents && (Array.IndexOf(Loot.RegTypes, t) >= 0 ||
                    Array.IndexOf(Loot.NecroRegTypes, t) >= 0 || Array.IndexOf(Loot.MysticRegTypes, t) >= 0);
            }

            public string Summary()
            {
                return (ammo == typeof(Arrow) ? "화살 " : ammo == typeof(Bolt) ? "볼트 " : ammo != null ? "탄약 " : "") +
                    (reagents ? "시약 " : "") + (bandages ? "붕대 " : "") + (instruments ? "악기 " : "");
            }
        }

        private sealed class Order
        {
            public PlayerMobile Owner;
            public BaseVendor Vendor;
            public bool Buying, Review, Bulk, GeneralStore;
            public string Kept;

            public void SelectBulk()
            {
                if (Buying || !GeneralStore || Review) return;
                var keep = new Keep(Owner);
                int count = 0, remaining = 0, skipped = 0;
                long sum = 0;
                int cap = Math.Min(Limit, BaseVendor.MaxSell);
                foreach (var row in Rows)
                {
                    row.Quantity = 0;
                    var item = World.FindItem(row.Id);
                    if (row.Price <= 0 || keep.Protected(item) || !item.IsChildOf(Owner.Backpack))
                    { skipped++; continue; }
                    int quantity = Math.Min(item.Amount, row.Stock);
                    long amount = (long)row.Price * quantity;
                    if (count >= cap || sum + amount > Int32.MaxValue) { remaining++; continue; }
                    row.Quantity = quantity;
                    sum += amount;
                    count++;
                }
                Selected = -1;
                Bulk = Review = count > 0;
                if (!Bulk) { Owner.SendMessage("보호 물품을 제외하면 일괄판매할 물건이 없습니다."); return; }
                SourcePage = Page;
                Page = 0;
                Kept = keep.Summary();
                Owner.SendMessage("판매 전 확인: " + count + "묶음 / 보호 제외 " + skipped + "묶음. 일반 마법 장비도 포함됩니다.");
                if (remaining > 0) Owner.SendMessage("한도 초과 " + remaining + "묶음은 다음 거래에 판매하세요.");
            }
            public int Size, Page, Selected = -1, SourcePage;
            public DateTime Expires = DateTime.UtcNow.AddMinutes(3);
            public readonly List<Row> Rows = new List<Row>();
            public readonly Dictionary<Server.Serial, Row> ById = new Dictionary<Server.Serial, Row>();

            public void Add(Server.Serial serial, string name, int art, int hue, int price, int amount)
            {
                if (price < 0 || amount <= 0 || ById.ContainsKey(serial)) return;
                var row = new Row { Id = serial, Name = name ?? "", Art = art, Hue = hue,
                    Price = price, Stock = Math.Min(amount, 32767) };
                Rows.Add(row);
                ById.Add(serial, row);
            }

            public bool Valid()
            {
                return Owner != null && !Owner.Deleted && Owner.Alive && Owner.NetState != null &&
                    Owner.Backpack != null && Vendor != null && !Vendor.Deleted && Vendor.Alive &&
                    Owner.Map == Vendor.Map && Owner.InRange(Vendor, 10) && Owner.CanSee(Vendor) &&
                    Owner.InLOS(Vendor) && !Owner.HasTrade && Owner.Holding == null &&
                    !World.Saving && !World.Loading && !Core.Closing && Vendor.CheckVendorAccess(Owner) &&
                    (Buying ? Vendor.IsActiveSeller : Vendor.IsActiveBuyer) && Use(Owner);
            }

            public long Total(out int lines)
            {
                long total = 0;
                lines = 0;
                foreach (var row in Rows)
                    if (row.Quantity > 0) { lines++; total += (long)row.Price * row.Quantity; }
                return total;
            }

            public void Show()
            {
                Owner.CloseGump(typeof(MobileTradeWindow));
                Owner.SendGump(new MobileTradeWindow(this));
            }

            public void Submit(Order fresh)
            {
                long total = Total(out int lines);
                if (!Review || !Valid() || DateTime.UtcNow >= Expires ||
                    lines < 1 || lines > Limit || total > Int32.MaxValue) return;
                if (Bulk && (Buying || !fresh.GeneralStore || lines > BaseVendor.MaxSell)) return;
                Keep keep = Bulk ? new Keep(Owner) : null;
                var buy = new List<BuyItemResponse>();
                var sell = new List<SellItemResponse>();
                foreach (var row in Rows)
                {
                    if (row.Quantity == 0) continue;
                    if (!fresh.ById.TryGetValue(row.Id, out Row updated) || row.Quantity < 0 ||
                        row.Quantity > updated.Stock || row.Price != updated.Price || row.Name != updated.Name ||
                        row.Art != updated.Art || row.Hue != updated.Hue)
                    {
                        Owner.SendMessage("가격, 수량 또는 품목이 바뀌어 거래를 취소했습니다. 다시 선택하세요.");
                        fresh.Show();
                        return;
                    }
                    if (Buying) buy.Add(new BuyItemResponse(row.Id, row.Quantity));
                    else
                    {
                        var item = World.FindItem(row.Id);
                        if (Bulk && (keep.Protected(item) || updated.Price <= 0))
                        {
                            Owner.SendMessage("보호 대상이 바뀌어 일괄판매를 취소했습니다. 다시 선택하세요.");
                            fresh.Show();
                            return;
                        }
                        if (item == null || item.Deleted || !item.IsChildOf(Owner.Backpack) ||
                            !item.IsStandardLoot() || !item.Movable || item.Amount < row.Quantity ||
                            item.Insured || item.QuestItem || item.BlessedFor != null || item.Nontransferable)
                        { Owner.SendMessage("판매할 수 없는 물건이 있습니다. 다시 확인하세요."); fresh.Show(); return; }
                        sell.Add(new SellItemResponse(item, row.Quantity));
                    }
                }
                bool accepted = Buying ? Vendor.OnBuyItems(Owner, buy) : Vendor.OnSellItems(Owner, sell);
                if (!accepted) Owner.SendMessage("거래하지 못했습니다. 골드와 가방을 확인하세요.");
                // Fetch fresh stock after the native transaction has completed.
                if (fresh.Valid()) Open(Vendor, Owner, Buying);
            }
        }

        public static void Open(BaseVendor vendor, PlayerMobile owner, bool buying)
        {
            Read(vendor, owner, buying, null);
        }

        private static void Read(BaseVendor vendor, PlayerMobile owner, bool buying, Order pending)
        {
            var quote = new Order { Owner = owner, Vendor = vendor, Buying = buying };
            if (!quote.Valid()) { owner.SendMessage("상인 가까이에서 거래할 수 있는 상태로 다시 시도하세요."); return; }
            if (!(owner.Account is Server.Accounting.Account a) ||
                !Int32.TryParse(a.GetTag(Key), out quote.Size) || quote.Size < 0 || quote.Size > 2) quote.Size = 1;
            if (buying)
            {
                vendor.MobileListBuy(owner, list =>
                {
                    foreach (var entry in list)
                        quote.Add((Server.Serial)entry.MySerial, entry.Description, entry.ItemID, entry.Hue, entry.Price, entry.Amount);
                    if (pending == null) quote.Show(); else pending.Submit(quote);
                });
            }
            else
            {
                foreach (var info in vendor.GetSellInfo())
                    if (info is SBProvisioner.InternalSellInfo || info is SBVarietyDealer.InternalSellInfo)
                    { quote.GeneralStore = true; break; }
                vendor.MobileListSell(owner, list =>
                {
                    foreach (var entry in list)
                    {
                        Item item = entry.Item;
                        if (item.Deleted || item.Insured || item.QuestItem || item.BlessedFor != null || item.Nontransferable) continue;
                        quote.Add(item.Serial, String.IsNullOrWhiteSpace(item.Name) ? entry.Name : item.Name,
                            item.ItemID, item.Hue, entry.Price, item.Amount);
                    }
                    quote.Rows.Sort((x, y) => ((int)x.Id).CompareTo((int)y.Id));
                    if (pending == null) quote.Show(); else pending.Submit(quote);
                });
            }
        }

        private readonly Order order;
        private readonly List<int> visible = new List<int>();
        private readonly int pages;
        private bool handled;

        private void ActionButton(int x, int y, int id, string text, bool cancel = false)
        {
            AddButton(x, y, cancel ? 4017 : 4005, cancel ? 4019 : 4007, id, GumpButtonType.Reply, 0);
            AddLabel(x + 33, y + 1, 1153, text);
        }

        private MobileTradeWindow(Order o) : base(8, 8)
        {
            order = o;
            int w = Widths[o.Size], h = Heights[o.Size];
            bool bulkButton = !o.Buying && o.GeneralStore && !o.Review;
            if (bulkButton || o.Bulk) h += 38;
            int step = o.Size == 0 ? 45 : o.Size == 1 ? 49 : 51;
            int per = o.Size == 2 ? 5 : 4;
            var indices = new List<int>();
            for (int i = 0; i < o.Rows.Count; i++)
                if (!o.Review || o.Rows[i].Quantity > 0) indices.Add(i);
            pages = Math.Max(1, (indices.Count + per - 1) / per);
            o.Page = Math.Max(0, Math.Min(pages - 1, o.Page));
            string verb = o.Buying ? "구매" : "판매";
            AddPage(0);
            AddBackground(0, 0, w, h, 5054);
            AddLabel(14, 12, 63, verb + (o.Review ? " 확인" : " 목록") + "  " + (o.Page + 1) + "/" + pages);
            if (o.Size > 0) AddLabelCropped(146, 12, w - 345, 24, 1153, o.Vendor.Name ?? "상인");
            ActionButton(w - 187, 10, 2, "크기 " + Sizes[o.Size]);
            ActionButton(w - 84, 10, 0, "닫기", true);
            if (indices.Count == 0) AddLabel(22, 89, 1153, o.Buying ? "판매 중인 상품이 없습니다." : "매입 가능한 물품이 없습니다.");
            for (int i = 0; i < per && o.Page * per + i < indices.Count; i++)
            {
                int index = indices[o.Page * per + i];
                Row row = o.Rows[index];
                visible.Add(index);
                int y = 44 + step * i;
                AddBackground(9, y - 2, w - 18, step - 1, 9350);
                AddButton(15, y + 7, index == o.Selected ? 4008 : 4005, 4007, 100 + i, GumpButtonType.Reply, 0);
                if (row.Id.IsItem && row.Art > 0)
                {
                    AddItem(51, y + 2, row.Art, row.Hue);
                    AddItemProperty((int)row.Id);
                }
                int right = w - 108;
                int nameWidth = right - 100;
                if (Int32.TryParse(row.Name.TrimStart('#'), out int cliloc) && cliloc > 500000)
                    AddHtmlLocalized(97, y, nameWidth, 23, cliloc, 0, false, false);
                else AddLabelCropped(97, y, nameWidth, 23, 1, row.Name);
                AddLabelCropped(97, y + 20, nameWidth, 21, 1, row.Price.ToString("N0") + " G / " + row.Stock.ToString("N0") + "개");
                AddLabel(right, y + 9, row.Quantity > 0 ? 33 : 1, "× " + row.Quantity);
                if (row.Quantity > 0 && (!o.Review || o.Bulk))
                    AddButton(w - 46, y + 8, 4017, 4019, 200 + i, GumpButtonType.Reply, 0);
                else AddButton(w - 46, y + 8, 4005, 4007, 100 + i, GumpButtonType.Reply, 0);
            }
            int foot = h - 121;
            if (bulkButton)
            {
                ActionButton(13, foot - 38, 8, "일괄판매");
                AddLabel(133, foot - 37, 63, "소모품 보호 · 최대 99묶음");
            }
            if (o.Bulk && o.Review)
                AddLabelCropped(16, foot - 35, w - 32, 26, 1153, "제외: " + o.Kept + "마법서·유물 등");
            if (!o.Review)
            {
                string[] labels = { "-1", "+1", "+10", "+100", "최대" };
                for (int i = 0; i < labels.Length; i++) ActionButton(12 + i * ((w - 16) / 5), foot, 10 + i, labels[i]);
            }
            else AddLabel(17, foot, 63, o.Bulk ? "마법 장비 포함 · 오른쪽 버튼으로 제외" :
                "품목과 수량 확인 후 " + verb + " 확정을 누르세요.");
            long total = o.Total(out int lines);
            AddLabel(15, foot + 37, 63, lines + "묶음  " + total.ToString("N0") + " G");
            ActionButton(w - 104, foot + 34, 4, o.Review ? "수정" : "초기화");
            ActionButton(13, h - 46, 5, "이전");
            ActionButton(99, h - 46, 6, "다음");
            ActionButton(w - 133, h - 46, 7, verb + (o.Review ? " 확정" : " 확인"));
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            var o = order;
            if (handled || sender == null || !sender.Running || sender.Mobile != o.Owner || sender != o.Owner.NetState) return;
            handled = true;
            int id = info.ButtonID;
            if (id == 0) return;
            if (!o.Valid() || DateTime.UtcNow >= o.Expires)
            { o.Owner.SendMessage("상점이 만료되었거나 거래 범위를 벗어났습니다. 다시 열어주세요."); return; }
            if (id == 2)
            {
                o.Size = (o.Size + 1) % 3;
                if (o.Owner.Account is Server.Accounting.Account a) a.SetTag(Key, o.Size.ToString());
                o.Page = 0;
                o.Selected = -1;
            }
            else if (id == 8 && o.GeneralStore && !o.Buying && !o.Review)
                o.SelectBulk();
            else if (id == 4)
            {
                if (o.Review) { o.Review = false; o.Page = o.SourcePage; }
                else { foreach (var row in o.Rows) row.Quantity = 0; o.Selected = -1; o.Bulk = false; }
            }
            else if (id == 5 || id == 6)
            {
                o.Page = Math.Max(0, Math.Min(pages - 1, o.Page + (id == 5 ? -1 : 1)));
                o.Selected = -1;
            }
            else if (id == 7)
            {
                long total = o.Total(out int lines);
                if (lines == 0) o.Owner.SendMessage("좌우 화살표로 상품을 선택하세요.");
                else if (lines > Limit || total > Int32.MaxValue) o.Owner.SendMessage("한 번에 거래할 수 있는 수량을 초과했습니다.");
                else if (o.Review) { Read(o.Vendor, o.Owner, o.Buying, o); return; }
                else { o.SourcePage = o.Page; o.Page = 0; o.Review = true; o.Selected = -1; }
            }
            else if ((!o.Review || o.Bulk) && id >= 200 && id < 200 + visible.Count)
            {
                int removed = visible[id - 200];
                o.Rows[removed].Quantity = 0;
                if (o.Selected == removed) o.Selected = -1;
                if (o.Bulk && !o.Rows.Exists(r => r.Quantity > 0))
                { o.Bulk = o.Review = false; o.Page = o.SourcePage; }
            }
            else if (id >= 100 && id < 100 + visible.Count)
            {
                o.Selected = visible[id - 100];
                if (o.Review) { o.Review = false; o.Page = o.Selected / (o.Size == 2 ? 5 : 4); }
                else if (o.Rows[o.Selected].Quantity == 0)
                {
                    if (o.Bulk && new Keep(o.Owner).Protected(World.FindItem(o.Rows[o.Selected].Id)))
                        o.Owner.SendMessage("일괄판매 보호 물품입니다. 개별 판매는 초기화 후 선택하세요.");
                    else o.Rows[o.Selected].Quantity = 1;
                }
            }
            else if (id >= 10 && id <= 14 && !o.Review && visible.Contains(o.Selected))
            {
                var row = o.Rows[o.Selected];
                if (o.Bulk && new Keep(o.Owner).Protected(World.FindItem(row.Id)))
                { o.Owner.SendMessage("일괄판매 보호 물품입니다."); o.Show(); return; }
                int change = id == 10 ? -1 : id == 11 ? 1 : id == 12 ? 10 : id == 13 ? 100 : row.Stock;
                row.Quantity = Math.Max(0, Math.Min(row.Stock, row.Quantity + change));
            }
            else if (id >= 10 && id <= 14 && !o.Review) o.Owner.SendMessage("먼저 상품 옆 화살표를 눌러주세요.");
            else return;
            o.Show();
        }
    }
}
