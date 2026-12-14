using System.Collections.Generic;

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

        public void ApplyPreset(AutoHuntPreset preset)
        {
            Preset = preset;
            UsePrimaryAbility = preset == AutoHuntPreset.Warrior || preset == AutoHuntPreset.Hybrid;
            UseMagery = preset == AutoHuntPreset.Mage || preset == AutoHuntPreset.Hybrid;
            UsePets = preset == AutoHuntPreset.Tamer || preset == AutoHuntPreset.Hybrid;
            UseDiscordance = preset == AutoHuntPreset.Bard || preset == AutoHuntPreset.Hybrid;
            UseBandages = true;
        }
    }
}
