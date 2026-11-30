# TRAY CONTROL DECK

<p>
  <a href="https://tray-control-deck.pages.dev"><b>공식 홈페이지 →</b></a> &nbsp;·&nbsp;
  <a href="https://github.com/traydev0328/tray-control-deck/releases/latest">최신 릴리스 내려받기 →</a> &nbsp;·&nbsp;
  <a href="docs/README_KO.md">사용 설명서</a> &nbsp;·&nbsp;
  <a href="https://tray0328.github.io">작업 허브</a> &nbsp;·&nbsp;
  <a href="https://www.youtube.com/@tray-t1j">YouTube</a>
</p>

<p>
  <a href="https://tray-control-deck.pages.dev"><img src="https://raw.githubusercontent.com/traydev0328/tray-control-deck-website/main/public/images/screens/en/deck-main.webp" alt="태블릿 덱 화면" width="32%"></a>
  <a href="https://tray-control-deck.pages.dev"><img src="https://raw.githubusercontent.com/traydev0328/tray-control-deck-website/main/public/images/screens/en/deck-gauges.webp" alt="PC 계기판" width="32%"></a>
  <a href="https://tray-control-deck.pages.dev"><img src="https://raw.githubusercontent.com/traydev0328/tray-control-deck-website/main/public/images/screens/en/deck-editor.webp" alt="가변 그리드 에디터" width="32%"></a>
</p>

Windows 11 PC ↔ Android 태블릿 스트림덱 + 실시간 PC 모니터링. 외부 서버·회원가입 없이 같은 LAN에서 TLS로 직접 연결합니다.

## 30초 설치

