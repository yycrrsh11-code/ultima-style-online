using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassicUO.Configuration
{
    internal enum AutoHuntPreset
    {
        Warrior = 0,
        Mage = 1,
        Tamer = 2,
        Bard = 3,
        Hybrid = 4,
        Archer = 5
    }

    internal enum AutoHuntLootCategory
    {
        Gems,
        // Reserved until ServUO provides an exact artifact/reward classification signal.
        Artifacts,
        PowerScrolls,
        MasteryBooks,
        Weapons,
        MagicWeapons,
        Armor,
        MagicArmor,
        Shields,
        Jewelry,
        Spellbooks,
        Instruments,
        Leather,
        Wood,
        OreAndIngots,
        Scales,
        Feathers,
        Meat,
        Wool,
        Alchemy,
        Reagents,
        ImbuingMaterials,
        OtherRareRewards
    }

    internal enum AutoHuntLootAttribute
    {
        HitChance, DefenseChance, SwingSpeed, DamageIncrease, LowerManaCost, LowerReagentCost,
        ManaRegeneration, ManaIncrease, Intelligence, SpellDamage, FasterCastRecovery, FasterCasting,
        Luck, HitPoints, Stamina, HitRegeneration, StaminaRegeneration,
        PhysicalResistance, FireResistance, ColdResistance, PoisonResistance, EnergyResistance, Durability,
        HitLifeLeech, HitManaLeech, HitStaminaLeech, Slayer, Exceptional
    }

    internal enum AutoHuntLootConditionMode
    {
        Any,
        All,
        AtLeast
    }

    internal sealed class AutoHuntLootAttributeRule
    {
        public AutoHuntLootAttribute Attribute { get; set; }
        public int Minimum { get; set; }
    }

    internal enum AutoHuntActionId
    {
        Discordance = 0,
        PeacemakingSingle = 1,
        PeacemakingArea = 2,
        Provocation = 3,
        Mastery = 4,
        PetAttack = 5,
        AttackSpell = 6,
        WeaponAbility = 7,
        Meditation = 8,
        WeaponSecondaryAbility = 9,
        BasicAttack = 10,
        RegisteredSkill = 11
    }

    internal enum AutoHuntTargetSelection
    {
        CurrentTarget,
        Player,
        SelectedPet,
        LowestHealthPet,
        PoisonedPet,
        IncomingAttacker,
        NearbyAttackable
    }

    internal sealed class AutoHuntActionPriority
    {
        public string RuleId { get; set; } = Guid.NewGuid().ToString("N");
        public AutoHuntActionId Action { get; set; }
        public bool Enabled { get; set; } = true;
        public int MinimumMana { get; set; }
        public int HealthAtOrBelow { get; set; }
        public int MinimumTargets { get; set; } = 1;
        public int CooldownMilliseconds { get; set; } = 5000;
        public int SpellID { get; set; }
        public int SkillIndex { get; set; } = -1;
        public AutoHuntTargetSelection TargetSelection { get; set; } = AutoHuntTargetSelection.CurrentTarget;
        public bool SkipIfEffectActive { get; set; } = true;
        public bool RetryOnFailure { get; set; } = true;
    }

    internal sealed class AutoHuntSettings
    {
        private const int MaxActionPriorityCount = 128;
        public AutoHuntPreset Preset { get; set; } = AutoHuntPreset.Hybrid;
        public int Radius { get; set; } = 10;
        public int CenterX { get; set; }
        public int CenterY { get; set; }
        public int CenterMap { get; set; } = -1;
        public bool HasCenter { get; set; }
        public bool MoveToTarget { get; set; } = true;
        public bool UseBasicAttack { get; set; } = true;
        public bool UseMeleeAttack { get; set; } = true;
        public bool UseRangedAttack { get; set; } = true;
        public bool MaintainCombatRange { get; set; } = true;
        public int PreferredCombatRange { get; set; } = 1;
        public bool ReturnToStart { get; set; }
        public bool UseMagery { get; set; }
        // SpellDefinition.ID is the existing full school-aware spell index.
        public int SpellID { get; set; } = 4;
        public bool UsePrimaryAbility { get; set; }
        public bool UsePets { get; set; }
        public bool UseDiscordance { get; set; }
        public bool UsePeacemaking { get; set; }
        public bool UseProvocation { get; set; }
        public bool UseMastery { get; set; }
        public bool UseAreaPeacemaking { get; set; } = true;
        public int MasterySpellID { get; set; } = 701;
        public uint InstrumentSerial { get; set; }
        public uint BackupInstrumentSerial { get; set; }
        public bool UseSlayerInstrumentByTarget { get; set; } = true;
        public int PeaceAtPlayerHealthPercent { get; set; } = 50;
        public int PeaceAtPetHealthPercent { get; set; } = 35;
        public int PeaceAtIncomingMonsters { get; set; } = 3;
        public bool UseBandages { get; set; } = true;
        public bool LootGold { get; set; } = true;
        public HashSet<AutoHuntLootCategory> LootCategories { get; set; } = new HashSet<AutoHuntLootCategory>();
        public HashSet<ushort> AlwaysLootGraphics { get; set; } = new HashSet<ushort>();
        public HashSet<ushort> NeverLootGraphics { get; set; } = new HashSet<ushort>();
        public bool LootAllEquipment { get; set; }
        public bool LootImbuingMaterials { get; set; }
        public List<AutoHuntLootAttributeRule> MinimumAttributes { get; set; } = new List<AutoHuntLootAttributeRule>();
        public AutoHuntLootConditionMode LootConditionMode { get; set; } = AutoHuntLootConditionMode.Any;
        public int LootConditionsRequired { get; set; } = 1;
        public int MinimumMagicPropertyCount { get; set; }
        public bool CarveCorpses { get; set; }
        public bool CutHidesWithShears { get; set; }
        public int MaximumLootWeightPercent { get; set; } = 90;
        public int MaximumLootItemCount { get; set; } = 120;
        public int HealAtPercent { get; set; } = 50;
        public int StopAtPercent { get; set; } = 30;
        public int PetHealAtPercent { get; set; } = 60;
        public int PetStopAtPercent { get; set; } = 25;
        public int PetResumeAtPercent { get; set; } = 80;
        public bool UsePetBandages { get; set; } = true;
        public bool UsePetHealingSpells { get; set; } = true;
        public bool UsePetCureSpells { get; set; } = true;
        public bool StopOnPetDeath { get; set; } = true;
        public bool PetSelectionConfigured { get; set; }
        public List<uint> SelectedPetSerials { get; set; } = new List<uint>();
        public int ManaRestAtPercent { get; set; } = 20;
        public List<ushort> ExcludedGraphics { get; set; } = new List<ushort>();
        public bool UseAllowedGraphics { get; set; }
        public List<ushort> AllowedGraphics { get; set; } = new List<ushort>();
        public List<AutoHuntActionPriority> ActionPriority { get; set; } = CreateDefaultActionPriority();

        private static List<AutoHuntActionPriority> CreateDefaultActionPriority()
        {
            return new List<AutoHuntActionPriority>
            {
                new AutoHuntActionPriority { Action = AutoHuntActionId.Discordance, CooldownMilliseconds = 5000 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.PeacemakingSingle, HealthAtOrBelow = 50, CooldownMilliseconds = 10000 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.PeacemakingArea, HealthAtOrBelow = 50, MinimumTargets = 3, CooldownMilliseconds = 10000 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.Provocation, MinimumTargets = 2, CooldownMilliseconds = 10000 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.Mastery, CooldownMilliseconds = 5000 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.PetAttack, CooldownMilliseconds = 1000 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.AttackSpell, CooldownMilliseconds = 2500 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.WeaponAbility, CooldownMilliseconds = 2500 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.WeaponSecondaryAbility, Enabled = false, CooldownMilliseconds = 2500 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.Meditation, MinimumMana = 20, CooldownMilliseconds = 5000 },
                new AutoHuntActionPriority { Action = AutoHuntActionId.BasicAttack, CooldownMilliseconds = 1000 }
            };
        }

        public void EnsureActionPriority()
        {
            if (ActionPriority == null)
            {
                ActionPriority = CreateDefaultActionPriority();
                return;
            }

            ActionPriority.RemoveAll(rule => rule == null || !System.Enum.IsDefined(typeof(AutoHuntActionId), rule.Action));
            if (!ActionPriority.Any(rule => rule.Action == AutoHuntActionId.BasicAttack))
                ActionPriority.Add(new AutoHuntActionPriority { Action = AutoHuntActionId.BasicAttack, CooldownMilliseconds = 1000 });
            HashSet<string> ruleIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (AutoHuntActionPriority rule in ActionPriority)
            {
                if (string.IsNullOrWhiteSpace(rule.RuleId) || !ruleIds.Add(rule.RuleId))
                {
                    rule.RuleId = Guid.NewGuid().ToString("N");
                    ruleIds.Add(rule.RuleId);
                }
            }

            foreach (AutoHuntActionPriority rule in ActionPriority)
            {
                rule.MinimumMana = Math.Max(0, Math.Min(100, rule.MinimumMana));
                rule.HealthAtOrBelow = Math.Max(0, Math.Min(100, rule.HealthAtOrBelow));
                rule.MinimumTargets = Math.Max(1, Math.Min(20, rule.MinimumTargets));
                rule.CooldownMilliseconds = Math.Max(1000, Math.Min(60000, rule.CooldownMilliseconds));
                if (!System.Enum.IsDefined(typeof(AutoHuntTargetSelection), rule.TargetSelection))
                {
                    rule.TargetSelection = AutoHuntTargetSelection.CurrentTarget;
                }
            }
        }

        public bool AddNextAction()
        {
            EnsureActionPriority();
            if (ActionPriority.Count >= MaxActionPriorityCount)
            {
                return false;
            }
            foreach (AutoHuntActionPriority candidate in CreateDefaultActionPriority())
            {
                if (candidate.Action == AutoHuntActionId.AttackSpell || !ActionPriority.Any(rule => rule.Action == candidate.Action))
                {
                    ActionPriority.Add(candidate);
                    return true;
                }
            }

            return false;
        }

        public bool AddSpellAction(int spellId, AutoHuntTargetSelection targetSelection)
        {
            EnsureActionPriority();
            if (spellId <= 0 || ActionPriority.Count >= 24
                || ActionPriority.Any(rule => rule.Action == AutoHuntActionId.AttackSpell
                    && (rule.SpellID == spellId || rule.SpellID == 0 && SpellID == spellId)))
            {
                return false;
            }

            AutoHuntActionPriority rule = new AutoHuntActionPriority
            {
                Action = AutoHuntActionId.AttackSpell,
                SpellID = spellId,
                TargetSelection = targetSelection,
                CooldownMilliseconds = 2500
            };
            int fallbackSpellIndex = ActionPriority.FindIndex(item => item.Action == AutoHuntActionId.AttackSpell && item.SpellID == 0);
            if (fallbackSpellIndex >= 0)
            {
                ActionPriority.Insert(fallbackSpellIndex, rule);
            }
            else
            {
                InsertBeforeBasicAttack(rule);
            }
            return true;
        }

        public bool SetSpellAction(string ruleId, int spellId, AutoHuntTargetSelection targetSelection)
        {
            EnsureActionPriority();
            AutoHuntActionPriority rule = ActionPriority.FirstOrDefault(item =>
                item.RuleId == ruleId && item.Action == AutoHuntActionId.AttackSpell);
            if (rule == null || spellId <= 0
                || ActionPriority.Any(item => item != rule && item.Action == AutoHuntActionId.AttackSpell
                    && (item.SpellID == spellId || item.SpellID == 0 && SpellID == spellId)))
            {
                return false;
            }

            rule.SpellID = spellId;
            rule.TargetSelection = targetSelection;
            return true;
        }

        public bool AddRegisteredSkillAction(int skillIndex)
        {
            EnsureActionPriority();
            if (skillIndex < 0 || ActionPriority.Count >= 24
                || ActionPriority.Any(rule => rule.Action == AutoHuntActionId.RegisteredSkill && rule.SkillIndex == skillIndex))
            {
                return false;
            }

            InsertBeforeBasicAttack(new AutoHuntActionPriority
            {
                Action = AutoHuntActionId.RegisteredSkill,
                SkillIndex = skillIndex,
                TargetSelection = AutoHuntTargetSelection.CurrentTarget,
                CooldownMilliseconds = 5000
            });
            return true;
        }

        public bool SetRegisteredSkillAction(string ruleId, int skillIndex)
        {
            EnsureActionPriority();
            AutoHuntActionPriority rule = ActionPriority.FirstOrDefault(item =>
                item.RuleId == ruleId && item.Action == AutoHuntActionId.RegisteredSkill);
            if (rule == null || skillIndex < 0
                || ActionPriority.Any(item => item != rule && item.Action == AutoHuntActionId.RegisteredSkill && item.SkillIndex == skillIndex))
            {
                return false;
            }

            rule.SkillIndex = skillIndex;
            return true;
        }

        private void InsertBeforeBasicAttack(AutoHuntActionPriority rule)
        {
            int basicAttackIndex = ActionPriority.FindIndex(item => item.Action == AutoHuntActionId.BasicAttack);
            if (basicAttackIndex < 0)
            {
                ActionPriority.Add(rule);
            }
            else
            {
                ActionPriority.Insert(basicAttackIndex, rule);
            }
        }

        public void RestoreDefaultActionPriority()
        {
            ActionPriority = CreateDefaultActionPriority();
        }

        public void ApplyPreset(AutoHuntPreset preset)
        {
            Preset = preset;
            UsePrimaryAbility = preset == AutoHuntPreset.Warrior || preset == AutoHuntPreset.Archer || preset == AutoHuntPreset.Hybrid;
            UseMagery = preset == AutoHuntPreset.Mage || preset == AutoHuntPreset.Hybrid;
            UsePets = preset == AutoHuntPreset.Tamer || preset == AutoHuntPreset.Hybrid;
            UseDiscordance = preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Hybrid;
            UsePeacemaking = preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Hybrid;
            UseProvocation = preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Hybrid;
            UseBandages = true;
            UseBasicAttack = preset == AutoHuntPreset.Warrior || preset == AutoHuntPreset.Archer || preset == AutoHuntPreset.Hybrid;
            UseMeleeAttack = preset == AutoHuntPreset.Warrior || preset == AutoHuntPreset.Hybrid;
            UseRangedAttack = preset == AutoHuntPreset.Archer || preset == AutoHuntPreset.Hybrid;
            PreferredCombatRange = preset == AutoHuntPreset.Tamer ? 9
                : preset == AutoHuntPreset.Mage || preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Archer ? 7
                : preset == AutoHuntPreset.Hybrid ? 1 : 1;
        }
    }
}
