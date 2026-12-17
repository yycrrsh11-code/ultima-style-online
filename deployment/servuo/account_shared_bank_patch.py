#!/usr/bin/env python3
"""Idempotent account-bank patch for ServUO pub57. Fails on unknown source layout."""
import argparse
from pathlib import Path

SOURCE = r'''using System;
using System.Collections.Generic;
using System.Linq;
using Server.Items;

namespace Server.Accounting
{
    // Only accessed by the server. Character-facing banks retain their normal UI,
    // ownership, range checks and item limits.
    public sealed class AccountBankReserve : Container
    {
        public string Token { get; private set; }

        public AccountBankReserve(string token) : base(0xE40)
        {
            Token = token;
            Name = "Internal account bank reserve";
            Movable = false;
            Visible = false;
            MaxItems = 0;
            Internalize();
        }

        public AccountBankReserve(Serial serial) : base(serial) { }

        public override bool IsAccessibleTo(Mobile from) { return false; }

        public override void Serialize(GenericWriter writer)
        {
            base.Serialize(writer);
            writer.Write(0);
            writer.Write(Token);
        }

        public override void Deserialize(GenericReader reader)
        {
            base.Deserialize(reader);
            reader.ReadInt();
            Token = reader.ReadString();
        }
    }

    public static class AccountSharedBank
    {
        private const string Tag = "Custom.AccountBankReserve.v1";
        private static readonly HashSet<Account> Busy = new HashSet<Account>();

        public static void Initialize()
        {
            Mobile.AccountBankResolver = Resolve;
            Mobile.AccountBankBeforeDelete = PreserveBeforeDelete;
            Server.Commands.CommandSystem.Register("BankAudit", AccessLevel.Player, e =>
            {
                var account = e.Mobile.Account as Account;
                if (account == null || !IsMember(account, e.Mobile) || World.Loading || World.Saving)
                    return;
                try
                {
                    long coins = 0, checks = 0;
                    int boxes = 0, items = 0;
                    for (int i = 0; i < account.Length; i++)
                    {
                        Mobile m = account[i];
                        if (m == null || m.Deleted || !ReferenceEquals(m.Account, account)) continue;
                        BankBox box = m.FindBankNoCreate();
                        if (box == null || box.Deleted || box.Owner != m) continue;
                        boxes++;
                        items += box.TotalItems;
                        coins += box.FindItemsByType<Gold>().Sum(o => (long)o.Amount);
                        checks += box.FindItemsByType<BankCheck>().Sum(o => (long)o.Worth);
                    }
                    var reserve = GetReserve(account, false);
                    if (reserve != null)
                    {
                        items += reserve.TotalItems;
                        coins += reserve.FindItemsByType<Gold>().Sum(o => (long)o.Amount);
                        checks += reserve.FindItemsByType<BankCheck>().Sum(o => (long)o.Worth);
                    }
                    long treasury;
                    double total;
                    account.GetGoldBalance(out treasury, out total);
                    e.Mobile.SendMessage("Bank audit: boxes={0}, items={1}, coins={2}, checks={3}, treasury={4:N0}, reserve={5}",
                        boxes, items, coins, checks, total, reserve != null);
                    e.Mobile.SendMessage("Backpack gold: {0}", e.Mobile.Backpack == null ? 0 : e.Mobile.Backpack.TotalGold);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("BankAudit: invalid account storage for {0}: {1}", e.Mobile.Serial, ex);
                    e.Mobile.SendMessage("Bank storage requires administrator review.");
                }
            });
        }

        private static bool IsMember(Account account, Mobile m)
        {
            for (int i = 0; i < account.Length; ++i)
                if (ReferenceEquals(account[i], m))
                    return true;
            return false;
        }

        private static AccountBankReserve GetReserve(Account account, bool create)
        {
            string saved = account.GetTag(Tag);
            if (String.IsNullOrEmpty(saved))
            {
                if (!create) return null;
                string token = Guid.NewGuid().ToString("N");
                var fresh = new AccountBankReserve(token);
                account.SetTag(Tag, fresh.Serial.Value + ":" + token);
                return fresh;
            }
            string[] parts = saved.Split(':');
            int serial;
            if (parts.Length != 2 || !Int32.TryParse(parts[0], out serial))
                throw new InvalidOperationException("Invalid account bank reserve reference.");
            var reserve = World.FindItem((Serial)serial) as AccountBankReserve;
            if (reserve == null || reserve.Deleted || reserve.Parent != null ||
                reserve.Map != Map.Internal || reserve.Token != parts[1])
                throw new InvalidOperationException("Account bank reserve reference does not match its storage.");
            return reserve;
        }

        // Transfer existing objects, never clone, stack or manufacture replacements.
        // Bypass capacity checks only for migration; ordinary deposits still use BankBox.
        private static void MoveContents(Container source, Container target)
        {
            if (source == null || source.Deleted || ReferenceEquals(source, target))
                return;
            var bank = source as BankBox;
            if (bank != null && bank.Opened) bank.Close();
            foreach (Item item in source.Items.ToArray())
            {
                if (!item.Deleted && ReferenceEquals(item.Parent, source))
                    target.AddItem(item);
            }
            if (source.Items.Count != 0)
                throw new InvalidOperationException("Account bank migration left items in its source.");
        }

        private static BankBox Resolve(Mobile requested)
        {
            var account = requested.Account as Account;
            if (!requested.Player || requested.Deleted || account == null ||
                World.Loading || !World.Loaded || World.Saving ||
                !IsMember(account, requested) || Busy.Contains(account))
                return requested.CharacterBankBox;

            // Offline rewards go to the active character's physical box, if any.
            Mobile target = requested;
            if (requested.NetState == null)
                for (int i = 0; i < account.Length; ++i)
                {
                    Mobile candidate = account[i];
                    if (candidate != null && !candidate.Deleted &&
                        candidate.Player && candidate.NetState != null &&
                        ReferenceEquals(candidate.Account, account))
                    {
                        target = candidate;
                        break;
                    }
                }

            BankBox destination = target.CharacterBankBox;
            Busy.Add(account);
            try
            {
                var reserve = GetReserve(account, false);
                if (reserve != null)
                {
                    MoveContents(reserve, destination);
                    reserve.Delete();
                    account.RemoveTag(Tag);
                }
                for (int i = 0; i < account.Length; ++i)
                {
                    Mobile other = account[i];
                    if (other == null || other.Deleted || !other.Player ||
                        ReferenceEquals(other, target) || !ReferenceEquals(other.Account, account))
                        continue;
                    BankBox source = other.FindBankNoCreate();
                    if (source != null && ReferenceEquals(source.Owner, other))
                        MoveContents(source, destination);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Account bank migration failed for {0}: {1}", account.Username, ex);
                requested.SendMessage("Bank storage migration requires administrator review.");
            }
            finally { Busy.Remove(account); }
            return destination;
        }

        private static bool PreserveBeforeDelete(Mobile character)
        {
            var account = character.Account as Account;
            if (!character.Player || account == null)
                return true;
            if (Busy.Contains(account))
                return false;
            BankBox source = character.FindBankNoCreate();
            if (source == null || source.Items.Count == 0)
                return true;
            Busy.Add(account);
            try
            {
                var reserve = GetReserve(account, true);
                MoveContents(source, reserve);
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("Character deletion blocked to preserve bank for {0}: {1}", account.Username, ex);
                return false;
            }
            finally { Busy.Remove(account); }
        }

        public static bool HasReserve(Account account)
        {
            // Also protects a broken reference against automatic empty-account expiry.
            return !String.IsNullOrEmpty(account.GetTag(Tag));
        }

        public static void RemoveAccount(Account account)
        {
            // Explicit account deletion, unlike character deletion, removes the account's assets.
            var reserve = GetReserve(account, false);
            if (reserve != null) reserve.Delete();
            account.RemoveTag(Tag);
        }
    }
}
'''

