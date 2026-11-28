# CHANGELOG

## 1.6.0 — 2026-11-28
APK 없이 화면·테마·언어·프리셋을 갱신하는 **OTA 풀 소스 번들**(자동 롤백 포함) · 기기 안 버튼 편집 · 멀티 제스처 ·
슬라이더/다이얼 · PC 계기판 · PIN·지문 잠금 · 덱 백업/복원 · 프리셋 스토어 · 60fps 최적화 · 소리 반응형 테마·햅틱.

- **OTA 번들**: `BundleManager`(양쪽) — 매니페스트 파싱 · 버전 비교 · SHA-256 스트리밍 검증 · 안전 경로 검사 ·
  `bundles/{version}` 스테이징 추출 · 포인터 원자 스왑 · health 2회 미보고 시 자동 롤백 · 3개만 남기는 정리.
  `bundle.status|check|apply|rollback|healthy` IPC, Android `BundleManager.kt` + `bundleCheck/Apply/State/Healthy`.
  서버 `GET /api/version`의 `bundle`(또는 `bundles[]`, 플랫폼 선택) 블록. `minNativeVersion`이 더 높으면 앱 설치 안내만.
- **번들 패키징**: `scripts/build-web-bundle.py` — `deck/`(생성된 `fx/` 포함) · `studio/` · `themes/` · `i18n/` ·
  `presets/` · `catalog/actions.json`(Catalogs.cs에서 유도) · `catalog/tiles.json` → 결정적 ZIP + `bundle.json`.
  `--check`로 저장소와 일치 검증, `--stage-ui`로 렌더 검증용 트리 생성.
- **데크(플레이어) UI**: 설정에 업데이트 센터·편집 시작·프리셋 보기·덱 백업/복원·60fps·마이크 반응 행,
  OTA 모달(단계 애니메이션·진행률·해시 검증·패치노트 카드), 인앱 에디터(`enterEdit/editTile/addTile/addDashboardTile`),
  슬라이더·다이얼(관성·틱), 계기판 타일(스파크라인·게이지·카운트업), 프리셋 카드, PIN 패드, 스와이프 트레일.
  모든 신규 애니메이션은 `transform`/`opacity`/`clip-path`만 사용하고, 저부하 모드는 blur·파티클만 제거.
