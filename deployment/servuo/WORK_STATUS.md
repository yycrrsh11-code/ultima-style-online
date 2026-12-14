# ServUO integration status

## Integrated branches

- `servuo-production` includes the automatic-hunt 4-5 server action envelope V2 and the travel-integration destination/source inventory from their branch heads.
- The `content-economy-audit` and `korean-server-localization` patch scripts and audit documentation are included here.
- The existing updater calls the economy and Korean display-string patches after its normal backups and graceful stop, before the server build. Failure remains within the updater's rollback path.
- The client travel menu already calls `[DungeonTravel`; server travel destinations are validated at runtime before the existing charge/move sequence.

## Verification performed

- Rechecked the attached `Cliloc.enu` and `Cliloc.kor` binaries, including their BWT-compressed form. English IDs: 124,490; Korean IDs: 69,123; English IDs absent from Korean: 55,414; duplicate IDs: 0; malformed UTF-8 records: 0.
- All 58 server-localization candidate IDs are present with Korean text in the supplied Cliloc.kor; the candidate overlay therefore contains 0 new translations and preserves all 58 existing translations.
- The client localization audit against those files reports 68,762 effective Korean IDs, 55,728 English-state entries, 24 glossary/overlay additions, and 0 normalized placeholder errors. Its broader source metrics remain in the generated local report; they are not a full translation-quality review.
- Economy and direct-string patch scripts were applied to a temporary ServUO pub57 source checkout and then passed idempotent read-only rechecks. The patch touches Banker/PlayerVendor plus Korean display strings in BaseVendor, TreasureMap, HouseGump, BaseHouse, BaseCreature, and PlayerMobile. No game data or saves were modified.
- ServUO Python regression suite: 48 tests passed. Shell syntax checks, patch-script Python compilation, and patch-source whitespace checks with CRLF treated as line endings passed.

## Not verified / not deployed

- No ServUO C# compiler/runtime, Unity Editor, Android SDK, APK signing key, or production VPS session is available in this environment. Server and Unity C# compilation, test-server runtime, Android installation, server backup, and production deployment were not performed.
- No operating-server data, account, character, or world files were accessed or changed. Do not treat these source patches as live until the normal backup, staging compile, health check, and approved deployment succeed.
- APK update code is integrated on `unity-client`, but code 76 has not been compared with the installed APK versionCode. No signed APK or update release asset was produced.

- GitHub merge checkpoint: `6234f96b21e40bd0ceec89891f11a8036c7777f9` has current `servuo-production` as first parent and reviewed `travel-integration`, `content-economy-audit`, and `korean-server-localization` branch heads as additional parents. Tree content keeps the V2 server source and validated patch runner.
