# TRAY Control Deck v2.2.0 — remote access (P2P, account-free tunnel, end-to-end encryption)

**Operate the PC you left running at home from anywhere. There is no central server: no relay and no login server run
by the developer. P2P connects over public STUN with a one-time QR invite; when that is blocked the engine starts an
account-free Cloudflare Quick Tunnel. Every command is end-to-end encrypted between the PC and the deck, so even the
tunnel provider sees only ciphertext.**

Native build: `versionCode 14` / `versionName 2.2.0`. The OTA bundle requires **minimum native 2.2.0**, because the
tunnel and the E2EE layer live in the native engine: a 2.1.x app has to be replaced once with the new installer.

## Encryption

- `Security/X25519.cs` implements RFC 7748 directly (with a P-256 fallback suite); the session key runs
  X25519 → HKDF-SHA256 → AES-256-GCM with a key per direction, a 4-byte prefix plus an 8-byte counter nonce and a
  128-frame replay window.
- The handshake is a two-way proof signed with the pairing secret (derived from the device token and a per-device
  salt), so a man in the middle or a downgrade cannot slip in. Both screens show an **8-digit confirmation code** and a
  26-character key fingerprint to compare by eye.
- A plaintext frame on a protected link is answered with `E2EE_STATE` and the link is closed.

## Tunnel

`cloudflared tunnel --url https://127.0.0.1:<port> --no-tls-verify --no-autoupdate` runs as a supervised child process:
locate the binary, start it, parse the public address, wait for readiness, watch it every 30 seconds, restart with
exponential backoff (up to five attempts) and clean up on exit. Without the binary the state says `missing` honestly
and shows where to download it.

## P2P

Public STUN yields the public mapping that a one-time, expiring QR invite carries; the deck punches UDP and rides its
own trust layer (fragmentation, sequence numbers, cumulative ACKs, retransmission, HMAC-authenticated control packets)
under the E2EE frames.

## Switching and UI

`RemoteAccessManager` governs LAN → P2P → tunnel and pushes state and the NAT verdict to Studio and the deck. A remote
session drops into saver mode automatically (mini-view 5 fps, 45%, 640 px). Studio's connect view gains the remote card
(mode badge, tunnel address and QR, P2P invite QR, NAT verdict, E2EE fingerprint and confirmation code, a link badge per
session); the deck gains a 🔒 link badge and the confirmation-code sheet. 61 new i18n keys in four languages.

## Kept from v2.1.1

The five security fixes from v2.1.1 — path escape on `/deck` and `/studio`, the studio token and CSRF/DNS-rebinding
checks on `/api/studio`, `profile.edit` injection, imported decks and presets, and the Home Assistant token — remain in
place with their regression tests.

## Verification

- **315/315** .NET tests (276 existing + 39 new): E2EE round trips, replay window, tamper rejection, tunnel opacity
  (the relay sees only `e2ee.data`), P2P session negotiation, LAN→P2P→tunnel switching, saver mode.
- **18/18** C#↔JS E2EE interop: the browser web deck encrypts and decrypts with the same keys and nonces.
- Studio connect view and web deck rendered in real Chromium (Playwright): 24 screens, zero JavaScript errors; the i18n
  catalogue gate and the OTA bundle `--check` pass.
- Windows installers, the Linux/macOS hosts and the four APKs are built by GitHub Actions from this tag.

## Known limits, stated plainly

- A real Windows `cloudflared.exe`, a real Android device and traversal of a symmetric NAT were **not** tested here. The
  tunnel manager is verified against a fake child process and P2P over loopback with a 15% loss simulation.
- The **Android app has no P2P client in this release**: it does remote control over LAN direct and the tunnel (E2EE).
  P2P runs on the PC (Windows) side.
- Remote-path performance (RTT, frame rate) has not been measured; it needs a real connection.
- The Windows installers and the APKs are **unsigned** (no code-signing certificate), so SmartScreen may warn.

## Assets

`TRAY_Control_Deck_Setup.exe`, `TRAY_Control_Deck_Setup_EN.exe`, `TRAY_Control_Deck_Tablet.apk`,
`TRAY_Control_Deck_Tablet_EN.apk`, `TRAY_Control_Deck_Phone.apk`, `TRAY_Control_Deck_Phone_EN.apk`,
`TRAY_Control_Deck_Linux_x64.tar.gz`, `TRAY_Control_Deck_macOS_arm64.tar.gz`, `tray-deck-web-bundle-2.2.0.zip`,
`TRAY_Control_Deck_Source_v2.2.0.zip` and `SHA256SUMS.txt`.
