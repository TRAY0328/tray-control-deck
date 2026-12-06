# TRAY Control Deck — build fork

> **This repository is the build fork.** The product, its source of truth, its documentation and its downloads live at
> **[traydev0328/tray-control-deck](https://github.com/traydev0328/tray-control-deck)**.
>
> - Product page: <https://tray-control-deck.pages.dev>
> - Downloads: [traydev0328/tray-control-deck/releases](https://github.com/traydev0328/tray-control-deck/releases)
> - Source / issues / docs: [traydev0328/tray-control-deck](https://github.com/traydev0328/tray-control-deck)

## Why this fork exists

`traydev0328` is the body. This fork carries the `release-build` workflow
(`.github/workflows/release-build.yml`), which runs on `windows-latest` and produces the assets that are published
with each release: the Windows installer, the four Android APKs (tablet/phone, KO/EN), the Linux and macOS engine
archives, the OTA web bundle, the source ZIP and `SHA256SUMS.txt`.

Because the workflow lives here, this fork must stay unarchived: archiving a repository disables its workflows, and
the next release build would have nothing to run in. The releases published here are build artefacts of the same
version tags as the body; take the body's release page as the download entry point.

## Working with it

```bash
git remote add upstream https://github.com/traydev0328/tray-control-deck.git
git fetch upstream && git merge upstream/main     # keep the fork current before a build
gh workflow run release-build -R TRAY0328/tray-control-deck
```

The build inputs (signing key, keystore properties) are repository secrets, not files in this repository. See the
body's [`docs/README_KO.md`](https://github.com/traydev0328/tray-control-deck/blob/main/docs/README_KO.md) and
`signing/` notes for what a release build needs.

## License

MIT (inherited from the body) — Copyright (c) 2026 TRAY.
