using System;
using Server.Commands;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;

namespace Server.Custom
{
    public static class BeginnerGuide
    {
        public static void Initialize()
        {
            EventSink.Login += OnLogin;
            CommandSystem.Register("Beginner", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile player)
                    Open(player, 0);
            });
        }

        // LoginComplete has already been sent when Login fires. Give the mobile
        // client time to initialize its world/UI, then use the native paperdoll
        // request (not a self double-click, which can dismount a mounted player).
        private static void OnLogin(LoginEventArgs e)
        {
            if (!(e.Mobile is PlayerMobile player) || player.Deleted)
                return;

            NetState session = player.NetState;
            if (session == null || !session.Running)
                return;

            Console.WriteLine("LoginWire: serial={0} version={1} container25={2} map={3} backpackGold={4}",
                player.Serial, session.Version, session.ContainerGridLines ? 21 : 20,
                player.Map, player.Backpack == null ? 0 : player.Backpack.TotalGold);

            Timer.DelayCall(TimeSpan.FromSeconds(1.5), () =>
            {
                if (player.Deleted || player.NetState != session ||
                    !session.Running || session.Mobile != player ||
                    player.Map == null || player.Map == Map.Internal)
                    return;

                player.OnPaperdollRequest();
                Console.WriteLine("LoginPaperdoll: native request sent for {0}.", player.Serial);
            });
        }

        public static void OnCreated(PlayerMobile player)
        {
            // Creation only; no repeat grant from login or guide.
            if (player.Backpack != null)
                player.Backpack.DropItem(new Bandage(20));

            Timer.DelayCall(TimeSpan.FromSeconds(5), () =>
            {
                if (!player.Deleted && player.NetState != null)
                {
                    player.SendMessage(68, "환영합니다! 채팅에 [Beginner 를 입력하면 안내를 다시 열 수 있습니다.");
                    Open(player, 0);
                }
            });
        }

        internal static void Open(PlayerMobile player, int page)
        {
            if (player == null || player.Deleted || player.NetState == null)
                return;
            player.CloseGump(typeof(BeginnerGuideGump));
            player.SendGump(new BeginnerGuideGump(player, page));
        }
    }

    internal sealed class BeginnerGuideGump : Gump
    {
        private readonly PlayerMobile _owner;
        private readonly int _page;
        private static readonly string[] Titles = { "첫 모험", "전투와 회복", "마법과 조련", "생활과 골드", "성장과 이동" };
        private static readonly string[][] Lines =
        {
            new [] {
                "울티마 스타일 온라인에 오신 것을 환영합니다.",
                "직업은 고정되지 않으며 기술을 직접 성장시킵니다.",
                "가방을 열어 처음 지급된 장비를 확인하세요.",
                "장비를 캐릭터 인형에 끌어 놓아 착용합니다.",
                "초반에는 마을 주변의 약한 동물부터 연습하세요.",
                "은행원과 상점 NPC를 찾아보세요.",
                "처음에는 전투 기술 한 가지부터 익히면 쉽습니다."
            },
            new [] {
                "전사: 검술 또는 창술·곤봉술 중 하나를 선택하세요.",
                "전술과 해부학은 무기 전투에 도움이 됩니다.",
                "전투 모드를 켜고 적을 두 번 눌러 공격합니다.",
                "붕대 사용 후 자신을 선택하면 회복을 시도합니다.",
                "치유·해부학이 낮으면 회복량도 적을 수 있습니다.",
                "체력이 부족하면 전투를 멈추고 안전하게 쉬세요.",
                "사망하면 치료사를 찾아 부활하세요."
            },
            new [] {
                "마법: 마법학·평가 지능·명상을 함께 익히세요.",
                "마법책의 주문과 필요한 시약을 확인하세요.",
                "조련: 동물 조련·동물학·수의학을 추천합니다.",
                "약한 동물부터 조련 기술을 사용해 보세요.",
                "자신의 펫에게 all follow me 로 따라오게 합니다.",
                "all kill 명령 후 공격할 몬스터를 선택하세요.",
                "수의학과 붕대로 부상당한 펫을 치료할 수 있습니다."
            },
            new [] {
                "곡괭이: 광석 / 도끼: 나무 / 낚싯대: 물가",
                "도구를 두 번 누른 뒤 적절한 대상에 사용하세요.",
                "사냥 전리품은 시체를 열어서 가방에 넣으세요.",
                "가죽을 얻으려면 적절한 칼로 시체를 가공하세요.",
                "상인에게 판매 가능한 물건을 팔아 골드를 모으세요.",
                "다른 사람의 물건을 무단으로 가져가지 마세요.",
                "귀중품과 여유 골드는 은행에 보관하세요."
            },
            new [] {
                "기술창에서 상승·유지·하락 방향을 설정합니다.",
                "전체 기술 한도 1200 / 기본 개별 한도 100",
                "파워스크롤로 개별 기술 한도를 최대 120까지 확장합니다.",
                "채팅에 [DungeonTravel 을 입력하면 이동 메뉴가 열립니다.",
                "마을은 2000 골드이며 던전은 요금이 다릅니다.",
                "초보자 보호 중에는 펠루카 이동이 제한됩니다.",
                "헤이븐 광산: 대지 정령부터 연습, 오우거 로드는 피하세요.",
                "브리튼 여관 주변에 장비 상인과 기술 교관이 있습니다."
            }
        };

        public BeginnerGuideGump(PlayerMobile player, int page) : base(20, 20)
        {
            _owner = player;
            _page = Math.Max(0, Math.Min(Titles.Length - 1, page));
            AddPage(0);
            AddBackground(0, 0, 370, 334, 5054);
            AddLabel(16, 12, 1153, String.Format("초보자 안내 {0}/{1} - {2}", _page + 1, Titles.Length, Titles[_page]));
            string body = "<BASEFONT COLOR=#FFFFFF>" + String.Join("<BR><BR>", Lines[_page]) + "</BASEFONT>";
            AddHtml(16, 45, 338, _page == 4 ? 185 : 225, body, false, true);
            if (_page == 4)
            {
                AddButton(16, 239, 4005, 4007, 3, GumpButtonType.Reply, 0);
                AddLabel(50, 239, 1153, "입문 던전 안내 / 무료 이동");
            }
            if (_page > 0)
            {
                AddButton(16, 282, 4014, 4016, 1, GumpButtonType.Reply, 0);
                AddLabel(50, 282, 1153, "이전");
            }
            if (_page < Titles.Length - 1)
            {
                AddButton(250, 282, 4005, 4007, 2, GumpButtonType.Reply, 0);
                AddLabel(284, 282, 1153, "다음");
            }
            AddButton(145, 282, 4017, 4019, 0, GumpButtonType.Reply, 0);
            AddLabel(179, 282, 1153, "닫기");
            AddLabel(16, 309, 1153, "다시 보기: 채팅에 [Beginner");
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted)
                return;
            if (info.ButtonID == 3 && _page == 4)
                BeginnerServices.OpenTravel(_owner);
            else if (info.ButtonID == 1 && _page > 0)
                BeginnerGuide.Open(_owner, _page - 1);
            else if (info.ButtonID == 2 && _page < Titles.Length - 1)
                BeginnerGuide.Open(_owner, _page + 1);
        }
    }
}
