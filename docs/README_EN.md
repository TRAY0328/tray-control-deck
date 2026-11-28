# TRAY Control Deck — User Manual (v1.2.0)

TRAY Control Deck turns a Windows PC into a controller and live monitor for an Android tablet. Use the tablet like a Stream Deck: tap tiles to run apps, hotkeys, macros, media and power actions, and watch CPU/GPU/memory sensors on the same screen.

**No external server, no account, no internet required.** The PC and tablet talk directly over the same Wi‑Fi/LAN with TLS.

| Component | File | Role |
|---|---|---|
| Control Deck Engine | `TrayControlDeck.Engine.exe` (tray app) | Runs actions, collects sensors, serves the tablet, stores data |
| Control Deck Studio | `TrayControlDeck.Studio.exe` | Edits pages, tiles, sensors, macros, automation and themes |
| Control Deck Player | `TRAY_Control_Deck.apk` | Tablet deck, ambient screen, video playback |

[한국어 사용 설명서](README_KO.md) · [Project README](../README.md) · [Known limitations](KNOWN_LIMITATIONS.md)

---

## A. Put both devices on the same network

1. Connect the PC and the tablet to the **same router**. A wired PC and a Wi‑Fi tablet are fine as long as the router is the same.
2. Windows Settings → Network & internet → current network → set the network profile to **Private**. Do this only on a network you trust (for example, your home).
3. Café, hotel and **guest Wi‑Fi** networks often block device-to-device traffic (AP/client isolation). The apps cannot connect there.

## B. Install on the PC

1. Run `TRAY_Control_Deck_Setup.exe`.
   - The installer is a personal build **without a code-signing certificate**, so Windows SmartScreen may show “Windows protected your PC”. First compare the file hash with `SHA256SUMS.txt` from the release:
     ```powershell
     Get-FileHash .\TRAY_Control_Deck_Setup.exe -Algorithm SHA256
     ```
   - If the hashes match, choose **More info → Run anyway**. You do not need to disable antivirus or other security features.
2. Choose components. The defaults (Engine + Studio, firewall rule, start at sign-in, PresentMon) are recommended.
3. Studio opens when installation finishes (as a normal user). A TRAY icon appears in the notification area.

## C. Install on the tablet

1. Copy `TRAY_Control_Deck.apk` to the tablet (USB, cloud drive, messenger, etc.).
2. Tap the APK in the Files app. If Android asks to allow “install unknown apps”, allow it **only for that Files app**; you can turn it off afterwards.
3. To update, install a newer APK signed with the same key. Your data and pairing are kept.

## D. Pair once with a QR code

1. PC Studio → **Connection · Devices** → **Create QR code**. The code is valid for 120 seconds and can be used once.
2. Tablet app → **Scan QR** → allow camera → point at the QR code on the PC screen.
3. When the PC shows “A new tablet is requesting a connection”, check that it is the device you just scanned and choose **Approve**.
4. The tablet receives the deck and shows the MAIN page. After that, opening the app reconnects automatically.

**No camera? Use manual pairing.** Studio shows the *PC address, port, security fingerprint (26 characters) and one-time code* below the QR. Enter them in the tablet’s “Manual connection” screen. An IP address alone never authenticates; if the fingerprint differs, the tablet refuses the connection.

**Unpair a device**: Studio → Connection · Devices → *Unpair (revoke)* or tray menu → connected devices. The tablet is disconnected immediately and needs a new QR to reconnect.

## E. Build your first page

1. Studio → **Deck editor** → **+ Add** on the left to create a page. Set columns/rows (for example 5×3) and a theme in the properties panel.
2. **Tile library** → *Search apps* → select several apps → *Create tiles from selected apps*. Tiles are placed in empty cells and use the real application icons.
3. In **Sensors**, pick a sensor and choose *Create sensor tile* (for example CPU usage or GPU temperature).
4. **Drag** tiles to move them and use the yellow handle at the bottom-right to resize. Overlapping tiles are outlined in red/orange.
5. Press **Apply to tablet** (Ctrl+S). When the tablet receives the new revision, the header shows “Tablet received rN ✓”.
6. On the tablet, **swipe left/right** to change pages. Pressing and dragging a tile does not run it.

Check that a tile is really wired to an action from the action line under the tile in the editor, or with **▶ Test run**. The editor preview itself never controls the PC.

## F. Video tiles

- **Play on the tablet**: Studio → Media → *Import file* (MP4, etc.) → *Tablet video tile* → Apply. The file is hash-verified, stored on the tablet and **plays offline**. H.264/AAC MP4 is recommended. If the format cannot be decoded, the tablet shows an explicit error and a fallback frame.
- **Play on the PC**: Media → *Create PC playback tile* → choose the source file. Fullscreen, playback speed and monitor selection work when VLC is installed; select “VLC” in the action properties.
- **YouTube/Spotify**: the default YouTube/Spotify tiles open the official page/app. Control media that is already playing with the play/pause/next/previous/seek tiles on the MEDIA page (only when the app exposes Windows media controls through GSMTC). Opening a URL is never reported as “playback started”.

## F-1. Themes and the online theme hub (v1.2.0)

