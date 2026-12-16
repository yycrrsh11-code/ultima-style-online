#!/usr/bin/env python3
"""Review/apply isolated ServUO pub57 economy fixes. Default is read-only.
Run on a backed-up staging checkout with --apply; does not deploy/restart.
"""
import argparse
from pathlib import Path

BANK = "Scripts/Mobiles/NPCs/Banker.cs"
VENDOR = "Scripts/Mobiles/NPCs/PlayerVendor.cs"
OLD_BANK = """            Item[] gold, checks;
            var balance = GetBalance(from, out gold, out checks);

            if (balance < amount)
            {
                return false;
            }"""
NEW_BANK = """            // The combined account balance is not the same as the physical bank balance.
            // In the legacy fallback, count only the items that can actually be debited.
            Item[] gold, checks;
            GetBalance(from, out gold, out checks);
            long physicalBalance = gold.Sum(item => (long)item.Amount)
                + checks.OfType<BankCheck>().Sum(check => (long)check.Worth);
            if (physicalBalance < amount)
            {
                // Both payment sources may be used, but never consume physical gold
                // unless the account has successfully paid the outstanding portion.
                int accountPortion = (int)(amount - physicalBalance);
                if (!AccountGold.Enabled || from.Account == null || !from.Account.WithdrawGold(accountPortion))
                    return false;
                amount -= accountPortion;
            }"""
OLD_HEAD = """public static bool Withdraw(Mobile from, int amount, bool message = false)
        {"""
NEW_HEAD = OLD_HEAD + """
            if (from == null || amount <= 0)
                return false;

            int requestedAmount = amount;"""
OLD_VENDOR = """                    Banker.Withdraw(to, amount, true);
                    m_Vendor.HoldGold += amount;"""
NEW_VENDOR = """                    if (!Banker.Withdraw(to, amount, true))
                    {
                        to.SendLocalizedMessage(1155867);
                        return;
                    }
                    m_Vendor.HoldGold += amount;"""
OLD_LIMIT = "else if (m_Vendor.HoldGold + amount > 1000000)"
NEW_LIMIT = "else if ((long)m_Vendor.HoldGold + amount > 1000000)"
OLD_MSG = 'from.SendLocalizedMessage(1155856, amount.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("en-US")));'
NEW_MSG = OLD_MSG.replace("amount.ToString", "requestedAmount.ToString")
# Localization runs after this patch; subsequent updates must accept its exact Unicode output.
NEW_MSG_KO = 'from.SendMessage("은행에서 {0} 골드가 출금되었습니다.", requestedAmount.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("en-US")));'

def change(text, old, new):
    if new in text:
        return text
    if text.count(old) != 1:
        raise ValueError("Expected exactly one upstream anchor: " + old[:80])
    return text.replace(old, new, 1)

def patch_bank(text):
    start = text.index("public static bool Withdraw(Mobile from, int amount, bool message = false)")
    end = text.index("public static bool Deposit(Mobile from, int amount, bool message = false)", start)
    method = text[start:end]
    method = change(method, OLD_HEAD, NEW_HEAD)
    method = change(method, OLD_BANK, NEW_BANK)
    # Only the legacy/fallback success message uses the mutated remainder.
    patched_messages = method.count(NEW_MSG) + method.count(NEW_MSG_KO)
    if patched_messages > 1:
        raise ValueError("Duplicate patched banker withdrawal message")
    if patched_messages == 0:
        if method.count(OLD_MSG) != 2:
            raise ValueError("Unexpected banker withdrawal messages")
        pos = method.rindex(OLD_MSG)
        method = method[:pos] + NEW_MSG + method[pos + len(OLD_MSG):]
    if "using System.Linq;" not in text:
        raise ValueError("Missing existing LINQ import")
    return text[:start] + method + text[end:]

