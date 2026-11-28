# Changelog

All notable changes to TRAY Control Deck. Format based on Keep a Changelog; versions follow SemVer.
Every "verified" line names what was actually run — see [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md).

## [Unreleased] — nothing

## 1.2.0 — 2026-11-28 (themes, online theme hub, Korean/English)

> Source release. **No 1.2.0 installer or APK has been published and no real-device run has happened yet** — see
> *Verification* below. The last published binaries are 1.1.0.

### Added

- **Theme engine, format v2** — colour tokens, motion, animated canvas backgrounds (24 effects), overlays, tile
  surfaces/shapes/icon styles, press and idle effects, per-theme fonts. Unknown fields round-trip so forks can extend
  the format. Runtime shared by the player and Studio: `themes/runtime/themefx.js` (+ `themefx.css`).
- **36 built-in themes** as individual JSON files in `themes/builtin/`, embedded into the engine at build time
  (`builtin-theme:*` resources) and bundled into both apps by `scripts/sync-theme-runtime.py`.
- **Online theme hub in Studio** — the Themes screen lists the website store, previews each theme with the real
  `themefx` canvas plus sample tiles (before downloading anything), searches by name/author/tag/description,
  filters by source (official/community) and effect, marks themes that are already installed, and installs + applies
  a theme to the current page in one click.
  - Engine IPC: `theme.online.list` (10-minute TTL memory + disk cache, offline fallback, engine-side query filter),
    `theme.online.install` (downloads a `.traytheme` pack or a ThemeDef JSON, optional SHA-256 check, imports through
    the validated pack path), `theme.online.config` (read/change the hub URL).
  - Network rules: https only (plain http for a localhost hub during development), at most 4 hand-followed redirects
    with no https→http downgrade, 4 MiB list / 1 MiB JSON / 128 MiB pack caps, revocation checking on.
  - Settings: `theme.hub.url`, environment `TRAYDECK_THEME_HUB_URL`, default `https://tray-control-deck.pages.dev`.
- **`.traytheme` pack import/export** — `theme.importPack` / `theme.exportPack` (verified hashes, zip-bomb/path/
  symlink refusal, optional preview and licence text). Studio can import a pack file and adopts the themes into the
  draft (undoable) before applying.
- **Korean ↔ English UI** — Studio HTML UI (833 strings), Android player UI (109), Android native resources (83),
  engine/tray/validator (114). Instant switch, remembered (`ui.lang`, Android `lang`), locale-aware dates.
  English action names/categories for the 52 actions.
- **Phone flavour** — `TRAY_Deck_Phone` (`com.tray.controldeck.phone`), portrait flow grid, installs next to the
  tablet app; both from one code base with the same signing key.
- Documentation: `docs/THEME_HUB.md` (hub contract, cache, previews, failure handling), `docs/I18N.md`, English main
  `README.md` with the Korean manual linked, English `CONTRIBUTING`/`SECURITY`/`CODE_OF_CONDUCT`/issue and PR
  templates.
