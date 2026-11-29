# Online theme hub

The Studio can browse the project's theme store, preview a theme with the real rendering engine and apply it — all
from one screen. This document is the contract: what the website serves, what the engine does with it, what the page
renders, and what happens when the network is gone.

- Default hub: `https://tray-control-deck.pages.dev` (store page: `/themes`, API: `/api/themes`)
- Engine code: `windows/src/TrayDeck.Core/Data/ThemeHub.cs`
- IPC handlers: `windows/src/TrayDeck.Core/Engine/EngineIpc.cs` (`theme.online.*`)
- Studio UI: `windows/src/TrayDeck.Studio/ui/views.js` (Themes screen), styles in `ui/studio.css`
- Rendering: `themes/runtime/themefx.js` (copied to `ui/fx/themefx.js` by `scripts/sync-theme-runtime.py`)

## 1. Why the engine does the networking

The Studio page is a WebView2 document with `connect-src 'none'`, no navigation, no downloads and no new windows: it
must not be able to talk to the internet. So the page only ever talks to its host over `postMessage`, and the host
forwards to the engine over the current-user named pipe. The engine performs the HTTPS request, validates the answer,
imports the theme through the same path as a local `.traytheme` file and returns plain theme objects.

```
ui/views.js ── host('engine', {method:'theme.online.list'}) ──▶ WebStudioWindow ── named pipe ──▶ EngineHost.ThemeHub
     ▲                                                                                              │
     └──────────────── theme objects + status ◀─────────────────────────────────────────────────────┘
```

## 2. API contract used by the client

### `GET {hub}/api/themes`

Returns the theme list. The client accepts any of these shapes, so the website can evolve:

```jsonc
[ { …theme entry… } ]
{ "themes": [ … ] }
{ "items":  [ … ] }
{ "data":   [ … ] }
{ "data": { "themes": [ … ] } }
```

An entry may look like this (unknown extra fields are ignored):

```jsonc
{
  "id": "aurora-veil",                 // "themeId" also accepted
  "name": "Aurora Veil",
  "author": "tray",
  "description": "Soft northern lights",
  "license": "CC-BY-4.0",
  "homepage": "https://…",
  "source": "official",                // "builtin" → official, anything else → community
  "tags": ["dark", "calm"],
  "effect": "aurora",                  // falls back to theme.fx.background
  "downloads": 42,
  "createdAt": "2026-11-20T…",
  "downloadUrl": "/api/themes/aurora-veil/download",   // relative URLs are resolved against the hub
  "jsonUrl":     "/api/themes/aurora-veil/download?format=json",
  "previewUrl":  "/previews/aurora-veil.png",
  "sha256": "…",                        // optional; verified after download when present
  "theme": { …complete ThemeDef (format v2)… }        // optional: enables the animated preview without a download
}
```

Normalisation rules (engine side):

| Field | Rule |
|---|---|
| `id` | `id` → `themeId`; an entry without either is dropped |
| `name` | falls back to the id |
| `source` | `builtin`/`official` → `official`; everything else → `community` |
| `effect` | `effect` → `theme.fx.background` → `none` |
| URLs | relative paths are resolved against the hub base URL; absolute URLs are kept |
| `tags` | non-string or empty entries are skipped |

### Download endpoints

- `.traytheme` pack: `GET {downloadUrl}` → the ZIP described in [themes/README.md](../themes/README.md).
- Single theme JSON: `GET {jsonUrl}` → a ThemeDef, or `{ "theme": { … } }`, or `{ "themes": [ … ] }` (first item).

## 3. IPC surface

| Method | Params | Result |
|---|---|---|
| `theme.online.list` | `{ refresh?: bool, query?: string }` | see below |
| `theme.online.install` | `{ themeId: string }` | `{ ok, via: "pack"\|"json"\|"inline", themeId, name, hubUrl, themes:[ThemeDef], meta, issues, assetsImported, previewHash, license }` |
| `theme.online.config` | `{}` or `{ hubUrl: string }` | `{ hubUrl, defaultUrl, saved, envOverride, ttlSeconds, cachePath }` |

`theme.online.list` result:

```jsonc
{
  "ok": true,                       // false when the refresh failed
  "hubUrl": "https://tray-control-deck.pages.dev",
  "fetchedAt": "2026-11-28T05:12:33.000Z",
  "fromCache": true,                // served without a network round trip
  "offline": false,                 // true: network failed, the cached list is shown
  "error": null,                    // human readable reason when ok=false
  "total": 38, "shown": 38, "official": 36, "community": 2,
  "themes": [ …normalised entries… ]
}
```

`query` filters on the engine side across name, author, id, description and tags; every word must match, case
insensitive. The Studio normally passes `null` and filters in the page for instant keystroke response, which also
lets the source/effect filters work without another request.

## 4. Loading optimisation

- **Engine cache:** the last successful payload is kept in memory **and** in `{dataRoot}/cache/theme-hub.json` for
  10 minutes (`ThemeHub.ListTtl`). `refresh:false` inside the TTL is a pure memory read — no sockets.
- **Page cache:** the Themes screen keeps its own copy (`hubState.data` + timestamp) for the same window, so leaving
  the screen and coming back (or switching the language, which re-renders) does not fetch again.
- **Manual refresh:** the ↻ button sends `refresh:true`. A failed refresh keeps the previous list and reports
  `offline:true` with the reason; the screen shows *"Offline — showing the cached list"* instead of an empty page.
