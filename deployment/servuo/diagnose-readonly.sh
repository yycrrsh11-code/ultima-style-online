#!/usr/bin/env bash
set -uo pipefail

# Read-only ServUO/pub57 audit. Does not stop/restart services, write files,
# contact the database, or invoke ServUO commands. Optional first arg overrides
# the installation root (default /srv/servuo).
SERVUO_DIR="${1:-/srv/servuo}"
SERVICE_NAME="${SERVUO_SERVICE:-servuo.service}"
ERRORS=0

say() { printf '%s\n' "$*"; }
section() { printf '\n[%s]\n' "$*"; }
file_state() { [[ -s "$1" ]] && printf 'present' || printf 'missing'; }
cfg_value() {
  local file="$1" key="$2"
  [[ -r "$file" ]] || { printf 'UNAVAILABLE'; return; }
  awk -F= -v key="$key" '
    /^[[:space:]]*#/ { next }
    $1 == key { count++; value = $2 }
    END { if (count == 1) print value; else if (count == 0) print "MISSING"; else print "DUPLICATE" }
  ' "$file"
}
check_value() {
  local file="$1" key="$2" expected="$3" actual
  actual=$(cfg_value "$file" "$key")
  if [[ "$actual" == "$expected" ]]; then
    say "  $key=$actual [OK]"
  else
    say "  $key=$actual [EXPECTED $expected]"
    ERRORS=$((ERRORS + 1))
  fi
}
has_match() {
  local pattern="$1" path="$2"
  [[ -d "$path" ]] && grep -R -I -E -q --include='*.cs' --include='*.cfg' --include='*.xml' "$pattern" "$path" 2>/dev/null
}
matching_spawn_files() {
  local pattern="$1" path="$SERVUO_DIR/Spawns"
  [[ -d "$path" ]] || { printf '0'; return; }
  grep -R -I -i -l -E --include='*.xml' "$pattern" "$path" 2>/dev/null | wc -l | tr -d ' '
}

section 'Server process (observational only)'
say "Install path: $SERVUO_DIR"
say "ServUO service: $(systemctl is-active "$SERVICE_NAME" 2>/dev/null || printf 'unknown')"
if command -v ss >/dev/null 2>&1; then
  if ss -ltnH 2>/dev/null | awk '$4 ~ /:2593$/ {found=1} END {exit !found}'; then
    say 'TCP 2593 listener: present'
  else
    say 'TCP 2593 listener: absent'
  fi
else
  say 'TCP 2593 listener: unknown (ss unavailable)'
fi
if command -v git >/dev/null 2>&1 && [[ -d "$SERVUO_DIR/.git" ]]; then
  say "ServUO source revision: $(git -C "$SERVUO_DIR" describe --always --dirty 2>/dev/null || printf 'unknown')"
else
  say 'ServUO source revision: unavailable (not a Git checkout)'
fi
for artifact in ServUO.exe Scripts.dll; do
  path="$SERVUO_DIR/$artifact"
  if [[ -s "$path" ]]; then
    say "Build artifact $artifact: $(sha256sum "$path" | awk '{print $1}')"
  else
    say "Build artifact $artifact: missing"
    ERRORS=$((ERRORS + 1))
  fi
done
active_since=$(systemctl show -p ActiveEnterTimestamp --value "$SERVICE_NAME" 2>/dev/null || true)
if [[ -n "$active_since" && "$active_since" != 'n/a' ]]; then
  say "Service active since: $active_since"
  active_epoch=$(date -d "$active_since" +%s 2>/dev/null || true)
  latest_runtime_input=0
  for path in "$SERVUO_DIR/Config/PlayerCaps.cfg" "$SERVUO_DIR/Config/Expansion.cfg" "$SERVUO_DIR/ServUO.exe" "$SERVUO_DIR/Scripts.dll"; do
    [[ -e "$path" ]] || continue
    modified=$(stat -c %Y "$path" 2>/dev/null || printf 0)
    (( modified > latest_runtime_input )) && latest_runtime_input=$modified
  done
  if [[ -n "$active_epoch" && "$latest_runtime_input" -gt "$active_epoch" ]]; then
    say 'Runtime freshness: installed config/build is newer than this service start; restart required before it can be active.'
  else
    say 'Runtime freshness: installed files predate service start; active in-memory settings still require application-level confirmation.'
  fi