OLD_VENDOR_RETURN_1 = "if (AccountGold.Enabled)\n                            {\n                                Banker.Deposit(Owner, HoldGold, true);\n                            }\n                            else\n                            {\n                                Banker.Deposit(House.MovingCrate, HoldGold);\n                            }"
NEW_VENDOR_RETURN_1 = "if (!AccountGold.Enabled || Owner == null || !Banker.Deposit(Owner, HoldGold, true))\n                            {\n                                Banker.Deposit(House.MovingCrate, HoldGold);\n                            }"
OLD_VENDOR_RETURN_2 = "if (AccountGold.Enabled && Owner != null)\n                        {\n                            Banker.Deposit(Owner, HoldGold, true);\n                        }\n                        else\n                        {\n                            Banker.Deposit(backpack, HoldGold);\n                        }"
NEW_VENDOR_RETURN_2 = "if (!AccountGold.Enabled || Owner == null || !Banker.Deposit(Owner, HoldGold, true))\n                        {\n                            Banker.Deposit(backpack, HoldGold);\n                        }"


def patch_vendor(text):
    text = change(change(text, OLD_VENDOR, NEW_VENDOR), OLD_LIMIT, NEW_LIMIT)
    # Preserve held funds if account/bank deposit fails during vendor destruction.
    text = change(text, OLD_VENDOR_RETURN_1, NEW_VENDOR_RETURN_1)
    return change(text, OLD_VENDOR_RETURN_2, NEW_VENDOR_RETURN_2)

TRADE = "Server/SecureTrade.cs"
TRADE_CHANGES = [
    ("\t\t\t\tvar allowed = true;", "\t\t\t\tvar allowed = m_From.Gold >= 0 && m_From.Plat >= 0 && m_To.Gold >= 0 && m_To.Plat >= 0;\n\t\t\t\tif ((m_From.Gold != 0 || m_From.Plat != 0 || m_To.Gold != 0 || m_To.Plat != 0) &&\n\t\t\t\t\t(!AccountGold.Enabled || m_From.Mobile.Account == null || m_To.Mobile.Account == null))\n\t\t\t\t{\n\t\t\t\t\tallowed = false;\n\t\t\t\t}"),
    ("\t\t\tUpdateCurrency(m_From, m_To);", "\t\t\tif (!m_Valid || m_From.IsDisposed || m_To.IsDisposed)\n\t\t\t\treturn;\n\t\t\tm_From.Container.ClearChecks();\n\t\t\tUpdateCurrency(m_From, m_To);"),
    ("\t\t\tUpdateCurrency(m_To, m_From);", "\t\t\tif (!m_Valid || m_From.IsDisposed || m_To.IsDisposed)\n\t\t\t\treturn;\n\t\t\tm_To.Container.ClearChecks();\n\t\t\tUpdateCurrency(m_To, m_From);"),
    ("if (ls != null && ls.NewSecureTrading)", "if (ls != null && ls.NewSecureTrading && left.Mobile.Account != null)"),
]

def patch_trade(text):
    for old, new in TRADE_CHANGES:
        text = change(text, old, new)
    return text

HARVEST = "Scripts/Services/Harvest/HarvestSystem.cs"
HARVEST_CHANGES = [
    ("                                Caddellite.OnHarvest(from, tool, this, bonusItem);\n\n                                if (Give(from, bonusItem, true))", "                                if (bonusItem != null)\n                                    Caddellite.OnHarvest(from, tool, this, bonusItem);\n\n                                if (bonusItem != null && Give(from, bonusItem, true))"),
    ("                                    bonusItem.Delete();", "                                    if (bonusItem != null)\n                                        bonusItem.Delete();"),
]

def patch_harvest(text):
    for old, new in HARVEST_CHANGES:
        text = change(text, old, new)
    return text

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source_root", type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    plans = []
    # Validate every source file before writing any.
    for rel, patch in [(BANK, patch_bank), (VENDOR, patch_vendor), (TRADE, patch_trade), (HARVEST, patch_harvest)]:
        path = args.source_root / rel
        raw = path.read_bytes()
        original = raw.decode("utf-8")
        normalized = original.replace("\r\n", "\n")
        updated = patch(normalized)
        if updated == normalized:
            print(rel + ": already patched")
            continue
        if b"\r\n" in raw:
            updated = updated.replace("\n", "\r\n")
        plans.append((path, updated.encode("utf-8")))
        print(rel + ": patch ready")
    if args.apply:
        for path, data in plans:
            path.write_bytes(data)
    else:
        print("Read-only check; no files changed.")

if __name__ == "__main__":
    main()
