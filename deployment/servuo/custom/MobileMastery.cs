using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Server;
using Server.Accounting;
using Server.Commands;
using Server.Gumps;
using Server.Items;
using Server.Mobiles;
using Server.Network;
using Server.Spells;
using Server.Spells.SkillMasteries;

namespace Server.Mobiles
{
    // Native spell execution, with character-specific mobile settings.
    public static class MobileMastery
    {
        private static readonly string[] Schools = {
            "평화유지", "도발", "불협화음", "마법", "신비술", "강령술", "주문직조",
            "무사도", "기사도", "닌술", "펜싱", "둔기", "검술", "투척",
            "방패술", "독술", "격투", "동물 길들이기", "궁술"
        };
        private static readonly string[] Names = {
            "고무", "활력", "회복의 노래", "인내의 노래", "고난", "절망", "죽음의 광선",
            "마나 회복", "황천 폭발", "신비 무기", "언데드 지배", "전도체", "마나 방패",
            "리퍼 소환", "소환 강화", "공격 예측", "전투 함성", "직관", "회복술", "신성한 주먹",
            "그림자", "백호 변신", "불꽃 사격", "확률의 사격", "찌르기", "관통",
            "비틀거리기", "강인함", "맹공", "집중의 눈", "원소의 분노", "조준 사격",
            "구원", "방패 강타", "호위", "감각 강화", "독 내성", "주입 공격",
            "독 효율", "광란", "분노의 주먹", "기절", "속삭임", "전투 훈련", "탑승"
        };
        // Targeted, area, transformation and queued special-move spells are manual
        // except for the two explicitly guarded single-target bard songs.
        private static readonly int[] Safe = { 700, 701, 702, 703, 704, 705, 707, 724, 727, 729, 730, 731, 735, 736, 739, 742 };
        private sealed class Attempt { public long Next; }
        private static readonly ConditionalWeakTable<PlayerMobile, Attempt> Attempts = new ConditionalWeakTable<PlayerMobile, Attempt>();

        public static void Initialize()
        {
            CommandSystem.Register("Mastery", AccessLevel.Player, e => { if (e.Mobile is PlayerMobile p) Open(p); });
        }

        public static string Name(int id) { return id >= 700 && id < 745 ? Names[id - 700] : id.ToString(); }
        private static int Index(SkillName name) { return Array.IndexOf(MasteryInfo.Skills, name); }
        private static string School(SkillName name) { int i = Index(name); return i < 0 ? "미선택" : Schools[i]; }
        private static Account AccountOf(PlayerMobile p) { return p.Account as Account; }
        private static string Key(PlayerMobile p) { return "MobileMastery_" + ((int)p.Serial).ToString(); }
        public static bool Enabled(PlayerMobile p) { return AccountOf(p)?.GetTag(Key(p)) == "1"; }
        private static ulong Disabled(PlayerMobile p)
        {
            ulong value;
            return UInt64.TryParse(AccountOf(p)?.GetTag(Key(p) + "_Disabled"), out value) ? value : 0UL;
        }
        private static bool Allowed(PlayerMobile p, int id) { return (Disabled(p) & (1UL << (id - 700))) == 0; }
        private static bool SafeId(int id) { return Array.IndexOf(Safe, id) >= 0; }
        public static int Reserve(Mobile p) { return Math.Max(15, p.ManaMax / 3); }
        private static bool Ready(PlayerMobile p)
        {
            return p != null && !p.Deleted && p.Alive && p.NetState != null && p.NetState.Running && !p.NetState.IsDisposing && p.Map != null &&
                p.Map != Map.Internal && !World.Saving && !World.Loading && !Core.Closing;
        }
        private static bool Idle(PlayerMobile p)
        {
            return Ready(p) && !p.Hidden && !p.Paralyzed && !p.Frozen && p.Spell == null &&
                p.Target == null && p.NextSpellTime <= Core.TickCount && !p.HasTrade && p.Holding == null;
        }