- **제스처**: `GestureKeys`(C#) / `gestures()`(JS) — tap·longPress·doubleTap·swipe 4방향, 28px·700ms, 방향별 바인딩·폴백.
- **잠금**: `PinLock`(PBKDF2-SHA256 `pbkdf2-sha256$iter$salt$hash`) + `PinThrottle`(5회/60초) + Android `BiometricGate`.
  엔진은 잠긴 타일 invoke에 `confirmed=true` 요구. 잠긴 타일에는 자물쇠 배지 표시.
- **백업**: `DeckBackup` — JSON / `.traydeck`(ZIP+체크섬) 쓰기·읽기·검사·복원 준비(새 프로필 ID, 없는 자산 제거).
- **프리셋**: `PresetStore` + `presets/catalog.json`(+ game-night·stream-deck·code-mode) — `script.run` 제거,
  고위험 확인 강제, ID 재발급, 유효성 보고. `preset.import` IPC / `presetImport` 브리지. APK assets에도 사본.
- **계기판**: `Dashboard`/`DashboardRow` — null≠0, 별칭 해석(`cpu`→`cpu.usage.total` …), 60초 시계열 그대로 전달.
- **Studio**: 업데이트 화면에 OTA 번들 카드(상태·확인·적용·롤백·패치노트), 타일 편집에 스와이프 4방향·햅틱·잠금 필드.
  `core.js`의 색상 입력이 번역 함수 `t`를 가려 색상이 있는 타일에서 예외를 던지던 v1.5.0 결함 수정.
- **패치노트 오버레이**: `shared/ui/patch-notes.js`가 버전에 따라 카드 세트를 고르도록 일반화(`patchnotes.v1_6_0.*`).
- **버전**: `1.6.0` (Android `versionCode 7` — v1.5.0이 이미 6을 사용해 업그레이드 설치를 위해 7로 올림).
- **CI**: `release-build.yml`에 `webbundle`(번들 ZIP 생성·`--check`·아티팩트·체크섬 포함)과
  `ui-check`(헤드리스 Chromium 전 화면·상호작용) 잡 추가.
- **검증**: i18n PASS(4개 언어), Core·테스트 Roslyn 컴파일 0 errors, 단위 테스트 150/150,
  헤드리스 UI 15화면 JS 에러 0, 번들 78파일 SHA-256 `81d89719…53968`.
  APK/Setup 실빌드는 이 환경에서 미실행(JDK·SDK·NSIS 없음) — CI에서 빌드.
- **같이 고친 v1.5.0 결함**: `ObsBridge`의 `ReceiveAsync` 인자 순서, `IDeckEngine.ServedUpdateFile` 누락,
  `EngineIpc`의 로컬 함수 오버로드(컴파일 불가)와 빠진 using 2개, `ActionTypeInfo`의 `NameEn/CategoryEn` 누락,
  `ThemeHub.Normalize`가 허브 페이로드 노드를 다시 부모에 붙이던 문제, `L10n.SetLanguage`가 4개 언어 카탈로그(`Loc`)를
  함께 바꾸지 않던 문제.

## 1.5.0 — 2026-11-28
앱 안 원클릭 업데이트(교차 기기 APK 전달 포함) · 업데이트 후 애니메이션 패치노트 · OBS/Discord/SMTC 실시간 연동 ·
범용 프로토콜 액션(`net.http`·`net.ws`·`net.osc`·`net.udp`·`smarthome.ha`) · 소리 반응형 테마 · 햅틱 · Linux/macOS 호스트와
아이폰/아이패드용 설치형 웹 덱 · GitHub Actions 4플랫폼 릴리스 파이프라인.

- **업데이트**: `GET /api/version` 감지(자동) → 사용자 승인 후 내려받기 → 스트리밍 SHA-256 검증 → 설치. PC는 같은 판의
  Android APK도 함께 캐시하고, 연결된 기기에 `/v1/update/<file>`로 제공한다(토큰 필요, 해시 검증 후 설치). `update.check|cache|download|install|openPage` IPC.
- **패치노트**: `shared/ui/patch-notes.{js,css}` 한 구현을 Studio와 조작대가 함께 사용. 버전이 바뀐 첫 실행에서 1회 표시.
- **연동**: `ObsBridge`(obs-websocket v5 상시 연결, GetStreamStatus/GetRecordStatus/GetCurrentProgramScene/GetInputMute),
  `DiscordBridge`(로컬 IPC `discord-ipc-N`, GET/SET_VOICE_SETTINGS), `LiveStatusProvider`(obs.*/discord.*/media.* 센서).
- **프로토콜 액션**: `NetworkActions` — URL/포트/크기/시간 제한과 실패 사유를 그대로 보고. Home Assistant 토큰은 `ha.token` 설정에만 저장.
- **테마 사운드**: 테마 `fx.audio`(on/strength/mode) + 런타임 `setAudio` + `fx.audio` 메시지(스로틀 16~500 ms, 끄기).
- **햅틱**: `Haptics.kt` — VibrationEffect 패턴 6종, 세기 설정, 미지원 기기 폴백.
- **크로스 플랫폼**: `TrayDeck.Platform.Unix`(Linux/macOS, 설치된 도구만 사용) · `TrayDeck.Host`(자체 포함 콘솔 호스트,
  브라우저 Studio `/studio/`, 웹 덱 `/deck/`, `/api/i18n/{lang}`) · `StudioBridge`(HTTP+SSE 전송, WebView2 없이 같은 ops).
- **CI**: `.github/workflows/release-build.yml` — i18n 게이트 → windows(테스트·publish·NSIS 2종) / linux(호스트 tar.gz) /
  macos(호스트 tar.gz) / android(테스트·lint·APK 4종, 서명키 없으면 디버그 폴백 명시) → 체크섬·릴리스.

### ADR (v1.5.0)
- **ADR-012 업데이트는 사용자 승인 후에만**: 감지는 자동, 다운로드는 버튼 뒤. 설치 파일은 해시 검증을 통과해야만 실행/전달된다.
- **ADR-013 UDP/OSC는 `UdpClient`로 직접 인코딩**: 외부 라이브러리 없이 OSC 1.0 최소 인코더(int32/float32/string)만 구현.
- **ADR-014 Discord는 로컬 RPC**: 키 입력 위조 대신 Discord가 보고하는 실제 음소거 상태를 읽고 바꾼다. 클라이언트 ID가 없으면 기존 핫키 액션 유지.
- **ADR-015 크로스 플랫폼은 같은 코어 + 다른 호스트**: `TrayDeck.Core`에 OS 분기를 넣지 않고 `IPlatform` 구현만 추가한다. Windows 전용 API는 `Platform.Windows`에 남는다.
- **ADR-016 브라우저 Studio는 HTTP+SSE 전송**: `WebStudio`(WebView2)와 `StudioBridge`(HTTP)가 같은 IPC 메서드 표를 쓰므로 op 구현이 하나다.
- **ADR-017 iOS는 PWA**: `.ipa`는 Apple 인증서가 필요해 만들지 않는다. `/deck`을 홈 화면에 추가하면 같은 프로토콜로 전체 화면 동작한다.

## 1.0.0 — 2026-11-27
최초 구현: Windows Engine(트레이)·Studio(WPF)·센서 도우미, Android Player APK, 공통 프로토콜 v1, NSIS 설치 프로그램.
수정한 결함 목록은 `evidence/TEST_REPORT.md` 참조.

## ADR (Architecture Decision Records)
- **ADR-001 크로스 플랫폼 Core**: 엔진 로직을 net10.0 Core로 분리하고 Windows 기능은 `IPlatform`으로 격리. 이유: Windows가 없는 환경에서도 실제 TLS/WSS·DB·동기화를 E2E 테스트하기 위해. Windows 기능은 Platform.Windows에만 존재.
- **ADR-002 NSIS 3 (Inno Setup 대신)**: Linux에서 재현 가능한 빌드. 기능(구성요소·방화벽·자동 시작·제거 정리·업데이트 백업) 동등.
- **ADR-003 Android 단일 모듈**: 명세 예시의 다중 모듈(core-protocol 등)을 패키지로 분리. 빌드 복잡도 감소, 경계는 패키지로 유지.
- **ADR-004 Room 대신 원자적 파일 캐시**: 태블릿은 PC 원본의 읽기 전용 캐시만 보유. 스냅샷 해시 검증 → 임시 파일 → rename 원자 전환, 이전 revision 보존. 필요한 트랜잭션 의미(전부 아니면 전무)를 충족.
- **ADR-005 규칙·매크로·경고를 프로필 문서에 포함**: 명세 표의 별도 테이블 대신 revision 스냅샷에 포함 → 적용·롤백·내보내기 일관성. 원장·실행 단계·감사·센서 기록·기기·자산은 별도 테이블.
- **ADR-006 NAudio 2.2.1 고정**: 최신 NAudio 3.x/22.x 계열은 API 확인이 불가하여 검증된 2.2.1 API 사용.
- **ADR-007 Android 툴체인 고정**: AGP 8.13.0, Kotlin 2.2.20, Compose BOM 2025.10.00, compile/target SDK 36, minSdk 29. AGP 9 계열(내장 Kotlin 등 구조 변화)은 위험으로 보류.
- **ADR-008 페어링 2경로**: QR(nonce 256bit) + 카메라 없는 수동 경로(단기 코드 50bit + SPKI 지문 26자 확인). IP만으로 인증하는 경로는 없음.
- **ADR-009 관리자 센서는 별도 프로세스**: 엔진 전체 관리자 실행 대신 읽기 전용 SensorHelper를 로그온 작업(최고 권한)으로 등록, 사용자 SID 전용 파이프.
- **ADR-010 Wi‑Fi Direct 미노출**: 실기기 호환 검증 불가 → 명세에 따라 노출하지 않음.
- **ADR-011 SQLite 보안 업데이트**: Microsoft.Data.Sqlite 10.0.0 → 10.0.15 (SQLitePCLRaw 3.0.5, GHSA-2m69-gcr7-jv3q 해소).
