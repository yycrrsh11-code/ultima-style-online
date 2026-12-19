#!/usr/bin/env python3
"""Apply server-only AI hooks after mastery and pure mage patches."""
from pathlib import Path
import argparse
import re

def apply(root, write):
    pending = {}
    def edit(path, old, new):
        p=root/path
        if p not in pending:
            raw=p.read_bytes()
            pending[p]=(raw,raw.decode("utf-8-sig"))
        raw,src=pending[p]
        normalized=src.replace("\r\n","\n")
        if normalized.count(new)==1:
            return
        if normalized.count(old)!=1:
            raise RuntimeError("Unexpected hunter source "+path+" : "+old[:100])
        m=re.search(r"\r?\n".join(re.escape(line) for line in old.split("\n")),src)
        nl="\r\n" if "\r\n" in m.group() else "\n"
        pending[p]=(raw,src[:m.start()]+new.replace("\n",nl)+src[m.end():])

    spell="Scripts/Spells/Base/Spell.cs"
    edit(spell,"        public IDamageable InstantTarget { get { return m_InstantTarget; } set { m_InstantTarget = value; } }",
        """        public IDamageable InstantTarget { get { return m_InstantTarget; } set { m_InstantTarget = value; } }
        public Func<bool> HuntCastGuard { get; set; }""")
    edit(spell,"\t\tpublic virtual int ScaleMana(int mana)\n\t\t{",
        """        public int PreviewHuntMana(int mana)
        {
            return Math.Max(0,ScaleManaInternal(mana,false));
        }

        public virtual int ScaleMana(int mana)
        {
            return ScaleManaInternal(mana,true);
        }

        private int ScaleManaInternal(int mana,bool consumeOrb)
        {""")
    edit(spell,"if (ManaPhasingOrb.IsInManaPhase(Caster))",
        "if (consumeOrb && ManaPhasingOrb.IsInManaPhase(Caster))")
    edit(spell,"\t\t\t\t\tTarget originalTarget = m_Spell.m_Caster.Target;",
        """                    Target originalTarget = m_Spell.m_Caster.Target;

                    if (m_Spell.HuntCastGuard != null)
                    {
                        var guard = m_Spell.HuntCastGuard;
                        m_Spell.HuntCastGuard = null;
                        if (!guard())
                            m_Spell.FinishSequence();
                        else if (m_Spell.InstantTarget == null)
                            m_Spell.OnCast();
                        else if (!m_Spell.OnCastInstantTarget())
                            m_Spell.FinishSequence(); // Never open a manual cursor during auto hunt.
                        return;
                    }""")
    ranged="Scripts/Items/Equipment/Weapons/BaseRanged.cs"
    edit(ranged,"""					if (OnFired(attacker, damageable))
					{
                        if (CheckHit(attacker, damageable))
						{
                            OnHit(attacker, damageable);
						}
						else
						{
                            OnMiss(attacker, damageable);
						}
					}""",
        """                    if (OnFired(attacker, damageable))
                    {
                        WeaponAbility autoRanged = null;
                        try
                        {
                            if (attacker is PlayerMobile hunter && damageable is BaseCreature foe)
                                autoRanged = Server.Mobiles.AutoHuntPets.PrepareMelee(hunter,foe,this);
                            if (CheckHit(attacker,damageable))
                                OnHit(attacker,damageable);
                            else
                                OnMiss(attacker,damageable);
                        }
                        finally
                        {
                            if (autoRanged != null && WeaponAbility.Table[attacker] == autoRanged)
                                WeaponAbility.ClearCurrentAbility(attacker);
                        }
                    }""")
    for path,(raw,src) in pending.items():
        data=src.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8")
        if write and data!=raw:
            path.write_bytes(data)
    print("Hunter AI checked" + (" and applied" if write else ""))

if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("root",type=Path)
    p.add_argument("--apply",action="store_true")
    a=p.parse_args()
    apply(a.root,a.apply)
