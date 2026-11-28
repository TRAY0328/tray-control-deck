# TRAY Control Deck

[![License: MIT](https://img.shields.io/badge/license-MIT-3CCB7F.svg)](#라이선스)
[![Version](https://img.shields.io/badge/version-1.1.0-5B8CFF.svg)](CHANGELOG.md)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2B%20%7C%20Android%2010%2B-3FD6E0.svg)](DEVICE_COMPATIBILITY.md)
[![Protocol](https://img.shields.io/badge/protocol-v1-B26BFF.svg)](docs/protocol.md)
[![Automated tests](https://img.shields.io/badge/automated%20tests-57%20.NET%20%2B%2010%20Android-3CCB7F.svg)](evidence/TEST_REPORT.md)
[![Device tests](https://img.shields.io/badge/real--device%20tests-not%20run-orange.svg)](docs/KNOWN_LIMITATIONS.md)

**Windows PC를 Android 태블릿 스트림덱 + 실시간 모니터로.** 외부 서버·회원가입·인터넷 없이, 같은 LAN에서 TLS로 직접 연결합니다.

[English user manual](docs/README_EN.md) · [한국어 사용 설명서](docs/README_KO.md) · [공식 홈페이지](https://tray-control-deck.pages.dev) · [변경 기록](CHANGELOG.md)

---

## 한눈에

| 구성 | 파일 | 역할 |
|---|---|---|
| **Engine** | `TrayControlDeck.Engine.exe` (트레이 상주) | 버튼 실행, 센서 수집, 태블릿 연결, SQLite 저장 |
| **Studio** | `TrayControlDeck.Studio.exe` | 페이지·버튼·센서·매크로·자동화·테마 편집 (HTML UI / WebView2) |
| **Player** | `TRAY_Control_Deck.apk` | 태블릿 조작대·대기 화면·영상 재생 (로컬 HTML UI) |

태블릿은 **PC에 등록된 타일 ID와 제스처만** 보냅니다. 셸 문자열을 실행하는 LAN 엔드포인트는 없고, 오프라인 중 누른 버튼은 저장되지 않으며 재연결 후 자동 실행되지 않습니다.

## 현재 상태 (2026-11-28 · v1.1.0)

| 항목 | 결과 | 근거 |
|---|---|---|
| .NET xUnit (Core·서버·E2E) | **57 / 57 통과** | [`evidence/logs/dotnet-tests.txt`](evidence/logs/dotnet-tests.txt) |
| Android JVM 단위 테스트 / lint(release) | **10 / 10 통과 / 오류 0** | [`evidence/logs/`](evidence/logs/) |
| Android ↔ .NET 상호운용 (TLS·페어링·동기화·명령·센서·재연결) | **1 / 1 통과** (`INTEROP OK`) | [`evidence/logs/interop-android-vs-dotnet.txt`](evidence/logs/interop-android-vs-dotnet.txt) |
| HTML UI 렌더링 (Chromium · 모의 데이터) | JS 오류 **0** — 앱 11장면, Studio 18장면 | [`evidence/ui-preview/`](evidence/ui-preview/), [`evidence/studio-preview/`](evidence/studio-preview/) |
| **실기기(Windows PC · 태블릿) 시험** | **수행되지 않음 (BLOCKED)** | [`evidence/TEST_REPORT.md`](evidence/TEST_REPORT.md) |

> **정직하게**: 자동 테스트는 실제 TLS·SQLite·파일 I/O·프로토콜 코드 경로를 검증했지만, Windows 전용 API(SendInput·Core Audio·GSMTC·PDH·NVML·DDC/CI·전원·트레이·WPF)와 Android 실기기 동작은 **컴파일 또는 Chromium 미리보기까지만** 확인했습니다. 성능 수치(RTT·FPS·CPU·RAM)도 측정하지 않았습니다. 자세한 목록은 [`docs/KNOWN_LIMITATIONS.md`](docs/KNOWN_LIMITATIONS.md).

### 다음 버전 — 다국어 지원 (v1.2.0-dev, 미배포)

`main` 소스에는 한국어·영어 UI가 반영되어 있습니다: Studio HTML UI 사전 **790개**, Android 플레이어 UI 사전 **109개**, Android 네이티브 리소스 **80개**, 엔진·WPF 셸·검증기 **74개** 문구. `scripts/verify-i18n.py`가 키 누락·고아·자리표시자·JS 문법·리소스 정합을 검사해 **0 failure**로 통과합니다.
다만 이 기능으로 빌드한 설치 파일·APK는 아직 없고 실기기 검증도 하지 않았으므로 **릴리스로 표기하지 않습니다.** 위 표의 산출물·체크섬은 모두 v1.1.0 기준입니다. 구조·문구 추가 절차·알려진 범위: [`docs/I18N.md`](docs/I18N.md) · 변경 요약: [`CHANGELOG.md`](CHANGELOG.md)의 *Unreleased* 절.

## 설치 파일과 체크섬

v1.1.0 빌드 산출물의 SHA-256입니다. 값은 빌드 로그([`evidence/logs/interop-android-vs-dotnet.txt`](evidence/logs/interop-android-vs-dotnet.txt))에 기록된 그대로이며, 배포 시에는 GitHub Releases의 `SHA256SUMS.txt`를 기준으로 삼으세요.

| 산출물 | SHA-256 | 서명 |
|---|---|---|
| `TRAY_Control_Deck_Setup.exe` | `4cea36dbb349d72bdf22f0edbb553ff00fa9d7ff075fb681325d14ead3f61859` | **없음** (코드 서명 인증서 미사용 → SmartScreen 경고 가능) |
| `TRAY_Control_Deck.apk` | `5f57a56e95586d88e0b6cff2d03912ef9c3612fac2f263ddcf54ca1b1809b838` | APK Signature Scheme v2, 개발자 릴리스 키(RSA-4096) |

```powershell
# Windows
Get-FileHash .\TRAY_Control_Deck_Setup.exe -Algorithm SHA256
```

```bash
# macOS / Linux
sha256sum TRAY_Control_Deck.apk
```

APK는 v1.0.0과 **같은 서명 키**로 서명되어 덮어쓰기 업데이트가 가능합니다(versionCode 2). 서명 키를 잃으면 같은 앱으로 업데이트할 수 없습니다.

## 스크린샷 — 미리보기(개발 스튜디오 캡처)

아래 이미지는 **실기기 캡처가 아닙니다.** Linux 빌드 컨테이너의 Chromium에서 모의 데이터로 렌더링한 미리보기이며, 실제 앱·Studio는 엔진의 실제 데이터만 표시합니다. 생성 스크립트: [`windows/ui-preview/shoot.js`](windows/ui-preview/shoot.js), [`android/ui-preview/shoot.js`](android/ui-preview/shoot.js).

| Studio — 홈 | Studio — 편집기 | 앱 — 태블릿 조작대 |
|---|---|---|
| ![Studio 홈](evidence/studio-preview/01-home.png) | ![Studio 편집기](evidence/studio-preview/03-editor-tile.png) | ![앱 조작대](evidence/ui-preview/deck-main-tablet.png) |
| **Studio — 센서** | **앱 — 미디어** | **앱 — 페어링(폰)** |
| ![Studio 센서](evidence/studio-preview/06-sensors.png) | ![앱 미디어](evidence/ui-preview/deck-media-tablet.png) | ![앱 페어링](evidence/ui-preview/pair-phone.png) |

전체 장면: [Studio 18장면](evidence/studio-preview/) · [앱 11장면](evidence/ui-preview/). 실기기 검증이 끝나면 실제 캡처로 교체하고, 이 문서의 표현도 함께 고칩니다.

## 주요 기능

- **무선 직접 연결** — 같은 LAN에서 TLS 1.2/1.3. QR 1회 페어링(256-bit nonce, 120초, 1회용) + 카메라 없는 수동 페어링(50-bit 단기 코드 + SPKI 지문 26자). 자동 재연결은 0.5→30초 백오프, 네트워크 복구 시 즉시 재시도, mDNS 재탐색.
- **6개 기본 페이지** — MAIN / SYSTEM / MEDIA / DEV / GAMING / POWER. 페이지 추가·삭제·복제·순서, 격자 1~12, 스와이프 전환 5종.
- **52종 액션** — 앱·URL·파일·단축키·텍스트·마우스·오디오·미디어·OBS·스크립트·매크로·디스플레이·전원·WOL. 매크로 엔진과 결정론적 자동화 규칙.
- **실측 센서** — PDH(CPU·RAM·디스크·GPU Engine), 네트워크, 프로세스, NVML, LibreHardwareMonitor(관리자 읽기 전용 도우미), PresentMon(FPS·1% LOW). 미지원 항목은 `0`이 아니라 `null` + `UNSUPPORTED`로 표시.
- **미디어** — 이미지/GIF/SVG/영상 타일, 태블릿 오프라인 재생(해시 검증 캐시), PC 미디어 제어(GSMTC), 음악 시각화(동의 시).
- **4종 내장 테마 + 사용자 테마** — 토큰 기반(색·반경·간격·그림자·글로우·RGB·모션). 대기 화면(시계/센서/미디어/사진/영상), 야간·저전력·과열 대응.
- **안전한 복구** — 로컬 자동 백업(최근 7일 + 4주), `.traydeck` 내보내기/가져오기, 가져온 스크립트·전원 동작·규칙은 검토 후 수동 활성화.

## 빠른 시작 (5분)

1. **같은 공유기**에 PC와 태블릿을 연결하고, Windows 네트워크 프로필을 **개인**으로 설정합니다.
2. PC에 `TRAY_Control_Deck_Setup.exe`를 설치합니다. SmartScreen이 뜨면 해시를 확인한 뒤 *추가 정보 → 실행*.
3. 태블릿에 `TRAY_Control_Deck.apk`를 설치합니다(출처를 알 수 없는 앱 허용은 해당 파일 앱에만).
4. Studio → **연결 · 기기** → **QR 코드 만들기** → 태블릿 앱에서 스캔 → PC의 승인 창에서 **예**.
5. Studio에서 페이지·타일을 편집하고 **태블릿에 적용**(Ctrl+S). 태블릿에서 좌우로 밀어 페이지를 넘깁니다.

전체 절차(설치·페어링·편집·영상·자동 시작·WOL·문제 해결): **[한국어 사용 설명서](docs/README_KO.md)** · **[English manual](docs/README_EN.md)**.

## 아키텍처

```
Windows 로그인 세션 (일반 권한)                         Android 태블릿
┌───────────────────────────────┐                     ┌──────────────────────────────┐
│ TrayControlDeck.Studio        │  named pipe (SID)   │ TRAY_Control_Deck.apk        │
│  WPF + WebView2 (HTML UI)     │◀───────────────────▶│  WebView (로컬 HTML UI)       │
└───────────────────────────────┘  JSON-lines IPC     │  DeckClient (Kotlin/OkHttp)  │
┌───────────────────────────────┐                     │  Keystore · 원자적 캐시       │
│ TrayControlDeck.Engine (트레이)│                     └──────────────┬───────────────┘
│  Kestrel HTTPS/WSS :43728     │◀════ TLS 1.2/1.3, SPKI pin ════════┘
│  SQLite · 자산 sha256 · 원장   │
└──────────────┬────────────────┘
               │ 사용자 SID 전용 파이프 (읽기 전용)
┌──────────────▼────────────────┐
│ SensorHelper (관리자, 선택)    │  LibreHardwareMonitor 스냅샷
└───────────────────────────────┘
```

| 프로젝트 | TFM | 역할 |
|---|---|---|
| `TrayDeck.Core` | net10.0 (크로스 플랫폼) | 프로토콜·모델·검증, SQLite, 페어링/인증/TLS, Kestrel 서버, 명령 원장, 액션·매크로·규칙·경고, 센서 허브, 백업, mDNS, IPC |
| `TrayDeck.Platform.Windows` | net10.0-windows10.0.19041 | SendInput, Core Audio, WASAPI, GSMTC, DDC/CI·WMI, 전원, 셸, 앱 카탈로그, DPAPI, PDH/네트워크/프로세스/NVML/LHM/PresentMon |
| `TrayDeck.Engine` | WinExe | 단일 인스턴스, 트레이, 페어링 승인, Windows 전용 IPC |
| `TrayDeck.Studio` | WPF + WebView2 | 13개 화면, undo/redo, 자동 저장, 적용. WebView2가 없으면 클래식 WPF 화면 |
| `TrayDeck.SensorHelper` | WinExe(관리자) | 읽기 전용 센서 스냅샷 파이프 (명령 수신 없음) |
| `TrayDeck.DevHost` | net10.0 | **테스트 전용** 헤드리스 호스트. 배포하지 않음 |

데이터 흐름: 편집 → `profile.saveDraft` → `profile.apply` → 검증 → revision 커밋 → manifest 브로드캐스트 → 태블릿이 SHA-256 확인 후 자산 동기화 → 원자 전환 → `profile.ack`. 탭은 `action.invoke{tileId, gesture, requestId}` → 원장 UNIQUE 검사 → `action.accepted` → OS 호출 → `action.result`. 상세: [`docs/architecture.md`](docs/architecture.md).

## 프로토콜 요약

- TLS 1.2/1.3, 자체 서명 ECDSA P-256, **신뢰 = QR의 `spkiSha256`**. 포트 TCP 43728, 사설/링크로컬/루프백 원본만 허용.
- WebSocket `/v1/ws`, UTF-8 JSON 봉투, 64 KiB 상한, 중첩 16, 비유한 숫자 거부, 초당 60개 제한.
- `hello` → `auth.challenge` → `auth.proof` → `auth.ok{sessionId, httpToken(1h, 메모리 전용)}` → `profile.manifest`·`telemetry.catalog`·`app.state`.
- `(deviceId, requestId)` UNIQUE 원장. 같은 요청 재전송은 기존 결과(`duplicate:true`), 다른 payload는 `REQUEST_CONFLICT`. 크래시 후 미완료 명령은 `UNKNOWN_OUTCOME`이며 재실행하지 않습니다.
- 스키마: [`protocol/*.schema.json`](protocol/), 공용 fixture: [`protocol/fixtures/`](protocol/fixtures/). .NET과 Kotlin 테스트가 **같은 fixture**를 파싱합니다.

전체 메시지·오류 코드·HTTPS 경로: [`docs/protocol.md`](docs/protocol.md).

## 보안 원칙

- **외부 노출 없음**: 인터넷 포트 포워딩·UPnP 없음. Kestrel은 사설/링크로컬/루프백 원본만 수락.
- **인증서 고정**: QR의 SPKI SHA-256과 다른 서버는 TLS 단계에서 거부. 가짜 mDNS 응답만으로는 연결되지 않습니다.
- **자격증명 보호**: Windows DPAPI(CurrentUser + entropy), Android Keystore AES-GCM. 서버는 기기 토큰의 HMAC-SHA256 해시만 저장. `httpToken`은 메모리 전용.
- **최소 권한**: 엔진은 `asInvoker`. UAC·UIPI·잠금 화면을 우회하지 않으며, 잠금/보안 데스크톱에서는 입력을 거부합니다. 관리자 센서는 별도 읽기 전용 프로세스.
- **명령 재실행 금지**: 오프라인 중 명령 미적재, 재연결 후 자동 실행 없음, 위험 동작은 확인 필수.
- **악성 프로필 방어**: zip-slip·절대 경로·심볼릭 링크·압축 폭탄 거부, SVG 스크립트/외부 참조 거부, 가져온 스크립트·전원·규칙 기본 비활성.
- **로그 마스킹**: 백업·로그에서 인증 해시와 OBS 비밀번호를 제거합니다.

위협 모델과 잔여 위험: [`docs/threat-model.md`](docs/threat-model.md) · 취약점 제보: [`SECURITY.md`](SECURITY.md).

## 저장소 구조

```
windows/    TrayControlDeck.sln — Core · Platform.Windows · Engine · Studio · SensorHelper · DevHost(테스트 전용) · tests
android/    Gradle 8.14.3, AGP 8.13.0, Kotlin 2.2.20, Compose BOM 2025.10, minSdk 29 / target 36
protocol/   JSON Schema + 공용 fixture
installer/  setup.nsi (NSIS 3)
scripts/    build-all.sh · interop-test.sh · *.ps1 (Windows용 빌드 계약)
evidence/   TEST_REPORT.md · capability-report.json · device-matrix.md · logs/ · 미리보기 캡처
docs/       사용 설명서(KO/EN) · 아키텍처 · 프로토콜 · 위협 모델 · 알려진 제한 · 릴리스 노트
third_party/presentmon/  PresentMon 2.4.1 (MIT) + 출처
```

## 빌드와 테스트

**요구 사항** — .NET SDK 10.0.x, JDK 17+, Android SDK(platform 36, build-tools 36.0.0), NSIS 3(`makensis`). Windows에서 빌드할 때는 PowerShell 7 권장. Linux에서도 Windows 앱을 빌드할 수 있도록 `EnableWindowsTargeting`이 켜져 있습니다.

```bash
# Linux/macOS — 실제 릴리스에 사용한 전체 빌드
scripts/build-all.sh
# → dotnet test(57) → win-x64 self-contained publish → NSIS → Android test/lint/assembleRelease
# → Kotlin↔.NET 상호운용 → dist/SHA256SUMS.txt

# 상호운용만
scripts/interop-test.sh
```

```powershell
# Windows
.\scripts\test-all.ps1
.\scripts\build-windows.ps1 -Configuration Release -Runtime win-x64
.\scripts\build-android.ps1
.\scripts\package.ps1
.\scripts\verify-release.ps1
```

APK 릴리스 서명에는 `signing/keystore.properties`와 `signing/tray-release.jks`가 필요합니다(저장소에 포함하지 않음). **키를 잃으면 같은 앱으로 업데이트할 수 없으니** 안전하게 보관하세요. 새 키를 만들어 기존 설치본을 덮어쓰지 마세요.

개발 환경·브랜치/커밋 규칙·프로토콜 스키마 변경 절차·PR 체크리스트: [`CONTRIBUTING.md`](CONTRIBUTING.md).

## 문서 지도

| 문서 | 내용 |
|---|---|
| [`docs/README_KO.md`](docs/README_KO.md) | 한국어 전체 사용 설명서 (설치 → 페어링 → 편집 → 영상 → WOL → 문제 해결) |
| [`docs/README_EN.md`](docs/README_EN.md) | English full user manual |
| [`docs/architecture.md`](docs/architecture.md) | 모듈·데이터 흐름·HTML UI 경계 |
| [`docs/protocol.md`](docs/protocol.md) | 봉투·연결 순서·HTTPS 경로·메시지·신뢰성 |
| [`docs/threat-model.md`](docs/threat-model.md) | 위협 → 방어 → 시험 대응표 |
| [`docs/KNOWN_LIMITATIONS.md`](docs/KNOWN_LIMITATIONS.md) | 미검증·조건부 기능·설계상 대체 |
| [`docs/I18N.md`](docs/I18N.md) | 다국어(ko/en) 구조·문구 추가 절차·검증·알려진 범위 |
| [`evidence/TEST_REPORT.md`](evidence/TEST_REPORT.md) | T001–T095 판정과 실기기 체크리스트 |
| [`CHANGELOG.md`](CHANGELOG.md) | 버전별 변경 + ADR(결정 기록) |
| [`DEVICE_COMPATIBILITY.md`](DEVICE_COMPATIBILITY.md) | 기기별 검증 상태 |
| [`SECURITY.md`](SECURITY.md) | 위협 모델 요약·취약점 제보 |
| [`CONTRIBUTING.md`](CONTRIBUTING.md) | 기여 절차 |
| [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md) | 행동 강령 (KO/EN) |
| [`LICENSES/THIRD_PARTY_NOTICES.md`](LICENSES/THIRD_PARTY_NOTICES.md) | 제3자 구성요소 고지 |

## 로드맵

일정은 확정되지 않았습니다. 아래는 **계획**이며, 완료 전에는 완료로 표기하지 않습니다.

- **v1.2 — 다국어(ko/en)**: 소스 반영·정적 검증 완료(위 *다음 버전* 참고). Windows·태블릿 실기기에서 언어 전환을 확인한 뒤 릴리스합니다.
- **v1.2 — 실기기 검증 우선**: T001–T095 체크리스트 수행(Windows 11 + Galaxy Tab S6 Lite), WebView2 실동작, 실제 센서 값 대조, 영상 코덱·재생, WOL(S3/S4/S5), 24시간 안정성, 성능 실측(RTT·FPS·CPU·RAM).
- **v1.2 — 문서·배포**: GitHub Releases에 서명된 체크섬과 함께 산출물 게시, 실기기 캡처로 스크린샷 교체.
- **이후(검증 후)**: Wi-Fi Direct는 실기기 호환이 입증될 때만 노출, Wi-Fi 신호 세기 센서, 테마 공유/갤러리, 이미지 크롭·영상 썸네일.
- **하지 않을 것**: 외부 서버·계정·클라우드 동기화, LAN API를 통한 임의 셸 실행, UAC/잠금 화면 우회, 검증되지 않은 기능의 "완성" 표기.

## 기여

이슈와 PR을 환영합니다. 버그 제보에는 **빌드 SHA-256, Windows/Android 버전, 기기 모델, 재현 절차, 로그**(`%LOCALAPPDATA%\TRAY\ControlDeck\logs\engine.log`)를 포함해 주세요. 보안 문제는 공개 이슈 대신 [SECURITY.md](SECURITY.md)의 비공개 경로를 사용해 주세요.

## 라이선스

**MIT License** — Copyright (c) 2026 TRAY. 전체 문구는 [LICENSE](LICENSE).
제3자 구성요소는 각 라이선스를 따릅니다: [LICENSES/THIRD_PARTY_NOTICES.md](LICENSES/THIRD_PARTY_NOTICES.md).

TRAY Control Deck은 개인 프로젝트이며 Windows·Android·LibreHardwareMonitor·PresentMon 등 제3자 프로젝트와 제휴 관계가 없습니다.