else
  say 'Service active since: unknown (service manager data unavailable)'
fi

section 'Configured growth caps (disk config; runtime effect is separate)'
CAPS="$SERVUO_DIR/Config/PlayerCaps.cfg"
check_value "$CAPS" SkillCap 1000
check_value "$CAPS" TotalSkillCap 12000
check_value "$CAPS" TotalStatCap 225
check_value "$CAPS" StrCap 125
check_value "$CAPS" DexCap 125
check_value "$CAPS" IntCap 125
if grep -F -q 'm_Skills.Cap = Config.Get("PlayerCaps.TotalSkillCap", 12000)' "$SERVUO_DIR/Server/Mobile.cs" 2>/dev/null; then
  say 'Existing-character load migration: present'
else
  say 'Existing-character load migration: missing'
  ERRORS=$((ERRORS + 1))
fi
if grep -F -q 'this.Value > 120.0' "$SERVUO_DIR/Scripts/Items/Consumables/PowerScroll.cs" 2>/dev/null; then
  say 'Power scroll maximum guard (>120 rejected): present'
else
  say 'Power scroll maximum guard (>120 rejected): missing'
  ERRORS=$((ERRORS + 1))
fi

section 'Expansion and system gates (installed source/config)'
EXPANSION=$(cfg_value "$SERVUO_DIR/Config/Expansion.cfg" CurrentExpansion)
say "CurrentExpansion=$EXPANSION"
if [[ "$EXPANSION" == EJ || "$EXPANSION" == TOL ]]; then
  say 'Time of Legends gate: enabled by selected expansion'
else
  say 'Time of Legends gate: not enabled by selected expansion'
fi
if has_match 'public static bool Enabled[[:space:]]*\{[[:space:]]*get[[:space:]]*\{[[:space:]]*return Core\.TOL' "$SERVUO_DIR/Scripts/Services/Pet Training"; then
  say 'Pet training implementation/gate: present'
else
  say 'Pet training implementation/gate: not detected'
fi
if has_match 'CheckPowerScroll|new PowerScroll\(sk,[[:space:]]*120\)' "$SERVUO_DIR/Scripts/Services/Pet Training"; then
  say 'Pet training skill power-scroll requirement/120-scroll support: present'
else
  say 'Pet training skill power-scroll requirement/120-scroll support: not detected'
fi
if has_match 'AnimalTaming|AnimalLore|Veterinary' "$SERVUO_DIR/Scripts/Misc"; then
  say 'Animal Taming/Lore/Veterinary skill-check definitions: present'
else
  say 'Animal Taming/Lore/Veterinary skill-check definitions: not detected'
fi
if has_match 'StableMaster|ResurrectPet|PetResurrectGump' "$SERVUO_DIR/Scripts"; then
  say 'Pet stable/resurrection implementation: source references present'
else
  say 'Pet stable/resurrection implementation: not detected'
fi
if has_match 'SkillMasteries|SkillMasteryPrimer|class SkillMasteryBook' "$SERVUO_DIR/Scripts"; then
  say 'Bard/mage mastery and primer/book source: present (source presence is not runtime acquisition proof)'
else
  say 'Bard/mage mastery and primer/book source: not detected'
fi
if has_match 'SkillMasteryPrimer\.CheckPrimerDrop' "$SERVUO_DIR/Scripts/Mobiles"; then
  say 'Mastery primer drop call sites: present (actual drop conditions require runtime/config review)'
else
  say 'Mastery primer drop call sites: not detected'
