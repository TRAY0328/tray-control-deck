# Control Deck Protocol v1

- Transport: TLS 1.2/1.3 (self-signed ECDSA P-256; trust = the QR's `spkiSha256` = base64(SHA-256(SubjectPublicKeyInfo))).
  TCP port 43728. Only private / link-local / loopback origins are accepted.
- Control messages: WebSocket `/v1/ws`, UTF-8 JSON envelopes, 64 KiB cap, nesting depth 16, non-finite numbers
  rejected, unknown types rejected, 60 messages/second rate limit.
- Schemas: `protocol/*.schema.json`, shared fixtures: `protocol/fixtures/` (both the .NET and Kotlin tests parse them).

## Envelope

```json
{"protocolVersion":1,"type":"…","messageId":"uuid","sessionId":"…","seq":N,"sentAt":"ISO8601","body":{…}}
```

## Connection order

1. `hello{protocolVersions:[1], deviceId}` → `hello.ok{protocolVersion, hostId, hostName}` + `auth.challenge{challenge}`
   (no common version → `error VERSION_MISMATCH`, then close).
2. `auth.proof{deviceId, deviceToken, challenge}` → `auth.ok{sessionId, httpToken(1 h, memory only), wol, heartbeatSec}`
   or `error{AUTH_REQUIRED|DEVICE_REVOKED}` and close.
3. Server → `profile.manifest`, `telemetry.catalog`, `app.state`, (`page.select` restore, `media.state`).
4. Heartbeat: both directions every 5 s (monotonic clock); three misses close the connection. RTT median/p95 are
   application-level values.

## HTTPS

| Path | Auth | Description |
|---|---|---|
| `GET /v1/capabilities` | none | product, hostId, version |
| `POST /v1/pair/claim` | none (one-time nonce or short code) | `{pairingId, nonce \| shortCode, deviceId, deviceName, model}` → `{status:PENDING, claimId, claimSecret}` |
| `POST /v1/pair/status` | claimSecret | `PENDING → APPROVED{deviceId, deviceToken(delivered once), wol} \| DENIED` |
| `GET /v1/profile/manifest` | Bearer httpToken | current revision and asset list |
| `GET /v1/profile/{id}/revision/{n}` | Bearer | snapshot JSON (`X-Snapshot-Sha256`) |
| `GET /v1/assets/{sha256}` | Bearer | only assets referenced by the active profile, Range supported |
| `GET /v1/media/thumb/{sha256}` | Bearer | current media album art |

## Messages

Tablet → PC: `action.invoke`, `action.query`, `action.cancel`, `action.confirm`,
`control.update`/`control.end{tileId, revision, seq, phase, value|x,y|dx,dy}`, `page.select{pageId, manual}`,
`page.pin`, `telemetry.subscribe{sensorIds[], spectrum, historySamples}`, `device.state`, `ambient.state`,
`profile.ack/nack`, `ping/pong`, `disconnect`.

PC → tablet: `profile.manifest`, `page.suggest`, `page.select`, `action.accepted/progress/result`, `control.state`,
`telemetry.catalog/snapshot/delta`, `app.state`, `media.state`, `media.spectrum`, `automation.state`, `ambient.state`,
`alert`, `error`.

## Command reliability

- The tablet sends only tileId + gesture. The PC looks up the stored action and validates it (revision mismatch →
  `REVISION_STALE`).
- Ledger: `(deviceId, requestId)` UNIQUE. A retry returns the original result (`duplicate:true`); a different payload is
  `REQUEST_CONFLICT`.
- Anything unfinished when the engine restarts becomes `UNKNOWN_OUTCOME` and is never re-run automatically. The tablet
  never stores commands while offline.
- Risky actions (`riskClass=high` or `confirm`) without `confirmed:true` → `CONFIRMATION_REQUIRED`.
- Continuous control: per-tile seq drops late input, the newest value is coalesced, a 1 s watchdog covers sliders and
  joysticks, and every key/button is released when the connection ends.

## Error codes

`windows/src/TrayDeck.Core/Protocol/ErrorCodes.cs` — code, Korean text, remedy, retryability. Every error message
carries a correlation id.

## Not part of this protocol

The online theme hub is **not** a Control Deck endpoint: it is a plain HTTPS GET against the project website
(`/api/themes`) performed by the engine, described in [THEME_HUB.md](THEME_HUB.md). It carries no device identity and
serves data only.
