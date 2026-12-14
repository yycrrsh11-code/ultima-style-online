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

The Linux patch sets `SkillCap=1000`, `TotalSkillCap=12000`, `TotalStatCap=225`,
and base `StrCap`, `DexCap`, and `IntCap` to 125 in `Config/PlayerCaps.cfg`.
The fixed-point total skill cap is 12000 (1200.0 skill points). On player
character load, the patch refreshes saved cap fields without changing base skill
or stat values. Existing per-skill caps below 100 remain at 100; power-scroll
caps are preserved through 120 and caps above 120 are bounded to 120. A
malformed scroll above 120 is rejected. Enhanced stat caps are left intact so
existing stat-scroll behavior is preserved.

These remain source changes until the normal backed-up server updater is
intentionally run. Existing characters migrate when loaded after that update;
this repository operation does not rewrite character or world saves.

The source checks run with `python3 -m unittest discover -s deployment/servuo/tests`.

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