fi
if has_match 'SkillName\.Imbuing|Imbuing' "$SERVUO_DIR/Scripts/Misc" && has_match 'SoulForge|Soul Forge' "$SERVUO_DIR/Scripts"; then
  say 'Imbuing and soul forge source: present (world decoration/runtime availability separate)'
else
  say 'Imbuing and soul forge source: not fully detected'
fi
if has_match 'RunicReforging|Reforging' "$SERVUO_DIR/Scripts"; then
  say 'Runic Reforging source: present'
else
  say 'Runic Reforging source: not detected'
fi
if has_match 'class[[:space:]]+PowerScroll' "$SERVUO_DIR/Scripts/Items/Consumables" && grep -q '^PowerScrolls=' "$SERVUO_DIR/Config/Champions.cfg" 2>/dev/null; then
  say 'Power scroll implementation/champion settings: source/config present'
else
  say 'Power scroll implementation/champion settings: not fully detected'
fi

section 'Pet definitions and spawn data (definitions, not live spawn proof)'
tameable_skill_entries=0
if [[ -d "$SERVUO_DIR/Scripts/Mobiles" ]]; then
  tameable_skill_entries=$(grep -R -I -h -E --include='*.cs' 'MinTameSkill[[:space:]]*=' "$SERVUO_DIR/Scripts/Mobiles" 2>/dev/null | wc -l | tr -d ' ')
fi
say "Taming-threshold assignments in creature source: $tameable_skill_entries (source inventory, not spawn count)"
for pet in CuSidhe GreaterDragon RuneBeetle Hiryu Nightmare; do
  if has_match "class[[:space:]]+$pet|class[[:space:]]+${pet}" "$SERVUO_DIR/Scripts/Mobiles"; then
    say "  $pet creature source: present; spawn XML files: $(matching_spawn_files "$pet")"
  else
    say "  $pet creature source: not detected; spawn XML files: $(matching_spawn_files "$pet")"
  fi
done
spawn_xml_count=0
if [[ -d "$SERVUO_DIR/Spawns" ]]; then
  spawn_xml_count=$(find "$SERVUO_DIR/Spawns" -maxdepth 1 -type f -name '*.xml' 2>/dev/null | wc -l | tr -d ' ')
fi
say "Spawn XML files present: $spawn_xml_count"
say "Champion spawn config: $(file_state "$SERVUO_DIR/Config/ChampionSpawns.xml")"
say "Champion settings: $(file_state "$SERVUO_DIR/Config/Champions.cfg")"
if [[ -d "$SERVUO_DIR/Saves" ]]; then
  say 'World/account save directory: present (contents not read or changed)'
  if [[ -s "$SERVUO_DIR/Saves/Misc/SpawnerPresistence.bin" ]]; then
    say 'Saved SpawnerPersistence state: present'
  else
    say 'Saved SpawnerPersistence state: absent/unknown (does not prove spawners are absent)'
  fi
else
  say 'World/account save directory: missing'
fi
say 'Live in-memory NPC, creature, champion and spawner counts: NOT OBSERVABLE from this read-only shell audit.'

section 'Artifact/recipe source indicators'
for term in WizardsCrystalGlasses PendantOfTheMagi CrystallineRing GwennosHarp IolosLute; do
  if has_match "$term" "$SERVUO_DIR/Scripts"; then
    say "  $term: source/reward references present; current shard availability unverified"
  else
    say "  $term: no source reference detected"
  fi
done
if has_match 'spellbook\.Slayer[[:space:]]*=[[:space:]]*GetRandomSlayer' "$SERVUO_DIR/Scripts/Items/Tools"; then
  say 'Random slayer spellbook property via runic tools: source reference present'
else
  say 'Random slayer spellbook property via runic tools: not detected'
fi

section 'Result'
if (( ERRORS == 0 )); then
  say 'Required cap/config/build checks: PASS. This is a read-only disk/process audit, not proof of live world content or in-memory values.'
  exit 0
else
  say "Required cap/config/build checks: $ERRORS issue(s) found. Inspect the lines marked missing/expected. No files were changed."
  exit 1
fi
