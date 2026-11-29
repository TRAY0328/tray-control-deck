# TRAY Control Deck — User Guide (v1.4.0)

Turn a Windows PC into a stream deck and live system monitor for an Android tablet (Galaxy Tab and others).
**No outside server, no sign-up, no internet needed.** The PC and the tablet talk to each other directly over the
same Wi‑Fi/LAN with an encrypted (TLS) connection.

| Part | File | Role |
|---|---|---|
| Control Deck Engine | `TrayControlDeck.Engine.exe` (tray) | Runs buttons, collects sensors, serves the tablet, stores data |
| Control Deck Studio | `TrayControlDeck.Studio.exe` | Edits pages, buttons, sensors, macros, automation, themes |
| Control Deck Player | `TRAY_Control_Deck.apk` | Tablet deck, ambient screen, video playback |

**Languages:** Korean, English, Japanese, Simplified Chinese. Pick one on first start (Studio and the tablet ask
before anything else); change it any time in Settings › Language. The installer asks at launch as well.

---

## A. Put both devices on the same network
1. Connect the PC and the tablet to **the same router**. A wired PC and a Wi‑Fi tablet are fine.
2. Windows Settings → Network & internet → current network → set the **network profile to Private**
   (only on networks you trust, such as home).
3. Café, hotel and **guest Wi‑Fi** networks often block device-to-device traffic (AP isolation), so pairing may fail there.

## B. Install on the PC
1. Run `TRAY_Control_Deck_Setup.exe`. Choose the language when asked.
   - This may be an unsigned personal build, so **Windows SmartScreen** can appear. Compare the file hash with the
     publisher's `SHA256SUMS.txt` first: `Get-FileHash .\TRAY_Control_Deck_Setup.exe -Algorithm SHA256`
   - Then choose *More info → Run*. You do not need to disable antivirus or security features.
2. Choose the components. The defaults (engine + Studio, firewall rule, autostart, PresentMon) are recommended.
3. Studio opens when the installer finishes (with normal user rights). A TRAY icon appears in the tray.

## C. Install on the tablet
1. Copy `TRAY_Control_Deck.apk` to the tablet (USB, cloud drive, messenger, …).
2. Tap the APK in Files. If Android asks to allow installs from unknown apps, allow it **for that file manager only**
   and turn it off again afterwards.
3. Updates must be built with the same signing key; your data is kept.

## D. Pair with a QR code (once)
1. PC Studio → **Connect · devices** → **Create a QR code** (valid once for 120 seconds).
2. Tablet app → **Scan QR** → allow the camera → point it at the QR code.
3. When the PC shows "A new tablet is asking to connect", check it is the device you just scanned and press **Approve**.
4. The tablet receives the deck and shows the MAIN page. From then on it connects automatically when the app opens.

**Without a camera (manual connect):** enter the *PC address / port / security fingerprint (26 characters) / one-time code*
shown below the QR code in Studio into Manual connect on the tablet. The IP alone is never trusted; a different
fingerprint rejects the connection.

**Unpairing:** Studio → Connect · devices → *Revoke trust*, or the tray menu. A revoked tablet drops immediately and
needs a new QR code.

## E. Build the first page
1. Studio → **Edit deck** → **+ Add** on the left to create a page. Set columns/rows (e.g. 5×3) and a theme on the right.
2. **Button library** → *Search apps* → select several apps → *Create buttons from selected apps*
   (placed in free cells automatically, with the real icons).
3. **Sensors** → pick a sensor → *Create sensor tile* (for example CPU usage or GPU temperature).
4. **Drag** tiles to move them and use the yellow handle (bottom right) to **resize**. Overlaps are outlined in red/orange.
5. Press **Apply to tablet** (Ctrl+S). When the tablet acknowledges, the top bar shows "Tablet got rN ✓".
6. Swipe left/right on the tablet to change pages. Pressing and dragging a button does not run it.

Check a binding from the tile's second line (action type) or with *▶ Run test*. The preview itself never touches the PC.

## F. Video buttons
- **Play on the tablet:** Studio → Media → *Import files* (MP4, …) → *Tablet video tile* → Apply. Videos are hash-verified,
  stored on the tablet and **play offline**. H.264/AAC MP4 is recommended; an unsupported file shows an error and a fallback.