def change(text, old, new, label):
    if text.count(new) == 1:
        return text
    if text.count(old) != 1:
        raise RuntimeError("Unexpected source layout: " + label)
    return text.replace(old, new, 1)

def prepare_bank_unravel(root):
    core = root / "Scripts/Services/LootGeneration/Imbuing/Core/Imbuing.cs"
    gump = root / "Scripts/Services/LootGeneration/Imbuing/Gumps/ImbuingGump.cs"
    t = core.read_text(encoding="utf-8-sig")
    t = change(t, "        public static bool CanUnravelItem(Mobile from, Item item, bool message = true)\n        {", "        // Bank access is opt-in, limited to the active character's own resolved account bank.\n        public static bool IsBankUnravelItem(Mobile from, Item item, BankBox bank)\n        {\n            if (from == null || !from.Player || !from.Alive || from.NetState == null ||\n                World.Loading || World.Saving || bank == null || bank.Deleted ||\n                bank.Owner != from || !ReferenceEquals(from.FindBankNoCreate(), bank) ||\n                item == null || item.Deleted || !item.IsChildOf(bank)) return false;\n            object parent = item.Parent;\n            while (parent is Container container && !ReferenceEquals(container, bank))\n            {\n                if (container.Deleted || (container is LockableContainer locked && locked.Locked)) return false;\n                parent = container.Parent;\n            }\n            return ReferenceEquals(parent, bank);\n        }\n\n        public static bool CanUnravelItem(Mobile from, Item item, bool message = true, BankBox bank = null)\n        {", "bank unravel 1")
    t = change(t, "            else if (!item.IsChildOf(from.Backpack))", "            else if (item == null || item.Deleted || (bank == null ? !item.IsChildOf(from.Backpack) : !IsBankUnravelItem(from, item, bank)))", "bank unravel 2")
    t = change(t, "public static bool UnravelItem(Mobile from, Item item, bool message = true)\n\t    {", "public static bool UnravelItem(Mobile from, Item item, bool message = true, BankBox bank = null)\n\t    {\n            if (bank != null && !CanUnravelItem(from, item, message, bank)) return false;", "bank unravel 3")
    t = change(t, "\t\t    Item res;\n\n\t\t    while (resAmount > 0)", "            // For bank bulk processing, deliver the full reward before deleting the\n            // source item. A full backpack leaves the original equipment untouched.\n            if (bank != null)\n            {\n                if (!IsBankUnravelItem(from, item, bank) || from.Backpack == null ||\n                    resAmount <= 0 || resAmount > 60000) return false;\n                Item reward = Activator.CreateInstance(resType) as Item;\n                if (reward == null) return false;\n                if (reward.Stackable) reward.Amount = resAmount;\n                else if (resAmount != 1) { reward.Delete(); return false; }\n                if (!from.Backpack.TryDropItem(from, reward, false))\n                {\n                    if (!reward.Deleted) reward.Delete();\n                    if (message) from.SendMessage(\"가방 공간이 부족해 장비를 분해하지 않았습니다.\");\n                    return false;\n                }\n                item.Delete();\n                return true;\n            }\n\n\t\t    Item res;\n\n\t\t    while (resAmount > 0)", "bank unravel 4")
    core_text = t
    t = gump.read_text(encoding="utf-8-sig")
    t = change(t, "            AddButton(15, 280, 4017, 4019, 1, GumpButtonType.Reply, 0);", "            AddButton(15, 240, 4005, 4007, 10012, GumpButtonType.Reply, 0);\n            AddHtml(50, 240, 430, 20, \"<BASEFONT COLOR=#FFFFFF>은행 전체 일괄 분해</BASEFONT>\", false, false);\n\n            AddButton(15, 280, 4017, 4019, 1, GumpButtonType.Reply, 0);", "bank unravel 1")
    t = change(t, "                case 10011:  // Unravel Container", "                case 10012: // Explicit account-bank bulk unravel\n                    {\n                        User.EndAction(typeof(Imbuing));\n                        if (!User.Alive || User.NetState == null || World.Saving || World.Loading ||\n                            !Imbuing.CheckSoulForge(User, 2)) break;\n                        BankBox bank = User.BankBox;\n                        if (bank == null || bank.Deleted || bank.Owner != User ||\n                            !ReferenceEquals(User.FindBankNoCreate(), bank)) break;\n                        var items = new List<Item>();\n                        CollectBankItems(User, bank, bank, items);\n                        if (items.Count == 0)\n                        {\n                            User.SendMessage(\"은행에 분해 가능한 장비가 없습니다.\");\n                            break;\n                        }\n                        User.CloseGump(typeof(BankUnravelConfirmGump));\n                        BaseGump.SendGump(new BankUnravelConfirmGump(User, bank, items));\n                        break;\n                    }\n                case 10011:  // Unravel Container", "bank unravel 2")
    t = change(t, "        private class UnravelTarget : Target", "        private static void CollectBankItems(PlayerMobile user, BankBox bank, Container container, List<Item> items)\n        {\n            foreach (Item item in container.Items)\n            {\n                if (item == null || item.Deleted) continue;\n                if (item is Container child)\n                {\n                    if (!(child is LockableContainer locked) || !locked.Locked)\n                        CollectBankItems(user, bank, child, items);\n                }\n                else if (Imbuing.CanUnravelItem(user, item, false, bank))\n                    items.Add(item);\n            }\n        }\n\n        private sealed class BankUnravelConfirmGump : BaseGump\n        {\n            private readonly BankBox _bank;\n            private readonly List<Item> _items;\n            private readonly DateTime _expires = DateTime.UtcNow.AddSeconds(30);\n            private bool _handled;\n\n            public BankUnravelConfirmGump(PlayerMobile user, BankBox bank, List<Item> items) : base(user, 25, 50)\n            {\n                _bank = bank;\n                _items = items;\n            }\n\n            public override void AddGumpLayout()\n            {\n                AddPage(0);\n                AddBackground(0, 0, 520, 245, 5054);\n                AddAlphaRegion(10, 10, 500, 225);\n                AddHtml(20, 20, 480, 30, \"<BASEFONT COLOR=#FFFFFF>은행 전체 분해 확인</BASEFONT>\", false, false);\n                AddHtml(20, 55, 480, 110, String.Format(\"<BASEFONT COLOR=#FFFFFF>대상 장비 {0}개 (하위 주머니 포함)<BR>성공한 장비는 영구 삭제됩니다. 희귀 장비도 포함될 수 있습니다.<BR>재료는 가방에 들어갑니다. 계속하시겠습니까?</BASEFONT>\", _items.Count), false, false);\n                AddButton(20, 175, 4005, 4007, 1, GumpButtonType.Reply, 0);\n                AddHtml(55, 175, 400, 25, \"<BASEFONT COLOR=#FFFFFF>은행 전체 분해 실행</BASEFONT>\", false, false);\n                AddButton(20, 210, 4017, 4019, 0, GumpButtonType.Reply, 0);\n                AddHtml(55, 210, 400, 25, \"<BASEFONT COLOR=#FFFFFF>취소</BASEFONT>\", false, false);\n            }\n\n            public override void OnResponse(RelayInfo info)\n            {\n                if (_handled) return;\n                _handled = true;\n                if (info.ButtonID != 1 || DateTime.UtcNow > _expires || !User.Alive ||\n                    User.NetState == null || World.Loading || World.Saving || _bank.Deleted ||\n                    _bank.Owner != User || !ReferenceEquals(User.FindBankNoCreate(), _bank) ||\n                    !Imbuing.CheckSoulForge(User, 2)) return;\n                int count = 0;\n                foreach (Item item in _items)\n                    if (Imbuing.CanUnravelItem(User, item, false, _bank) &&\n                        Imbuing.UnravelItem(User, item, false, _bank)) count++;\n                User.SendMessage(\"은행 일괄 분해: 성공 {0}개 / 미분해 {1}개. 재료는 가방을 확인하세요.\", count, _items.Count - count);\n                if (count > 0) User.PlaySound(0x1EB);\n            }\n        }\n\n        private class UnravelTarget : Target", "bank unravel 3")
    return {core: core_text, gump: t}