        public static bool Select(PlayerMobile p, SkillName skill)
        {
            if (!Ready(p) || (skill != SkillName.Alchemy && Index(skill) < 0)) return false;
            if (p.Skills.CurrentMastery == skill) return true;
            if (p.Spell != null || p.Target != null || p.HasTrade || p.Holding != null ||
                (AutoHuntPets.Hunting(p) || AutoHuntPets.SupplyingOrHunting(p)) || SpellHelper.CheckCombat(p) ||
                (p.Combatant is Mobile target && target.Alive && !target.Deleted && target.Map == p.Map) ||
                p.Aggressors.Any(a => a.LastCombatTime + TimeSpan.FromSeconds(30) > DateTime.UtcNow) ||
                p.Aggressed.Any(a => a.LastCombatTime + TimeSpan.FromSeconds(30) > DateTime.UtcNow))
            { p.SendMessage("전투와 자동사냥을 종료한 뒤 마스터리를 변경하세요."); return false; }
            if (skill != SkillName.Alchemy && !MasteryInfo.HasLearned(p, skill))
            { p.SendMessage("해당 기술의 순수 숙련도 90이 필요합니다."); return false; }
            SkillName old = p.Skills.CurrentMastery;
            p.Skills.CurrentMastery = skill;
            MasteryInfo.OnMasteryChanged(p, old);
            p.SendMessage("활성 마스터리: " + School(skill));
            return true;
        }

        internal static bool LiveGuard(PlayerMobile p, SkillMasterySpell spell, Func<bool> session)
        {
            return Ready(p) && p.Warmode && !p.Hidden && !p.Frozen && !p.Paralyzed &&
                p.Target == null && !p.HasTrade && p.Holding == null &&
                Enabled(p) && Allowed(p, SpellRegistry.GetRegistryNumber(spell)) &&
                MasteryInfo.HasLearned(p, spell.CastSkill) && p.Skills.CurrentMastery == spell.CastSkill &&
                (spell is EtherealBurstSpell || p.Mana >= Reserve(p) + spell.RequiredMana) &&
                SkillMasterySpell.GetSpell(p, spell.GetType()) == null && session();
        }

        internal static bool TryAuto(PlayerMobile p, BaseCreature enemy, long now, Func<bool> session)
        {
            if (!Idle(p) || !Enabled(p) || !MasteryInfo.HasLearned(p, p.Skills.CurrentMastery)) return false;
            Attempt attempt = Attempts.GetValue(p, _ => new Attempt());
            if (now < attempt.Next) return false;
            attempt.Next = now + 2500;
            foreach (int id in Safe)
            {
                MasteryInfo info = MasteryInfo.GetInfo(id, p.Skills.CurrentMastery);
                if (info == null || !Allowed(p,id) || SkillMasterySpell.IsInCooldown(p, info.SpellType, false) ||
                    SkillMasterySpell.GetSpell(p, info.SpellType) != null) continue;
                var spell = SpellRegistry.NewSpell(id, p, null) as SkillMasterySpell;
                if (spell == null || !LiveGuard(p, spell, session)) continue;
                if (id == 707 && p.Mana * 100L >= p.ManaMax * 35L) continue;
                if (spell is BardSpell)
                {
                    if (p.Skills[SkillName.Musicianship].Base < 90 || p.Backpack == null) continue;
                    BaseInstrument instrument = AutoHuntPets.BestHuntInstrument(p,enemy,BaseInstrument.GetInstrument(p));
                    if (instrument == null || instrument.Deleted || instrument.UsesRemaining <= 0)
                    {
                        instrument = p.Backpack.FindItemsByType<BaseInstrument>(true).FirstOrDefault(i => !i.Deleted && i.UsesRemaining > 0);
                        if (instrument == null) continue;
                    }
                    BaseInstrument.SetInstrument(p, instrument);
                }
                if ((id == 724 || id == 727 || id == 729 || id == 730 || id == 731 || id == 739) && !spell.CheckWeapon()) continue;
                if (id == 735 && !(p.FindItemOnLayer(Layer.TwoHanded) is BaseShield) && p.Weapon is Fists) continue;
                if (id == 742 && !p.AllFollowers.Any(m => m is BaseCreature pet && pet.Controlled &&
                    pet.ControlMaster == p && pet.Alive && !pet.IsDeadPet && pet.Map == p.Map && p.InRange(pet, 12))) continue;
                if (id == 704 || id == 705)
                {
                    if (!p.InRange(enemy, 10) || !p.CanSee(enemy) || !p.InLOS(enemy) ||
                        BardSpell.HasHarmfulEffects(enemy, info.SpellType)) continue;
                    spell.MobileAutoTarget = enemy;
                }
                spell.MobileAuto = true;
                spell.MobileAutoGuard = () => LiveGuard(p, spell, session) &&
                    (spell.MobileAutoTarget == null || (p.InRange(enemy,10) && p.CanSee(enemy) &&
                    p.InLOS(enemy) && !BardSpell.HasHarmfulEffects(enemy, info.SpellType)));
                // A failed native cast must not replace the current attack or create a targeting cursor.
                if (spell.Cast()) { attempt.Next = now + 5000; return true; }
                spell.MobileAutoGuard = null;
            }
            return false;
        }

