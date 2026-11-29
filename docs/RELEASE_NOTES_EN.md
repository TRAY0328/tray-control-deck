# TRAY Control Deck v2.1.0 — voice, air mouse, remote files, OBS, and a PC that builds itself

Your Windows 11 PC becomes a wireless stream deck for a tablet or phone on the same Wi-Fi — no account, no cloud,
no relay. **v2.1.0 adds nine surfaces and turns the PC into its own build machine.**

## Nine new surfaces

- **Voice commands** — push-to-talk or continuous listening ("start recording", "mute", "next slide") runs the tile,
  macro or page bound to the sentence. Sentences live in the profile; the microphone stays on the device.
- **Gyro air mouse + presenter laser** — tilt the phone to move the PC pointer (sensitivity, dead zone, recentre),
  and show a click-through red laser dot on the PC screen while presenting.
- **Remote file explorer + PC lock** — browse the PC's home, Desktop, Documents, Downloads and drives, open an item on
  the PC or pull it to the phone (chunked, up to 512 MB), and lock the PC in one tap. Every path is checked by
  `PathGuard`, so `..`, device namespaces and sibling prefixes are refused.
- **Deck preset marketplace** — eight official presets (gaming, streaming, video editing, coding, presenting, study,
  music, smart home); search, preview, merge or overwrite, and export your own deck as a `TRD1.` share code or QR.
- **Standby dashboard** — flip/modern clock, sensors, now playing and a pomodoro timer for the idle screen.
- **Game skill cooldowns** — cooldown rings that buzz and beep five seconds before they come back.
- **OBS control centre** — scene, stream, record, replay buffer and mute over obs-websocket 5 (OBS 28+).
- **Mergeable grid editor** — 1×1, 2×1, 1×2 and 2×2 tiles, drag to place, split to undo.
- **Power triggers** — rules on charger, battery level and screen state (open a page, start a macro).

## The PC builds itself (new in this build)

- **Source self-build** (`SelfBuildUpdater`): give Studio a source ZIP — or its own `/api/version`
  `sourceArchiveUrl` — and it streams the file to `downloads/`, unpacks it with traversal, symlink and size checks,
  detects the toolchain, runs `dotnet publish` for the engine, Studio and sensor helper, then swaps the install
  folder with `robocopy /E` (tools and documents are kept) and restarts Studio from a temporary script that waits for
  the running process to exit.
- **Missing tools install themselves**: only what is absent is fetched — `Microsoft.DotNet.SDK.10` (or SDK 9),
  `EclipseAdoptium.Temurin.17.JDK`, and for Android the command-line tools ZIP with `sdkmanager` licences accepted,
  `platform-tools`, `platforms;android-35` and `build-tools;35.0.0`. Every line streams into the Studio card; a UAC
  prompt appears once if elevation is needed.
- **APK build and delivery**: the same source runs `gradlew assembleTabletRelease/PhoneRelease`, records SHA-256 and
  offers `update.offer` to a connected device, which streams the file and verifies the hash before installing.

## Fixed in this build

- **OTA download file lock** — `BundleManager.DownloadAsync` renamed the `.part` file before closing its `FileStream`,
  so Windows refused with "The process cannot access the file because it is being used by another process". Writes
  now go through `CopyHashedAsync` and the move happens only after the handle is closed, with `MoveFileWithRetry`
  (6 tries, 120 ms) for antivirus and indexer locks. Folder staging uses the same retry. Regression tests:
  `BundleDownloadLockTests`.
- **Studio update centre** — a "PC source self-build" card (tool chips, progress, live log, build-APK toggle, swap and
  restart now) in four languages; the `.ghost` CSS class no longer drops the OTA "Restore" and update "Release page"
  buttons out of flow on top of other buttons, and the progress caption that was squeezed into an 8px bar now has a
  two-row grid. WPF `Field` labels ellipsize with a tooltip instead of overflowing.
- **Installer (NSIS)** — `ManifestSupportedOS all`, header image kept at source size, shorter welcome/finish copy on
  standard pages, no Markdown license page, no clipped `SMALLDESC`, and no `MUI_BGCOLOR`/`MUI_TEXTCOLOR` that made
  white text on a white background. `scripts/installer-lint.py` checks four languages, file references and syntax.
- **Phone app** — the in-app APK updater checks `canRequestPackageInstalls()` first and opens that settings screen when
  it is off; a `MY_PACKAGE_REPLACED` receiver reopens the app after the install (or posts a notification when Android
  10+ blocks the background start).

## Verification (honest scope)

- .NET unit tests **260/260** (223 existing + 37 new), i18n gate **2,639 keys × 4 languages**, web bundle
  `--check` (89 files), `installer-lint.py`, Studio layout check (4 languages × 2 widths, 0 overlaps), tablet UI
  regression (14 screens), and an extract test with the real source ZIP (361 files, gradlew found, 3 publish targets).
- Headless Chromium render of every v1.6.0 + v2.0.0 + v2.1.0 surface with zero JS errors.
- **Not tested on real hardware here**: voice recognition quality, gyro sensitivity, the laser overlay, a live OBS
  connection and file saving need a Windows PC and a tablet. APKs are signed with the debug key unless a release key
  secret is configured, and the Windows installers are unsigned (SmartScreen will warn).

## Assets

| File | Notes |
| --- | --- |
| `TRAY_Control_Deck_Setup.exe` / `_EN.exe` | Windows 11 x64, self-contained engine + Studio + sensor helper |
| `TRAY_Control_Deck_Tablet.apk` / `_EN.apk` | Android tablet deck, `versionCode 12` / `versionName 2.1.0` |
| `TRAY_Control_Deck_Phone.apk` / `_EN.apk` | Separate phone app, same versionCode |
| `TRAY_Control_Deck_Linux_x64.tar.gz` / `TRAY_Control_Deck_macOS_arm64.tar.gz` | Console host + browser Studio |
| `tray-deck-web-bundle-2.1.0.zip` | OTA UI bundle (89 files, `minNativeVersion 2.1.0`) |
| `TRAY_Control_Deck_Source_v2.1.0.zip` | Full source for the PC self-build card |
| `SHA256SUMS.txt` | Every file above |

iOS/iPadOS has no install file: open `/deck` on the engine in Safari and "Add to Home Screen" installs the PWA.
