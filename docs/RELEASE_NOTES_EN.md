# TRAY Control Deck v1.6.0 — Release Notes

Your Windows 11 PC becomes a wireless stream deck and live dashboard for a tablet or phone on the same Wi-Fi, with no
account and no cloud. v1.6.0 adds an **OTA web bundle** that updates the UI, themes, languages and presets without
reinstalling the app, plus ten features that live on the device itself.

## 1. OTA full-source hot update — same app, new screen

The APK and the installer now only carry the **native engine** (sockets/TLS, haptics, fingerprint/PIN, file I/O, the
WebView container). The UI, themes, language packs, presets and the action catalogue arrive separately as
`tray-deck-web-bundle-1.6.0.zip` (78 files).

- Settings › Update centre reads the `bundle` block of `GET https://tray-control-deck.pages.dev/api/version`.
- If `minNativeVersion <= current app version`: patch-notes modal → download → **SHA-256 check** → unpack into
  `bundles/{version}/` → atomic pointer swap → WebView reload. **No APK reinstall.**
- If the new UI does not report healthy within 3–5 s, the app **rolls itself back** to the previous bundle (or the
  built-in one). It cannot brick itself.
- If `minNativeVersion` is higher, the app only says a new app build is required — it never swaps the UI under an
  incompatible engine.
- `scripts/build-web-bundle.py` produces the ZIP and `--check` verifies it against the checkout; CI's `webbundle` job
  builds it from the same commit as the APK and Setup and includes it in the checksums.

## 2. 60 fps on the S23 Ultra

- `60fps optimisation`: **Auto** (measured frame time) · **Best quality** · **Eco 60 fps**.
- Eco mode only removes `backdrop-filter: blur()` and particles; motion is always `transform`/`opacity`/`clip-path`
  so it stays on the GPU compositor.

## 3. Edit buttons and macros on the device

Without PC Studio: edit mode → add / move / delete tiles, edit label, icon, accent colour and action. The PC engine
validates the change and commits it as a new revision, so Studio and the deck never disagree.

## 4. Sound-reactive themes and per-button haptics

- Device or PC microphone level and beat drive theme effects (quietly off when there is no permission).
- Each button gets its own vibration pattern (none, light, short, double, heavy, tick, success, warning) and strength.

## 5. Deck backup and restore

Export the whole deck (buttons, macros, themes, pages) as `.json` or `.traydeck` (ZIP + checksum) and restore it in one
tap as a new profile. Restore issues new IDs, skips assets that are not present, and refuses a file whose checksum does
not match.

## 6. Multi-action gestures

One button carries **tap · long press · double tap · swipe up/down/left/right**, each bound to its own action, with a
direction trail while you drag (28 px / 700 ms thresholds).

## 7. Touch sliders and dials

Master volume, per-app volume, screen brightness and OBS audio faders by finger, with inertia, snapping and haptic
ticks; values are throttled while you move, not only when you let go.

## 8. Live PC dashboard tile

CPU/GPU load and temperature, RAM, network and FPS as mini graphs. A sensor that does not exist shows `UNSUPPORTED`,
never `0`, and a gap in the 60-second series stays a gap.

## 9. Fingerprint / PIN lock on dangerous buttons

Shutdown, restart and sensitive macros can require a PIN (4–8 digits) or Android biometrics. The PIN is stored only as
a PBKDF2-SHA256 hash, five failures lock the button for 60 s, and the engine requires `confirmed=true` for a locked
tile. (This is a device-local gate; defence against a rooted device is explicitly out of scope.)

## 10. Community preset store

Import game, streaming and coding decks in one tap from `/api/presets` or the bundled catalogue. The PC sanitises every
preset: `script.run` and similar privileged actions are dropped, remaining high-risk actions must confirm, and all IDs
are re-issued.

---

## Verification (stated honestly)

| Item | Result |
|---|---|
| Four-language catalogue (`scripts/i18n-check.py`) | **PASS** — keys, placeholders, translations, sources, references, generated modules; zero hard-coded Hangul |
| `TrayDeck.Core` + tests compile | **PASS** — compiled directly with Roslyn (0 errors) |
| Unit tests | **150/150 PASS**, including 30 new v1.6.0 tests (bundle, rollback, PIN, gestures, presets, backup, dashboard) |
| Headless Chromium UI check | **15 screens, 0 JS errors** — OTA modal, 60 fps toggle, dashboard, editor, PIN pad, backup, presets, patch notes |
| OTA bundle ZIP | 78 files · SHA-256 `81d89719…53968` · `--check` passes |
| Android APK / Windows Setup real build | **Not run in this environment** (no JDK/Android SDK/NSIS). `.github/workflows/release-build.yml` builds them from the same commit |
| Real-device (S23 Ultra, tablet) check | **Not performed** — needs the APK installed |
