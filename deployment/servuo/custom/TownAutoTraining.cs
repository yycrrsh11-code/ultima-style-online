using System;
using System.Collections.Generic;
using Server;
using Server.Commands;
using Server.Gumps;
using Server.Mobiles;
using Server.Network;
using Server.Regions;

namespace Server.Custom
{
    public static class TownAutoTraining
    {
        private const int StopButton = 50;
        private const int GainFixedPoint = 1; // 0.1 skill
        private const long GainIntervalMilliseconds = 30000;
        private static readonly Dictionary<Serial, TrainingSession> Sessions = new Dictionary<Serial, TrainingSession>();
        private static readonly TrainingSkill[] Skills =
        {
            new TrainingSkill(SkillName.AnimalTaming, "테이밍"),
            new TrainingSkill(SkillName.AnimalLore, "동물학"),
            new TrainingSkill(SkillName.Veterinary, "수의학"),
            new TrainingSkill(SkillName.Magery, "마법학"),
            new TrainingSkill(SkillName.EvalInt, "평가 지능"),
            new TrainingSkill(SkillName.Meditation, "명상"),
            new TrainingSkill(SkillName.MagicResist, "마법 저항"),
            new TrainingSkill(SkillName.Musicianship, "음악"),
            new TrainingSkill(SkillName.Discordance, "불협화음"),
            new TrainingSkill(SkillName.Peacemaking, "평화"),
            new TrainingSkill(SkillName.Provocation, "도발")
        };

        public static void Initialize()
        {
            CommandSystem.Register("AutoTraining", AccessLevel.Player, e =>
            {
                PlayerMobile player = e.Mobile as PlayerMobile;
                if (player != null)
                {
                    Open(player);
                }
            });

            EventSink.Disconnected += OnDisconnected;
            new TrainingTimer().Start();
        }

        internal static void Open(PlayerMobile player)
        {
            if (player == null || player.Deleted || player.NetState == null)
            {
                return;
            }

            player.CloseGump(typeof(TownAutoTrainingGump));
            player.SendGump(new TownAutoTrainingGump(player));
        }

        internal static bool TryGetSkill(int buttonID, out SkillName skill)
        {
            int index = buttonID - 1;
            if (index >= 0 && index < Skills.Length)
            {
                skill = Skills[index].Skill;
                return true;
            }

            skill = SkillName.AnimalTaming;
            return false;
        }

        internal static string GetSkillName(SkillName skill)
        {
            for (int i = 0; i < Skills.Length; i++)
            {
                if (Skills[i].Skill == skill)
                {
                    return Skills[i].Name;
                }
            }

            return skill.ToString();
        }

        internal static string GetStatus(PlayerMobile player)
        {
            TrainingSession session;
            if (player == null || !Sessions.TryGetValue(player.Serial, out session))
            {
                return IsInTown(player)
                    ? "수련 중이 아닙니다. 기술을 선택하세요."
                    : "마을 안에서만 수련을 시작할 수 있습니다.";
            }

            Skill skill = player.Skills[session.Skill];
            return String.Format(
                "수련 중: {0} {1:0.0}/{2:0.0} · 30초마다 0.1",
                GetSkillName(session.Skill),
                skill.Base,
                skill.Cap
            );
        }

