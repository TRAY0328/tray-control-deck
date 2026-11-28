# TRAY Control Deck 1.1.0 릴리스 노트

현재 배포·문서의 기준 버전은 **v1.1.0**(2026-11-28, HTML UI 개편)입니다.
전체 한국어 릴리스 노트는 [`docs/RELEASE_NOTES_KO.md`](docs/RELEASE_NOTES_KO.md)에 있습니다.

## 산출물

`scripts/build-all.sh`가 만드는 파일이며, 바이너리는 저장소에 커밋하지 않습니다.

| 산출물 | 내용 | SHA-256 |
|---|---|---|
| `dist/TRAY_Control_Deck_Setup.exe` | Windows 10/11 x64 설치 프로그램 (자체 포함 .NET 10.0.15, 코드 서명 없음) | `4cea36dbb349d72bdf22f0edbb553ff00fa9d7ff075fb681325d14ead3f61859` |
| `dist/TRAY_Control_Deck.apk` | Android 10+ (API 29~36), package `com.tray.controldeck`, versionCode **2**, 개발자 릴리스 키(RSA-4096, APK Signature Scheme v2) 서명 | `5f57a56e95586d88e0b6cff2d03912ef9c3612fac2f263ddcf54ca1b1809b838` |
| `dist/SHA256SUMS.txt` | 위 두 파일의 체크섬 | — |

체크섬은 빌드 로그([`evidence/logs/interop-android-vs-dotnet.txt`](evidence/logs/interop-android-vs-dotnet.txt))에 기록된 값입니다.
**GitHub Releases 공개는 아직 하지 않았습니다.**

## 주요 변경 (v1.0.0 → v1.1.0)

- Android Player와 Windows Studio 화면을 로컬 HTML/CSS/JS로 전면 재작성(WebView / WebView2). 엔진·프로토콜은 변경 없음(프로토콜 v1 유지).
- APK 약 6.0 MB → 3.3 MB(Media3·Coil·Material3 제거), versionCode 2. v1.0.0과 같은 서명 키라 덮어쓰기 업데이트가 됩니다(페어링 정보 유지).
- Windows Studio 13개 화면을 HTML로 이전, 홈 대시보드·실물 태블릿 프레임 편집기·QR 카운트다운·테마 실시간 미리보기. WebView2가 없으면 클래식 WPF로 자동 대체(`--classic` 강제 가능).
- 설치 프로그램 아트워크·환영/완료 페이지 갱신, 제거 시 Studio 캐시 정리.
- 라이선스를 **MIT**로 확정(ADR-012).

## 검증 상태

.NET xUnit **57/57**, Android JVM **10/10**, lint(release) 오류 **0**, Android↔.NET 상호운용 **1/1**(`INTEROP OK`), Chromium 미리보기 JS 오류 **0**.
**실기기(Windows PC·태블릿) 시험은 수행하지 않았습니다.** → [`evidence/TEST_REPORT.md`](evidence/TEST_REPORT.md), [`docs/KNOWN_LIMITATIONS.md`](docs/KNOWN_LIMITATIONS.md).

## Unreleased — 다국어 지원 (v1.2.0-dev)

한국어·영어 UI가 `main` 소스에 반영되어 정적 검증(`scripts/verify-i18n.py`)을 통과했습니다.
이 버전으로 빌드한 설치 파일·APK가 없고 실기기 검증도 하지 않았으므로 **릴리스로 보지 않습니다.** → [`docs/I18N.md`](docs/I18N.md), [`CHANGELOG.md`](CHANGELOG.md)의 *Unreleased* 절.

## v1.0.0 (2026-11-27)

최초 릴리스: Windows 엔진(트레이)·Studio(WPF)·NSIS 설치, Android 플레이어(Compose), QR 페어링, 자동 재연결, 실제 센서·미디어·매크로·자동화·대기 화면·WOL·백업.
