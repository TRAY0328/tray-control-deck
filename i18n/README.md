# i18n — one catalogue, four languages

| File | Language | Role |
|---|---|---|
| `ko.json` | Korean | **Source language.** Every key exists here first. |
| `en.json` | English | |
| `ja.json` | Japanese | |
| `zh-CN.json` | Simplified Chinese | |

Keys are semantic dotted names (`studio.home.connectedTablets`, `deck.pair.scanButton`,
`common.cancel`). A value is either a string with `{name}` placeholders or an object
`{"one": "…", "other": "…"}` for counts (Korean/Japanese/Chinese repeat the same text in both forms).

## Pipeline

```
i18n/ko.json + en + ja + zh-CN
        │  python3 scripts/i18n-build.py
        ▼
windows/src/TrayDeck.Studio/ui/i18n/messages.js   (ES module, whole catalogue)
android/app/src/main/assets/ui/i18n/messages.js   (ES module, deck.*/common.*/error.*)
```

The pages run with `connect-src 'none'`, so they cannot fetch JSON at runtime; the catalogue is baked
into those two modules instead. Never edit the modules by hand — edit the JSON and rebuild.

## Checks

```
python3 scripts/i18n-build.py     # regenerate the two modules
python3 scripts/i18n-check.py     # key/placeholder parity, no untranslated text, no Hangul literals,
                                  # every t('key') exists and is shipped, modules up to date
python3 scripts/i18n-render-check.py --lang en    # headless Chromium: 0 Hangul in the DOM, 0 JS errors
```

## Language selection

Order: user choice (`?lang` for tests/deep links, otherwise the stored preference) > the language the
edition was built/installed with (Android `DEFAULT_LANG`, Windows `HKCU\Software\TRAY\ControlDeck\DefaultLang`
written by the installer) > the OS language > English (Korean only when the OS is Korean).

On first start, Studio and the tablet app show a language picker before anything else when no choice is
stored. The NSIS installer shows its language dialog first (`MUI_LANGDLL_DISPLAY`).

## Other surfaces

- **Engine**: `ErrorCodes.Message(lang)` / `Hint(lang)`; the tablet sends `hello.locale` and the engine keeps
  it per session (missing field → Korean, protocol v1 compatible).
- **Themes**: every `themes/builtin/*.json` has `i18n.en/ja/zh-CN {description, tags}`; the gallery prefers
  the current language.
- **Installer**: `installer/setup.nsi` is fully `LangString`-based for Korean/English/Japanese/Simplified Chinese.
- **Glossary**: `i18n/GLOSSARY.md` (deck, tile, macro, ambient screen, …).
