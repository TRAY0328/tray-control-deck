# Threat model (spec §18.1 mapping)

| Threat | Defence (where) | Tests |
|---|---|---|
| Unauthorised device on the same Wi-Fi | TLS + SPKI pinning (`PinnedTrustManager`), device token (server stores only an HMAC-SHA256 hash, `HostIdentity.CredentialHash`), one-time QR nonce | T004, T008 |
| Fake mDNS server | Discovery only yields address candidates; a pin/hostId mismatch is rejected | T009 |
| QR reuse or brute force | 120 s expiry, atomic single use, reissue revokes the previous code, 10/min per IP + global rate limit, PC approval required, 50-bit short code, 120 s, single use | T006, T007 |
| Duplicate or replayed commands | `requestId` UNIQUE ledger, revision check, risky work is never re-run, offline commands are not stored | T046, T047, T028 |
| Arbitrary command execution | No shell endpoint on the LAN API, only tile ids registered on the PC, scripts get structured argv/working dir/timeout, URL scheme allow-list, OS-critical processes cannot be killed | T092 |
| Hostile profile or theme pack | zip-slip / absolute path / symlink / unknown entry / compression-ratio, size and count limits, checksums, imported scripts, power actions, absolute paths and rules disabled, SVG scripts and external references refused | T081, T080 |
| Overload or slow client | 64 KiB messages, 60 messages/s, 4 sessions, 512-entry high-priority queue (overflow closes), 64-entry telemetry queue (drop-oldest), 15 s request headers | T092 |
| Credential leak | DPAPI (CurrentUser + entropy) for TLS/HMAC keys, Android Keystore AES-GCM for tokens, log masking, auth hashes and OBS passwords removed from backups, `httpToken` memory only | T091, T079 |
| Lock screen or privilege escalation | Engine runs `asInvoker`, refuses input on the lock/secure desktop, detects UIPI and fails clearly, never bypasses UAC, the sensor helper is a read-only pipe | T048, T082 |
| Lost device | Revoke on the PC: hash deleted, session closed, `DEVICE_REVOKED` | T010 |
| Exposure to the public internet | Only private/link-local/loopback origins accepted (middleware), firewall rule scoped to the private profile and local subnet, no UPnP | design |
| A malicious or compromised theme hub | https only (http only for a loopback dev hub), redirects followed by hand (max 4, no downgrade), 4 MiB / 1 MiB / 128 MiB caps, optional SHA-256 from the list, and every pack still goes through `ThemePackage.Import` (no executable content, hashes verified) and `ProfileValidator` | theme hub checks in `ThemeHubTests` |

Residual risk: an attacker on the same LAN can send a Wake-on-LAN magic packet (protocol property). Mutual TLS is not
used; authentication is token based. The Windows installer is not code signed. A theme can be visually poor even
though it cannot execute anything.
