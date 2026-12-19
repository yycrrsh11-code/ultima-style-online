# ServUO pub57 production deployment

This directory contains only deployment code and Linux compatibility patches.
It does not contain UO client data, world saves, credentials, private keys, or
passwords.

The installer clones official ServUO `pub57`, applies the checked patch,
installs the .NET SDK/runtime, runs the existing official `uo-patcher` for the
client data, builds for Linux, configures TCP 2593, systemd, UFW, and rotating
world backups. It intentionally stops before creating an administrator
password; that step is interactive and private. It records completed phases in
`/var/lib/servuo-install`; rerunning the same command preserves existing source,
partial client data, builds, and Saves and resumes the first incomplete phase.

The installer checks Ubuntu/x86_64, reports RAM and free disk, verifies .NET 11,
copies the required `System.Drawing.Common` Linux dependencies, sets the public
server address when discoverable, explicitly allows SSH 22 before enabling UFW,
installs and verifies `zlib1g`/`libz.so.1` for compressed login, world, and Gump
packets, and validates each backup archive. Recovery is manual and guarded by
`sudo /usr/local/sbin/servuo-restore-latest` while ServUO is stopped.

The Linux patch explicitly binds zlib to `libz.so.1` and marshals
`zlibVersion()` through `IntPtr`; this avoids the .NET 11/Linux invalid-pointer
failure observed when the native version string was returned directly. Login
sets packet compression after acceptance, while disposed sessions clear the
mobile, account, Gump, menu, hue-picker, and send queues. The server's
`Entered World` log is therefore not treated as proof that the client rendered
the world; compressed packet ABI and the actual client transition must be
tested separately.

### Character skill and stat caps

The Linux patch sets `SkillCap=1000`, `TotalSkillCap=70000`, `TotalStatCap=225`,
and base `StrCap`, `DexCap`, and `IntCap` to 125 in `Config/PlayerCaps.cfg`.
The fixed-point total skill cap is 70000 (7000.0 skill points), enough for every
current skill at the 120.0 individual ceiling. On player
character load, saved caps below the configured baseline are raised without
changing base skill or stat values. Existing individual skill caps below 100
rise to 100; power-scroll caps above 120 are bounded to 120. Existing stat-cap
scroll effects above 225 and higher saved per-stat caps are preserved. A
malformed power scroll above 120 is rejected.

These remain source changes until the normal backed-up server updater is
intentionally run. Existing characters migrate when loaded after that update;
this repository operation does not rewrite character or world saves.

The source checks run with `python3 -m unittest discover -s deployment/servuo/tests`.

### pub57 content source review

The upstream pub57 checkout was inspected without changing live world data:

- `Config/Expansion.cfg` defaults to `EJ`; `Core.TOL` gates pet training and
  several mastery/primer drops. This confirms the source default only; an
  existing shard can have a different expansion setting.
- The five requested creatures have tame definitions and control slots in
  their mobile classes: Cu Sidhe 101.1/4, Greater Dragon 104.7/5, Rune Beetle
  93.9/3, Hiryu 98.7/4, and Nightmare 95.1/2 (minimum taming skill/slots).
  Upstream spawn XML references them across Twisted Weald, Tokuno, Trammel,
  Felucca, and Ilshenar. Pet training definitions and its required pet-skill
  power-scroll check are present. Veterinary, pet stable, resurrection,
  special-ability and spell code paths are present in source.
- Bard skills and bard mastery spells are registered. Mastery primers are
  distributed by champion rewards and have additional boss drop call sites;
  champion primer distribution is guarded by `Core.TOL`.
- Imbuing registers its skill handler, checks for soulforge proximity during
  imbue/unravel, has recipe/loot power-scroll references, and includes soul
  forge addons/decorations. Runic Reforging source and reward call sites exist.
- Source acquisition references include Wizard's Crystal Reading Glasses in
  Filbert's collection reward, Pendant of the Magi in the Tinkering recipe,
  Crystalline Ring in Shimmering Effusion and collection rewards, Gwennos' Harp
  and Iolo's Lute in Leviathan/treasure loot pools, and slayer spellbook
  attributes through runic tools.

