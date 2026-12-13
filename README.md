# MobileUO Unity Cloud project

This branch contains the complete MobileUO Unity project in `MobileUO/`.
It is pinned to MobileUO upstream commit
`14e40366d7a6cae314a5f06d116aa586139f8d72` (v1.0.37) and Unity
`6000.3.8f1`.

## Build with Unity Cloud

1. Connect `yycrrsh11-code/ultima-style-online` in Unity Cloud Build Automation.
2. Select branch `unity-client` and project path `MobileUO`.
3. Select Unity `6000.3.8f1` and an Android build target, then start a build.

Android builds use `appsettings.UnityCloud.json` by default. It avoids a
machine-specific keystore path and builds without a custom signing key. Add a
private keystore and its credentials in Unity Cloud before using a build for
distribution or updates. iOS builds need the Apple signing credentials required
by Unity Cloud.

This branch contains the upstream client project only. It does not change or
configure an operational game server.
