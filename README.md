# TRAY Control Deck

[![License: MIT](https://img.shields.io/badge/license-MIT-3CCB7F.svg)](LICENSE)
[![Version](https://img.shields.io/badge/version-1.2.0-5B8CFF.svg)](CHANGELOG.md)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2B%20%7C%20Android%2010%2B-3FD6E0.svg)](DEVICE_COMPATIBILITY.md)
[![Protocol](https://img.shields.io/badge/protocol-v1-B26BFF.svg)](docs/protocol.md)
[![Languages](https://img.shields.io/badge/UI-%ED%95%9C%EA%B5%AD%EC%96%B4%20%7C%20English-3CCB7F.svg)](docs/I18N.md)
[![Device tests](https://img.shields.io/badge/real--device%20tests-not%20run-orange.svg)](docs/KNOWN_LIMITATIONS.md)

**Turn an Android tablet — or a phone — into a live stream deck for your Windows PC.**
No cloud account, no outside server, no internet: the PC and the tablet find each other on the same LAN and speak
TLS directly. Buttons run real actions, sensors stream real numbers, and the whole deck is themed with an open,
shareable theme format that the desktop app can download from the project website and apply in one click.

[한국어 사용 설명서](docs/README_KO.md) · [English user manual](docs/README_EN.md) · [Theme store](https://tray-control-deck.pages.dev/themes) · [Website](https://tray-control-deck.pages.dev) · [Changelog](CHANGELOG.md)

---

## Table of contents

- [What you get](#what-you-get)
- [What is new in v1.2.0](#what-is-new-in-v120)
- [Themes: format, packs and the online theme hub](#themes-format-packs-and-the-online-theme-hub)
- [Languages](#languages)
- [Screenshots (preview renders, not device captures)](#screenshots-preview-renders-not-device-captures)
- [Quick start (5 minutes)](#quick-start-5-minutes)
- [Architecture](#architecture)
- [Protocol in one page](#protocol-in-one-page)
- [Security model](#security-model)
- [Repository layout](#repository-layout)
- [Build and test](#build-and-test)
- [Verification status](#verification-status)
- [Documentation map](#documentation-map)
- [Roadmap](#roadmap)
- [Contributing](#contributing)
- [License](#license)

## What you get

| Piece | File | Role |
|---|---|---|
| **Engine** | `TrayControlDeck.Engine.exe` (tray, single instance) | Runs actions, collects sensors, serves the tablet over TLS/WSS, stores everything in SQLite |
| **Studio** | `TrayControlDeck.Studio.exe` | Pages, tiles, sensors, macros, automation, themes — an HTML UI in WebView2 (classic WPF screens as a fallback) |
| **Player (tablet)** | `TRAY_Control_Deck.apk` (`com.tray.controldeck`) | Landscape deck, ambient screen, media playback — local HTML UI in a WebView |
| **Player (phone)** | `TRAY_Deck_Phone.apk` (`com.tray.controldeck.phone`) | The same app built for portrait phones (scrollable flow grid, installs next to the tablet app) |

The tablet only ever sends **a tile id and a gesture**. There is no LAN endpoint that executes shell strings, a tap
made while offline is never queued, and nothing re-runs by itself after a reconnect.

## What is new in v1.2.0

- **Theme engine (format v2).** Themes are plain JSON: colour tokens, motion, an animated canvas background
  (`aurora`, `stars`, `warp`, `matrix`, `sakura`, `nebula`, `topo`, … 24 effects), tile surfaces
  (solid/glass/gradient/outline/neon/holo/metal/paper/comic), touch effects, overlays and idle animations.
  Unknown fields survive a round trip, so forks can extend the format.
- **36 built-in themes**, shipped as individual files in [`themes/builtin/`](themes/builtin) and embedded into the
  engine at build time — add a JSON file, no C# change needed.
- **Online theme hub inside the EXE.** The Themes screen in Studio lists the website store, previews every theme
  with the real `themefx` canvas runtime and sample tiles, filters/searches the list, and applies a theme to the
  current page in one click. Already-installed themes carry an **Installed** badge. → [docs/THEME_HUB.md](docs/THEME_HUB.md)
- **`.traytheme` packs.** A ZIP with `pack.json` + one or more `themes/*.json` + content-addressed assets and an
  optional preview/licence. Import verifies every hash and refuses anything executable; export creates the same
  format, so a theme can travel between PCs or be published on the site.
- **Korean ↔ English UI everywhere.** Studio HTML UI (833 strings), Android player UI (109), Android native
  resources (83), engine/tray/validator (114). The language follows the OS, switches instantly in place, and is
  remembered (`ui.lang` in the engine, `lang` on the device). → [docs/I18N.md](docs/I18N.md)
- **Phone build.** One code base, two flavours: tablet (landscape, fixed 5×3 grid) and phone (portrait,
  scrollable flow grid), same signing key, different applicationId so both can be installed at once.

## Themes: format, packs and the online theme hub

### Theme format v2

```jsonc
{
  "themeId": "aurora",              // [A-Za-z0-9._-]{1,64}, unique
  "name": "AURORA",
  "tokens": { "background": "#050B14", "surface": "#0B1626", "accent": "#3BE0C8", "text": "#EAF6FF",
              "radius": 20, "glow": true, "fontScale": 1.0, "font": "system" },
  "motion": { "pageTransition": "spring", "durationMs": 240, "press": "ripple", "idle": "breathe", "stagger": true },
  "fx":     { "background": "aurora", "intensity": 0.6, "speed": 1.0, "overlay": "none", "interactive": true },
  "tile":   { "surface": "glass", "shape": "rounded", "border": 1, "iconStyle": "tint", "blur": 14 }
}
```

- Schema: [`themes/schema/theme.schema.json`](themes/schema/theme.schema.json) · authoring guide: [`themes/README.md`](themes/README.md).
- The runtime that draws all of it is one file — [`themes/runtime/themefx.js`](themes/runtime/themefx.js) — shared by
  the Android player and the Studio. `scripts/sync-theme-runtime.py` copies it (and bundles
  `themes/builtin/*.json` into `builtin-themes.js`) into both apps; `--check` proves the copies are in sync.
- Every field has a safe default, so a v1 theme (or a partial community theme) still renders.

### `.traytheme` packs

```
pack.json                  {"format":"traytheme","formatVersion":1,"name":"…","author":"…","license":"CC-BY-4.0"}
themes/<themeId>.json      one or more complete ThemeDefs (max 64)
assets/<sha256>.<ext>      images / GIF / video used by fx.assetHash (hash verified on import)
preview.png                optional card image
LICENSE, README.md         optional text
```

Import (`theme.importPack`) rejects path traversal, symlinks, zip bombs, oversized entries, unknown files and hash
mismatches **before** anything is stored, and never modifies a profile by itself.

### Online theme hub (Studio → website)

```
Studio (Themes screen) ──IPC──▶ Engine (ThemeHub) ──HTTPS──▶ https://tray-control-deck.pages.dev/api/themes
        ▲                            │                                   │
        └── theme objects ───────────┘                          built-in + community themes
```

- The **engine**, not the page, does the network work: the Studio WebView keeps `connect-src 'none'` and cannot
  reach the internet at all.
- `theme.online.list` → cached list (10-minute TTL, plus an on-disk copy used when offline), normalised entries with
  `id`, `name`, `author`, `source` (`official`/`community`), `tags`, `effect`, `downloadUrl`, `jsonUrl`, `sha256` and
  the full theme object when the hub sends one.
- `theme.online.install` → downloads the `.traytheme` pack (or a ThemeDef JSON) into a temp file, verifies the hash,
  imports it through the same validated path as a local pack, and returns the theme objects.
- The Studio adds what comes back to the **draft** (undoable), points the current page at the theme and applies —
  the usual revision + ACK path, so the tablet follows immediately.
- **Fast by design:** one fetch per 10 minutes, manual *Refresh*, plain in-memory filtering for the search box and
  the source/effect filters, animated previews only for cards actually on screen.
- Hub address: `https://tray-control-deck.pages.dev` by default; change it in the hub settings dialog or with the
  `TRAYDECK_THEME_HUB_URL` environment variable. https only (plain http is accepted for a localhost hub while
  developing the website).

Full contract, normalisation rules and troubleshooting: **[docs/THEME_HUB.md](docs/THEME_HUB.md)**.

## Languages

| Surface | Korean | English | How it switches |
|---|---|---|---|
| Studio HTML UI | ✓ | ✓ | Top-right `EN` / `한국어`, saved to `ui.lang` |
| Engine tray, dialogs, validator | ✓ | ✓ | Follows `ui.lang` (and the OS on first run) |
| Android player UI | ✓ | ✓ | Settings → Language (`system` / 한국어 / English) |
| Android native (link state, errors, QR) | ✓ | ✓ | Same choice as the player |

The Korean source string is the translation key, so a missing entry stays readable instead of turning into an id.
`python3 scripts/verify-i18n.py` proves every key used has English text, no entry is orphaned, placeholders match,
the JS parses, imports resolve and the Android resources agree. → [docs/I18N.md](docs/I18N.md)

## Screenshots (preview renders, not device captures)

These images come from Chromium rendering the real HTML UI with mock data in the build container. They are **not**
real-device captures, and the apps themselves only ever show data that the engine actually produced.

| Studio — home | Studio — editor | Studio — themes |
|---|---|---|
| ![Studio home](evidence/studio-preview/01-home.png) | ![Studio editor](evidence/studio-preview/03-editor-tile.png) | ![Studio themes](evidence/studio-preview/09-themes.png) |
| **Player — tablet deck** | **Player — media** | **Player — pairing** |
| ![Deck](evidence/ui-preview/deck-main-tablet.png) | ![Media](evidence/ui-preview/deck-media-tablet.png) | ![Pairing](evidence/ui-preview/pair-phone.png) |

More: [Studio scenes](evidence/studio-preview/) · [player scenes](evidence/ui-preview/) · [theme lab](evidence/theme-lab/).

## Quick start (5 minutes)

1. Put the PC and the tablet on the **same Wi-Fi/LAN** and set the Windows network profile to **Private**.
2. Install `TRAY_Control_Deck_Setup.exe` on the PC (SmartScreen may warn: check the hash, then *More info → Run*).
3. Install `TRAY_Control_Deck.apk` on the tablet (allow unknown sources for the file manager only).
4. Studio → **Connect · devices** → **Create QR code** → scan it in the app → **Yes** on the PC approval dialog.
5. Edit pages and tiles in Studio, press **Apply to tablet** (Ctrl+S), then swipe between pages on the device.

Full walkthrough (install, pairing without a camera, editing, video, autostart, Wake-on-LAN, troubleshooting):
**[English manual](docs/README_EN.md)** · **[한국어 설명서](docs/README_KO.md)**.

## Architecture

```
Windows logon session (normal privileges)                     Android tablet / phone
┌───────────────────────────────┐   named pipe (SID ACL)  ┌──────────────────────────────┐
│ TrayControlDeck.Studio        │◀───────────────────────▶│ TRAY_Control_Deck.apk        │
│  WPF + WebView2 (HTML UI)     │   JSON-lines IPC        │  WebView (local HTML UI)     │
│  Themes · online theme hub    │                         │  DeckClient (Kotlin/OkHttp)  │
└───────────────────────────────┘                         │  Keystore · atomic cache     │
┌───────────────────────────────┐                         └──────────────┬───────────────┘
│ TrayControlDeck.Engine (tray) │                                        │
│  Kestrel HTTPS/WSS :43728     │◀════ TLS 1.2/1.3, SPKI pin ════════════┘
│  SQLite · sha256 assets       │
│  ThemeHub (website /api)      │──HTTPS──▶ tray-control-deck.pages.dev
└──────────────┬────────────────┘
               │ user-SID-only pipe (read-only)
┌──────────────▼────────────────┐
│ SensorHelper (admin, opt-in)  │  LibreHardwareMonitor snapshot
└───────────────────────────────┘
```

| Project | TFM | Role |
|---|---|---|
| `TrayDeck.Core` | net10.0 (cross-platform) | Protocol, models, validation, SQLite, pairing/auth/TLS identity, Kestrel server, command ledger, actions, macros, rules, sensor hub, backups, mDNS, IPC, `EngineHost`, `ThemePackage`, `ThemeHub` |
| `TrayDeck.Platform.Windows` | net10.0-windows10.0.19041 | `IPlatform`: SendInput, Core Audio/WASAPI, GSMTC, DDC/CI + WMI, power, shell, app catalog, DPAPI, PDH/NVML/LHM/PresentMon sensors, DNS-SD |
| `TrayDeck.Engine` | WinExe | Single instance, tray, pairing approvals, Windows-only IPC |
| `TrayDeck.Studio` | WPF + WebView2 | 13 screens, undo/redo, autosave, apply, theme hub; classic WPF fallback (`--classic`) |
| `TrayDeck.SensorHelper` | WinExe (admin) | Read-only sensor snapshot over a user-SID pipe (accepts no commands) |
| `TrayDeck.DevHost` | net10.0 | **Test only** headless host (Linux `/proc` sensors); never shipped |

Data flow: edit → `profile.saveDraft` (800 ms debounce) → `profile.apply` → validation → revision commit in one SQLite
transaction → manifest broadcast → the tablet verifies SHA-256, fetches missing assets, swaps atomically → `profile.ack`.
A tap is `action.invoke{tileId, gesture, requestId}` → ledger UNIQUE check → `action.accepted` → real OS call →
`action.result`. Details: [docs/architecture.md](docs/architecture.md).

## Protocol in one page

- TLS 1.2/1.3 with a self-signed ECDSA P-256 certificate; **trust = the QR code's `spkiSha256`**. TCP 43728, private /
  link-local / loopback origins only.
- WebSocket `/v1/ws`, UTF-8 JSON envelopes, 64 KiB cap, nesting 16, no non-finite numbers, 60 messages/second.
- `hello` → `auth.challenge` → `auth.proof` → `auth.ok{sessionId, httpToken(1 h, memory only)}` →
  `profile.manifest`, `telemetry.catalog`, `app.state`.
- `(deviceId, requestId)` is UNIQUE in the ledger: a retry returns the original result (`duplicate:true`), a different
  payload is `REQUEST_CONFLICT`, and anything unfinished when the engine restarts becomes `UNKNOWN_OUTCOME` and is
  never re-run.
- Schemas: [`protocol/*.schema.json`](protocol/), shared fixtures: [`protocol/fixtures/`](protocol/fixtures/) — the
  .NET and Kotlin test suites parse the same files.

Full message list and error codes: [docs/protocol.md](docs/protocol.md).

## Security model

- **No outside exposure.** No port forwarding, no UPnP; Kestrel accepts only private/link-local/loopback origins.
- **Pinned identity.** A server whose SPKI SHA-256 differs from the QR is rejected during the TLS handshake, so a
  spoofed mDNS answer alone cannot get a connection.
- **Credential protection.** Windows DPAPI (CurrentUser + entropy) for TLS/HMAC keys, Android Keystore AES-GCM for
  device tokens; the server stores only an HMAC-SHA256 hash of each device token; `httpToken` never touches disk.
- **Least privilege.** The engine runs `asInvoker`, never bypasses UAC/UIPI or the lock screen, and refuses input on
  the secure desktop. Admin sensors live in a separate read-only process.
- **Nothing re-runs.** Offline commands are never stored, reconnects do not replay, risky actions need confirmation.
- **Hostile files are refused.** For profiles *and* theme packs: zip-slip, absolute paths, symlinks, zip bombs, unknown
  entries, size/count limits, checksum mismatches. Imported scripts, power actions and rules start disabled.
- **The theme hub never weakens this.** https only, bounded redirects and sizes, and every download goes through the
  same pack importer (plus an optional hub-provided SHA-256).

Threat model and residual risk: [docs/threat-model.md](docs/threat-model.md) · reporting: [SECURITY.md](SECURITY.md).

## Repository layout

```
windows/    TrayControlDeck.sln — Core · Platform.Windows · Engine · Studio · SensorHelper · DevHost(test) · tests
android/    Gradle 8.14.3, AGP 8.13.0, Kotlin 2.2.20, minSdk 29 / target 36 (tablet + phone flavours)
themes/     builtin/*.json (36) · runtime/themefx.js+css · schema/theme.schema.json · lab/ · tools/
protocol/   JSON Schema + shared fixtures
installer/  setup.nsi (NSIS 3)
scripts/    build-all.sh · interop-test.sh · verify-i18n.py · sync-theme-runtime.py · hub-render-check.mjs · *.ps1
evidence/   TEST_REPORT.md · capability-report.json · device-matrix.md · logs/ · preview captures
docs/       user manuals (EN/KO) · architecture · protocol · threat model · known limitations · i18n · theme hub
third_party/presentmon/   PresentMon 2.4.1 (MIT) + provenance
```

## Build and test

**Requirements** — .NET SDK 10.0.x, JDK 17+, Android SDK (platform 36, build-tools 36.0.0), NSIS 3 (`makensis`),
Node.js 20+ only for the optional UI/i18n checks. `EnableWindowsTargeting` is on, so the Windows apps can be built
from Linux as well.

```bash
# Full release build (Linux/macOS) → dotnet test → win-x64 publish → NSIS → Android test/lint/APK → SHA256SUMS
scripts/build-all.sh

# Static verification without any toolchain (Python only)
python3 scripts/verify-i18n.py
python3 scripts/sync-theme-runtime.py --check
```

```powershell
# Windows
.\scripts\test-all.ps1
.\scripts\build-windows.ps1 -Configuration Release -Runtime win-x64
.\scripts\build-android.ps1
.\scripts\package.ps1
.\scripts\verify-release.ps1
```

```bash
# Optional UI checks (Node 20+)
node scripts/i18n-smoke.mjs          # both i18n runtimes, dictionaries, placeholders
node scripts/hub-render-check.mjs    # renders the Themes screen headlessly: hub cards, search, filters, badges
```

Android release signing needs `signing/keystore.properties` and `signing/tray-release.jks` (never committed).
**Losing that key means you can no longer update the installed app** — back it up, and never sign a new build with a
different key over an existing install.

Conventions, protocol-change rules and the PR checklist: [CONTRIBUTING.md](CONTRIBUTING.md).

## Verification status

| Check | Result | Evidence |
|---|---|---|
| .NET xUnit (Core, server, E2E) | 63/63 recorded for 1.2.0 in the test report (not re-run here; no 1.2.0 log in `evidence/logs`) | [`evidence/TEST_REPORT.md`](evidence/TEST_REPORT.md) |
| Android JVM tests / lint (release) | 11/11 and lint 0 recorded for 1.2.0 (not re-run here) | [`evidence/TEST_REPORT.md`](evidence/TEST_REPORT.md) |
| Android ↔ .NET interop | `INTEROP OK` recorded for 1.2.0 / logged for 1.1.0 | [`evidence/logs/interop-android-vs-dotnet.txt`](evidence/logs/interop-android-vs-dotnet.txt) |
| i18n static verification (ko/en) | 0 failures — Studio 833, Android 109, native 83, engine 114 | [`scripts/verify-i18n.py`](scripts/verify-i18n.py) |
| Theme runtime copies and built-in bundle | in sync (`--check` exits 0) | [`scripts/sync-theme-runtime.py`](scripts/sync-theme-runtime.py) |
| Themes screen headless render (hub, search, filters, installed badge) | all checks passed | [`scripts/hub-render-check.mjs`](scripts/hub-render-check.mjs) |
| New static/render checks for this change set | 0 failures — see the log file | [`evidence/logs/v1.2.0-static-and-render-checks.txt`](evidence/logs/v1.2.0-static-and-render-checks.txt) |
| **Real device tests (Windows PC + tablet + phone)** | **not run (BLOCKED)** | [`evidence/TEST_REPORT.md`](evidence/TEST_REPORT.md) |

> **Honestly:** the v1.2.0 sources add the theme engine, the online hub and full Korean/English UI. **This change set was
> verified with the static checks and headless renders above; no v1.2.0 installer or APK was built here and no
> real-device run has happened yet.** The 63/63 and 11/11 figures are what
> [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md) records for the upstream 1.2.0 tree — they were not re-run in
> this environment and the corresponding logs are not in `evidence/logs`, so treat them as that author's record. Windows-only APIs (SendInput, Core Audio, GSMTC, PDH,
> NVML, DDC/CI, power, tray, WPF) and Android device behaviour were only exercised by compilation and Chromium
> previews, and performance numbers (RTT, FPS, CPU, RAM) were not measured. The detailed list is in
> [docs/KNOWN_LIMITATIONS.md](docs/KNOWN_LIMITATIONS.md); nothing here is marked "done" before it is verified.

## Documentation map

| Document | Contents |
|---|---|
| [docs/README_EN.md](docs/README_EN.md) | Full English user manual (install → pairing → editing → video → WOL → troubleshooting) |
| [docs/README_KO.md](docs/README_KO.md) | 한국어 전체 사용 설명서 |
| [docs/THEME_HUB.md](docs/THEME_HUB.md) | Online theme hub: API contract, engine flow, settings, cache, previews, failure handling |
| [themes/README.md](themes/README.md) | Theme format v2 authoring guide and effect catalogue |
| [docs/architecture.md](docs/architecture.md) | Modules, data flow, HTML UI boundaries |
| [docs/protocol.md](docs/protocol.md) | Envelopes, connection order, HTTPS paths, messages, reliability |
| [docs/threat-model.md](docs/threat-model.md) | Threat → defence → test mapping |
| [docs/KNOWN_LIMITATIONS.md](docs/KNOWN_LIMITATIONS.md) | What is unverified, conditional or intentionally absent |
| [docs/I18N.md](docs/I18N.md) | Korean/English structure, adding strings, verification |
| [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md) | T001–T095 verdicts and the device checklist |
| [CHANGELOG.md](CHANGELOG.md) | Version history and ADRs |
| [DEVICE_COMPATIBILITY.md](DEVICE_COMPATIBILITY.md) | Per-device verification state |
| [SECURITY.md](SECURITY.md) | Security policy and private reporting |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Development environment, conventions, PR checklist |
| [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) | Contributor Covenant |
| [LICENSES/THIRD_PARTY_NOTICES.md](LICENSES/THIRD_PARTY_NOTICES.md) | Third-party components |

## Roadmap

Dates are not fixed, and nothing below is marked finished before it is verified.

- **Real-device verification first:** run the T001–T095 checklist on Windows 11 + a Galaxy Tab S6 Lite and a phone,
  check WebView2 behaviour, compare sensor values with the OS, exercise codecs/WOL/24-hour stability, measure
  RTT/FPS/CPU/RAM.
- **Release v1.2.0 properly:** build the installer and both APKs, record checksums, publish them as GitHub Releases
  with `SHA256SUMS.txt`, and replace preview captures with real device screenshots.
- **Theme hub growth:** community upload moderation, download counters on the site, one-click "share this theme"
  from Studio, `.traytheme` import directly from a URL.
- **Later (only after verification):** Wi-Fi Direct, Wi-Fi signal strength sensor, image cropping and video
  thumbnails.
- **Never:** an outside server or account, a LAN API that runs arbitrary shell strings, UAC/lock-screen bypass, or
  calling an unverified feature "complete".

## Contributing

Issues and pull requests are welcome. For a bug report please include the **build SHA-256**, Windows/Android version,
device model, reproduction steps and the log (`%LOCALAPPDATA%\TRAY\ControlDeck\logs\engine.log`). For security
problems use the private channel in [SECURITY.md](SECURITY.md) instead of a public issue.

## License

**MIT License** — Copyright (c) 2026 TRAY. Full text in [LICENSE](LICENSE).
Third-party components keep their own licences: [LICENSES/THIRD_PARTY_NOTICES.md](LICENSES/THIRD_PARTY_NOTICES.md).

TRAY Control Deck is a personal project and is not affiliated with Windows, Android, LibreHardwareMonitor or
PresentMon.