1. **Studio → Themes** applies a theme per page. 36 themes ship built in, and every theme can be duplicated and edited
   (colours, radius, motion, background effect, tile surface).
2. **Online theme hub** (top of the Themes screen) lists the store from
   <https://tray-control-deck.pages.dev/themes>:
   - **Preview** shows the real animated background and four sample tiles before anything is downloaded.
   - **Download & apply** fetches the theme, adds it to the draft and applies it to the current page — the tablet
     follows immediately. A theme you already have shows an **Installed** badge and the button becomes **Apply to page**
     (no download).
   - The search box matches name, author, tag and description; the **Official / Community** switch and the **Effect**
     dropdown narrow the list. Filtering is local, so typing never waits for the network.
   - The list is cached for 10 minutes (↻ refreshes). Without a connection the last list stays visible and is marked
     *Offline*.
3. **Import a theme pack** takes a `.traytheme` file. It is validated (hashes, paths, zip-bomb limits) and lands in the
   draft — nothing changes on the tablet until you apply.
4. The hub address can be changed in the gear dialog (https only); the default is
   `https://tray-control-deck.pages.dev`. For website development set `TRAYDECK_THEME_HUB_URL=http://localhost:8788`.

## F-2. Changing the language (한국어 ↔ English)

- **Studio:** the `EN` / `한국어` button in the top-right corner, or Settings → language.
- **Tablet / phone app:** Settings → **Language** (`System` / `한국어` / `English`).
- The choice is remembered, and the tray menu, dialogs and device text follow the same language.

## G. Start at sign-in, ambient screen, Wake-on-LAN

1. Studio → Settings → *Start Engine at Windows sign-in* (on by default after installation).
2. Studio → Ambient screen → mode (clock/sensors/music/photos/video), interval and night brightness → Apply.
3. Tablet → Settings → *Keep screen on: only while charging* is recommended.
4. **Wake-on-LAN**: Studio → Connection → Wake-on-LAN, select the wired network adapter. Then:
   - Enable LAN wake in the BIOS (on MSI: Settings → Advanced → Wake Up Event Setup → *Resume By PCI-E Device*; names vary by version) and **disable ErP**.
   - Device Manager → network adapter → Properties → Power Management → *Only allow a magic packet to wake the computer*; Advanced → *Wake on Magic Packet*.
   - Power Options → turning off *Fast Startup* is recommended for S5 (full shutdown) compatibility.
   - The tablet’s POWER page *Wake PC* sends the magic packet and waits up to 2 minutes for a real authenticated connection. It reports “online confirmed” only if the connection succeeds; otherwise it says “unconfirmed”.

## H. If the connection fails

Check in this order:

1. Is the TRAY icon in the PC notification area? If not, Start menu → *Start TRAY Control Deck Engine*.
2. Are both devices on the same router/network? (No guest Wi‑Fi, no mobile data.)
3. Is the Windows network profile **Private**? Studio → Connection → *Check firewall and network profile*.
4. Is **AP/client isolation** disabled on the router?
5. Tablet app → Settings → **Connection diagnostics**: it shows where the connection stops — network → same LAN → TCP port → TLS key → authentication.
6. If you see **“PC security key differs”**, do not ignore it. Re-pair only if you reinstalled or reset the PC.
7. If the PC IP changes, mDNS should find it again. If it cannot, scan the QR code again.

---

## Backup, restore and moving a profile

- Automatic backup: once a day when something changed, keeping the last 7 days plus 4 weeks. Studio → Data · Backup for manual backup/verify/restore.
- The current state is backed up automatically before a restore; device pairing is preserved.
- `.traydeck` export/import moves a profile to another PC. Imported scripts, power actions, absolute paths and automation rules must be **reviewed and enabled manually**.
- Data location: `%LOCALAPPDATA%\TRAY\ControlDeck\` (db, assets, logs, backups). Authentication keys are protected with Windows DPAPI.

## Uninstall

- Settings → Apps → TRAY Control Deck → Uninstall. The start-up entry, firewall rule and sensor helper task are removed together.
- User data (profiles/backups) is **kept by default**. It is deleted only if you select *Delete user data* in the uninstaller.

## Safety principles

- The tablet can only send tile IDs that were approved by the PC. There is no endpoint for arbitrary commands or shell execution.
- Risky actions (shutdown, restart, sleep) require confirmation and run with a countdown; *Cancel shutdown* aborts them.
- Buttons pressed while disconnected are not stored and **never run automatically** after reconnecting.
- Input is never sent to the lock screen or a UAC prompt (Windows protections are not bypassed).

## Verification status

This manual describes the implemented product, but **real-device verification has not been performed yet** (no Windows PC or tablet was available in the build environment). Automatic tests cover the protocol, TLS, storage and sync paths; Windows-specific APIs and the tablet UI are verified only up to compilation and Chromium previews. Read [KNOWN_LIMITATIONS.md](KNOWN_LIMITATIONS.md) before relying on a feature.

## License

MIT License — Copyright (c) 2026 TRAY. See [LICENSE](../LICENSE). Third-party notices: [LICENSES/THIRD_PARTY_NOTICES.md](../LICENSES/THIRD_PARTY_NOTICES.md).