1. [Releases › Latest](https://github.com/traydev0328/tray-control-deck/releases/latest)에서 `TRAY_Control_Deck_Setup.exe`(Windows)를 실행합니다. 코드 서명이 없어 SmartScreen 경고가 뜰 수 있습니다 → **추가 정보 → 실행**.
2. 같은 릴리스의 `TRAY_Control_Deck_Tablet.apk`(태블릿) 또는 `TRAY_Control_Deck_Phone.apk`(폰)를 Android 10+ 기기에 설치합니다.
3. PC 앱에서 **QR 페어링**을 열고, 기기 앱으로 스캔합니다. 같은 LAN이면 TLS로 바로 연결되고, 계정·중계 서버는 없습니다.
4. 처음 화면에서 덱 페이지를 고르고, Studio에서 버튼·테마를 편집합니다. 더 자세한 단계는 [사용 설명서](docs/README_KO.md).

| 받을 것 | 파일 | 대상 |
|---|---|---|
| Windows 설치본 | `TRAY_Control_Deck_Setup.exe` | Windows 10/11 x64 |
| 태블릿 앱 | `TRAY_Control_Deck_Tablet.apk` | Android 10+ 태블릿 |
| 폰 앱 | `TRAY_Control_Deck_Phone.apk` | Android 10+ 폰 |
| OTA 웹 번들 | `tray-deck-web-bundle-2.1.1.zip` | 앱에서 자동/수동 업데이트 |
| 소스 | `TRAY_Control_Deck_Source_v2.1.1.zip` | 직접 빌드·감사 |

무결성 확인: 각 릴리스의 `SHA256SUMS.txt`와 대조하세요. Windows EXE는 코드 서명이 없고, APK는 개발자 릴리스 키로 서명되어 있습니다.

**v2.1.0** — 말하고, 휘두르고, 파일까지: 음성 명령 · 자이로 에어마우스·PPT 레이저 · 원격 파일 탐색기·PC 잠금 ·
덱 프리셋 마켓플레이스(공식 8종) · 스탠바이 시계·포모도로 · 게임 쿨다운 덱 · OBS 컨트롤 센터 · 가변 그리드 에디터 ·
충전·배터리 자동 트리거. v2.0.0의 PC 라이브 기능 9가지: 실행 앱 자동 전환 · 클립보드/이미지 양방향 · 앱별 실시간 볼륨 믹서 · 트랙패드·무선 키보드 ·
PC 화면 미니뷰 · 원탭 굿나잇 · Wake-on-LAN · 게이밍 계기판 · 플러그인 SDK, 그리고 페어링 전 OTA 확인/웹사이트 링크.
v1.7.0의 12가지 덱 기능(Adaptive FX · 자동 프로필 · 타자 기록 매크로 · 오디오 덱 · 원격 덱 · PPT 리모트 등)과
기기 안 편집 · 멀티 제스처 · PIN·지문 잠금 · 백업/복원 · 프리셋 스토어 · 60fps 최적화 · 소리 반응형 테마도 그대로입니다.
자세한 내용은 [릴리스 노트](RELEASE_NOTES.md), 검증 범위는 [KNOWN_LIMITATIONS](docs/KNOWN_LIMITATIONS.md).

| 산출물 | 경로 | 상태 |
|---|---|---|
| Windows 설치 프로그램 | `dist/TRAY_Control_Deck_Setup.exe` | v1.6.0 빌드는 CI(`release-build.yml`)에서 생성 |
| Android APK | `dist/TRAY_Control_Deck_{Tablet,Tablet_EN,Phone,Phone_EN}.apk` | v1.6.0 빌드는 CI에서 생성 |
| OTA 웹 번들 | `dist/tray-deck-web-bundle-2.1.0.zip` | 89개 파일 · 878,348 B · `aba0189480944e8356fd6faa550aaaefb09eb430f29c240ce269daf22ee10950` · `minNativeVersion 2.0.0` |

PC는 자기 소스를 받아 직접 빌드할 수 있습니다: Studio › 설정 › **PC 소스 자동 빌드**(`SelfBuildUpdater`).
소스 ZIP을 받아 `dotnet publish`로 컴파일하고, `%TEMP%`의 교체 스크립트가 앱을 바꾼 뒤 Studio를 다시 엽니다.
같은 빌드에서 `gradlew assembleTabletRelease/PhoneRelease`로 APK도 만들어 연결된 기기에 바로 보낼 수 있고,
기기는 PC에서 받아 설치한 뒤 자동으로 다시 시작합니다(설치 확인 창 한 번은 Android 정책).

이 작업 환경에는 JDK·Android SDK·NSIS가 없어 APK/Setup을 실제로 빌드하지 않았습니다(정직하게 구분).
v2.1.0 소스의 Android `versionCode`는 **12**(1.7.0의 9보다 높음)이며, 네이티브 설치 파일은 CI에서만 만들어집니다. v1.5.0의 이전 빌드 파일과
해시는 [릴리스 노트](docs/RELEASE_NOTES_KO.md)와 GitHub Release에 남아 있습니다.

- Windows EXE: **코드 서명 없음** (SmartScreen 경고 가능). APK: 개발자 릴리스 키(RSA-4096) v2 서명, 인증서 SHA-256 `2bc15ad6…ce7abd`.
- **실기기(Windows PC·태블릿) 검증은 아직 수행되지 않았습니다.** → [`evidence/TEST_REPORT.md`](evidence/TEST_REPORT.md), [`docs/KNOWN_LIMITATIONS.md`](docs/KNOWN_LIMITATIONS.md)

## 문서
- 사용 설명서: [`docs/README_KO.md`](docs/README_KO.md) (설치 → QR 페어링 → 페이지 만들기 → 영상 → 자동 시작/WOL → 문제 해결)
- 구조: [`docs/architecture.md`](docs/architecture.md) · 프로토콜: [`docs/protocol.md`](docs/protocol.md) · 위협 모델: [`docs/threat-model.md`](docs/threat-model.md)
- 결정 기록(ADR)·변경: [`CHANGELOG.md`](CHANGELOG.md) · 릴리스 노트: [`RELEASE_NOTES.md`](RELEASE_NOTES.md) · 호환성: [`DEVICE_COMPATIBILITY.md`](DEVICE_COMPATIBILITY.md)
- 라이선스: [`LICENSES/THIRD_PARTY_NOTICES.md`](LICENSES/THIRD_PARTY_NOTICES.md)

## 저장소 구조
```
windows/   TrayControlDeck.sln — Core(크로스플랫폼 엔진) · Platform.Windows · Engine(트레이) · Studio(WPF) · SensorHelper · DevHost(테스트 전용) · tests
android/   Gradle Wrapper 8.14.3, app (Kotlin/Compose, com.tray.controldeck)
protocol/  JSON Schema + 공용 fixture (.NET·Kotlin 양쪽 테스트가 파싱)
installer/ setup.nsi (NSIS 3)
scripts/   build-all.sh (실제 사용한 빌드), interop-test.sh, *.ps1 (Windows용 빌드 계약)
evidence/  TEST_REPORT.md, capability-report.json, device-matrix.md, logs/
third_party/presentmon/  PresentMon 2.4.1 (MIT) + 출처
```

## 빌드
```bash
scripts/build-all.sh          # 테스트 → win-x64 publish → NSIS → Android test/lint/assembleRelease → 상호운용 → SHA256SUMS
```
APK 릴리스 서명에는 `signing/keystore.properties` + `signing/tray-release.jks`가 필요합니다 (저장소에 포함하지 않음). 키를 잃으면 같은 앱으로 업데이트할 수 없으니 안전하게 보관하세요.
