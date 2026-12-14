# MobileUO Unity Cloud project

This branch contains the complete MobileUO Unity project in `MobileUO/`.
It is pinned to MobileUO upstream commit
`14e40366d7a6cae314a5f06d116aa586139f8d72` (v1.0.37) and Unity
`6000.3.8f1`.

## Build with Unity Cloud

1. Connect `yycrrsh11-code/ultima-style-online` in Unity Cloud Build Automation.
2. Select branch `unity-client` and project path `MobileUO`.
3. Select Unity `6000.3.8f1` and an Android build target, then start a build.

Android builds use `appsettings.UnityCloud.json` by default. The build settings
use package ID `com.yycrrsh11.ultimastyleonline`, product name `Ultima Style
Online`, and Unity's custom-keystore signing option. Keep the registered
`UltimaRelease` key and its credentials in Unity Cloud; never commit keystore
files or passwords. iOS builds need the Apple signing credentials required by
Unity Cloud.

## Korean client resources

The Korean UI catalogs are in
`MobileUO/ClassicUO.Resources/Localization/ko-KR/`. Regenerate the satellite
resource files with:

```sh
python3 MobileUO/ClassicUO.Resources/Localization/build-ko-resources.py
dotnet build MobileUO/ClassicUO.Resources/ClassicUO.Resources.csproj --configuration Release
```

The game data language defaults to `KOR`; licensed Korean client data is used
when available. `ClilocLoader` applies the project glossary to matching English
entries and then applies ID-preserving overrides from
`MobileUO/Assets/Resources/Localization/ko-KR/cliloc-overrides.json`. The
ClassicUO renderer loads the bundled Unicode table as a per-glyph fallback, so
existing client Unicode fonts remain intact. The Noto-derived font is renamed
as required by the SIL Open Font License; its license is in
`MobileUO/Assets/Resources/Fonts/OFL-Noto.txt`.

To extract a translation template from an installed client file, keep the
output outside the repository and run:

```sh
python3 MobileUO/Tools/cliloc_catalog.py /path/to/your/Cliloc.enu --template /tmp/Cliloc.ko-KR.json
python3 MobileUO/Tools/cliloc_catalog.py /path/to/your/Cliloc.enu --translations /tmp/Cliloc.ko-KR.json
```

The template contains source English, stable Cliloc IDs, and blank translation
fields. Run the Korean localization audit with:

```sh
python3 MobileUO/Tools/korean_localization_audit.py
python3 MobileUO/Tools/korean_localization_audit.py --cliloc-enu /srv/uo-client/Cliloc.enu --cliloc-kor /srv/uo-client/Cliloc.kor --unicode-font-dir /srv/uo-client
```

The audit checks resource coverage, skill and spell labels, placeholders,
duplicate and missing Cliloc IDs, exact glossary matches, and characters
missing from the bundled renderer font. The current checked UI catalogs contain
660 keys: 651 translated, 9 intentionally unchanged, and none missing. All 58
skill names and 182 spell names are translated. The paired Cliloc audit reports
English and Korean source counts, effective Hangul translation rate,
English-state entries, raw missing IDs, glossary/override additions, duplicate
IDs, placeholder errors, and unsupported font glyphs. The optional font
directory audits each available `unifont.mul` variant against the same strings
and reports its coverage separately from the bundled Korean fallback. Cliloc
source files remain user-owned and are read directly from the supplied paths;
none are bundled. The parser and audit tests run with
`python3 -m unittest discover -s MobileUO/Tools`.

The first-download filter accepts `.kor` files. For already-downloaded UOS
profiles, startup checks for missing `Cliloc.kor`, `Cliloc.enu`, and available
Unicode font slots 0 through 12. It reads the existing file listing and
downloads only advertised missing files, using temporary files, length and
format validation, retries, and local SHA256 sidecars. Existing game files are
preserved. The file server could not be reached from the build workspace, so
its live listing and payload availability still need VPS/device confirmation.

### Resumable Cliloc translation work

The VPS-only workbench reads the two original Cliloc files in place and writes
an inventory plus 500–1,000-record JSONL batches outside the repository. It never
copies the original MUL/Cliloc files into Git:

```sh
python3 MobileUO/Tools/cliloc_workbench.py extract \
  --cliloc-enu /srv/uo-client/Cliloc.enu \
  --cliloc-kor /srv/uo-client/Cliloc.kor \
  --output-dir /tmp/uo-cliloc-work --batch-size 500
```

Each batch includes ID, source text, existing Korean text, placeholders, HTML
tags, category, priority, translation/review flags, and a blank `translation`
field. Fill that field with reviewed Korean, then validate and merge:

```sh
python3 MobileUO/Tools/cliloc_workbench.py merge \
  --cliloc-enu /srv/uo-client/Cliloc.enu \
  --cliloc-kor /srv/uo-client/Cliloc.kor \
  --batch-dir /tmp/uo-cliloc-work \
  --overlay MobileUO/Assets/Resources/Localization/ko-KR/cliloc-overrides.json \
  --progress /tmp/uo-cliloc-work/progress.json
```

The merger checks source IDs/text, Hangul, variable multiplicity, HTML tags,
and line breaks, reuses translations for exact duplicate English strings, and
writes only ID-to-translation entries to the overlay. Re-running `extract`
preserves existing batches and adds only new IDs. Pure numeric/symbol and
format-only rows are excluded with explicit reasons. Identifier-shaped rows
remain in the translation queue for review. Text-only analysis cannot establish
whether a string is used at runtime; inventory marks that usage status unknown
instead of silently excluding it. Audit all current counts with:

```sh
python3 MobileUO/Tools/cliloc_workbench.py audit \
  --cliloc-enu /srv/uo-client/Cliloc.enu \
  --cliloc-kor /srv/uo-client/Cliloc.kor \
  --overlay MobileUO/Assets/Resources/Localization/ko-KR/cliloc-overrides.json \
  --report-json /tmp/uo-cliloc-work/audit.json
```

Android IME composition and UTF-8 Unicode chat send/receive paths are present in
the client source, but have not been verified on a physical Android device in
this workspace.

This branch contains the upstream client project only. It does not change or
configure an operational game server.
