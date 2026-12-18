"""Route ordinary BaseVendor list presentation through a server gump, keeping native deals."""
from pathlib import Path
import sys

root = Path(sys.argv[1])
path = root / "Scripts/Mobiles/NPCs/BaseVendor.cs"
data = path.read_bytes()
src = data.decode("utf-8-sig").replace("\r\n", "\n")
for side, state, container, hook, argument in (
    ("Buy", "BuyItemState", "List", "\t\t\tif (list.Count > 0)\n\t\t\t{\n\t\t\t\tlist.Sort(new BuyItemStateComparer());", "list"),
    ("Sell", "SellItemState", "ICollection", "\t\t\t\tif (table.Count > 0)\n\t\t\t\t{\n\t\t\t\t\tSendPacksTo(from);", "table.Values"),
):
    signature = "\t\tpublic virtual void Vendor" + side + "(Mobile from)\n\t\t{"
    start = src.index(signature)
    end = src.index("\n\t\t}", start)
    inner = "\t\tinternal void MobileList" + side + "(Mobile from, Action<" + container + "<" + state + ">> present)"
    wrapper = signature + """
            if (MobileTradeWindow.Use(from))
                MobileTradeWindow.Open(this, (PlayerMobile)from, """ + ("true" if side == "Buy" else "false") + """);
            else
                MobileList""" + side + """(from, null);
        }
""" + inner + "\n\t\t{"
    if side == "Buy":
        replace = """            if (present != null)
            {
                list.Sort(new BuyItemStateComparer());
                present(list);
                return;
            }

""" + hook
    else:
        replace = """                if (present != null)
                {
                    present(table.Values);
                    return;
                }

""" + hook
    if inner in src:
        if src.count(wrapper) != 1 or src.count(replace) != 1:
            raise SystemExit("Unexpected mobile shop hook: " + side)
        continue
    block = src[start:end]
    if src.count(signature) != 1 or block.count(hook) != 1:
        raise SystemExit("Unknown BaseVendor layout: " + side)
    src = src[:start] + block.replace(signature, wrapper, 1).replace(hook, replace, 1) + src[end:]

if b"\r\n" in data:
    src = src.replace("\n", "\r\n")
out = src.encode("utf-8-sig" if data.startswith(b"\xef\xbb\xbf") else "utf-8")
if data != out:
    path.write_bytes(out)
print("Mobile buy/sell presentation hooks verified")
