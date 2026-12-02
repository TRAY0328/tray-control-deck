# TRAY Control Deck v2.1.1 — security release (five advisories)

**A private security audit by `Verba et Acta` reported five issues. All five are fixed in this build, and every fix
has a regression test. Thank you to `Verba et Acta` for the careful report and for following responsible disclosure;
we are not publishing an advisory yet.**

Native build: `versionCode 13` / `versionName 2.1.1`. Protocol v1 is unchanged and existing pairings and decks keep
working without migration.

## 1. Unauthenticated arbitrary file read through `/deck/` and `/studio/` — High

The static-file routes only checked for the literal text `..` before handing the value to `Path.Combine`, so a rooted
path (`C:\…`, `/etc/passwd`), a UNC share, a URL-encoded escape (`%2e%2e`, `%2f`, `%5c`) or a drive-relative path could
step outside the served folder — with no authentication at all.

`PathGuard.ResolveUnderRoot(root, relative)` now accepts a **relative** path only: absolute, drive-letter, UNC and
device namespaces, `..` segments and any surviving `%` escape are refused, then `Path.GetFullPath` must still sit under
the canonical root (`Path.EndsInDirectorySeparator` guaranteed, `OrdinalIgnoreCase` on Windows). Symbolic links are
resolved component by component (`PathGuard.RealPath` → `ResolveLinkTarget(true)`), so a link inside the folder that
points elsewhere is a 404 as well. Every route (`/studio/`, `/studio/{**file}`, `/deck/`, `/deck/{**file}`) goes through
it, and the 404 never echoes the requested path.

## 2. `/api/studio` had no authentication or CSRF protection (GHSA-fh2c-vcjp-wrmf) — High

Checking only that the peer was loopback left the API open to a cross-site request from a browser (CSRF) and to DNS
rebinding: either could run programs on the host PC.

- A 32-byte **studio token** is created per engine boot (`StudioGuard.NewToken`, never written to disk). When the engine
  serves `/studio/` it injects it as `<meta name="tray-studio-token">` (a meta tag, because the CSP blocks inline
  scripts) and as an `HttpOnly; SameSite=Strict` cookie; the page JS sends `X-Tray-Studio-Token` on every call, and the
  SSE stream (`EventSource`, which cannot set headers) carries `?t=`.
- Every request must pass four checks (`StudioGuard.Check`): loopback peer, `Host` header naming this machine and port
  (a rebound page arrives with its own host name), the token, and — when present — an `Origin`/`Referer` from this
  machine. Cross-site origins, rebound hosts and missing tokens get 403; a non-JSON body gets 415.

## 3. A paired device could replace the active profile with runnable programs (GHSA-8275-4jj2-3g5q) — High

`profile.edit` committed whatever profile the tablet sent, so a device could add `script.run`, `app.launch`,
`url.open`, `net.*` or `smarthome.ha` actions — plus automation that fires them — onto the PC.

`ProfileSanitizer` keeps the host-execution actions the PC already approved (matched by type plus a canonical
fingerprint of their arguments) and switches off anything new or altered: `enabled=false`, `requiresReview=true`.
Rules the device sends that do not match an approved rule become disabled, `needsReview`, and lose `allowHighRisk`;
program steps inlined in macros are removed. The reply carries a `review[]` list, which the tablet shows
(`deck.edit.reviewed`), and pressing such a button on the tablet is refused with `ActionDisabled`.

## 4. Imported decks, backups and presets kept runnable actions and rules enabled (GHSA-h4w9-3j3q-g597) — High

Profile packages (`.traydeck`), deck backups, community presets and the market/share-code path carried host-execution
actions and automation that arrived switched on.

All four paths now run the same sanitiser: **every** host-execution action in an imported deck arrives off
(`requiresReview`), every automatic rule arrives `enabled=false` + `needsReview=true`, and inline program steps in
macros are dropped. Nothing runs automatically until the user reviews it in Studio.

## 5. `smarthome.ha` sent the stored Home Assistant token to any URL in the profile (GHSA-g4vg-5m3q-jh2x) — Moderate

The action sent `Authorization: Bearer <stored token>` to the `baseUrl` written in the profile — which a profile author
could point at their own server.

A stored token is now usable only when the action's URL matches the `ha.url` configured in Studio exactly on scheme,
host, port and path prefix (`NetworkActions.SameServer`), and the request always goes to the configured address. The
token setting key must be `ha.token`. The client does not follow redirects (`AllowAutoRedirect=false`), so a 3xx cannot
carry the header anywhere else.

## Regression tests

`windows/tests/TrayDeck.Tests/DeckV211SecurityTests.cs` (16 tests) reproduces each attack and proves the refusal:
twelve path-escape shapes plus a symlink escape over real HTTPS; token/Origin/Host/Referer/Content-Type enforcement and
the cookie path on `/api/studio`; a device edit that injects a program, alters an approved one and adds automation
(all off, the approved one untouched, the injected button refused with zero platform calls); `.traydeck`, backup and
preset imports arriving inert; and Home Assistant with a foreign server (zero bytes), the configured server (token
arrives), a non-token setting key, and a 302 that is not followed.

Full `dotnet test` suite: **276/276 passing** (260 existing + 16 security). `scripts/i18n-check.py`,
`scripts/v18-render-check.py` and the Studio UI/Playwright checks still pass.

## Packaging

| File | What it is |
| --- | --- |
| `TRAY_Control_Deck_Setup.exe` | Windows installer (engine, Studio, sensor helper) |
| `TRAY_Control_Deck.apk` | Tablet/phone player, `versionCode 13` |
| `tray-deck-web-bundle-2.1.1.zip` | OTA UI bundle (89 files, `minNativeVersion 2.1.1`) |
| `SHA256SUMS.txt` | Hashes of every file above |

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

## v2.2.0 — Remote access (P2P + account-free tunnel + end-to-end encryption)

Control the PC you left running at home from anywhere, with no central server of ours.

- **E2EE**: X25519 (or P-256) → HKDF-SHA256 → AES-256-GCM, per-direction keys and counters, 128-frame replay window.
  Handshake proofs are keyed by the pairing secret, so a relay cannot swap keys or force a downgrade. Both screens
  show an 8-digit confirmation code and a 26-character fingerprint.
- **Tunnel**: the engine runs `cloudflared tunnel --url … --no-tls-verify --no-autoupdate` as a child process, reads
  the public address, probes readiness, restarts with backoff, and kills the child on exit. Missing binary is reported
  honestly with a download address.
- **P2P**: public STUN + a one-use QR invite, UDP hole punching, a small reliable layer, E2EE on top.
- **UI**: a remote card in Studio (mode badge, tunnel address/QR, P2P invite QR, NAT verdict, fingerprints and
  per-session link badges) and a 🔒 badge + confirmation sheet on the deck, in ko/en/ja/zh-CN.
- Remote sessions default to the saving profile (5 fps / 45 % / 640 px mini-view).

Verified in this environment: 315/315 .NET tests (Roslyn csc + xUnit runner; `dotnet test` cannot restore here),
18/18 C#↔JS E2EE interop checks, Playwright Studio + web-deck run with 0 JS errors. Not verified here: a real Windows
`cloudflared.exe`, real Android devices, symmetric-NAT traversal, and the Kotlin E2EE client (no JDK/Android SDK).
