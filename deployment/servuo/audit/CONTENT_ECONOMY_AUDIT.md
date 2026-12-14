# ServUO original content and economy audit

Baseline upstream: [pub57 d76bf4443cf76d081ddaf8f57c87ff33749256af](https://github.com/ServUO/ServUO/tree/d76bf4443cf76d081ddaf8f57c87ff33749256af).

Scope: inspect existing original systems only. Do not create a new player feature, adjust loot rates, generate world content, reset saves, touch AutoHuntPets, travel, Unity/mobile, or APK code. All findings below are source-level evidence, not live gameplay results.

| Existing system | Inspected upstream implementation | Live acceptance check (not executed) |
|---|---|---|
| Pet taming and training | Scripts/Skills/AnimalTaming.cs registers taming and checks CurrentTameSkill; Scripts/Services/Pet Training/PetTrainingHelper.cs gates training on Core.TOL; BaseCreature supports training and bonding. | Tame eligible animal, verify follower slots, training progress, bonding, veterinary resurrection and pet power-scroll eligibility. |
| Champions and power scrolls | Config/Champions.cfg, Config/ChampionSpawns.xml, ChampionSystem.cs, ChampionSpawn.cs: enabled by default, spawn configuration and artifact/scroll reward paths. | Existing altar advances on kills, spawns champion, awards only eligible characters, rotates and persists. |
| Artifacts | BaseChampion.cs has unique/shared/decorative reward lists and construction; TreasureMapChest.cs has artifact pools. | Earn a naturally awarded item, check eligibility, property values and persistence. Individual bosses and every artifact not exhaustively checked. |
| Imbuing | Scripts/Services/LootGeneration/Imbuing/Core/Imbuing.cs: soulforge proximity, skill checks, resource consumption, unravel logic. | Use existing forge, verify eligible item, material requirements, success/failure and unravel. |
| Runic reforging | Scripts/Services/LootGeneration/RunicReforging/RunicReforging.cs: options, property budget, runic tool target and Gump. | Reforge eligible item, verify charge consumed once and resulting properties. |
| Crafting | DefBlacksmithy, DefTailoring, DefCarpentry, DefAlchemy, DefTinkering, DefInscription, DefBowFletching under Scripts/Services/Craft: recipe definitions and skill/material entries. | Craft at least one item in each existing skill; verify tools, materials, station, skill and failure behavior. |
| Personal shops | Scripts/Mobiles/NPCs/PlayerVendor.cs: owner balance, operating costs, deposits, withdrawals and house integration. | Place vendor at eligible house, list item, purchase from other account, withdraw proceeds, verify operating costs and persistence. See economy finding below. |
| Housing | Scripts/Multis/BaseHouse.cs: ownership, co-owners, storage, vendor handling and decay. | Place legally, lock down/secure, test outsider access, transfer and persistence on staging. |
| Treasure hunting | Scripts/Services/TreasureMaps/TreasureMap.cs and TreasureMapChest.cs: map level, cartography and chest generation, traps, guardians and loot. Config/TreasureMaps.cfg Enabled=True controls randomized locations, not whole-system availability. | Decode/dig normal map, defeat guardian, verify trap and chest rewards, no duplicate chest. |
| Bulk orders | Scripts/Services/BulkOrders/BulkOrderSystem.cs: Core.TOL newer system, eight reward categories, next-order and reward calculations. | Request order from vendor, fill valid items, reject invalid items, redeem and verify timer and reward once. |
| NPC quests | Scripts/Services/Quests/QuestSystem.cs: offer eligibility and registered quest types. | Find actual quest NPC, accept/complete/redeem, verify reward and restart eligibility. Other quest frameworks not exhaustively checked. |
| Skill masteries | Scripts/Spells/Skill Masteries/Core/SkillMasteryPrimer.cs: learn and random primer code; BaseChampion.cs gates primer distribution on Core.TOL. | Obtain legitimate primer, learn eligible mastery, activate skill, verify mana/cooldown and persistence. |
| Economy | Scripts/Misc/LootPack.cs, Banker.cs, BaseVendor.cs, PlayerVendor.cs: loot generation, currency, NPC buy/sell and vendor operating costs. | Verify conservation of funds during buying, selling, banking, vendor funding, mixed currency, insufficient funds, cancellation and relog. |

## Configuration and world generation

- Upstream Config/Expansion.cfg: CurrentExpansion=EJ. Server/ExpansionInfo.cs orders EJ after TOL; Server/Main.cs checks Expansion >= Expansion.TOL. Thus default source supports TOL-gated training, newer bulk orders and champion primers. Installed and running configuration has not been checked.
- Champions.cfg: Enabled=true; PowerScrolls=6; StatScrolls=16; champion gold shower 50 piles at 4,000–5,500, nominal 200,000–275,000 total if all generated; Harrower 75 piles at 5,000–10,000, nominal 375,000–750,000. Protection, eligibility, region rules and collection alter player outcomes. These are original configuration values, not an economy rebalance or measured hourly income.
- Project servuo-production/deployment/servuo/apply-linux-patch.sh sets total skill cap 12,000 fixed-point (1,200.0), base per-skill 100.0, base stat cap total 225, and rejects malformed skill power scrolls over 120.0. Existing high stat-scroll caps preserved. Actual installed state unknown.
- CreateWorld.cs registers XmlLoad Spawns and GenChampSpawns as world creation operations. Do not run CreateWorld/RecreateWorld wholesale against an existing world. Champions.cfg explicitly warns disabling the system on start removes existing spawns.
- Existing project diagnose-readonly.sh can inspect source and installed configuration without starting/stopping the world. It cannot establish live NPC/spawn counts.

## Economy correction staged, NOT deployed

Two upstream files contain inconsistent payment handling. A narrow patch is staged in economy_guard_patch.py:
- Banker.Withdraw: validates positive requests, preserves original account-first withdrawal, counts actual bank items when falling back, and requires the remaining account portion to be successfully debited before consuming physical items; reports original debit amount.
- PlayerVendor.DepositGoldPrompt: credits only after successful withdrawal; account-limit arithmetic uses long.

No rates, rewards or prices changed. Other economy paths have not been exhaustively audited. The exact source anchors and transform idempotence were checked independently against pinned source with JS; Python execution, C# compilation and actual mixed-balance transaction tests remain outstanding. No upstream files, live service, world saves or production branch were modified.

Run read-only anchor check on a staging checkout:
```sh
python3 deployment/servuo/audit/economy_guard_patch.py /path/to/staging/servuo
```
Apply only on a backed-up staging source checkout:
```sh
python3 deployment/servuo/audit/economy_guard_patch.py /path/to/staging/servuo --apply
```
Compile server and scripts before deployment. Test account-only, bank-item-only, split funds, insufficient funds, invalid amounts, vendor cap and failed debit with two test accounts. Verify total balances before/after each transaction. No production merge until those checks pass.

## Remaining blocker

No authenticated VPS shell or live game client is available to this chat. No runtime checks, build, save changes, world spawn generation or deployment performed. The upstream pinned source is a reference, not proof of the installed source revision. Coordinate with the owner of the server deployment branch after staging validation.
