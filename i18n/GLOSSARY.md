# TRAY Control Deck — i18n Glossary (ko → en)

Single vocabulary for every language file in this repository. Every term below is used exactly as listed
in `ko.json` / `en.json`, in the Android resources, in the engine's `ErrorCodes.cs` and in the NSIS installer.
Change a term here first, then everywhere.

## Product terms

| Korean | English | Notes |
|---|---|---|
| 조작대 | deck | The whole button surface on the tablet (never "control deck" inside a sentence) |
| 타일 | tile | One button cell on a deck page |
| 페이지 | page | A screen of the deck (home, media, …) |
| 매크로 | macro | A recorded sequence of actions |
| 자동화 | automation | Trigger → condition → action rules |
| 대기 화면 | ambient screen | The always-on clock/weather screen |
| 페어링 | pairing | QR code pairing between Studio and a tablet |
| 연결 | connect / connection | Verb vs. noun by position ("Connect" button, "Connection" state) |
| 적용 | apply | Pushing a new revision to the tablet ("Apply to tablet") |
| 초안 | draft | Unsaved working copy of the profile |
| 리비전 | revision | Applied profile version (`r12`) |
| 테마팩 | theme pack | A `.traytheme` package file |
| 위젯 | widget | Timer, note, weather, calendar, slides |
| 엔진 | engine | The tray-resident Windows service process |
| Studio | Studio | Never translated (product name) |
| 버튼 라이브러리 | button library | The catalog of ready-made actions |
| 센서 공급자 | sensor provider | Source of a sensor value (LHM, PDH, GPU…) |
| 검증 | validate / validation | Profile validation before applying |
| 기기 해제 | revoke device | Removing a paired tablet's trust |
| 백업 / 복구 | backup / restore | Data screen |
| 진단 | diagnostics | Logs screen and diagnostic export |
| 원격 조작 | remote control | Deck control of the PC |
| 수신 확인 | acknowledgement (ACK) | Tablet confirming a revision |

## UI wording rules

- **Sentence case** for every button, label, menu item and title: "Add tile", not "Add Tile".
  Only product names (TRAY, Studio, Windows) keep their capitals.
- No trailing periods on buttons, labels, menu items, chips, or table headers. Full sentences in
  descriptions, hints and dialogs end with a period.
- Ellipsis is the single character `…` (e.g. "Saving…"), never three dots.
- Numbers stay Latin digits in both languages; units follow the value with a non-breaking space only
  where the original Korean had no space (`72%`, `3.2 GB`, `12 ms`).
- Time is 24-hour in both languages (`14:05`); dates use the locale's own format through `Intl`
  (`2026-11-28` / `Nov 28, 2026`), never a hand-built string.
- Counts that can be 1 use a plural message: `1 tile` / `3 tiles`. Korean keeps one form.
- Safety wording is never weakened: 확인 → "Confirm", 경고 → "Warning", 위험 → "Dangerous",
  실행 전 확인 → "Confirm before running", 되돌릴 수 없음 → "This cannot be undone".

## Status vocabulary (same words everywhere)

| Korean | English |
|---|---|
| 활성 | Active |
| 일시정지 | Paused |
| 미지원 | Unsupported |
| 권한 필요 | Permission required |
| 지연 | Stale |
| 사용 불가 | Unavailable |
| 연결됨 / 연결 끊김 | Connected / Disconnected |
| 대기 중 | Waiting |
| 저장 중… | Saving… |
| 적용됨 | Applied |
| 미적용 | Not applied |
| 실패 | Failed |
| 성공 | Succeeded |

## Things that are never translated

- Protocol field names, error codes (`DEVICE_REVOKED`), IPC method names, JSON keys, log event codes.
- File names and extensions (`.traytheme`, `.trayprofile`), registry paths, ports.
- Third-party product names (Windows, WebView2, Open-Meteo, PresentMon, LibreHardwareMonitor).
- Theme names in `themes/builtin/*.json` (already English; only `description`/`tags` are localized).
