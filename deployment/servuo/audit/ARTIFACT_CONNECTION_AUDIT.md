# Artifact connection audit

ServUO pub57 was scanned across all C# sources. A constructable, non-decorative
artifact class with only its declaration and two constructors and no fourth
source reference was treated as having no native acquisition connection.

## Newly connected source-orphan artifacts (26)

- Talismans: `JadeSnakeHead`, `FrostguardTalisman`
- Weapon: `TheRedeemer`
- Spellbook: `ConjurersGrimoire`
- Jewelry and containers: `PetrifiedMatriarchsTongue`, `LuckyNecklace`,
  `EarringBoxSet`
- Glasses: `WizardsGlasses`, `TreasureTrinketGlasses`, `TradeGlasses`,
  `ArtsGlasses`
- Clothing: `ShadowCloakOfRejuvenation`, `RangersCloakOfAugmentation`,
  `ObiDiEnse`, `ConjureresGarbHarbringer`, `ConjureresGarb`, `CloakOfSilence`,
  `CloakOfPower`, `CloakOfLife`, `CloakOfDeath`
- Armor and set rewards: `WardedDemonboneBracers`, `PhoenixTicket`,
  `MyrmidonBascinet`, `LeafweaveChest`, `InitiationSuitBag`, `AloronsShorts`

## Spellbook pool (8)

The top ordinary-artifact tier also contains `ConjurersGrimoire`,
`OssianGrimoire`, `ScrappersCompendium`, `TomeOfLostKnowledge`,
`TomeOfEnlightenment`, `ClaininsSpellbook`, `HallowedSpellbook`, and
`FallenMysticsSpellbook`.

## Intentionally not duplicated

Decorative artifacts are not combat loot. Gargoyle variants produced by an
artifact's native alter path, internal timers/addon components, and classes
already referenced by native bosses, recipes, collections, events, tokens or
reward tables were not classified as disconnected. Their existing native
connections remain intact.

The CI audit reruns against a clean ServUO pub57 checkout and fails if a newly
introduced source-orphan combat artifact is absent from the ordinary drop pool.
