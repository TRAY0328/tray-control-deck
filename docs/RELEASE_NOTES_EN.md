# TRAY Control Deck v2.2.1 — QR pairing fix (E2EE suite negotiation)

**v2.2.0 could pair over QR and then never connect: the Android app stayed on screen with two errors repeating
forever — “End-to-end encryption could not be negotiated” (`E2EE_FAILED`) and “Remote access is turned off on the PC”
(`remote.state`). Both symptoms came from one bug, plus a reconnect loop that had no brake.**

Native build: `versionCode 15` / `versionName 2.2.1`. The OTA bundle is `tray-deck-web-bundle-2.2.1.zip`. Protocol v1,
existing pairings and decks are unchanged; a 2.2.0 app takes this fix by installing the new APK once.

## Root cause 1 — the engine misread the deck's E2EE offer (no connection)

The server looked for **its own preferred suite name (X25519)** in the deck's `hello` offer list. The Android app can
only run P-256 (Conscrypt has no X25519 on the supported API levels), so every phone was judged “this deck does not
want encryption”: the PC marked the session online in plaintext while still handing out the per-device E2EE salt in
`auth.ok`. The app took the salt, started the handshake, and the server answered `E2EE_FAILED` and closed the link
because its own flag said E2EE had not been offered. QR pairing itself succeeded; the session never came up.

Fix — `E2eeSuite.NegotiateSuite` picks the first suite from the supported list (`X25519`, `P-256`) that the deck
actually offered. The salt is only sent to a deck that offered a usable suite, a handshake whose suite was not offered
is refused with the same error instead of a silent downgrade, and `e2ee.ready` and the remote status JSON now report the
suite that was really negotiated instead of the engine's preference.

## Root cause 2 — the reconnect loop had no brake and repeated every banner

The refusal above never reached the app as a fatal error:

1. `Outcome.ENDED` called `backoff.reset()`, so the deck reconnected 0.5 s later, forever, with no growing delay.
2. `remote.state` raised a toast on every session start regardless of whether anything changed.
3. `error` frames raised a toast every time, with no de-duplication.

Together that produced the recorded stack of alternating messages.

Fix — `E2EE_FAILED` / `E2EE_REQUIRED` / `E2EE_STATE` now count as non-retryable: the deck shows one error and stops
retrying (the retry button, or reopening the app, makes one fresh attempt). The backoff is reset only by a session that
stayed up for 20 seconds or more. Identical toasts are dropped within a 10-second window, and `remote.state` only
speaks when the value actually changes.

The deck also starts a handshake only when the PC hands out both a salt and a suite this build can run, so an older PC
or a plaintext LAN session is never dragged into a handshake that cannot finish.

## Verification

- **4 new regression tests** (`DeckV221QrPairTests`): a P-256-only deck receives the salt and suite, finishes the
  handshake over real TLS and exchanges an encrypted ping/pong; a plaintext LAN deck stays online with no salt; a deck
  offering only an unknown suite is not treated as encrypted and starts no handshake. All four pass.
- Full .NET suite: 306 pass / 13 fail after the change versus 302 pass / 13 fail on the untouched v2.2.0 tree — the
  failing set is identical (this Linux workroom cannot run the Windows-platform tests or the repository fixture path),
  so there is no regression. CI re-runs the suite on Windows.
- Installers, the Linux/macOS hosts and the four APKs are built by GitHub Actions from this tag.

## Known limits, stated plainly

- A real Android device has **not** been used to re-test the QR flow here: the negotiation and handshake are verified
  with a C# deck that reproduces the phone's exact offer (P-256 only) and against the real engine over TLS. Please
  re-scan the QR on the tablet/phone and report what the app shows.
- The Windows installers and APKs remain **unsigned** (no code-signing certificate), so SmartScreen may warn.
- Everything v2.2.0 listed as untested stays untested: a real `cloudflared.exe`, symmetric-NAT traversal, and the
  Android P2P client (still not part of this release — phones use LAN direct or the tunnel, both E2EE).

## Assets

`TRAY_Control_Deck_Setup.exe`, `TRAY_Control_Deck_Setup_EN.exe`, `TRAY_Control_Deck_Tablet.apk`,
`TRAY_Control_Deck_Tablet_EN.apk`, `TRAY_Control_Deck_Phone.apk`, `TRAY_Control_Deck_Phone_EN.apk`,
`TRAY_Control_Deck_Linux_x64.tar.gz`, `TRAY_Control_Deck_macOS_arm64.tar.gz`, `tray-deck-web-bundle-2.2.1.zip`,
`TRAY_Control_Deck_Source_v2.2.1.zip` and `SHA256SUMS.txt`.