        internal static void Start(PlayerMobile player, SkillName skillName)
        {
            if (player == null || player.Deleted || player.NetState == null ||
                !player.NetState.Running || player.NetState.IsDisposing || World.Loading || World.Saving || Core.Closing)
            {
                return;
            }

            if (!IsInTown(player))
            {
                player.SendMessage("마을 안에서만 자동수련을 시작할 수 있습니다.");
                return;
            }

            if (!player.Alive || player.Combatant != null || Server.Spells.SpellHelper.CheckCombat(player))
            {
                player.SendMessage("생존 상태이며 전투 중이 아닐 때 자동수련을 시작할 수 있습니다.");
                return;
            }

            if (!IsSupported(skillName))
            {
                player.SendMessage("선택할 수 없는 수련 기술입니다.");
                return;
            }

            Skill skill = player.Skills[skillName];
            if (skill == null || skill.Lock != SkillLock.Up)
            {
                player.SendMessage("기술창에서 해당 기술을 상승(↑)으로 설정해야 수련할 수 있습니다.");
                return;
            }

            if (skill.BaseFixedPoint >= skill.CapFixedPoint || player.Skills.Total >= player.Skills.Cap)
            {
                player.SendMessage("해당 기술 또는 전체 기술 한도에 도달했습니다.");
                return;
            }

            TrainingSession current;
            if (Sessions.TryGetValue(player.Serial, out current) && current.Skill == skillName)
            {
                player.SendMessage("이미 해당 기술을 자동수련 중입니다.");
                return;
            }

            Sessions[player.Serial] = new TrainingSession(player, skillName, Core.TickCount + GainIntervalMilliseconds);
            player.SendMessage(String.Format("{0} 자동수련을 시작했습니다. 마을에 머무는 동안 30초마다 0.1 상승합니다.", GetSkillName(skillName)));
        }

        internal static void Stop(PlayerMobile player)
        {
            if (player == null)
            {
                return;
            }

            if (Sessions.Remove(player.Serial) && player.NetState != null)
            {
                player.SendMessage("자동수련을 중지했습니다.");
            }
        }

