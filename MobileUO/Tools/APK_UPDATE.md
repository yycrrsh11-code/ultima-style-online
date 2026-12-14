# Dedicated APK update — source integration

The app checks the repository's latest GitHub release for update.json on startup, before the normal resource download/login. A missing release, failed check or equal/older version continues normal startup. No mandatory update, no silent installation. Downloaded files are private cache files, checked by byte length and SHA-256, then by the installed Android package name, increasing versionCode and exact signing certificate. Android still performs its own install/signature checks.

Release operator:
1. Verify the currently installed/published APK's actual versionCode. Increment Assets/Scripts/AndroidReleaseVersionCode.txt above it (initial proposed code 76; not a confirmed live value).
2. Build with Unity 6000.3.8f1, existing UltimaRelease keystore and package com.yycrrsh11.ultimastyleonline. Do not distribute debug-signed APKs as release updates.
3. Rename the verified release APK UltimaStyleOnline.apk. Run create_apk_update_manifest.py using Android SDK aapt/apksigner and the independently known public signing certificate SHA-256, with --previous-code set to the highest published code. No private key/password is needed for metadata generation.
4. Publish APK and update.json together as assets of a GitHub release tagged apk-<actual versionCode>; mark it latest only after both assets are present. Repository/release must be publicly downloadable over HTTPS.
5. Test older release-signed APK -> new release-signed APK on Android; verify save settings remain, declined installation and offline startup, corrupt/wrong-signature APK rejection, insufficient storage, permission denied, cancelled download and successful restart.
6. If the previous APK was debug-signed, Android may require a one-time manual uninstall/reinstall to switch to the release key; preserve local settings before uninstalling. Never change keys for normal updates.

No APK or live release is published by this source commit. No live server changes. Unity/Gradle compilation and Android integration testing are required before use. This is full-APK replacement; the existing game resource downloader remains unchanged.
