# TRAY Control Deck v2.2.1 릴리스 노트 (QR 연결·무한 오류 수정)

> **2026-12-12** — v2.2.0에서 QR로 연결하면 안드로이드 앱이 붙지 않고, 화면에
> `종단간 암호화 협상에 실패했습니다`와 `원격 접속이 꺼져 있습니다`가 무한히 쌓이던 문제를 고쳤습니다.

## 무엇이 잘못됐나

- **연결 실패** — 엔진이 hello의 E2EE 제안 목록에서 자기 기본 스위트(X25519) 이름만 찾았습니다. 안드로이드 앱은
  P-256만 제안할 수 있어(Conscrypt 제약) 폰이 "암호화를 원하지 않는 기기"로 판정됐고, PC는 평문으로 세션을
  온라인 처리하면서 E2EE 솔트는 그대로 내려줬습니다. 앱은 솔트를 받고 핸드셰이크를 시작했고, 서버는
  `E2EE_FAILED`로 연결을 닫았습니다. QR 페어링은 성공했지만 세션이 서지 않았습니다.
- **무한 오류 토스트** — 그 거부가 앱에서 치명 오류로 처리되지 않았고, 세션이 끝날 때마다 백오프를 초기화해
  0.5초 간격으로 재연결했습니다. `remote.state`와 `error`는 값 변화·중복과 무관하게 매번 토스트를 띄웠습니다.

## 고친 것

- 지원 스위트(`X25519`, `P-256`)에서 협상하고, E2EE 솔트는 지원 스위트를 실제로 제안한 기기에만 전달합니다.
- `e2ee.ready`·원격 상태 JSON이 실제 협상된 스위트를 보고합니다.
- E2EE 거부는 재시도 불가 오류로 처리해 재연결 루프를 멈춥니다(재시도 버튼·앱 재진입 시 1회 재시도).
- 20초 이상 유지된 세션만 백오프를 초기화하고, 같은 토스트는 10초에 한 번, `remote.state`는 값이 바뀔 때만 표시합니다.
- 앱은 PC가 솔트와 지원 스위트를 함께 알려 줄 때만 핸드셰이크를 시작합니다.

## 업그레이드

- APK `versionCode 15` / `versionName 2.2.1` — 2.2.0 앱은 새 APK로 한 번 교체하면 됩니다.
- OTA 번들 `tray-deck-web-bundle-2.2.1.zip` (화면·테마·언어팩만 바뀌는 일반 업데이트).
- 프로토콜 v1, 기존 페어링과 조작대는 그대로입니다.

## 검증

- 신규 회귀 테스트 4개(`DeckV221QrPairTests`): P-256만 제안하는 기기가 실제 TLS에서 핸드셰이크를 끝내고 암호화
  ping/pong까지 통과, 평문 LAN 기기는 솔트 없이 정상, 모르는 스위트만 제안하면 E2EE로 치지 않음 — 전부 통과.
- 전체 .NET 스위트: 수정 전 302 통과/13 실패 → 수정 후 306 통과/13 실패(실패 목록 동일 = 회귀 없음).
- 설치 파일·Linux/macOS 호스트·APK 4종은 이 태그에서 GitHub Actions가 빌드합니다.

## 정직한 경계

- 실제 안드로이드 기기로 QR 흐름을 다시 시험하지는 못했습니다. 폰이 보내는 것과 동일한 제안(P-256 전용)을 하는
  C# 덱과 실제 엔진의 TLS 연결로 검증했으니, 태블릿·폰에서 QR을 다시 찍어 화면 상태를 확인해 주세요.
- Windows 설치 파일과 APK는 코드 서명이 없어 SmartScreen 경고가 날 수 있습니다.
- v2.2.0에서 미검증으로 밝힌 항목(실제 cloudflared.exe, 대칭형 NAT 통과, 안드로이드 P2P 클라이언트)은 그대로입니다.

## 자산

`TRAY_Control_Deck_Setup.exe`, `TRAY_Control_Deck_Setup_EN.exe`, `TRAY_Control_Deck_Tablet.apk`,
`TRAY_Control_Deck_Tablet_EN.apk`, `TRAY_Control_Deck_Phone.apk`, `TRAY_Control_Deck_Phone_EN.apk`,
`TRAY_Control_Deck_Linux_x64.tar.gz`, `TRAY_Control_Deck_macOS_arm64.tar.gz`, `tray-deck-web-bundle-2.2.1.zip`,
`TRAY_Control_Deck_Source_v2.2.1.zip`, `SHA256SUMS.txt`.