- **Play on the PC:** Media → *Play-on-PC button* → choose the original file. With VLC installed, choose *VLC* in the action
  properties for full screen, playback speed and monitor selection.
- **YouTube/Spotify:** the built-in buttons open the official page/app. What is already playing is controlled from the MEDIA
  page (play, next, previous, seek) when the app supports Windows media controls.

## G. Autostart, ambient screen, waking the PC
1. Studio → Settings → *Start the engine at Windows sign-in* (on by default after installation).
2. Studio → Ambient screen → mode (clock/sensors/music/photos), idle time, night brightness → Apply.
3. Tablet → Settings → *Keep the screen on: while charging* is recommended.
4. **Wake‑on‑LAN:** Studio → Connect → Wake-on-LAN → choose the wired network card. Then
   - Enable LAN wake in the BIOS (MSI: Settings → Advanced → Wake Up Event Setup → *Resume By PCI-E Device*, names vary
     by version) and **disable ErP**.
   - Device Manager → network adapter → Properties → Power Management → *Only allow a magic packet to wake the computer*;
     Advanced → *Wake on Magic Packet*.
   - Power options → turning *Fast startup* off is recommended (WOL compatibility from full shutdown, S5).
   - The POWER page's *Turn PC on* sends the magic packet and waits up to two minutes for a real authenticated connection.
     It says "online confirmed" only when that succeeds, otherwise "unconfirmed".

## H. If it does not connect (check in this order)
1. Is the TRAY icon in the tray? If not: Start menu → *Start TRAY Control Deck engine*.
2. Are the PC and tablet on the same router/network? (No guest Wi‑Fi, no mobile data.)
3. Is the Windows network profile **Private**? Studio → Connect → *Check firewall and network profile*.
4. Is **AP isolation / client isolation** turned off on the router?
5. Tablet app → Settings → **Connection diagnostics**: it shows where it stops — network → same LAN → TCP port →
   TLS key → authentication.
6. If it says **"The PC security key differs"**, do not ignore it; pair again only if you reinstalled or reset the PC.
7. If the PC's IP changes, mDNS finds it again. If it cannot, scan a new QR code.

---

## Backup, restore, moving profiles
- Automatic backup: once a day when something changed, keeping 7 days plus 4 weeks. Manual backup/verify/restore in
  Studio → Data · backup.
- The current state is backed up automatically before a restore, and device pairing is kept.
- `.traydeck` export/import moves a profile to another PC. Scripts, power actions, absolute paths and automation rules in
  an imported profile stay **disabled until you review and enable them**.
- Data lives in `%LOCALAPPDATA%\TRAY\ControlDeck\` (db, assets, logs, backups). Credentials are protected with Windows DPAPI.

## Build this PC from source (v2.1.0 fix 2)

Studio › Settings › **Build this PC from source** downloads the source, compiles it on this PC, swaps the files and reopens Studio. When only the web UI or themes changed, the **OTA web bundle** above is faster (no restart).

1. **Check tools** shows whether the .NET SDK, JDK 17 and the Android SDK are present. **Install missing tools** runs winget plus the Android command-line tools (one UAC prompt).
2. **Download source, build and restart** takes a few minutes and then asks whether to swap and restart. Studio and the engine close for a moment while the files are replaced.
3. **Build the Android APKs too** produces the tablet/phone APKs from the same source and notifies connected devices. The device downloads from the PC, installs, and reopens itself (the one install confirmation dialog is Android policy).

An APK can only replace the installed app when it is signed with the **same key**; Android refuses a different signature.

## Uninstalling
- Settings → Apps → TRAY Control Deck → Uninstall. The autostart entry, firewall rules and the sensor helper task are
  removed with it.
- User data (profiles, backups) is **kept** by default; only the *Delete user data* option removes it.

## Safety rules
- The tablet can only send button ids approved on the PC; arbitrary commands or shell execution are impossible.
- Dangerous actions (shutdown, restart, sleep) run after a confirmation and a countdown, and *Cancel shutdown* stops them.
- Buttons pressed while disconnected are never stored and **never run later by themselves**.
- No input is sent to the lock screen or UAC prompts (Windows protection is never bypassed).