- **Offline start:** on the first use in a session the engine also loads the disk copy, so a PC that is offline at
  start-up still shows the last known store and marks every installed theme correctly.
- **Installed badges** come from the draft + built-in catalogue (`themeIds`), never from the network.
- **Render cost:** only cards inside the viewport start an animation (IntersectionObserver, max 8 live canvases,
  24 fps, DPR 1); everything else keeps a static colour preview. `prefers-reduced-motion` turns every preview into a
  single static frame.

## 5. Real-time preview

- Each card shows the theme's own background effect (real `themefx` canvas) plus four sample tiles drawn with the
  theme's tokens, tile surface/shape/glow and font scale.
- **Preview** opens a dialog with a larger canvas, the same sample tiles, the colour swatches, author, source, effect,
  tags, licence and download count. The animation starts when the dialog is on screen and stops the moment it closes.
- The dialog's primary button is **Download & apply** — or **Apply to page** when the theme is already installed (it
  then applies the local copy without touching the network).
- Effects are named technically (`aurora`, `matrix`, `topo`, …) because that is what the theme JSON says; the theme's
  display name is what the user sees on the card.

## 6. Search and filters

| Control | Behaviour |
|---|---|
| Search box | name · author · tag · description · id, case-insensitive, every word must match |
| Source | All · Official · Community (`source` field) |
| Effect | All effects · one of the effects present in the current list |
| Refresh | `theme.online.list{refresh:true}` |
| Gear | hub settings: change/reset the address (https, or `http://localhost` for development) |
| Upload | import a local `.traytheme` file (`theme.importPack`) — same adoption flow as a download |

Filtering happens in the page over the already-fetched list, so typing never triggers a request and the status line
always shows `total themes · shown`.

## 7. Installing a theme

1. `theme.online.install{themeId}` → the engine looks the entry up in its cached list (fetching once if needed).
2. `downloadUrl` present → download to a temp file (cap 128 MiB), verify the optional `sha256`, then
   `ThemePackage.Import` (entry allow-list, hash check per asset, zip-bomb/path/symlink refusal, `ProfileValidator`
   per theme).
3. Otherwise `jsonUrl` or an inline `theme` object → parse a ThemeDef and validate it with the same validator.
4. The result is returned to the page, which:
   - adds/replaces the themes in the **draft** (`doc.mutate`, so Ctrl+Z undoes the whole install),
   - points the current page at the new theme,
   - saves the draft and calls `profile.apply` → a new revision → tablets get the manifest and ACK it.
5. A toast reports either *"Installed and applied to the current page"* or the validation/apply message.

Nothing is installed without that click, and a failed download changes nothing.

## 8. Safety rules

- https only; plain http only for `localhost`/`127.0.0.1`/`::1` (development).
- Redirects are followed by hand, at most 4 hops, and a hop to a non-https URL is refused (no downgrade).
- Response size caps: list 4 MiB, theme JSON 1 MiB, pack 128 MiB; `Content-Length` is checked before reading and the
  stream is capped while reading.
- Certificate revocation checking is on; the request carries a product User-Agent.
- A pack goes through the same importer as a local file, so a hub — or a compromised hub — can never deliver
  executable content, and the optional `sha256` guards against a swapped file.
- Installing writes an audit entry (`THEME_HUB_INSTALLED`) with the id, path (`pack`/`json`/`inline`), theme and asset
  counts.

## 9. Configuration

| Where | Key | Default |
|---|---|---|
| Engine setting | `theme.hub.url` | empty → default |
| Environment | `TRAYDECK_THEME_HUB_URL` | empty → default |
| Code | `ThemeHub.DefaultUrl` | `https://tray-control-deck.pages.dev` |

Precedence: saved setting → environment → default. The settings dialog writes the setting; clearing it returns to the
default. `theme.online.config` returns the effective URL plus `cachePath` and `ttlSeconds`, which is handy in a bug
report.

## 10. Failure handling

| Situation | What the user sees |
|---|---|
| No network / DNS failure | list from cache + *"Offline — showing the cached list"* + *"Could not reach the theme hub: …"* |
| Hub returns 5xx or an HTML error page | same as above; the cached list stays |
| List empty and nothing cached | empty state + the error |
| Theme file hash mismatch | *"The theme file hash differs from the list (damaged or replaced)"*, nothing installed |
| Theme fails validation | *"Theme validation failed: …"* with up to 10 issues, nothing installed |
| Apply fails (e.g. tablet offline) | the theme stays in the draft, the toast says it was installed but not applied |
| Slow hub | 15 s for the list, 20 s for JSON, 2 min for a pack; then the cached list is used |

## 11. Testing without the website

- `python3 scripts/verify-i18n.py` — every new string has English text, placeholders match, JS parses.
- `node scripts/hub-render-check.mjs` — builds a small DOM, answers the WebView bridge with a fake hub, renders the
  real Themes screen and asserts the hub section, cards, author/effect text, installed badge, search filtering
  (without a second request) and the source filter.
- `dotnet test` — `ThemeHubTests` pins URL rules, payload shapes, query filtering, the disk cache and ThemeDef parsing.
- Point the hub at a local dev server with `TRAYDECK_THEME_HUB_URL=http://localhost:8788` while working on the site.
