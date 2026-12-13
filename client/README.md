# Cloud client builds

These workflows build a server-specific client from the pinned upstream
MobileUO source without copying UO game assets or signing keys into this
repository.

Pinned source:

- MobileUO tag `v1.0.37`
- Commit `14e40366d7a6cae314a5f06d116aa586139f8d72`
- Unity `6000.3.8f1`

The build injects the server configuration `210.204.157.145:2593`, optional
file server `210.204.157.145:8080`, and client data version `7.0.118.46` at
build time. The package ID defaults to
`com.yycrrsh11.ultimastyleonline`; change it only before the first release.
Changing it later creates a different Android application and prevents
in-place updates.

## Required GitHub Actions secrets

Add these under the repository's **Settings → Secrets and variables → Actions**.
Never commit any of them:

- `UNITY_EMAIL`, `UNITY_PASSWORD`, `UNITY_SERIAL` or `UNITY_LICENSE`
- `ANDROID_KEYSTORE_BASE64`
- `ANDROID_KEYSTORE_PASSWORD`
- `ANDROID_KEY_ALIAS`
- `ANDROID_KEY_ALIAS_PASSWORD`

The keystore is generated once on a trusted device, encoded with
`base64 -w0 server.keystore`, and stored only as the secret. Keep an offline
backup. All future APKs must use the same keystore and alias. If the keystore
is lost, Android cannot install an update over the existing app.

Unity licensing requirements depend on the account and plan. Unity Personal
may be used only if its current eligibility rules are satisfied; GitHub Actions
must receive a valid CI-compatible license credential. A failed activation is
reported by the workflow and does not produce an APK.

## Build and release

Run **Actions → Build server clients → Run workflow**. A tag matching
`client-v*` additionally creates a GitHub Release and uploads the signed APK
and Windows ZIP. The workflow fails before publishing if licensing or signing
secrets are absent. Published APKs contain no UO client data; the app obtains
authorized resources through the configured download path.

This repository does not claim the V1.2 mobile reconnection, UI, translation,
or real-device regression requirements are complete until an actual APK is
built and tested on the target Android device. The workflow provides the
reproducible build path; it does not substitute for those tests.
