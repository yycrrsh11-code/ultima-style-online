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

The game data language defaults to `KOR`; Korean cliloc, item, skill, and world
names still depend on the Korean client data supplied by the player/server.
The client UI satellite only translates the bundled resource strings.

This branch contains the upstream client project only. It does not change or
configure an operational game server.
