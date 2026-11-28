# TRAY Control Deck 1.2.0 — release notes

**Version:** 1.2.0 (source release) · **Protocol:** v1 · **Licence:** MIT

This release adds the theme engine, the online theme hub inside Studio, `.traytheme` packs and full Korean/English UI.

> **Not published as binaries yet.** No 1.2.0 installer or APK was built in the development environment, and no
> real-device run has happened. The last published builds are 1.1.0. Nothing here is marked "done" before it is
> verified — see [Verification](#verification) and [docs/KNOWN_LIMITATIONS.md](docs/KNOWN_LIMITATIONS.md).

## Highlights

- **Themes, format v2** — colours, motion, animated backgrounds (24 effects), tile surfaces, press/idle effects,
  per-theme fonts. 36 built-in themes ship as JSON files.
- **Online theme hub in the EXE** — browse the website store from Studio, preview a theme with the real renderer and
  sample tiles *before* downloading, search by name/author/tag, filter by source and effect, then install and apply
  to the current page with one click. Installed themes carry a badge; the list is cached for 10 minutes and stays
  readable offline.
- **`.traytheme` packs** — one file with `pack.json`, one or more themes, content-addressed assets, optional preview
  and licence. Import verifies every hash and refuses anything executable; export produces the same format.
- **Korean ↔ English everywhere** — Studio (833 strings), Android player (109), native Android resources (83),
  engine/tray/validator (114). Switches instantly, remembered across launches.
- **Phone build** — `TRAY_Deck_Phone`, portrait, installs beside the tablet app.

## Artifacts (1.1.0, the last published build)

Produced by `scripts/build-all.sh`; binaries are never committed.

| Artifact | Contents | SHA-256 |
|---|---|---|
| `dist/TRAY_Control_Deck_Setup.exe` | Windows 10/11 x64 installer, self-contained .NET 10.0.15, not code signed | `4cea36dbb349d72bdf22f0edbb553ff00fa9d7ff075fb681325d14ead3f61859` |
| `dist/TRAY_Control_Deck.apk` | Android 10+ (API 29–36), `com.tray.controldeck`, versionCode **2**, developer release key (RSA-4096, APK Signature Scheme v2) | `5f57a56e95586d88e0b6cff2d03912ef9c3612fac2f263ddcf54ca1b1809b838` |
| `dist/SHA256SUMS.txt` | checksums of the two files above | — |

The 1.2.0 build will add `TRAY_Deck_Phone.apk` and new checksums; **GitHub Releases publication has not happened yet.**

## Changes since 1.1.0

See [CHANGELOG.md](CHANGELOG.md) for the complete list. In short:

- new: theme engine v2, 36 built-in themes, online theme hub (list/install/config IPC, cache, previews, search and
  filters), `.traytheme` import/export in Studio, Korean/English UI, phone flavour;
- fixed: the Android player was missing its `ui/fx/*` theme runtime files; a draft theme without `motion` no longer
  breaks the Themes screen; pack and hub errors are translated.

## Verification

| Check | Result |
|---|---|
| i18n static verification | 0 failures — Studio 833, Android 109, native 83, engine 114 |
| Theme runtime / built-in bundle in sync (`--check`) | yes |
| i18n runtime smoke test (Node) | all checks passed |
| Themes screen headless render (hub, search, filters, badge) | all checks passed |
| ES module syntax (17 modules) | 0 errors |
| .NET xUnit / Android JVM / interop / installer / APK | recorded as 63/63, 11/11, lint 0, `INTEROP OK`, both APKs in [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md); **not re-run for this change set** (no working .NET restore, no Android device) |
| Real device (Windows PC, tablet, phone) | **not run** |

## Upgrade notes

- Engine, Studio and both apps are version 1.2.0; the protocol stays v1, so a 1.2.0 tablet keeps working with a 1.1.0
  PC only if the protocol and profile features it uses exist there — pin both to 1.2.0 for themes.
- Profiles saved with 1.2.0 use the new built-in theme ids. An older tablet without those themes still renders them,
  because the engine embeds the definitions the profile uses (`BuiltinThemes.EmbedUsed`).
- The APK keeps the same signing key as 1.0.0/1.1.0, so in-place updates keep the pairing.
- The theme hub is optional: with no network the Themes screen shows the cached list and every local theme, pack
  import and editor feature keeps working.

## 1.1.0 (2026-11-28)

HTML UI rewrite of the Android player and Windows Studio, APK 6.0 MB → 3.3 MB, 13 Studio screens in HTML, classic WPF
fallback, installer artwork refresh, MIT licence. Verification: .NET 57/57, Android JVM 10/10, lint 0, interop 1/1,
Chromium preview JS errors 0, real-device tests not run.

## 1.0.0 (2026-11-27)

First implementation: Windows engine (tray) + Studio (WPF) + NSIS installer, Android player (Compose), QR pairing,
auto reconnect, real sensors, media, macros, automation, ambient screen, Wake-on-LAN, backups.

한국어 릴리스 노트: [docs/RELEASE_NOTES_KO.md](docs/RELEASE_NOTES_KO.md)
