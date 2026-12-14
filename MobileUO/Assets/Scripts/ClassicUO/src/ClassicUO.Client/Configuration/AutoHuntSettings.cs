using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassicUO.Configuration
{
    internal enum AutoHuntPreset
    {
        Warrior,
        Mage,
        Tamer,
        Bard,
        Hybrid
    }

    internal enum AutoHuntActionId
    {
        Discordance,
        PeacemakingSingle,
        PeacemakingArea,
        Provocation,
        Mastery,
        PetAttack,
        AttackSpell,
        WeaponAbility,
        Meditation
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
        public AutoHuntActionId Action { get; set; }
        public bool Enabled { get; set; } = true;
        public int MinimumMana { get; set; }
        public int HealthAtOrBelow { get; set; }
        public int MinimumTargets { get; set; } = 1;
        public int CooldownMilliseconds { get; set; } = 5000;
        public int SpellID { get; set; }
        public AutoHuntTargetSelection TargetSelection { get; set; } = AutoHuntTargetSelection.CurrentTarget;
        public bool SkipIfEffectActive { get; set; } = true;
        public bool RetryOnFailure { get; set; } = true;
    }

    internal sealed class AutoHuntSettings
    {
        public AutoHuntPreset Preset { get; set; } = AutoHuntPreset.Hybrid;
        public int Radius { get; set; } = 10;
        public int CenterX { get; set; }
        public int CenterY { get; set; }
        public int CenterMap { get; set; } = -1;
        public bool HasCenter { get; set; }
        public bool MoveToTarget { get; set; } = true;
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
                new AutoHuntActionPriority { Action = AutoHuntActionId.Meditation, MinimumMana = 20, CooldownMilliseconds = 5000 }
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
            foreach (AutoHuntActionPriority candidate in CreateDefaultActionPriority())
            {
                if (!ActionPriority.Any(rule => rule.Action == candidate.Action))
                {
                    ActionPriority.Add(candidate);
                    return true;
                }
            }

            return false;
        }

        public void RestoreDefaultActionPriority()
        {
            ActionPriority = CreateDefaultActionPriority();
        }

        public void ApplyPreset(AutoHuntPreset preset)
        {
            Preset = preset;
            UsePrimaryAbility = preset == AutoHuntPreset.Warrior || preset == AutoHuntPreset.Hybrid;
            UseMagery = preset == AutoHuntPreset.Mage || preset == AutoHuntPreset.Hybrid;
            UsePets = preset == AutoHuntPreset.Tamer || preset == AutoHuntPreset.Hybrid;
            UseDiscordance = preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Hybrid;
            UsePeacemaking = preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Hybrid;
            UseProvocation = preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Hybrid;
            UseBandages = true;
        }
    }
}
