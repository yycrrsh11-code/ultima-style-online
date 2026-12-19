using System;
using Server;
using Server.Commands;
using Server.Mobiles;

namespace Server.Spells
{
    // Skill-derived passive; no items, serialized state or entitlement to maintain.
    public static class MobilePureMage
    {
        private static readonly SkillName[] Incompatible = {
            SkillName.AnimalTaming, SkillName.AnimalLore, SkillName.Veterinary,
            SkillName.Musicianship, SkillName.Provocation, SkillName.Peacemaking, SkillName.Discordance,
            SkillName.Swords, SkillName.Fencing, SkillName.Macing, SkillName.Archery, SkillName.Throwing,
            SkillName.Tactics
        };

        public static void Initialize()
        {
            CommandSystem.Register("PureMage", AccessLevel.Player, e =>
            {
                if (e.Mobile is PlayerMobile p)
                {
                    int stage = Stage(p);
                    p.SendMessage("순수 마법사: " + Status(p));
                    if (stage == 0)
                        p.SendMessage("마법학·평가지능·명상 순수 숙련도 100 이상, 테이밍·바드·공격 무기 및 전술 기술 50 미만이 필요합니다.");
                    else
                        p.SendMessage("마법학 주문에만 적용되며 기존 시전 및 장비 상한을 공유합니다.");
                }
            });
        }

        public static int Stage(Mobile caster)
        {
            if (!(caster is PlayerMobile) || caster.Deleted || caster.Skills == null)
                return 0;
            foreach (SkillName skill in Incompatible)
                if (caster.Skills[skill].Base >= 50.0)
                    return 0;
            double skillMin = Math.Min(caster.Skills[SkillName.Magery].Base,
                Math.Min(caster.Skills[SkillName.EvalInt].Base, caster.Skills[SkillName.Meditation].Base));
            return skillMin >= 120.0 ? 3 : skillMin >= 110.0 ? 2 : skillMin >= 100.0 ? 1 : 0;
        }

        public static int ManaReduction(Mobile caster, SkillName castSkill)
        {
            int stage = castSkill == SkillName.Magery ? Stage(caster) : 0;
            return stage == 0 ? 0 : 10 + 10 * stage;
        }
        public static int CastSpeed(Mobile caster, SkillName castSkill)
        {
            return castSkill == SkillName.Magery && Stage(caster) >= 2 ? 1 : 0;
        }
        public static int CastRecovery(Mobile caster, SkillName castSkill)
        {
            return castSkill == SkillName.Magery ? Stage(caster) : 0;
        }

        public static string Status(Mobile caster)
        {
            int stage = Stage(caster);
            if (stage == 0) return "비활성";
            return stage + "단계 / 마나 -" + (10 + stage * 10) + "% / FC +" +
                (stage >= 2 ? 1 : 0) + " / FCR +" + stage;
        }
    }
}