def prepare(root):
    mobile = root / "Server/Mobile.cs"
    account = root / "Scripts/Accounting/Account.cs"
    custom = root / "Scripts/Custom/AccountSharedBank.cs"
    m = mobile.read_text(encoding="utf-8-sig")
    a = account.read_text(encoding="utf-8-sig")
    m = change(m,
        "\t\tprivate BankBox m_BankBox;\n\n\t\t[CommandProperty(AccessLevel.GameMaster)]\n\t\tpublic BankBox BankBox",
        "\t\tprivate BankBox m_BankBox;\n"
        "\t\tpublic static Func<Mobile, BankBox> AccountBankResolver;\n"
        "\t\tpublic static Func<Mobile, bool> AccountBankBeforeDelete;\n\n"
        "\t\t[CommandProperty(AccessLevel.GameMaster)]\n"
        "\t\tpublic BankBox BankBox\n\t\t{\n"
        "\t\t\tget { return AccountBankResolver != null ? AccountBankResolver(this) : CharacterBankBox; }\n"
        "\t\t}\n\n\t\tpublic BankBox CharacterBankBox",
        "Mobile.BankBox")
    m = change(m,
        "\t\t\tDropHolding();\n\n\t\t\tRegion.OnRegionChange(this, m_Region, null);",
        "\t\t\tDropHolding();\n\n"
        "\t\t\tif (AccountBankBeforeDelete != null && !AccountBankBeforeDelete(this))\n"
        "\t\t\t\treturn;\n\n\t\t\tRegion.OnRegionChange(this, m_Region, null);",
        "Mobile.Delete")
    a = change(a,
        "\t\t\t\tvar inactiveLength = DateTime.UtcNow - LastLogin;",
        "\t\t\t\tif (Count == 0 && AccountSharedBank.HasReserve(this)) return false;\n"
        "\t\t\t\tvar inactiveLength = DateTime.UtcNow - LastLogin;",
        "Account.Inactive")
    a = change(a,
        "\t\t\t\tm.Delete();\n\n\t\t\t\tm.Account = null;",
        "\t\t\t\tm.Delete();\n\t\t\t\tif (!m.Deleted) return;\n\n\t\t\t\tm.Account = null;",
        "Account.Delete failure guard")
    a = change(a,
        "\t\t\tAccounts.Remove(Username);",
        "\t\t\tAccountSharedBank.RemoveAccount(this);\n\t\t\tAccounts.Remove(Username);",
        "Account.Delete reserve cleanup")
    legacy = SOURCE.replace("            Mobile.AccountBankBeforeDelete = PreserveBeforeDelete;\n            Server.Commands.CommandSystem.Register(\"BankAudit\", AccessLevel.Player, e =>\n            {\n                var account = e.Mobile.Account as Account;\n                if (account == null || !IsMember(account, e.Mobile) || World.Loading || World.Saving)\n                    return;\n                try\n                {\n                    long coins = 0, checks = 0;\n                    int boxes = 0, items = 0;\n                    for (int i = 0; i < account.Length; i++)\n                    {\n                        Mobile m = account[i];\n                        if (m == null || m.Deleted || !ReferenceEquals(m.Account, account)) continue;\n                        BankBox box = m.FindBankNoCreate();\n                        if (box == null || box.Deleted || box.Owner != m) continue;\n                        boxes++;\n                        items += box.TotalItems;\n                        coins += box.FindItemsByType<Gold>().Sum(o => (long)o.Amount);\n                        checks += box.FindItemsByType<BankCheck>().Sum(o => (long)o.Worth);\n                    }\n                    var reserve = GetReserve(account, false);\n                    if (reserve != null)\n                    {\n                        items += reserve.TotalItems;\n                        coins += reserve.FindItemsByType<Gold>().Sum(o => (long)o.Amount);\n                        checks += reserve.FindItemsByType<BankCheck>().Sum(o => (long)o.Worth);\n                    }\n                    long treasury;\n                    double total;\n                    account.GetGoldBalance(out treasury, out total);\n                    e.Mobile.SendMessage(\"Bank audit: boxes={0}, items={1}, coins={2}, checks={3}, treasury={4:N0}, reserve={5}\",\n                        boxes, items, coins, checks, total, reserve != null);\n                    e.Mobile.SendMessage(\"Backpack gold: {0}\", e.Mobile.Backpack == null ? 0 : e.Mobile.Backpack.TotalGold);\n                }\n                catch (Exception ex)\n                {\n                    Console.WriteLine(\"BankAudit: invalid account storage for {0}: {1}\", e.Mobile.Serial, ex);\n                    e.Mobile.SendMessage(\"Bank storage requires administrator review.\");\n                }\n            });", "            Mobile.AccountBankBeforeDelete = PreserveBeforeDelete;", 1)
    if custom.exists() and custom.read_text(encoding="utf-8-sig") not in (SOURCE, legacy):
        raise RuntimeError("Refusing to overwrite modified AccountSharedBank.cs")
    files = {mobile: m, account: a, custom: SOURCE}
    files.update(prepare_bank_unravel(root))
    return files

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    files = prepare(args.root)
    if args.apply:
        for path, data in files.items():
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(data, encoding="utf-8")
    print("Account bank source layout verified" + (" and patched" if args.apply else " (dry run)"))

if __name__ == "__main__":
    main()
