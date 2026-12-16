"""Expand only provisioner and variety dealer purchase lists; idempotent on live upgrades."""
from pathlib import Path
import re
import sys

TARGETS = ("SBProvisioner", "SBVarietyDealer")
SOURCES = ("SBBlacksmith", "SBPlateArmor", "SBChainmailArmor", "SBRingmailArmor", "SBStuddedArmor", "SBLeatherArmor", "SBHelmetArmor", "SBMetalShields", "SBWoodenShields", "SBWeaponSmith", "SBSwordWeapon", "SBAxeWeapon", "SBMaceWeapon", "SBKnifeWeapon", "SBPoleArmWeapon", "SBSpearForkWeapon", "SBStavesWeapon", "SBRangedWeapon", "SBCarpenter", "SBMiner", "SBTanner", "SBLeatherWorker", "SBTailor", "SBWeaver", "SBFisherman", "SBButcher", "SBFurtrader", "SBJewel", "SBMage", "SBScribe", "SBVarietyDealer")
MORE_SOURCES = ("SBTinker", "SBBowyer", "SBAlchemist", "SBBaker", "SBCook", "SBFarmer")
ENTRY = re.compile(r'Add\(typeof\((\w+)\),\s*(\d+)\);')
MANAGED = re.compile(r'(?m)^ +// Unified native sell tables\n(?: +Add\(typeof\(\w+\), \d+\);\n)+')
V2 = re.compile(r'(?ms)^ +// Unified merchant sell tables v2 BEGIN\n.*?^ +// Unified merchant sell tables v2 END\n')
EXPLICIT = {"BoneHelm": 15, "BoneChest": 60, "BoneArms": 40, "BoneGloves": 25, "BoneLegs": 50,
            "Bone": 2, "IronOre": 1, "OilFlask": 3}
for level, metal in enumerate(("DullCopper", "ShadowIron", "Copper", "Bronze", "Gold", "Agapite", "Verite", "Valorite"), 1):
    EXPLICIT[metal + "Ore"] = level + 1
    EXPLICIT[metal + "Ingot"] = 4 + level * 2
    EXPLICIT[metal + "Granite"] = level + 1
EXPLICIT["Granite"] = 2
for level, wood in enumerate(("Oak", "Ash", "Yew", "Heartwood", "Bloodwood", "Frostwood"), 1):
    EXPLICIT[wood + "Log"] = level + 1
    EXPLICIT[wood + "Board"] = level + 2
for level, leather in enumerate(("Spined", "Horned", "Barbed"), 1):
    EXPLICIT[leather + "Hides"] = 2 + level * 2
    EXPLICIT[leather + "Leather"] = 5 + level * 2
for color in ("Red", "Yellow", "Black", "Green", "White", "Blue"):
    EXPLICIT[color + "Scales"] = 3

HELPER = """        // Unified merchant fallback: register concrete equipment types without constructing items.
        private bool m_UnifiedMerchant;
        private static readonly Lazy<Type[]> m_UnifiedEquipment = new Lazy<Type[]>(() =>
            typeof(BaseArmor).Assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters &&
                (typeof(BaseArmor).IsAssignableFrom(t) || typeof(BaseWeapon).IsAssignableFrom(t) ||
                 typeof(BaseJewel).IsAssignableFrom(t) || typeof(BaseClothing).IsAssignableFrom(t) ||
                 typeof(BaseTalisman).IsAssignableFrom(t) || typeof(Spellbook).IsAssignableFrom(t) ||
                 typeof(BaseInstrument).IsAssignableFrom(t) || typeof(BaseDecorationArtifact).IsAssignableFrom(t) ||
                 typeof(BaseDecorationContainerArtifact).IsAssignableFrom(t) ||
                 (typeof(Item).IsAssignableFrom(t) && typeof(IArtifact).IsAssignableFrom(t)))).ToArray());

        public void AddUnifiedEquipmentFallback()
        {
            m_UnifiedMerchant = true;
            foreach (Type type in m_UnifiedEquipment.Value)
            {
                if (IsInList(type)) continue;
                int price = typeof(BaseArmor).IsAssignableFrom(type) || typeof(BaseWeapon).IsAssignableFrom(type) ? 50 :
                    typeof(BaseDecorationArtifact).IsAssignableFrom(type) || typeof(BaseDecorationContainerArtifact).IsAssignableFrom(type) ? 100 :
                    typeof(BaseJewel).IsAssignableFrom(type) || typeof(BaseTalisman).IsAssignableFrom(type) ? 10 : 5;
                Add(type, price);
            }
        }

"""
def read(path):
    return path.read_text(encoding="utf-8-sig")

def strip_managed(text):
    return V2.sub("", MANAGED.sub("", text))

def prices(text):
    start = text.index("public InternalSellInfo()")
    return [(name, int(price)) for name, price in ENTRY.findall(text[start:])]

def excluded(name):
    return any(word in name.lower() for word in ("deed", "contract", "key", "rune", "bag", "box"))

def collect(texts, names, target, existing):
    found = {}
    for source in names:
        if source == target:
            continue
        for name, price in prices(texts[source]):
            if name not in existing and not excluded(name) and price > 0:
                found[name] = min(price, found.get(name, price))
    return found

def apply(root):
    vendor = root / "Scripts/VendorInfo"
    all_names = set(TARGETS + SOURCES + MORE_SOURCES)
    texts = {name: strip_managed(read(vendor / (name + ".cs"))) for name in all_names}
    for target in TARGETS:
        native = texts[target]
        existing = {name for name, _ in prices(native)}
        stock = collect(texts, SOURCES, target, existing)
        # Never lower existing or previously unified prices due to newly included vendors.
        for name, price in collect(texts, MORE_SOURCES + ("SBProvisioner",), target, existing).items():
            stock.setdefault(name, price)
        for name, price in EXPLICIT.items():
            if name not in existing:
                stock.setdefault(name, price)
        start = native.index("{", native.index("public InternalSellInfo()")) + 1
        block = "\n                // Unified merchant sell tables v2 BEGIN\n"
        block += "".join(f"                Add(typeof({name}), {price});\n" for name, price in sorted(stock.items()))
        block += "                AddUnifiedEquipmentFallback();\n                // Unified merchant sell tables v2 END\n"
        # Native entries execute last and retain the original prices/expansion logic.
        updated = native[:start] + block.rstrip("\n") + native[start:]
        p = vendor / (target + ".cs")
        if read(p) != updated:
            p.write_text(updated, encoding="utf-8")
        print(f"{target}: {len(stock)} explicit additions + concrete equipment fallback")
    p = vendor / "GenericSell.cs"
    s = read(p)
    if "public void AddUnifiedEquipmentFallback()" not in s:
        anchor = "        public int GetSellPriceFor(Item item)"
        if s.count(anchor) != 1 or s.count("if (item.QuestItem)") != 2:
            raise RuntimeError("Unexpected GenericSellInfo layout")
        s = s.replace(anchor, HELPER + anchor, 1)
        s = s.replace("if (item.QuestItem)", "if (item.QuestItem || (m_UnifiedMerchant && item.Nontransferable))")
        p.write_text(s, encoding="utf-8")

if __name__ == "__main__":
    apply(Path(sys.argv[1]))
