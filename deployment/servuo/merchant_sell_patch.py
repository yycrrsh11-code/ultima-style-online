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
                 typeof(BaseInstrument).IsAssignableFrom(t) || typeof(SpellScroll).IsAssignableFrom(t) || typeof(BaseDecorationArtifact).IsAssignableFrom(t) ||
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

ARCHER_STOCK = """
                // Premium archer stock BEGIN
                Add(new GenericBuyInfo("상급 궁수 화살통", typeof(PremiumArcherQuiver), 60000, 20, 0x2B02, 0x489));
                Add(new GenericBuyInfo("화살 2000개 묶음", typeof(PremiumArrowBundle), 50000, 20, 0xE76, 0));
                // Premium archer stock END
"""
ARCHER_TYPES = """
// Premium archer item classes BEGIN
namespace Server.Items
{
    public sealed class PremiumArcherQuiver : BaseQuiver
    {
        public override int DefaultMaxWeight { get { return 250; } }
        public override bool CanAlter { get { return false; } }

        [Constructable]
        public PremiumArcherQuiver() : base(0x2B02)
        {
            Name = "상급 궁수 화살통";
            Hue = 0x489;
            LootType = LootType.Blessed;
            Capacity = 2000;
            WeightReduction = 80;
            LowerAmmoCost = 50;
            DamageIncrease = 25;
            Attributes.DefendChance = 10;
        }
        public PremiumArcherQuiver(Serial serial) : base(serial) { }
        public override void Serialize(GenericWriter writer) { base.Serialize(writer); writer.Write(0); }
        public override void Deserialize(GenericReader reader) { base.Deserialize(reader); reader.ReadInt(); }
    }

    public sealed class PremiumArrowBundle : Bag
    {
        [Constructable]
        public PremiumArrowBundle()
        {
            Name = "화살 2000개 묶음";
            DropItem(new Arrow(2000));
        }
        public PremiumArrowBundle(Serial serial) : base(serial) { }
        public override void Serialize(GenericWriter writer) { base.Serialize(writer); writer.Write(0); }
        public override void Deserialize(GenericReader reader) { base.Deserialize(reader); reader.ReadInt(); }
    }
}
// Premium archer item classes END
"""

def patch_archer_stock(vendor):
    for target in TARGETS:
        p = vendor / (target + ".cs")
        source = read(p)
        source = re.sub(r"(?ms)^ *// Premium archer stock BEGIN\n.*?^ *// Premium archer stock END\n", "", source)
        source = re.sub(r"(?ms)^// Premium archer item classes BEGIN\n.*?^// Premium archer item classes END\n?", "", source)
        anchor = "public InternalBuyInfo()"
        if source.count(anchor) != 1:
            raise RuntimeError("Unexpected merchant buy list: " + target)
        start = source.index("{", source.index(anchor)) + 1
        source = source[:start] + ARCHER_STOCK.rstrip("\n") + source[start:]
        if target == "SBProvisioner":
            source = source.rstrip() + "\n" + ARCHER_TYPES
        p.write_text(source, encoding="utf-8")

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
    patch_archer_stock(vendor)
    p = vendor / "GenericSell.cs"
    s = read(p)
    if "public void AddUnifiedEquipmentFallback()" not in s:
        anchor = "        public int GetSellPriceFor(Item item)"
        if s.count(anchor) != 1 or s.count("if (item.QuestItem)") != 2:
            raise RuntimeError("Unexpected GenericSellInfo layout")
        s = s.replace(anchor, HELPER + anchor, 1)
        s = s.replace("if (item.QuestItem)", "if (item.QuestItem || (m_UnifiedMerchant && item.Nontransferable))")
        p.write_text(s, encoding="utf-8")
    # Migrate the existing installed helper as well as fresh installs. Preserve
    # native explicit vendor prices; unlisted concrete spell scrolls default to 5 gold.
    s = read(p)
    old = "typeof(BaseInstrument).IsAssignableFrom(t) || typeof(BaseDecorationArtifact).IsAssignableFrom(t) ||"
    new = "typeof(BaseInstrument).IsAssignableFrom(t) || typeof(SpellScroll).IsAssignableFrom(t) || typeof(BaseDecorationArtifact).IsAssignableFrom(t) ||"
    if s.count(new) != 1:
        if s.count(old) != 1:
            raise RuntimeError("Unexpected unified merchant scroll fallback layout")
        s = s.replace(old, new, 1)
        p.write_text(s, encoding="utf-8")

if __name__ == "__main__":
    apply(Path(sys.argv[1]))
