# Online-only Neoto and mandatory updates

The access gate is bootstrapped automatically before the first game scene. Existing scene edits are not
saved/discarded by the delivery setup command. Its real editable UI prefab and settings live in Resources.

## Runtime behavior

- Player builds require a fresh response from the Neoto website heartbeat endpoint. Wi-Fi status alone does
  not unlock the game. Startup remains blocked until verification completes. After starting, short failed
  requests are retried; sustained failure pauses local gameplay and shows Reconnect. A reported loss of the
  network connection blocks immediately. No offline-play button exists.
- A running timed task is cancelled on connection loss. Multiplayer clients try to leave the stale connection
  and rejoin their room code when connectivity returns. A closed room, expired membership or an occupied
  character can require returning to the menu/choosing another character. Other room members are not paused.
- Native apps verify an RSA/SHA-256 signed release manifest at startup and periodically. Every newer available
  native release is mandatory. An update discovered during gameplay waits for a safe menu break, outside a
  car/timed run. The previous Later prompt is disabled. Refusing an update leaves Exit as the alternative.
- Update & Continue gives permission to download/install. Download progress is shown, partial downloads are
  resumed when supported, and a server ignoring Range is retried without appending. A SHA-256 and size check
  runs before installation. Failed/no-space/cancelled installation keeps the update gate closed and permits Retry.
- Android website APK builds open the OS installation confirmation. If required, users must explicitly allow
  this app to request package installation. APK package ID, newer version code and the existing signing
  certificate must match. Android may close the old process; reopen the app after installation. Nothing
  silently approves Android permission or confirmation dialogs.
- Windows downloads a portable ZIP inside the app. The embedded helper waits for Neoto to exit, verifies
  signature/hash again, stages on the installation volume, backs up only managed game files, installs, and
  restarts Neoto. A failed transaction rolls back. Unrelated files and player saves are not replaced. A writable
  game folder is required. Previous-version backups are retained as `.neoto-backup-*` in that folder.
- Web builds refresh the game page for a new build. The site checks its real server response before loading
  Unity and puts the published build number on all loader/data/framework/WASM URLs.
- Ads and new gameplay/room entry stay disabled behind the gate. Editor play normally bypasses it; use
  Enforce In Editor only for testing. Player builds enforce the configured online-only requirement.

## First publication (required before distributing the new apps)

1. Publish the local website changes, especially `releases/online.json`, `releases/signed.json` and the
   version-aware wrapper. These files are prepared locally; they have not been pushed by this task.
2. Rebuild WebGL/Windows/Android with the new Unity code. Already-distributed binaries cannot acquire this
   new gate/native installer code without a rebuild. Keep Android package ID and signing keystore stable.
3. Increment App Build in `Assets/Neoto/Resources/NeotoMultiplayerSettings.asset` for each release. Android
   versionCode is matched to it by the build hook. The hook writes the Web/Windows `neoto-build.json` stamp
   and a Windows managed-file inventory. Keep the Windows product executable named Neoto.exe.
4. For Windows, run `Package-NeotoWindowsRelease.ps1 -BuildDirectory <build> -OutputZip <new-version.zip>`.
   Upload the ZIP or signed Android APK at an immutable URL in your GitHub release/site.
5. Run `Update-NeotoAppRelease.ps1` with Platform, Version, Build, DownloadUrl and the actual PackagePath.
   It hashes the package and signs the release metadata. Publish latest.json, signed.json and online.json
   together after the package is available. For Web, `Update-NeotoGame.ps1` reads the generated build stamp
   and updates the signed metadata/online marker too.

Do not release online-only builds before their website endpoints are published: they intentionally refuse
to start if the server/version information cannot be verified. The initial native entries stay unavailable
until real binaries exist; no fake app release was published.

## Signing and build assets

The publisher's private RSA key is protected by Windows DPAPI for the current Windows account at
`%LOCALAPPDATA%/NeotoPublisher/release-signing.key`, outside both repositories. Only the public key is
embedded in the apps/updater. Do not commit/export the unprotected private key. Preserve the key and
Windows user profile in your secure backup; losing the signing key prevents signing updates for existing
clients. Key rotation needs an explicitly planned app update, not regeneration of a different key.

The public key is in `Assets/Neoto/Delivery/public-key.json` and `releases/public-key.json`.
`Build-NeotoUpdater.ps1` can rebuild the helper from publisher-tools source with that public key; import
the resulting bytes as `Assets/Neoto/Resources/NeotoUpdater.bytes` before building.
Use Tools > Neoto > Online and Updates > Prepare Delivery Settings / Check Delivery Configuration.

This Android flavor is for APKs distributed from the website. A Play Store flavor must use Play's in-app
update API and exclude the website installer/REQUEST_INSTALL_PACKAGES permission; the build hook refuses
an unconfigured store flavor rather than silently publishing an invalid updater.

## Verification

Completed: Unity configuration checks and Android/Windows/WebGL conditional C# compilation,
Android Java compilation against API 35, an advancing Unity Play Mode offline-block/layout check
(gameplay paused, menu blocked, reconnect screen above the startup menu, zero current console errors),
11 isolated signed-package/security/Windows transaction tests (including forged signatures, tampering,
traversal/ADS/symlink/unrelated-file rejection, install/restart and locked-file rollback), plus website
startup/versioned-loading checks. The last CLI recompile request timed out, but the responsive Editor
reported compilationFailed=false and compiling=false, and the final Play Mode test passed. No installed
copy of the user's game was replaced in those tests. Temporary test settings were restored.

Before publishing native releases, test one real Android signed APK update and one Windows build-to-build
update, interruption/resume, cancellation of the OS installer, connection loss while driving, and room
rejoin from two devices. Full native-device and live website publication tests remain release checks.
