# Known limitations and unverified items (v1.2.0)

This list exists so nothing is hidden or exaggerated. "Implemented" and "verified on hardware" are different things.

## 1. Limits of the verification environment (most important)

- This build was **developed in a Linux cloud container**. It has **never been run on a real Windows 11 PC, a Galaxy
  Tab S6 Lite or a real router**.
  - Windows-only code (SendInput, Core Audio, GSMTC, PDH, NVML, LHM, DDC/CI, power, tray, WPF Studio, NSIS installer)
    was verified by **compilation only**; its behaviour needs a device run.
  - Android could not use an emulator (no KVM). **APK build, signing, lint (0 errors), JVM unit tests and interop
    against the real .NET engine** passed, but rendering, touch, camera QR, video playback and NSD need a device.
  - Trying the Windows binaries under Wine failed (wineboot segfault) → **BLOCKED**.
- Performance numbers (RTT 20 ms, 60 FPS, engine CPU 2% / RAM 250 MiB, 24 hours) were **not measured**. A loopback
  RTT of ~2.5 ms is not LAN performance.
- For v1.2.0 specifically: the theme engine, the online theme hub and the Korean/English UI were verified by static
  checks (`scripts/verify-i18n.py`, `scripts/sync-theme-runtime.py --check`, `scripts/i18n-smoke.mjs`, ES module
  syntax) and a headless render of the Themes screen (`scripts/hub-render-check.mjs`). **No v1.2.0 installer or APK
  was produced here, `dotnet test` could not run (no working package restore in the container), and no device run has
  happened.** The .NET/Android evidence in `evidence/` is from the 1.1.0 tree.

## 2. Conditional features (hardware / OS / permission)

| Feature | State | Reason / alternative |
|---|---|---|
| CPU package temperature/power/voltage, board fan/voltage | conditional | needs admin. Studio → Sensors → *Sensor helper* (one UAC). LibreHardwareMonitor 0.9.5+ may need a separate PawnIO driver for CPU sensors (never installed automatically). Without it the tile shows "permission needed". |
| Game FPS / frame time (PresentMon) | conditional | Windows ETW may need admin or the *Performance Log Users* group. The engine runs unprivileged, so failure shows "permission needed". Measures the foreground process. |
| NVIDIA GPU detail (NVML) | conditional | needs the NVIDIA driver. Some fields (fan, throttle reason) may be unsupported on GeForce and show per-field "unsupported". GPU hot spot comes via LHM, not NVML. |
| External monitor brightness | conditional | needs a DDC/CI capable monitor with DDC/CI enabled in its OSD. Laptop panels use WMI. Monitor-off affects all monitors (no per-monitor power). |
| SMART / disk health | partial | only what LHM exposes; HDDs behind a USB bridge may not be readable. |
| Wi-Fi signal strength | not implemented | not in the sensor catalogue (a future WLAN API item). |
| Wake-on-LAN | conditional | depends on BIOS/NIC/Fast Startup/ErP; S3/S4/S5 all need device verification. Wi-Fi WOL (WoWLAN) needs separate support. WOL across the internet is out of scope. |
| Wi-Fi Direct | **not offered** | the spec says "expose only when real compatibility is proven"; it cannot be verified, so only same-LAN connections are supported (T094: BLOCKED). |
| Audio output device switching | workaround | no public API, so it opens the Windows sound settings. |
| Detailed media control (seek/rate) | conditional | only apps that expose it through GSMTC; otherwise "unsupported" is returned. |
| YouTube / Spotify | limited | opens the official web/app; playback control only through GSMTC. No login or subscription-limit circumvention, and opening a URL is never reported as "playback started". |
| Full-screen / rate / monitor choice for PC video | conditional | supported through VLC arguments when VLC is installed; the default player is only opened. |
| Music visualiser | conditional | needs consent in Studio settings; DRM-protected output may not be analysable; silence draws nothing. |
| Simultaneous video decoding (tablet) | limited | 2 at a time; more tiles show a still frame. HEVC/AV1 depends on the device decoder and shows an error when unsupported. |

## 3. Design substitutions (ADR summary, details in CHANGELOG.md)

- **Room → atomic file cache** — the tablet cache verifies the hash, writes a temp file and renames atomically
  (previous revision kept). Same guarantees, less build complexity.
- **Android multi-module → one module with packages** (`protocol`, `net`, `data`, `ui`).
- **Inno Setup → NSIS 3** (buildable on Linux, equivalent features).
- **Kotlin/Gradle toolchain pinned** — AGP 8.13 / Kotlin 2.2.20 / Compose BOM 2025.10; AGP 9 is deferred as too risky.
- **Rules and macros live inside the profile revision** (instead of separate tables) → atomic apply and consistent
  export.
- **Themes are data, not code** — `themes/builtin/*.json` + one renderer (`themes/runtime/themefx.js`); community themes
  arrive as `.traytheme` packs whose content is validated. Consequence: a theme can't add behaviour, only looks.

## 4. Studio editor limitations

- Multi-select is for delete/copy; dragging moves one tile at a time.
- No image crop editor (fill / fit / icon modes). No automatic video thumbnails (poster image is set by hand).
- Portrait mode shows the same grid rotated; there is no separate portrait layout editor (the phone build uses a flow
  grid instead).
- 100 pages / 2,000 tiles: validation, serialisation and deserialisation are covered by automated tests (hundreds of
  ms); Studio and tablet UI performance at that size is unmeasured.

## 5. Security and distribution

- **No code signing** — the Windows installer is unsigned, so SmartScreen may warn. Check `SHA256SUMS.txt`. (No paid
  certificate was purchased.)
- **The APK is signed with a developer release key** (not a debug key). The key file and password are not in the
  repository, and the same key must be kept for updates.
- After pairing, authentication is TLS public-key pinning plus a device token (the server stores only its HMAC hash).
  Mutual TLS (client certificates) is not used.
- At most 4 concurrent sessions (one per device); the supported setup is one PC + one tablet/phone.
- The theme hub is a plain HTTPS download from the project website; it never receives device identity, and the engine
  refuses anything that is not https (a loopback dev hub excepted), oversized, or failing validation.

## 6. v1.1.0 HTML UI notes

- The Android player UI is HTML in a WebView. Video tiles and background video now play through the device's Android
  System WebView `<video>`, so codecs follow the WebView version (H.264/AAC MP4 recommended). Media3/Coil were removed.
- The Windows Studio UI is HTML in WebView2. Most Windows 10/11 machines have the runtime; when it is missing Studio
  falls back to the classic WPF screens, and `TrayControlDeck.Studio.exe --classic` forces them.
- Both HTML UIs were checked in Chromium (Playwright) in the Linux container with **mock data** — layout and zero JS
  errors (`evidence/ui-preview`, `evidence/studio-preview`). Real WebView/WebView2 behaviour with real engine data
  needs a device.
- Reordering pages in Studio uses HTML5 drag and drop; on a touch-screen PC use the ▲▼ buttons.

## 7. Licence and distribution

- **MIT License** — Copyright (c) 2026 TRAY. [LICENSE](../LICENSE) · third-party notices
  [LICENSES/THIRD_PARTY_NOTICES.md](../LICENSES/THIRD_PARTY_NOTICES.md).
- Public repository: <https://github.com/traydev0328/tray-control-deck> · website and theme store:
  <https://tray-control-deck.pages.dev> (`/themes`).
- Items marked unverified stay in this list until a device test proves them; when it does, the entry is updated with
  the device, OS, build SHA-256 and a screenshot.