These findings establish available code paths, not that an existing world has
loaded its XML spawners or that bosses, vendors, recipes, and reward systems are
currently reachable. No spawn regeneration or `CreateWorld` operation was run.

One-command install from the VPS after this branch is pushed:

```sh
curl -fsSL https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/install.sh | sudo bash
```

For an already-installed VPS, use the separate resumable updater. It takes a
non-blocking `/run/servuo-update.lock`, requests a graceful service stop first
(the service's shutdown handler saves the world), and waits for confirmed
termination before backing up Saves/accounts. It then validates both the world
archive and a source/configuration archive with tar listing checks and SHA-256
checksums. The latest patch is applied and rebuilt without downloading game
data. Any failure restores the saved source/configuration and build artifacts,
restores ownership, starts the previous service, and retains the backup for
inspection:

```sh
curl -fsSL https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/update.sh | sudo bash
```

After installation, run the printed private administrator bootstrap command,
log in with MobileUO, use `CreateWorld`, save, and verify Imbuing, salvage,
and Runic Reforging before opening the shard to users.

### Read-only server audit

For an existing VPS, this command reads the installed configuration, source,
build artifact hashes, systemd state, port 2593, and selected spawn/content
files. It does not stop or restart ServUO and does not read or change account,
character, or world save contents:

```sh
curl -fsSL https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/diagnose-readonly.sh | sudo bash
```

This reports installed settings and the running service start time, not values
inside ServUO's process. XML entries and source references do not prove that
spawners, bosses, NPCs, mastery drops, or rewards are active in the live world.
The report labels live in-memory spawn counts as unavailable; confirm those
in-game with an authorized administrator before enabling content.

### Paid town and dungeon travel

The deployment patch installs `Scripts/Custom/DungeonTravel.cs`. Players open
the menu with the in-game `DungeonTravel` command and select the town or dungeon
tab. Town moves cost 2,000 gold. Dungeon tiers cost 1,000, 2,000, 4,000, 6,000,
8,000, or 10,000 gold. Fees are charged from the backpack first and then the
bank after the server checks life state, combat state, map bounds, and that the
destination tile can fit the player. Duplicate requests within two seconds are
ignored. Administrators can edit dungeon names, coordinates, and facet; fees
are fixed by tier. Settings are persisted in `Saves/Misc/DungeonTravel.bin` and
are included in the normal world backup.

The six seeded entrances and town centers are initial coordinates. The server
rechecks that each selected tile is inside the map and passable before charging.
Verify the displayed locations in-game before enabling paid travel; this code
does not alter world or character data.


### Vendor economy and Korean server strings

The normal backed-up update path also downloads the reviewed economy and
server-localization patch scripts from this branch and applies them to the
existing ServUO checkout before compilation. The economy patch verifies the
bank withdrawal result before crediting a player vendor and fixes the held-gold
limit calculation and withdrawal message amount. The localization patch
changes user-facing direct strings only; it does not change Cliloc IDs,
protocol fields, or game rules. The Cliloc audit tool reads the operator's
local `Cliloc.enu` and `Cliloc.kor` files and can write a separate candidate
overlay without modifying either original.

Run the Cliloc audit on the VPS using local game data:

```sh
AUDIT=/tmp/audit_cliloc_ko.py
curl -fsSL https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/localization/audit_cliloc_ko.py -o "$AUDIT"
python3 "$AUDIT" /srv/uo-client/Cliloc.enu /srv/uo-client/Cliloc.kor \
  --output /tmp/Cliloc.ko-candidates.json
```

The audit input files must not be copied into the public repository. Updates
still require the normal source/data backup, graceful stop, compile, health
check, and rollback flow. This commit does not deploy or restart the live VPS.

## Mobile pet training

Open the Korean companion-training launcher from the automatic hunting settings, or use `[PetTrain`. It lists live owned pets within 8 tiles, their current and maximum control slots, training progress, and available points. The detail button hands off to the native Animal Lore/Training menus (key category and action labels are translated; individual ability names may still come from the client). Start training there, fight eligible wild monsters with your pet, and allocate points after the native training progress fills. Native species slot limits, training costs, taming skill requirements, ability compatibility, save format, and power scroll requirements are retained. The existing +25% progress multiplier is preserved and not compounded. No second kill/idle XP system or reset/refund is introduced. Reject owned/summoned/protected opponents, inactive owners and invalid menu ownership. Existing taming_guard_patch.py continues to reject invalid late confirmations. Client display and live gameplay still require test-shard verification. No expansion configuration or APK files are changed.


### Mobile mastery

Open server auto-hunt settings → 마스터리 (or `[Mastery`). Native mastery schools unlock from base 90/100/120 skill; earned higher primer volumes are preserved. Select one school outside combat; each school exposes native manual abilities, plus per-character auto switches for the explicitly allow-listed abilities. Automatic use is off until enabled, limited to the server hunter with a current validated enemy, respects spell costs, cooldowns, instruments and weapon conditions, and protects a one-third mana reserve (minimum 15). Targeted bard songs revalidate the exact enemy and hunt immediately before effect execution. Area spells, transformations, targeted support/training menus and queued special moves remain manual. Deploy via apply-linux-patch.sh, then restart using the normal save-safe maintenance procedure; no APK changes.


### Pure mage

Magery, Evaluate Intelligence and Meditation base skill minima of 100/110/120 give +20/+30/+40 lower mana cost, +0/+1/+1 faster casting and +1/+2/+3 faster cast recovery for Magery-school spells. Animal taming/lore/veterinary, music/bard skills, offensive weapon skills (including throwing) or tactics at 50+ disable the passive. Resist, focus, wrestling and defensive skills remain allowed. Native equipment caps, inherent armor LMC, Protection penalties, minimum cast/recovery intervals, mana/reagent handling and damage calculations are unchanged. No additional spell damage bonus is granted. View status in the mastery menu or via `[PureMage`.


### Hunter AI v2

Server hunt selects among seven ordinary Magery attacks by expected damage, elemental resistance, skill chance, cast/recovery time, remaining health and mana cost. Flame Strike, Mind Blast and Explosion have individual switches; Explosion has a short repeat lockout. The estimator does not roll random damage or consume a mana-phasing orb. Curative mana is a hard reserve, capped by maximum mana; area Chain Lightning remains gated to engaged wild creatures. Native cast completion revalidates session, target, map, line of sight, health, mana and non-PvP context. Existing PvE damage scaling remains unchanged. Auto defensive spells cast Bless and an appropriate native armor; Protection is considered against multiple threats, never automatically toggling an existing buff off. Disable individual buffs and bard abilities in common settings. Native armor/Protection resistance and cast-speed tradeoffs still apply.

When outnumbered, trained bards can pacify a spare aggressor or provoke two already-engaged wild monsters using the native handlers. Never area-peace, provoke owned pets or start a new fight. Healing candidates are ranked by urgency; Magery can cure/heal an owned pet when available and veterinary care remains native. Native ranged swing hook chooses only supported single-target weapon abilities on a real shot, respects ammo and skill/mana/cooldown checks, and clears an unused queued ability after the shot. Moving Shot and unvalidated-area moves remain manual. Emergency retreat (when enabled) briefly gathers pets and tries normal paid travel; on failure it takes validated safe steps away from aggressors and retries up to 20 seconds, then stops with a message. No travel bypass or forced teleport. Distant/dead/stay pets may still prevent gathering. No APK changes; live combat and timing require in-game testing.

### Server hunter intelligence

The common settings menu adds safe meditation (below 65% mana, native skill, up to 12 seconds),
optional automatic same-type slayer equipment (disabled by default, restores at safe halt where possible),
native difficulty-based bard instrument choice, front-line tank and rear support assignments when multiple
eligible controlled pets are present, relative threat avoidance and session-local combat learning.
Slayer swaps require a compatible equipped item and a suitable top-level backpack item; no item is
dropped on the ground. Learning observes applied spell damage and attributed damage entries; no damage
multiplier changes, no persistent learning, no PvP automation. Support healing uses native casting,
a 15-second attempt cooldown, and owner emergency healing retains priority. Existing retreat and
manual control restrictions remain in effect. The player command `[HuntDiag` reports the latest reason
and learning/role counts. Builds validate native hook application twice against upstream; live
combat behavior still requires a server playtest.
