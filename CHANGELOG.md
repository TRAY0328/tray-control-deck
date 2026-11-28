# CHANGELOG

## [Unreleased] — 1.2.0-dev (한국어·영어 지원 / ko · en)

> **아직 릴리스가 아닙니다.** 아래 다국어 지원은 `main` 소스에 반영되어 있고 정적 검증(`scripts/verify-i18n.py`, `scripts/check-all.sh`)을 통과했지만, **1.2.0 설치 파일·APK는 빌드·게시하지 않았고 실기기 검증도 하지 않았습니다.** 지금 배포하는 버전은 아래 **1.1.0**이며, 저장소의 빌드 산출물 체크섬(README)도 1.1.0 기준입니다. 구조와 문구 추가 절차는 [`docs/I18N.md`](docs/I18N.md)를 보세요.

- Windows Studio·엔진 트레이·Android 앱 전체에 다국어 지원 추가. 시스템 언어 자동 감지 + 화면에서 즉시 전환(Studio 오른쪽 위 `EN`/`한국어`, Android 설정 → 언어), 선택은 엔진 설정 `ui.lang`과 기기 설정 `lang`에 저장되어 트레이·다음 실행까지 같은 언어를 씁니다.
- Studio HTML UI: `i18n.js` + 사전 3모듈(**790개 문구**), 정적 문구는 `data-i18n*`, 날짜·시간은 로케일 인식. 동작 카탈로그에 영어 이름(52 동작·11 분류) 추가.
- 엔진/WPF 셸/프로필 검증기: `L10n.cs`(**74개 항목**) — 트레이 메뉴·승인 대화상자·검증 오류 문구가 영어로 표시.
- Android: `values/`(영어 기본)·`values-ko/`·`values-en/` 분리(**80개 문자열**), 네이티브 문구(연결 상태·오류·진단·QR 안내)가 선택 언어를 따르고, 플레이어 WebView UI 사전(**109개 문구**)과 같은 선택을 공유.
- 검증: `scripts/verify-i18n.py` 100% 통과(키 누락·고아·자리표시자·JS 문법·모듈 import/export·Android 리소스·C# 사전 정합). 이 환경에는 Node/JDK/dotnet이 없어 **컴파일·단위 테스트 실행은 불가** — `dotnet test`/`gradlew test`용 테스트(`LocalizationTests.cs`, `L10nTest.kt`)는 추가했으나 이 환경에서 실행하지 못했습니다.
- 문서: `docs/I18N.md`(구조·문구 추가 절차·검증 방법), `scripts/sync-lang.py`·`build-lang.py`·`i18n_scan.py`.

## 1.1.0 — 2026-11-28 (HTML UI 개편)
- Android Player와 Windows Studio 화면을 로컬 HTML/CSS/JS로 전면 재작성(WebView / WebView2). 엔진·프로토콜 변경 없음(프로토콜 v1 유지).
- Android: 오로라·유리 카드·리플·페이지 스와이프·타일 등장·센서 카운트업·미디어 위젯·대기 화면. Media3/Coil/Material3 제거로 APK 약 6.0 MB → 3.3 MB, versionCode 2.
- Windows Studio: 13개 화면을 HTML로 이전, 홈 대시보드·실물 태블릿 프레임 편집기·QR 카운트다운·테마 실시간 미리보기·모달/토스트. WebView2가 없으면 클래식 WPF로 자동 대체(`--classic` 강제 가능).
- 설치 프로그램 아트워크·환영/완료 페이지 갱신, 제거 시 Studio 캐시 정리.
- 검증: .NET 57/57, Android JVM 10/10, lint 0, 상호운용 1/1, Chromium 미리보기 JS 오류 0. **실기기 시험은 여전히 수행되지 않음** → `evidence/TEST_REPORT.md`.
- 라이선스를 **MIT**로 확정(ADR-012). GitHub 공개 저장소 `traydev0328/tray-control-deck` 기준으로 문서를 정리.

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
- **ADR-012 라이선스 MIT**: 개인 프로젝트를 누구나 읽고·고치고·재배포할 수 있게 하되, 보증은 하지 않는다(MIT). GPL/AGPL은 앱과 설치 프로그램의 재배포 조건을 복잡하게 만들고, Apache-2.0은 특허 조항·NOTICE 관리 부담이 있어, 이 규모에서는 MIT가 가장 단순하고 예측 가능하다. 제3자 고지는 `LICENSES/THIRD_PARTY_NOTICES.md`에 별도 유지한다.
- **ADR-013 HTML UI(WebView/WebView2) 채택**: 네이티브(Compose/WPF) UI를 로컬 HTML로 이전해 디자인 일관성과 반복 속도를 얻었다. 대가는 ① WebView 런타임 의존(Windows 10 일부·구형 WebView에서 코덱/렌더 차이), ② 보안 경계가 하나 늘어남(CSP `connect-src 'none'` + 요청 가로채기, 네트워크·TLS·Keystore는 전부 네이티브 유지), ③ 실기기에서의 성능·터치 검증 필요. 이 세 가지 위험을 문서와 미리보기 검증으로 관리하고, 실기기 검증 전에는 "완성"으로 표기하지 않는다.