- Verification scripts: `scripts/verify-i18n.py` (static i18n + JS + Android resources + C# dictionary),
  `scripts/sync-theme-runtime.py [--check]`, `scripts/i18n-smoke.mjs`, `scripts/hub-render-check.mjs`.

### Changed

- Default profile pages now use the new themed look (`midnight-glass`, `neon-city`, `digital-rain`, `gamer-pro`,
  `storm-breaker`) instead of the four v1 themes.
- Built-in themes are data (`themes/builtin/*.json`) rather than C# code; `BuiltinThemes.EmbedUsed` embeds the
  versions a profile actually uses, so an older tablet can still render a theme it does not bundle.
- The classic WPF Studio screens and the HTML Studio follow the same language choice.
- Android player keeps unknown theme fields (raw JSON pass-through) instead of deserialising into a fixed model.

### Fixed

- Android player shipped without `ui/fx/themefx.js`, `ui/fx/themefx.css` and `ui/fx/builtin-themes.js`, so the
  player's module graph could not load. The files are now generated from `themes/runtime/` and
  `themes/builtin/` by `scripts/sync-theme-runtime.py` (checked by `--check`).
- Studio: a draft theme without a `motion` block no longer breaks the theme card.
- Pack and hub error messages are translated (`L10n.T`) instead of always Korean.

### Verification

| Check | Result |
|---|---|
| `python3 scripts/verify-i18n.py` | **0 failures** — Studio 833/833, Android 109/109, native 83 strings, engine 114/114 |
| `python3 scripts/sync-theme-runtime.py --check` | in sync (2 targets × 3 files) |
| `node scripts/i18n-smoke.mjs` | all checks passed (both runtimes, 833 + 109 entries) |
| `node scripts/hub-render-check.mjs` | all checks passed (hub section, cards, search without refetch, source filter, installed badge) |
| All 36 built-in themes | valid against `themes/schema/theme.schema.json`; default profile valid against `protocol/deck.schema.json` |
| Relative links in README/docs | 0 broken |
| ES module syntax (`node --check`, 17 modules incl. `fx/`) | 0 errors |
| `dotnet test` / Gradle / installer / APK build | **not re-run for this change set** (the container has no working .NET package restore and no Android device; [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md) records 63/63 .NET, 11/11 Android, lint 0 and both APKs for the upstream 1.2.0 tree, without a log file in `evidence/logs`) |
| Real device (Windows PC, tablet, phone) | **not run** |

## 1.1.0 — 2026-11-28 (HTML UI rewrite)

- Android player and Windows Studio screens rewritten as local HTML/CSS/JS (WebView / WebView2). Engine and protocol
  unchanged (protocol v1).
- Android: aurora/glass cards, ripples, page swipes, tile entrance, sensor count-ups, media widget, ambient screen.
  Dropping Media3/Coil/Material3 shrank the APK from ~6.0 MB to 3.3 MB, versionCode 2.
- Windows Studio: 13 screens moved to HTML — home dashboard, real tablet frames in the editor, QR countdown, live
  theme preview, modals and toasts. Falls back to the classic WPF UI when WebView2 is missing (`--classic` forces it).
- Installer artwork, welcome/finish pages, Studio cache cleanup on uninstall.
- Verification: .NET 57/57, Android JVM 10/10, lint 0, interop 1/1, Chromium preview JS errors 0.
  **Real-device tests still not run** → [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md).
- Licence settled as **MIT** (ADR-012); documentation reorganised for the public repository
  `traydev0328/tray-control-deck`.

## 1.0.0 — 2026-11-27

First implementation: Windows Engine (tray) + Studio (WPF) + sensor helper, Android player APK, shared protocol v1,
NSIS installer. The defects fixed along the way are listed in [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md).

## Architecture Decision Records

- **ADR-001 Cross-platform Core** — engine logic in a `net10.0` Core project, Windows features isolated behind
  `IPlatform`, so real TLS/WSS, DB and sync can be tested end-to-end without Windows.
- **ADR-002 NSIS 3 (not Inno Setup)** — reproducible from Linux; feature parity (components, firewall, autostart,
  uninstall cleanup, update backup).
- **ADR-003 Single Android module** — the spec's multi-module layout becomes packages; less build complexity, the
  boundaries stay.
- **ADR-004 Atomic file cache instead of Room** — the tablet only holds a read-only cache of the PC's originals;
  snapshot hash → temp file → atomic rename, previous revision kept.
- **ADR-005 Rules, macros and alerts inside the profile document** — one revision snapshot gives apply/rollback/export
  consistency; ledger, macro steps, audit, telemetry, devices and assets stay in their own tables.
- **ADR-006 NAudio pinned at 2.2.1** — the 3.x series API could not be verified here.
- **ADR-007 Android toolchain pinned** — AGP 8.13.0, Kotlin 2.2.20, Compose BOM 2025.10, compile/target SDK 36,
  minSdk 29. AGP 9 was considered too risky (built-in Kotlin and other structural changes).
- **ADR-008 Two pairing paths** — QR (256-bit nonce) plus a camera-less manual path (50-bit short code + 26-character
  SPKI fingerprint). There is no IP-only path.
- **ADR-009 Admin sensors in a separate process** — a read-only SensorHelper running as a logon task instead of the
  whole engine elevated; user-SID-only pipe.
- **ADR-010 Wi-Fi Direct not exposed** — device compatibility could not be verified.
- **ADR-011 SQLite security update** — Microsoft.Data.Sqlite 10.0.0 → 10.0.15 (SQLitePCLRaw 3.0.5, GHSA-2m69-gcr7-jv3q).
- **ADR-012 MIT licence** — read, modify and redistribute freely, with no warranty. GPL/AGPL would complicate
  redistribution of the app and installer; Apache-2.0 adds patent/NOTICE overhead. Third-party notices stay separate.
- **ADR-013 HTML UI (WebView/WebView2)** — moving the native UIs to local HTML bought design consistency and speed.
  The cost: a WebView runtime dependency (codec/render differences on some Windows 10 machines), one more security
  boundary (CSP `connect-src 'none'` + request interception, with network/TLS/Keystore still native), and device-level
  performance/touch verification still to do. Managed in the docs and preview checks; not called "done" before a
  real-device run.
- **ADR-014 Themes are data, not code** — `themes/builtin/*.json` embedded at build time, `themefx.js` as the single
  renderer, `.traytheme` as the distribution format. Reason: community themes must be safe to import (no code, hashes
  verified) and cheap to add (no C# change, one JSON file + `sync-theme-runtime.py`).
- **ADR-015 The theme hub is fetched by the engine** — the Studio page keeps `connect-src 'none'`; the engine owns
  HTTPS, caching (10-minute TTL + disk copy) and validation, and returns plain theme objects over the existing IPC.
  Reason: one network boundary, one validator, and the page can never be talked into fetching anything.
