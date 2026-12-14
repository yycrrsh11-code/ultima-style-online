using System;
using System.Collections.Generic;
using Server.Commands;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;

namespace Server.Custom
{
    public static class BeginnerServices
    {
        internal static readonly Point3D BritainInn = new Point3D(1602, 1591, 20);
        // Original pub57 Data/teleporters.csv:
        // 3508,2777,26,Trammel,5912,355,0,Trammel,True
        internal static readonly Point3D MineEntry = new Point3D(5912, 355, 0);

        public static void Initialize()
        {
            CommandSystem.Register("BeginnerMine", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile player) OpenTravel(player);
            });
            Timer.DelayCall(TimeSpan.FromSeconds(10), EnsureNpcs);
        }

        private static void EnsureNpcs()
        {
            bool vendor = false, trainer = false;
            foreach (Mobile m in World.Mobiles.Values)
            {
                if (m.Deleted) continue;
                if (m is BeginnerEquipmentVendor) vendor = true;
                if (m is BeginnerSkillTrainer) trainer = true;
            }
            // Use validated nearby tiles rather than placing NPCs in walls.
            // No duplicate spawn on restart; NPCs are saved by normal world persistence.
            if (!vendor) Place(new BeginnerEquipmentVendor(), 1);
            if (!trainer) Place(new BeginnerSkillTrainer(), -1);
        }

        private static void Place(BaseCreature npc, int side)
        {
            Map map = Map.Trammel;
            for (int distance = 1; distance <= 5; distance++)
            {
                for (int dy = -distance; dy <= distance; dy++)
                {
                    int x = BritainInn.X + distance * side, y = BritainInn.Y + dy;
                    int z = BritainInn.Z;
                    if (!map.CanSpawnMobile(x, y, z)) continue;
                    Point3D loc = new Point3D(x, y, z);
                    npc.Home = loc;
                    npc.RangeHome = 1;
                    npc.MoveToWorld(loc, map);
                    return;
                }
            }
            Console.WriteLine("BeginnerServices: no usable Britain tile for {0}; NPC not placed.", npc.GetType().Name);
            npc.Delete();
        }

        internal static bool CanUseRoute(PlayerMobile player, bool returning)
        {
            if (player == null || player.Deleted || player.NetState == null || player.Map != Map.Trammel)
                return false;
            return player.InRange(returning ? MineEntry : BritainInn, returning ? 6 : 12);
        }

        public static void OpenTravel(PlayerMobile player)
        {
            if (player == null || player.Deleted || player.NetState == null) return;
            player.CloseGump(typeof(BeginnerMineGump));
            player.SendGump(new BeginnerMineGump(player));
        }
    }

    internal sealed class BeginnerMineGump : Gump
    {
        private readonly PlayerMobile _owner;
        private readonly DateTime _expires;
        public BeginnerMineGump(PlayerMobile player) : base(25, 25)
        {
            _owner = player;
            _expires = DateTime.UtcNow.AddSeconds(30);
            AddPage(0);
            AddBackground(0, 0, 370, 270, 5054);
            AddLabel(18, 15, 1153, "입문 던전 - 헤이븐 광산 (트라멜)");
            AddHtml(18, 45, 334, 130, "<BASEFONT COLOR=#FFFFFF>원본 입문 광산입니다.<BR>주력 전투 기술 60~80 권장(참고값).<BR>대지 정령부터 연습하세요. 깊은 곳의 오우거 로드는 강합니다.<BR>브리튼 여관과 광산 입구 근처에서만 무료 이동이 가능합니다.</BASEFONT>", false, true);
            if (BeginnerServices.CanUseRoute(player, false))
            {
                AddButton(18, 188, 4005, 4007, 1, GumpButtonType.Reply, 0);
                AddLabel(53, 188, 1153, "광산 입구 이동 (무료)");
            }
            if (BeginnerServices.CanUseRoute(player, true))
            {
                AddButton(18, 188, 4005, 4007, 2, GumpButtonType.Reply, 0);
                AddLabel(53, 188, 1153, "브리튼 여관 복귀 (무료)");
            }
            AddButton(18, 230, 4017, 4019, 0, GumpButtonType.Reply, 0);
            AddLabel(53, 230, 1153, "닫기");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || DateTime.UtcNow > _expires) return;
            if (info.ButtonID == 1 || info.ButtonID == 2)
                DungeonTravel.TryBeginnerMine(_owner, info.ButtonID == 2);
        }
    }
}

namespace Server.Mobiles
{
    public sealed class BeginnerEquipmentVendor : BaseVendor
    {
        private readonly List<SBInfo> _stock = new List<SBInfo>();
        protected override List<SBInfo> SBInfos { get { return _stock; } }
        public override bool ForceStayHome { get { return true; } }

        [Constructable]
        public BeginnerEquipmentVendor() : base("초보자 장비 상인")
        {
            Name = "초보자 장비 상인";
        }

        public BeginnerEquipmentVendor(Serial serial) : base(serial) { }

        public override void InitSBInfo()
        {
            // Existing price tables and normal vendor stock/payment/sell rules.
            _stock.Add(new SBSwordWeapon());
            _stock.Add(new SBKnifeWeapon());
            _stock.Add(new SBMaceWeapon());
            _stock.Add(new SBSpearForkWeapon());
            _stock.Add(new SBRangedWeapon());
            _stock.Add(new SBStavesWeapon());
            _stock.Add(new SBLeatherArmor());
            _stock.Add(new SBProvisioner());
        }

        public override void Serialize(GenericWriter writer) { base.Serialize(writer); writer.Write(0); }
        public override void Deserialize(GenericReader reader) { base.Deserialize(reader); reader.ReadInt(); }
    }

    public sealed class BeginnerSkillTrainer : BaseVendor
    {
        private readonly List<SBInfo> _stock = new List<SBInfo>();
        protected override List<SBInfo> SBInfos { get { return _stock; } }
        public override bool IsActiveVendor { get { return false; } }
        public override bool ForceStayHome { get { return true; } }

        [Constructable]
        public BeginnerSkillTrainer() : base("초보자 기술 교관")
        {
            Name = "초보자 기술 교관";
            SkillName[] skills = {
                SkillName.Swords, SkillName.Fencing, SkillName.Macing, SkillName.Archery,
                SkillName.Tactics, SkillName.Anatomy, SkillName.Healing, SkillName.Parry,
                SkillName.Magery, SkillName.EvalInt, SkillName.Meditation, SkillName.MagicResist,
                SkillName.AnimalTaming, SkillName.AnimalLore, SkillName.Veterinary,
                SkillName.Musicianship, SkillName.Discordance, SkillName.Peacemaking, SkillName.Provocation,
                SkillName.Mining, SkillName.Lumberjacking, SkillName.Fishing,
                SkillName.Blacksmith, SkillName.Tailoring, SkillName.Carpentry
            };
            // Native NPC training enforces cost, skill cap, locks and max teachable value.
            foreach (SkillName skill in skills) SetSkill(skill, 90.0);
        }
        public BeginnerSkillTrainer(Serial serial) : base(serial) { }
        public override void InitSBInfo() { }
        public override void Serialize(GenericWriter writer) { base.Serialize(writer); writer.Write(0); }
        public override void Deserialize(GenericReader reader) { base.Deserialize(reader); reader.ReadInt(); }
    }
}
