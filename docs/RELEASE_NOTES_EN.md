# TRAY Control Deck v1.5.0 — release notes

A wireless stream deck and live monitor for your own PC. v1.5.0 adds in-app updates with cross-device handover,
streaming-tool and universal-protocol integrations, sound-reactive themes, real haptics, Linux/macOS hosts and an
installable iPhone/iPad web deck.

## In-app update (Windows, Android)

- The app reads the public version manifest (`GET https://tray-control-deck.pages.dev/api/version`) and shows a banner
  when a newer build exists. **Detection is automatic; the download only starts after you press the button.**
- The file is hashed while it downloads and compared with the published SHA-256. A mismatch deletes the file; the
  installer only ever sees a verified one.
- When the PC downloads an update it also fetches the matching Android APK (tablet and phone of the same edition).
  A connected device whose version is lower is offered that file over the LAN (`/v1/update/<file>`, token required) and
  installs it after the same hash check — the tablet does not need an internet path of its own.
- The tablet/phone does the same for itself when it has a network path, with the same approval-first rule.

## What's new after the update

The first launch of a new version shows an animated patch-notes overlay (staggered cards, glow, particles; disabled
under reduced motion) in Studio and on the deck, in all four languages. Settings › About (Studio) and the deck's
settings sheet can open it again at any time.

## Live integrations

- **OBS (obs-websocket v5)**: scene, stream, recording and microphone state are read from OBS and can be bound to tiles;
  actions switch scene (by name or next/previous), toggle stream/record and mute the configured microphone input.
- **Discord**: mute and deafen are read from and written to the Discord desktop client over its local RPC pipe. This
  needs a Discord application client ID (Studio › Settings); without it the existing global-hotkey actions still work.
  Nothing leaves the machine — the pipe is local.
- **Windows media (SMTC)**: now-playing status, title, artist, album, position and duration are sensors
  (`media.playing`, `media.title`, …), so a tile can show the current song; play/pause/next/previous were already actions.

## Universal protocols (Bitfocus Companion / Macro Deck style)

Five new actions reach anything that speaks a common protocol:

| action | what it does |
|---|---|
| `net.http` | GET/POST/PUT/PATCH/DELETE with headers and a text or JSON body; expected status; 64 KiB cap |
| `net.ws` | connect, send a message, optionally read one reply, close |
| `net.osc` | OSC 1.0 message over UDP (int32 / float32 / string arguments) for lighting and audio consoles |
| `net.udp` | raw UDP packet (text or hex) |
| `smarthome.ha` | Home Assistant service call (lights, switches, scenes) with a long-lived token kept in engine settings |

## Sound-reactive themes and haptics

- The engine measures the WASAPI loopback level and peak, detects beats and pushes a throttled `fx.audio` frame to
  subscribed decks (interval configurable 16–500 ms, on/off switch). Themes declare `fx.audio` (on, strength, mode:
  level/beat/pulse) and the runtime turns the level into glow, pulses and beat rings. The theme studio previews it live
  (or with an explicit demo pulse when audio analysis is not consented).
- Haptics use `VibrationEffect` patterns per gesture (tap, tick, long press, confirm, reject, macro finished) with an
  amplitude/strength slider and an on/off switch; devices without amplitude control fall back to
  `HapticFeedbackConstants`.

## Languages

Korean, English, Japanese and Simplified Chinese are complete for everything the web UIs render (Studio HTML UI, deck
player UI, patch notes, update dialogs). The engine's tray menu, validation messages, weather descriptions, theme-pack
errors and the Android native status/diagnostics texts use the same catalogue (see the coverage note below). The
Japanese "connected" label is now 接続済み everywhere (it was 接続中 next to "connecting").

## Linux, macOS and iPhone/iPad

- **Linux and macOS hosts**: the same engine core is published for `linux-x64` and `osx-arm64` as a self-contained
  console host with a browser Studio (`https://<lan-ip>:43728/studio/`) and an installable web deck
  (`https://<lan-ip>:43728/deck/`). OS features are available only through tools that are actually installed
  (xdg-open/open, systemctl/pmset, playerctl, wpctl/pactl, brightnessctl); the rest report CAPABILITY_UNSUPPORTED.
- **iPhone/iPad (PWA)**: open `/deck` in Safari, accept the engine's certificate once, then "Add to Home Screen". It runs
  full screen and speaks the same deck protocol (pairing with the PC's short code, profile sync, actions, telemetry).
  Browsers cannot pin a TLS key, so this view relies on HTTPS plus the per-device token; that difference is shown in the
  pairing screen. **No `.ipa` is produced** — that needs an Apple Developer signing certificate.

## Verification status (please read)

- `scripts/i18n-build.py` and `scripts/i18n-check.py`: 6/6 PASS (1,864 keys × 4 languages, no Hangul left in the web
  UIs, generated modules current).
- Unit tests: the .NET suite (including new tests for update target selection, version comparison and hash verification)
  and the Android JVM tests run in CI.
- These artifacts are built by GitHub Actions on `windows-latest`, `ubuntu-latest` and `macos-latest`; the run's own log
  and `SHA256SUMS.txt` are the record of what was produced.
- Windows installers are **not code-signed** (SmartScreen may warn). APKs are signed with the developer release key when
  the `ANDROID_KEYSTORE_BASE64` / `KEYSTORE_PROPERTIES` secrets exist; otherwise they are **test-signed with the debug
  key** and the job summary says so — a test-signed APK cannot replace an install made with the release key.
- The Linux/macOS host and the web deck are compiled and packaged by CI but have not been run on real hardware here.
  The Windows-only features (SendInput, DDC/CI, NVML, PresentMon, WASAPI analysis) stay Windows-only by design.
- Engine-side texts that have not been converted to the catalogue yet, and the classic WPF fallback window, still show
  Korean. `scripts/i18n-source-coverage.py` prints the exact numbers for the commit being released.
