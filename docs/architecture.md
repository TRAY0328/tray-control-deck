# Architecture

```
Windows logon session (normal privileges)                        Android tablet / phone
┌──────────────────────────────┐  named pipe (current-user SID ACL)  ┌──────────────────────────────┐
│ TrayControlDeck.Studio       │ ──────────────────────────────────▶ │ TrayControlDeck.Engine        │
│  (HTML UI in WebView2)       │ ◀──── JSON-lines event push ─────── │  (WinForms tray + Core)       │
│  · editor · themes · hub     │                                     │  Kestrel HTTPS/WSS :43728     │
└──────────────────────────────┘                                     │  SQLite · sha256 assets       │
                                                                     │  ThemeHub → website /api      │
  (optional) TrayControlDeck.SensorHelper (admin, read-only) ──────▶ │  LHM sensor pipe              │
                                                                     └───────────────┬───────────────┘
                                                                                     │ TLS 1.2/1.3, SPKI pin
                                                                     ┌───────────────▼───────────────┐
                                                                     │ TRAY_Control_Deck.apk         │
                                                                     │  WebView HTML UI, OkHttp      │
                                                                     └───────────────────────────────┘
```

## Modules (`windows/src`)

| Project | TFM | Role |
|---|---|---|
| `TrayDeck.Core` | net10.0 (cross-platform) | Protocol, models, validation, SQLite stores, pairing/auth/TLS identity, Kestrel server (WSS + HTTPS), command ledger, action dispatcher, macro engine, rules and alerts, sensor hub and history, backups/`.traydeck`, `.traytheme` packs (`ThemePackage`), online theme hub client (`ThemeHub`), mDNS, IPC, `EngineHost` |
| `TrayDeck.Platform.Windows` | net10.0-windows10.0.19041 | `IPlatform`: SendInput, Core Audio (NAudio), WASAPI spectrum, GSMTC, DDC/CI + WMI, power, shell, app catalog, DPAPI, PDH/network/process/NVML/LHM/PresentMon sensors, DNS-SD |
| `TrayDeck.Engine` | WinExe | Single instance, WER restart registration, tray, pairing approvals, Windows-only IPC methods (autostart, firewall, helper) |
| `TrayDeck.Studio` | WPF host + WebView2 HTML UI (`ui/`), classic WPF screens when WebView2 is missing | 13 screens (home, editor, library, sensors, media, macros, automation, themes + online hub, ambient, connect, data, logs, settings), undo/redo, autosave, apply |
| `TrayDeck.SensorHelper` | WinExe (admin) | Read-only LHM snapshot over a user-SID pipe (accepts no commands) |
| `TrayDeck.DevHost` | net10.0 | **Test only** headless host (Linux `/proc` sensors, every OS action `CAPABILITY_UNSUPPORTED`). Never shipped |

## Android (`android/app`, package `com.tray.controldeck`)

- `protocol/` — models, envelopes, error text, backoff, RTT, WOL.
- `net/` — `PinnedTrustManager`, `DeckClient` (state machine, sync, commands, telemetry).
- `data/` — Keystore `SecretBox`, atomic profile cache, sha256 asset cache.
- `web/` — WebView host (`AssetServer`: local assets and sha256 media with Range support; `DeckBridge`: JS ↔ native).
- QR scanner (CameraX + ZXing).
- `assets/ui/` — the player UI (deck, pairing, ambient, settings, diagnostics) and `assets/ui/fx/` — the generated
  copies of `themes/runtime/themefx.js` + `themefx.css` + `builtin-themes.js`.
- Two flavours from one code base: `tablet` and `phone` (same signing key, different applicationId).

## HTML UI boundary (v1.1+, unchanged in 1.2.0)

- **Android**: `MainActivity` shows one WebView and loads only `https://appassets.androidplatform.net/ui/index.html`.
  Network requests are blocked by CSP (`connect-src 'none'`) plus request interception; TLS pinning, pairing and
  Keystore stay in native code. JS calls `TrayNative.call(method, json)` and receives state through
  `window.deck.emit(type, payload)`.
- **Windows Studio**: `WebStudioWindow` (WPF) hosts WebView2 at `https://studio.traydeck.local/` (the installed `ui/`
  folder). The page asks the host with `chrome.webview.postMessage({id, op, args})`; the host forwards to the engine
  IPC. Assets are served only as `https://asset.traydeck.local/{sha256}` (64-hex check, read-only, Range). Navigation,
  new windows, downloads and permission requests are all blocked.
- **Consequence for the theme hub**: the page cannot fetch the store. It asks the engine
  (`theme.online.list` / `.install`), and the engine does the HTTPS work and returns theme objects. See
  [THEME_HUB.md](THEME_HUB.md).

## Data flow

1. Studio edits → `profile.saveDraft` (800 ms debounce) → `profile.apply` → validation → revision N committed in one
   SQLite transaction → manifest broadcast.
2. Tablet compares the manifest → `GET /v1/profile/{id}/revision/{n}` (verify SHA-256) → fetch missing assets
   `GET /v1/assets/{sha}` (temp file + hash) → free space check → atomic switch → `profile.ack`.
3. Tap → `action.invoke{requestId, profileId, revision, tileId, gesture}` → ledger UNIQUE(device, requestId) →
   `action.accepted` → real OS call → `action.result`.
4. Sensors: per-provider sampling → 15-minute ring buffer + optional SQLite history → `telemetry.delta` only to
   subscribed tablets (low priority, bounded queue).
5. Theme install: `theme.online.install` → download → hash check → `ThemePackage.Import` (assets into the store) →
   the Studio adds the themes to the draft → `profile.saveDraft` + `profile.apply` → steps 1–2 above.