        private static void Cast(PlayerMobile p, int id)
        {
            if (!Idle(p)) { p.SendMessage("현재는 기술을 사용할 수 없습니다."); return; }
            var info = MasteryInfo.GetInfo(id, p.Skills.CurrentMastery);
            if (info == null || info.Passive || !MasteryInfo.HasLearned(p, info.MasterySkill)) return;
            SpecialMove move = SpellRegistry.GetSpecialMove(id);
            if (move != null) { SpecialMove.SetCurrentMove(p, move); return; }
            Spell spell = SpellRegistry.NewSpell(id,p,null);
            if (spell != null) spell.Cast();
        }
        public static void Open(PlayerMobile p, int page = 0, bool details = false)
        {
            if (!Ready(p)) return;
            p.CloseGump(typeof(Menu));
            p.SendGump(new Menu(p,page,details));
        }
        private sealed class Menu : Gump
        {
            private readonly PlayerMobile owner;
            private readonly int page;
            private readonly bool details;
            private void Button(int x,int y,int id,string label)
            {
                AddButton(x,y,4005,4007,id,GumpButtonType.Reply,0);
                AddLabel(x+34,y,63,label);
            }
            public Menu(PlayerMobile p,int n,bool detail) : base(12,12)
            {
                owner=p; page=Math.Max(0,Math.Min(2,n)); details=detail;
                AddPage(0); AddBackground(0,0,340,424,5054);
                AddLabel(18,12,63,"마스터리 / "+School(p.Skills.CurrentMastery));
                AddLabel(18,394,63,"순수 마법: " + MobilePureMage.Status(p));
                Button(18,42,1,Enabled(p) ? "자동 사용 ON" : "자동 사용 OFF");
                Button(205,42,2,detail ? "계열 목록" : "기술 목록");
                AddLabel(18,72,0x481,"순수 숙련도 90 / 100 / 120 → 1 / 2 / 3단계");
                if (!detail)
                {
                    for(int i=page*7;i<Math.Min(Schools.Length,page*7+7);i++)
                    {
                        SkillName sk=MasteryInfo.Skills[i];
                        int y=101+(i-page*7)*36;
                        int level=MasteryInfo.GetMasteryLevel(p,sk);
                        Button(18,y,100+i,Schools[i]+(sk==p.Skills.CurrentMastery?" *":""));
                        AddLabel(198,y,63,p.Skills[sk].Base.ToString("0.0")+" / "+level+"단계");
                    }
                    if(page>0) Button(18,359,3,"이전");
                    if(page<2) Button(108,359,4,"다음");
                    Button(210,359,5,"해제");
                }
                else
                {
                    int y=103;
                    foreach(var info in MasteryInfo.Infos.Where(x=>x.MasterySkill==p.Skills.CurrentMastery))
                    {
                        if(info.Passive) AddLabel(18,y,63,Name(info.SpellID)+" (지속 효과)");
                        else
                        {
                            Button(18,y,1000+info.SpellID,Name(info.SpellID));
                            if(SafeId(info.SpellID)) Button(198,y,2000+info.SpellID,Allowed(p,info.SpellID)?"자동 ON":"자동 OFF");
                            else AddLabel(232,y,0x481,"수동");
                        }
                        y+=43;
                    }
                    AddLabel(18,340,0x481,"자동 시 마나 1/3 이상을 보존합니다.");
                    AddLabel(18,369,0x481,"직접 사용은 일반 시전 조건을 따릅니다.");
                }
            }
            public override void OnResponse(NetState state, RelayInfo info)
            {
                if (state.Mobile != owner || !Ready(owner)) return;
                int id=info.ButtonID; Account account=AccountOf(owner);
                if(id==0) return;
                if(id==1 && account!=null) account.SetTag(Key(owner),Enabled(owner)?"0":"1");
                else if(id==2) { Open(owner,page,!details); return; }
                else if(id==3) { Open(owner,page-1,false); return; }
                else if(id==4) { Open(owner,page+1,false); return; }
                else if(id==5) Select(owner,SkillName.Alchemy);
                else if(!details && id>=100 && id<100+Schools.Length)
                { if(Select(owner,MasteryInfo.Skills[id-100])) { Open(owner,page,true); return; } }
                else if(details && id>=1700 && id<1745)
                { Cast(owner,id-1000); return; }
                else if(details && id>=2700 && id<2745 && account!=null)
                {
                    int spell=id-2000;
                    if(SafeId(spell) && MasteryInfo.GetInfo(spell,owner.Skills.CurrentMastery)!=null)
                        account.SetTag(Key(owner)+"_Disabled",(Disabled(owner)^(1UL<<(spell-700))).ToString());
                }
                Open(owner,page,details);
            }
        }
    }
}