        private static bool IsSupported(SkillName skill)
        {
            for (int i = 0; i < Skills.Length; i++)
            {
                if (Skills[i].Skill == skill)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsInTown(PlayerMobile player)
        {
            if (player == null || player.Deleted || player.Map == null || player.Map == Map.Internal)
            {
                return false;
            }

            Region region = Region.Find(player.Location, player.Map);
            return region != null && region.IsPartOf(typeof(TownRegion)) && !region.IsPartOf<Jail>();
        }

        private static void OnDisconnected(DisconnectedEventArgs args)
        {
            if (args != null && args.Mobile != null)
            {
                Sessions.Remove(args.Mobile.Serial);
            }
        }

        private static void TickSessions()
        {
            if (World.Loading || World.Saving || Core.Closing) return;
            long now = Core.TickCount;
            List<TrainingSession> snapshot = new List<TrainingSession>(Sessions.Values);

            foreach (TrainingSession session in snapshot)
            {
                PlayerMobile player = session.Player;
                if (player == null || player.Deleted || player.NetState == null || player.NetState != session.Connection ||
                    !session.Connection.Running || session.Connection.IsDisposing)
                {
                    Sessions.Remove(session.PlayerSerial);
                    continue;
                }

                if (!player.Alive || player.Combatant != null || Server.Spells.SpellHelper.CheckCombat(player))
                {
                    StopSession(session, "전투 또는 사망으로 자동수련이 중지되었습니다.");
                    continue;
                }

                if (!IsInTown(player))
                {
                    StopSession(session, "마을을 벗어나 자동수련이 중지되었습니다.");
                    continue;
                }

                Skill skill = player.Skills[session.Skill];
                if (skill == null || skill.Lock != SkillLock.Up)
                {
                    StopSession(session, "기술 상승 설정이 변경되어 자동수련이 중지되었습니다.");
                    continue;
                }

                if (now < session.NextGainAt)
                {
                    continue;
                }

                int nextFixedPoint = skill.BaseFixedPoint + GainFixedPoint;
                if (nextFixedPoint > skill.CapFixedPoint || player.Skills.Total + GainFixedPoint > player.Skills.Cap)
                {
                    StopSession(session, "기술 한도에 도달해 자동수련이 중지되었습니다.");
                    continue;
                }

                // Preserve the exact 0.1 gain, without normal random/accelerated multipliers.
                skill.BaseFixedPoint = nextFixedPoint;
                EventSink.InvokeSkillGain(new SkillGainEventArgs(player, skill, GainFixedPoint));
                player.SendMessage(String.Format("{0} 숙련도가 {1:0.0}이 되었습니다.", GetSkillName(session.Skill), skill.Base));
                if (skill.BaseFixedPoint >= skill.CapFixedPoint || player.Skills.Total >= player.Skills.Cap)
                {
                    StopSession(session, "기술 또는 전체 기술 한도에 도달해 자동수련이 중지되었습니다.");
                    continue;
                }

                session.NextGainAt = now + GainIntervalMilliseconds;
            }
        }

        private static void StopSession(TrainingSession session, string message)
        {
            Sessions.Remove(session.PlayerSerial);
            if (session.Player != null && !session.Player.Deleted && session.Player.NetState != null)
            {
                session.Player.SendMessage(message);
            }
        }

        private sealed class TrainingSkill
        {
            public readonly SkillName Skill;
            public readonly string Name;

            public TrainingSkill(SkillName skill, string name)
            {
                Skill = skill;
                Name = name;
            }
        }

        private sealed class TrainingSession
        {
            public readonly PlayerMobile Player;
            public readonly Serial PlayerSerial;
            public readonly SkillName Skill;
            public readonly NetState Connection;
            public long NextGainAt;

            public TrainingSession(PlayerMobile player, SkillName skill, long nextGainAt)
            {
                Player = player;
                Connection = player.NetState;
                PlayerSerial = player.Serial;
                Skill = skill;
                NextGainAt = nextGainAt;
            }
        }

        private sealed class TrainingTimer : Timer
        {
            public TrainingTimer() : base(TimeSpan.FromSeconds(1.0), TimeSpan.FromSeconds(1.0))
            {
            }

            protected override void OnTick()
            {
                TickSessions();
            }
        }
    }

    internal sealed class TownAutoTrainingGump : Gump
    {
        private readonly PlayerMobile _owner;

        public TownAutoTrainingGump(PlayerMobile player) : base(25, 25)
        {
            _owner = player;
            AddPage(0);
            AddBackground(0, 0, 370, 405, 5054);
            AddLabel(16, 12, 1153, "마을 자동수련");
            AddHtml(16, 38, 338, 42,
                "<BASEFONT COLOR=#FFFFFF>마을에 접속 중일 때만 수련됩니다.<BR>30초마다 0.1 상승하며, 한 번에 기술 하나만 선택할 수 있습니다.</BASEFONT>",
                false, true);
            AddLabel(16, 83, 1153, TownAutoTraining.GetStatus(player));

            AddLabel(16, 112, 1153, "테이밍 계열");
            AddSkillButton(16, 134, 1, "테이밍");
            AddSkillButton(188, 134, 2, "동물학");
            AddSkillButton(16, 160, 3, "수의학");

            AddLabel(16, 190, 1153, "마법 계열");
            AddSkillButton(16, 212, 4, "마법학");
            AddSkillButton(188, 212, 5, "평가 지능");
            AddSkillButton(16, 238, 6, "명상");
            AddSkillButton(188, 238, 7, "마법 저항");

            AddLabel(16, 268, 1153, "바드 계열");
            AddSkillButton(16, 290, 8, "음악");
            AddSkillButton(188, 290, 9, "불협화음");
            AddSkillButton(16, 316, 10, "평화");
            AddSkillButton(188, 316, 11, "도발");

            AddButton(16, 360, 4017, 4019, 50, GumpButtonType.Reply, 0);
            AddLabel(50, 360, 1153, "수련 중지");
        }

        private void AddSkillButton(int x, int y, int buttonID, string text)
        {
            AddButton(x, y, 4005, 4007, buttonID, GumpButtonType.Reply, 0);
            AddLabel(x + 35, y + 1, 1153, text);
        }

        public override void OnResponse(NetState sender, RelayInfo info)
        {
            if (sender.Mobile != _owner || _owner.Deleted || _owner.NetState != sender ||
                !sender.Running || sender.IsDisposing || World.Saving || World.Loading || Core.Closing || info.ButtonID == 0)
            {
                return;
            }

            if (info.ButtonID == 50)
            {
                TownAutoTraining.Stop(_owner);
            }
            else
            {
                SkillName skill;
                if (TownAutoTraining.TryGetSkill(info.ButtonID, out skill))
                {
                    TownAutoTraining.Start(_owner, skill);
                }
            }

            TownAutoTraining.Open(_owner);
        }
    }
}