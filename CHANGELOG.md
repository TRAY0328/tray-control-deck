# CHANGELOG

## 2.2.1 — 2026-12-12 (QR 연결 실패·무한 오류 루프 수정: E2EE 스위트 협상)

**v2.2.0에서 QR로 연결하면 안드로이드 앱이 붙지 않고, 화면에 `종단간 암호화 협상에 실패했습니다`와
`원격 접속이 꺼져 있습니다`가 무한히 쌓이던 문제를 고쳤습니다.** 두 증상은 같은 원인에서 나왔습니다.

- **원인 1 — 스위트 협상 오판(연결 실패).** 엔진이 hello의 E2EE 제안 목록에서 *기본 스위트(X25519) 이름만*
  찾았습니다(`DeckServer`). 안드로이드 앱은 Conscrypt에 X25519가 없어 P-256만 제안하므로 폰은 "암호화를
  원하지 않는 기기"로 판정됐고, PC는 세션을 평문으로 온라인 처리하면서 auth.ok에 E2EE 솔트는 그대로 내려줬습니다.
  앱은 솔트를 받고 핸드셰이크를 시작했고, 서버는 `!E2eeOffered`라며 `E2EE_FAILED`로 즉시 연결을 닫았습니다.
  QR 페어링 자체는 성공했지만 세션이 한 번도 서지 않았습니다. 이제 `E2eeSuite.NegotiateSuite`가 지원 목록
  (`X25519`, `P-256`)에서 협상하고, 솔트는 지원 스위트를 실제로 제안한 기기에만 내려갑니다. `e2ee.ready`와
  원격 상태 JSON도 실제 협상된 스위트를 보고합니다.
- **원인 2 — 재연결 루프와 중복 토스트(무한 오류).** 위 거부가 앱에서 치명 오류로 처리되지 않았습니다.
  ① 세션이 끝나면 `Outcome.ENDED`에서 `backoff.reset()`을 불러 백오프를 무력화하고 0.5초 뒤 즉시 재연결,
  ② `remote.state`는 값 변화와 무관하게 매번 토스트, ③ `error` 프레임도 중복 검사 없이 매번 토스트 —
  두 문구가 0.5~1초 간격으로 영원히 쌓였습니다. 이제 E2EE 거부(`E2EE_FAILED`·`E2EE_REQUIRED`·`E2EE_STATE`)는
  재시도 불가 오류로 보고 루프를 멈추며(사용자가 재시도/앱 재진입 시 1회 재시도), 20초 이상 유지된 세션만
  백오프를 초기화하고, 같은 토스트는 10초 안에 한 번만, `remote.state`는 값이 실제로 바뀔 때만 표시합니다.
- **앱 쪽 방어** — 서버가 솔트와 함께 지원 스위트를 알려 줄 때만 핸드셰이크를 시작합니다. 구버전 PC나 평문
  LAN 세션에서는 헛된 핸드셰이크 없이 그대로 동작합니다.
- **회귀 테스트 4개 추가** (`DeckV221QrPairTests`): P-256만 제안하는 안드로이드형 기기가 auth.ok에서 솔트와
  스위트를 받아 TLS 위에서 핸드셰이크를 끝내고 암호화 ping/pong까지 통과하는지, E2EE 미제안 LAN 기기는
  솔트 없이 정상인지, 모르는 스위트만 제안하면 E2EE로 치지 않는지.

네이티브는 `versionCode 15` / `versionName 2.2.1`, OTA 번들은 `tray-deck-web-bundle-2.2.1.zip`입니다.
프로토콜 v1과 기존 페어링·조작대는 그대로이며, 2.2.0 앱은 APK 1회 교체로 이 수정을 받습니다.

검증: xUnit 전체 스위트 **306 통과 / 13 실패** — 실패 13건은 수정 전 v2.2.0 기준선과 목록이 완전히 동일한
환경 제약(Windows 전용 플랫폼 테스트·리포지토리 fixtures 경로)이며, Windows CI에서 다시 확인합니다.


## 2.2.0 — 2026-12-02 (외부 원격 제어: P2P + 무계정 터널 + 종단간 암호화)

**집에 켜 둔 PC를 밖에서 조작할 수 있습니다. 중앙 서버는 없습니다 — 개발자·운영자가 운영하는 중계 서버도,
로그인 서버도 없습니다. P2P는 공용 STUN과 QR 초대로, 터널은 계정 없는 Cloudflare Quick Tunnel로 연결하고,
모든 명령은 PC와 덱 사이에서 종단간 암호화됩니다(터널 제공자도 내용을 볼 수 없음).**

- **E2EE (`Security/E2ee.cs`, `Security/X25519.cs`)** — X25519(RFC 7748 직접 구현, P-256 대체 스위트 포함) →
  HKDF-SHA256 → AES-256-GCM. 방향별 키와 4바이트 접두+8바이트 카운터 nonce, 128프레임 재전송 창.
  핸드셰이크는 페어링 비밀(기기 토큰+기기별 솔트에서 유도)로 서명한 양방향 증명 → 중간자·다운그레이드 차단.
  양쪽 화면에 8자리 확인 코드와 26자 키 지문을 표시.
- **터널** — `cloudflared tunnel --url https://127.0.0.1:<port> --no-tls-verify --no-autoupdate`를 엔진이 자식
  프로세스로 관리: 바이너리 탐색·실행·공개 주소 파싱·준비 확인·30초 감시·지수 백오프 재시작(최대 5회)·종료 시
  자식 정리. 없으면 상태를 `missing`으로 정직하게 표시하고 내려받기 주소를 안내.
- **P2P** — 공용 STUN으로 공인 매핑을 얻어 QR 초대를 만들고, 덱이 UDP 홀펀칭 → 자체 신뢰 계층(분할·순번·누적
  ACK·재전송, HMAC 인증 제어 패킷) 위에 E2EE 프레임을 싣는다. 초대는 1회용·만료형.
- **전환** — `RemoteAccessManager`가 LAN → P2P → 터널 순서를 관리하고 상태·NAT 판정을 Studio·덱에 push.
  원격 세션은 자동으로 절약 모드(미니뷰 5fps/45%/640px).
- **UI** — Studio 연결 화면에 원격 카드(모드 배지·터널 주소/QR·P2P 초대 QR·NAT 판정·E2EE 지문/확인 코드·세션별
  링크 배지), 덱에는 🔒 링크 배지와 확인 코드 시트. 4개 언어 키 61개 추가.
- **유지된 보안 패치** — v2.1.1의 5건(경로 탈출·`/api/studio` 토큰+CSRF·profile.edit 주입·import 정화·smarthome
  토큰)은 그대로이며 회귀 테스트가 포함됩니다.

네이티브는 `versionCode 14` / `versionName 2.2.0`, OTA 번들은 `minNativeVersion 2.2.0`입니다(터널·E2EE가
네이티브에 있으므로 2.1.x 앱은 새 설치 파일로 1회 교체가 필요합니다).

검증: Roslyn csc + xUnit 러너 **315/315**(기존 276 + 신규 39), C#↔JS E2EE 상호운용 18/18, Playwright Studio/웹덱
(0 JS 오류). 실제 Windows `cloudflared.exe`·실제 안드로이드 기기·대칭형 NAT 통과는 이 환경에서 시험하지 못했습니다.


## 2.1.1 — 2026-11-29 (보안 패치: `Verba et Acta` 비공개 제보 5건)

**외부 감사의 비공개 제보 5건을 모두 패치했습니다 — 인증 없이 PC의 파일을 읽던 정적 파일 경로, 인증·CSRF 없이
열려 있던 Studio API, 페어링된 기기가 프로필에 프로그램을 심어 실행하던 경로, 가져온 덱이 실행 동작·자동화를 켠 채
들어오던 문제, 저장된 Home Assistant 토큰을 프로필이 지정한 임의 URL로 보내던 문제. 감사·재현·책임 있는 공개
절차를 지켜 주신 `Verba et Acta`에 감사드립니다.**

네이티브는 `versionCode 13` / `versionName 2.1.1`입니다. 프로토콜 v1은 그대로이며, 기존 페어링과 조작대는
마이그레이션 없이 동작합니다.

### 1. 인증 없는 임의 파일 읽기 — `/deck/`, `/studio/` (High)
- `DeckServer.Web`의 정적 경로가 `..` 문자열만 검사하고 `Path.Combine`에 그대로 넘겨, `C:\...`·`/etc/passwd`·
  `\\UNC\...`·URL 인코딩(`%2e%2e`, `%2f`, `%5c`)·드라이브 상대 경로가 루트를 벗어날 수 있었습니다.
- `PathGuard.ResolveUnderRoot(root, relative)`를 추가해 **상대 경로만** 받고, 절대·드라이브·UNC·장치 경로·`..`·
  남은 `%` 이스케이프를 모두 거부한 뒤 `Path.GetFullPath` 결과가 정규화된 루트 접두사 안(`Path.EndsInDirectorySeparator`
  보장, Windows는 `OrdinalIgnoreCase`)인지 확인합니다. 심볼릭 링크는 `PathGuard.RealPath`가 경로 구성 요소마다
  `ResolveLinkTarget(true)`로 실제 대상을 풀어, 루트 밖을 가리키는 링크도 404로 끝냅니다.
- `/studio/`, `/studio/{**file}`, `/deck/`, `/deck/{**file}`이 모두 이 가드를 통과하며, 404는 요청 경로를 되돌려
  주지 않습니다.

### 2. `/api/studio` 인증·CSRF 부재 (GHSA-fh2c-vcjp-wrmf, High)
- 루프백 IP만 확인해, 브라우저의 크로스 사이트 요청(CSRF)과 DNS 리바인딩으로 호스트 PC에서 임의 프로그램을
  실행할 수 있었습니다.
- 부팅마다 새로 만드는 32바이트 **Studio 토큰**(`StudioGuard.NewToken`, 메모리에만 존재)을 도입했습니다. 엔진이
  `/studio/`를 서빙할 때 ① HTML `<meta name="tray-studio-token">`(CSP가 인라인 스크립트를 막으므로 meta 사용)과
  ② `HttpOnly; SameSite=Strict` 쿠키로 전달하고, 페이지 JS(`core.js`)는 `X-Tray-Studio-Token` 헤더와
  `EventSource`의 `?t=` 쿼리로 함께 보냅니다.
- 요청마다 **루프백 피어 + Host 헤더(이 PC의 이름·루프백·LAN 주소 + 포트) + 토큰 + Origin/Referer(있으면 같은
  머신만)** 네 가지를 모두 확인합니다(`StudioGuard.Check`). 다른 사이트의 Origin, 리바인딩된 Host, 토큰 없는
  요청은 403이며, JSON이 아닌 Content-Type은 415입니다.
- `/api/studio/events`(SSE)도 같은 검사를 받고, `?t=` 토큰은 SSE에서만 허용됩니다.

### 3. 페어링 기기가 프로필을 바꿔 프로그램 실행 (GHSA-8275-4jj2-3g5q, High)
- `profile.edit`가 기기가 보낸 프로필을 그대로 검증·커밋해, 새 `script.run`/`app.launch`/`url.open`/`net.*`/
  `smarthome.ha` 액션과 그 액션을 부르는 자동화 규칙을 PC에 심을 수 있었습니다.
- `ProfileSanitizer`를 추가했습니다. **PC가 이미 승인한 실행 액션**(타입 + 정규화된 인자 지문 일치)은 그대로 두고,
  새로 생기거나 인자가 바뀐 실행 액션은 `enabled=false` + `requiresReview=true`로 끕니다. 기기가 보낸 규칙도
  기존 승인 규칙과 지문이 다르면 `enabled=false`, `needsReview=true`, `allowHighRisk=false`가 됩니다. 매크로에
  직접 박힌 실행 단계는 제거하고, 결과를 `review[]`로 기기에 돌려줍니다(태블릿은 `deck.edit.reviewed` 문구로
  안내). 실행 시도는 `ActionDisabled`로 거절됩니다.

### 4. 가져온 덱·백업·프리셋이 실행 동작을 켠 채 유지 (GHSA-h4w9-3j3q-g597, High)
- `.traydeck` 프로필 가져오기, 덱 백업 복원(`DeckBackup.Prepare`), 커뮤니티 프리셋(`PresetStore.ToProfile`),
  프리셋 마켓·공유 코드(`EngineHost.PresetApply`)가 실행 동작과 자동화를 그대로 활성화했습니다.
- 네 경로 모두 같은 `ProfileSanitizer`를 통과합니다. 가져온 덱의 **모든 실행 액션은 기본적으로 꺼진 채**
  (`requiresReview`) 들어오고, 모든 자동화 규칙은 `enabled=false` + `needsReview=true`가 되며, 매크로의 인라인
  실행 단계는 제거됩니다. 사용자가 Studio에서 검토·승인하기 전에는 아무것도 자동 실행되지 않습니다.

### 5. `smarthome.ha`가 저장된 토큰을 임의 URL로 전송 (GHSA-g4vg-5m3q-jh2x, Moderate)
- 액션/프로필의 `baseUrl`로 `Authorization: Bearer <저장된 HA 토큰>`을 보내, 프로필이 지정한 외부 서버로 토큰이
  새어 나갈 수 있었습니다.
- 저장된 토큰은 Studio에서 설정한 `ha.url`과 **scheme·host·port·경로 접두사가 정확히 일치**할 때만
  (`NetworkActions.SameServer`) 사용되고, 요청은 설정된 주소로만 나갑니다. 토큰 설정 키도 `ha.token`만
  허용합니다. HTTP 클라이언트는 리다이렉트를 따라가지 않으므로(`AllowAutoRedirect=false`) 3xx가 와도
  Authorization 헤더가 다른 곳으로 재전송되지 않습니다.

### 보안 회귀 테스트 (`windows/tests/TrayDeck.Tests/DeckV211SecurityTests.cs`, 16개)
- 경로: 12가지 탈출 형태 + 심볼릭 링크 탈출 + 실제 HTTP 404(본문에 비밀 없음).
- Studio API: 토큰 없음/틀림, 크로스 사이트 Origin, 리바인딩 Host, 외부 Referer, JSON 아님(415), 쿠키 경로,
  SSE.
- 기기 편집: 새 프로그램·변경된 승인 프로그램·자동화 주입이 꺼지고, 기존 승인 프로그램은 유지되며, 주입된
  버튼이 `ActionDisabled`로 거절됨(플랫폼 실행 호출 0회).
- 가져오기: `.traydeck`·백업·프리셋이 실행 동작/규칙을 끈 채 들어오고, 매크로 인라인 단계가 제거됨.
- Home Assistant: 다른 서버로 0바이트, 설정 서버로 토큰 도착, 임의 설정 키 거부, 302 미추적(대상 서버 요청 0).

전체 `dotnet test`(TrayDeck.Tests) **276/276 통과** — 기존 260개 + 보안 회귀 16개. `scripts/i18n-check.py`,
`scripts/v18-render-check.py`, `scripts/v21-render-check.py`, `scripts/i18n-render-check.py`, `scripts/selfbuild-render-check.py`가
모두 통과하고, 새 `scripts/studio-token-check.py`가 실제 Chromium에서 Studio 페이지가 토큰을 붙여 자기 API를 부르고
JS 오류가 0인지 확인합니다(토큰 없이 호출하는 요청 0건).

### 그 밖에
- `ActionDef.requiresReview` 필드 추가(기존 JSON과 호환 — 없는 파일은 `false`).
- i18n 4개 언어에 `deck.edit.reviewed` 추가(태블릿 편집·복원 시 꺼진 동작 수 안내).
- 버전: `ProtocolInfo.AppVersion` 2.1.1, csproj 6종 2.1.1.0, `setup.nsi` 2.1.1, Android `versionCode 13` /
  `2.1.1`, 웹 번들 `tray-deck-web-bundle-2.1.1.zip` (`minNativeVersion 2.1.1`).

## 2.1.0 — 2026-11-29 (수정 2: OTA 파일 잠금·PC 자체 빌드·APK 자동 적용)

**"2.1.0 번들을 내려받으면 `실패: The process cannot access the file because it is being used by another process.`"를
고치고, 이제 PC가 자기 소스를 받아 직접 빌드해 교체·재시작하며, 그렇게 만든 APK를 폰이 받으면 설치 뒤 앱이 스스로
다시 열립니다.**

- **OTA 다운로드 파일 잠금 수정(최우선 버그)**: `BundleManager.DownloadAsync`가 `.part` 파일을 연 `FileStream`을
  닫기 전에 `File.Move`를 호출해, Windows가 "다른 프로세스가 파일을 사용 중"으로 거부했습니다. 쓰기를
  `CopyHashedAsync`로 분리해 **핸들을 닫은 뒤에만 이름을 바꾸도록** 순서를 고정했고, 백신·인덱서가 방금 만든 파일을
  잠깐 잡는 경우까지 `MoveFileWithRetry`(6회, 120ms)로 넘깁니다. 폴더 교체(`Stage`)도 같은 재시도를 씁니다.
  회귀 테스트: `BundleDownloadLockTests` (열린 핸들 확인 — Linux `/proc/self/fd`, Windows `FileShare.None` —,
  재적용, 해시 불일치, 기존 파일 덮어쓰기).
- **PC 자체 소스 빌드 + 재시작** (`Update/SelfBuildUpdater`): GitHub 소스 ZIP(또는 `/api/version`의
  `sourceArchiveUrl`)을 `downloads/`에 스트리밍 저장(핸들 닫고 이동) → `..` 경로 탈출·심볼릭 링크·크기 한도를
  거부하는 안전 압축 해제 → `.NET SDK`/JDK/Android SDK 자동 감지(`dotnet --list-sdks`, `java -version`,
  `ANDROID_HOME`·`%LocalAppData%\Android\Sdk`) → `dotnet publish -c Release`(엔진·Studio·센서 도우미, 개발 스크립트와
  동일) → `%TEMP%`에 교체 스크립트 생성(실행 PID 종료 대기 → 엔진/Studio 종료 → robocopy `/E`(도구·문서 보존)로
  설치 폴더 덮어쓰기 → Studio 재시작 → 자기 삭제).
- **빌드 도구 자동 설치**: 빠진 도구만 골라 `winget install --accept-source-agreements --accept-package-agreements -e
  --id Microsoft.DotNet.SDK.10`(없으면 SDK.9) · `EclipseAdoptium.Temurin.17.JDK`, Android는 command-line tools ZIP +
  `sdkmanager --licenses` 자동 동의 + `platform-tools`/`platforms;android-35`/`build-tools;35.0.0` 설치. 모든 줄이
  Studio 카드의 로그창에 실시간으로 흐릅니다(관리자 권한이 필요하면 OS의 UAC 확인 창이 한 번 뜹니다).
- **Android APK 동시 빌드·기기 전달**: 같은 소스에서 `gradlew assembleTabletRelease/PhoneRelease`를 실행해 APK를
  `updates/`에 두고 SHA-256을 기록한 뒤, 연결된 기기에 `update.offer`를 푸시합니다. 기기는 PC에서 스트리밍으로
  내려받아(진행률 표시) 해시를 확인하고 설치합니다.
- **폰 앱: 설치 권한 안내 + 설치 후 자동 재시작**: `canRequestPackageInstalls()`를 먼저 확인하고, 막혀 있으면 그
  설정 화면을 바로 엽니다. `MY_PACKAGE_REPLACED` 리시버가 설치 직후 앱을 다시 열고(Android 10+의 백그라운드 실행
  제한에 걸리면 알림으로 대신 안내), APK 설치는 OS가 한 번 확인하는 정책임을 화면에 명시했습니다.
- **Studio 업데이트 센터 UI**: "PC 소스 자동 빌드" 카드(도구 칩·진행률·실시간 로그·APK 함께 빌드 토글·지금 교체하고
  재시작)를 4개 언어로 추가했습니다.
- **설치기(NSIS) 수정**: `ManifestSupportedOS all`, 헤더 이미지 원본 크기 유지, 환영/완료 문구를 표준 페이지에 맞게
  축약, Markdown을 라이선스 페이지로 띄우던 화면 제거, `SMALLDESC`(항목 아래에서 잘리던 설명) 제거,
  **흰 배경에 흰 글자가 되던 `MUI_BGCOLOR`/`MUI_TEXTCOLOR` 제거**. `scripts/installer-lint.py`가 4개 언어 문자열·
  파일 참조·구문 균형을 검사합니다.
- **PC UI 겹침 수정**: CSS 클래스 `.ghost`를 드래그 오버레이와 버튼(`.btn.ghost`)이 함께 써서 **OTA 카드의 "복원"과
  업데이트 카드의 "릴리스 페이지" 버튼이 흐름에서 빠져 다른 버튼 위에 겹치던 문제**를 `.ghost:not(.btn)`으로 고쳤고,
  8px 높이 막대 안에 넣어 안 보이던 진행률 캡션을 2행 그리드로 바꿨습니다(Studio·태블릿 공통). WPF `Field`의 라벨은
  말줄임+툴팁으로 바꿔 입력칸 위로 넘치지 않게 했습니다. `scripts/selfbuild-render-check.py`가 4개 언어·2개 폭에서
  버튼 겹침/라벨 잘림/카드 밖 넘침을 실제 렌더로 검사합니다.
- **웹 번들 재빌드**: `tray-deck-web-bundle-2.1.0.zip` — 89개 파일 · 878,348 바이트 ·
  SHA-256 `aba0189480944e8356fd6faa550aaaefb09eb430f29c240ce269daf22ee10950` (minNative 2.0.0).

## 2.1.0 — 2026-11-29
**말로 하고, 휘두르고, 파일까지 — 9가지 새 기능.** 웹 번들은 `tray-deck-web-bundle-2.1.0.zip`
(89개 파일, `minNativeVersion 2.0.0` — v2.0.0 APK도 그대로 받아 실행되고, 새 브리지가 없는 부분만 안내로 대체됩니다),
네이티브는 `versionCode 12` / `versionName 2.1.0`입니다.

- **음성 명령**: Android `SpeechRecognizer` 브리지(부분 결과·연속 듣기·무음 톤) + 웹 `SpeechRecognition` 폴백.
  프로필에 저장된 문장·별칭을 엔진 `VoiceMatcher`가 정규화(NFKC·공백/문장부호 제거) 후 정확/포함/토큰/편집거리로
  점수화하고, 임계값(기본 0.75)을 넘으면 연결된 타일·매크로·페이지를 실행합니다. 파형 HUD, 인식 문장, 일치율 칩,
  기기 전용 추가 문장(로컬 실행)까지 포함.
- **자이로 에어마우스 + 레이저**: `TYPE_ROTATION_VECTOR`/`TYPE_GYROSCOPE` 60Hz 스트리밍(웹 `DeviceMotion` 폴백),
  감도·데드존·영점 리셋, 좌/우클릭·스크롤, `pointer` 예산(초당 400). 레이저는 Windows 최상단 클릭통과 WinForms
  오버레이(`ILaserPointer`)로 PC 화면에 빨간 점을 표시합니다.
- **원격 파일 탐색기 + PC 잠금**: 홈/바탕화면/문서/사진/동영상/드라이브 루트, 폴더 탐색(페이지네이션), PC에서 열기,
  청크 다운로드(96KiB 단위, 최대 512MB) 후 폰 다운로드 폴더에 저장. `PathGuard`가 `..`·장치 네임스페이스·루트 밖
  경로를 거부합니다. 상단 원탭 PC 잠금(확인 모달) + 세션 상태.
- **덱 프리셋 마켓플레이스**: 공식 프리셋 8종(게임·방송·영상 편집·코딩·발표·공부·음악·스마트홈)을 엔진에 내장
  (`preset:` 리소스)해 오프라인에서도 동작. 검색·카테고리·미리보기·원클릭 적용, **병합**(페이지 추가 + 액션/매크로/
  테마 ID 재매핑) 또는 **덮어쓰기**(기기 설정·음성·쿨다운·스탠바이는 유지). `TRD1.` 공유 코드(Deflate+Base64URL+SHA-256
  8자)와 QR로 내보내기/불러오기.
- **스탠바이 대시보드**: 플립/모던/미니멀 시계(초·날짜), 포모도로(집중/휴식/라운드·시작/일시정지/건너뛰기, 완료 시 폰
  알림 + PC 트레이 알림), PC CPU/RAM 미니 게이지·현재 창·미디어, OLED 번인 방지 픽셀 시프트, 감광 슬라이더.
- **게임 스킬 쿨다운 덱**: 롤 점멸 300s·순간이동 360s·점화 180s·회복 240s, 발로란트 궁/연막, FPS 수류탄 + 커스텀.
  엔진이 초를 소유(`cooldown.state` 푸시)하고 오프라인에서는 기기 타이머로 동작. 원형 진행 링, 끝나기 5초 전 펄스·
  진동·비프, 완료 알림. 덱 타일 종류 `cooldown` 추가.
- **OBS 컨트롤 센터**: obs-websocket v5(`ws://127.0.0.1:4455`, 인증 알고리즘 동일) — 방송/녹화 시작·중지·일시정지,
  장면 원탭 전환, 마이크·카메라·화면 소스 음소거/표시 토글, 경과 시간·드롭 프레임·kbps 배지. 연결 전에는 데모 화면과
  설정 안내만 보여 주고, 실제 제어는 `obs.config`로 서버를 켜야 합니다.
- **가변 그리드 에디터**: 1×1·2×1·1×2·2×2 병합, 드래그 이동, 겹침/범위 초과 자동 보정(`GridLayout`), 저장은 기존
  편집 모드의 `profile.edit` 경로 그대로. 엔진·Studio·프리셋 가져오기가 같은 규칙을 씁니다.
- **충전·배터리 자동 트리거**: `BatteryManager`/`ACTION_POWER_CONNECTED`·`SCREEN_ON` 브로드캐스트(웹
  `navigator.getBattery()` 폴백) → 충전 연결 시 스탠바이 켜기, N% 이하 저전력, 화면 켜짐 시 페이지 열기 등 규칙.
  디바운스로 중복 방송을 무시하고, PC가 꺼져 있어도 기기에서 실행됩니다.
- **i18n**: `deck.v21.*` 172키를 4개 언어에 추가(총 2,568키), `v21.js`도 한글 리터럴 금지·키 존재 검사 대상에 포함.
- **검증**: Roslyn(csc) Core+Tests 컴파일, **223/223 통과**(v2.1 신규 50케이스: 음성 매칭·쿨다운 보드·그리드 보정·
  트리거·프리셋 마켓/공유코드·경로 방어·OBS 인증), `scripts/v21-render-check.py` 14장 스크린샷 + JS 오류 0(구 APK
  폴백 패스 포함), 번들 `--check` 일치.
- **버전**: Android `versionCode 12` / `2.1.0`, csproj 6종·`setup.nsi`·`ProtocolInfo.AppVersion` 2.1.0.

## 2.0.0 — 2026-11-29
**PC를 손안으로 가져오는 릴리스** — 9가지 라이브 기능 + 접속 전 OTA 확인. 웹 번들은 `tray-deck-web-bundle-2.0.0.zip`
(82개 파일, `minNativeVersion 2.0.0`), 네이티브는 `versionCode 11` / `versionName 2.0.0`으로 올렸습니다.

- **전경 앱 자동 전환**: 엔진 `ForegroundLiveTick`이 400ms 주기로 `GetForegroundWindow`+`GetWindowTextW`를 읽어
  `foreground.state{process,title,pid}`를 푸시. 덱은 규칙(키워드→페이지)으로 슬라이드 전환하고 상단에 앱 칩을 띄웁니다.
  v1.7의 `activeWindow` 폴링은 푸시가 없을 때만 백필로 남습니다.
- **클립보드·이미지 양방향**: `WinClipboard`(CF_UNICODETEXT·CF_DIB↔PNG, 6회 재시도) + `live.request`의
  `clipboard.get/set/setImage/watch`. 덱은 텍스트/이미지 탭, 보내기·가져오기, 4MB 이미지 제한, 받은 텍스트를 기기
  클립보드에도 복사합니다.
- **앱별 실시간 믹서**: `mixer.list/set/watch`(1.5초 푸시). 슬라이더는 0.5초 감속 애니메이션으로 값이 따라가고,
  응답은 Windows에서 다시 읽은 실제 값입니다. 마스터 음소거 포함.
- **트랙패드·무선 키보드**: 전체 화면 멀티터치 트랙패드(이동·탭·두 손가락 탭=우클릭·두 손가락 스크롤·길게 눌러
  드래그) + 궤적/리플 + 보조키·방향키·미디어키·텍스트 입력. `pointer`/`key.text`/`key.hotkey`, 초당 400 이벤트 상한,
  잠금·UIPI에서는 실패를 그대로 표시.
- **PC 화면 미니뷰**: `screen.subscribe`(1~15fps·품질 20~90·최대 폭) → GDI 캡처를 JPEG로 푸시. 잠금 화면은
  `locked:true`만 보내고 픽셀을 보내지 않습니다.
- **원탭 굿나잇**: `system.goodnight`(음소거+볼륨0 → 모니터 끄기 → 잠금 → 선택적 종료 예약). 단계별 결과를
  `SUCCESS/PARTIAL/FAILED`로 보고하고 예약 시 '종료 취소' 버튼을 제공. `system.goodmorning`도 카탈로그에 추가.
- **Wake-on-LAN**: MAC/브로드캐스트를 기기에 저장(수동 입력)하고 PC 설정에도 저장(`wol.set`). 매직 패킷 3회 전송 뒤
  인증 재연결로만 부팅을 확인하며, 웨이브 펄스 애니메이션으로 진행을 보여 줍니다.
- **PC 게이밍 계기판**: 6개 게이지(CPU/GPU/GPU 온도/RAM/FPS/프레임타임) + 스윕 애니메이션, 프레임타임 그래프,
  네트워크·VRAM·1% Low·GPU 전력·업타임·CPU 온도·디스크·상위 프로세스.
- **플러그인 SDK**: `plugins/<id>/plugin.json`(스키마 `protocol/plugin.schema.json`) → `scripts/plugins-build.py`가
  `plugins.js` 생성 → 덱의 플러그인 시트. 플러그인은 화이트리스트 엔진 동작·페이지 이동·클립보드·대기만 실행할 수 있고,
  `docs/PLUGIN_SDK.md`와 샘플 `plugins/sample-focus`를 포함합니다.
- **접속 전 OTA 확인·웹사이트 링크**: 페어링 화면에서 앱/화면 버전, `bundleCheck`, 적용(진행률), 웹사이트·릴리스 노트 링크.
- **애니메이션**: 타일 스프링/팝, 시트·모달 진입·퇴장, 트랙패드 궤적, 믹서 감속 바, 게이지 스윕, 굿나잇·WOL 펄스,
  페이지 슬라이드. 전부 `transform`/`opacity`만 사용하며 `prefers-reduced-motion`·저모션 설정에서 꺼집니다.
- **i18n**: `deck.v18.*` 145키 + `patchnotes.v2_0_0.*` 18키를 4개 언어에 추가(총 2,391키). Kotlin 문구 5개도 번역.
- **검증**: Roslyn(csc)으로 Core·Platform.Windows·테스트 프로젝트 컴파일, 새 `DeckV18Tests` 23케이스 실행 통과,
  `scripts/v18-render-check.py` 데스크톱 18 + 모바일 6 화면 JS 오류 0, 번들 `--check` 일치.
- **버전**: Android `versionCode 11` / `2.0.0`, csproj 6종·`setup.nsi` 2.0.0, `ProtocolInfo.AppVersion` 2.0.0.

## 1.7.0 — 2026-11-29
**OTA 웹 번들 릴리스**(APK·설치 프로그램 변경 없음 · `minNativeVersion 1.6.0`) — v1.6.0 / v1.6.1 앱이 그대로 받습니다.
Adaptive FX(고화질·균형·렉 제로 + 실시간 FPS 배지) · 실행 앱별 자동 프로필 전환 · **타자를 기록하는 매크로 녹화기**(키캡 타임라인·
ms 지연·미리보기·JSON) · 오디오 비주얼라이저 덱 · 웹 원격 덱 · 멀티 콤보 · 버튼 타이머 · 합성 키 사운드 · OLED 트루 블랙 ·
QR 덱 공유 · 클릭 통계·히트맵 · PPT 프레젠테이션 리모트.

- **FX**: `fxMode()`(high/balanced/zero) — `균형`·`렉 제로`는 `backdrop-filter`를 끄고, `렉 제로`는 오로라·입자·컨페티·idle 효과를
  정지. 오버레이가 열리면 배경 캔버스를 멈춤(`html.ovopen`). 진단 시트에 rAF 기반 FPS/프레임 시간 배지.
- **자동 프로필**: 규칙(키워드→페이지)·주기(3/6/15초)·상단 감지 칩. `activeWindow` 브리지가 없으면 그 사실을 표시하고
  테스트 입력으로 같은 경로를 검증. PIN 중에는 전환하지 않음.
- **매크로 녹화기**: `input` 이벤트 diff로 타자(IME 포함) 기록, `keydown`으로 조합키·특수키 기록, 단계별 실제 ms 지연,
  타임라인(키캡·ms 알약·순서·삭제·텍스트 수정), 미리보기 재생, `profileEdit`로 `MacroDef` + `macro.run` 동작 + 실행 버튼 생성.
  JSON 내보내기/가져오기(`backupSave`/`backupOpen`).
- **오디오 덱**: PC 스펙트럼 · 마이크(`getUserMedia` → 실패 시 네이티브 `fxMic` → 내장 비트) · 내장 신스 비트. 버튼별 3밴드 미터.
- **원격 덱**: `?mode=remote`, 연결 정보 카드, 페이지별 큰 버튼 그리드, 즉시 `invoke`.
- **콤보·타이머·키 사운드·OLED·통계·QR·PPT**: 위 릴리스 노트 참고. QR은 `vendor/qrcode.js`(MIT, qrcode-generator 1.4.4)로
  로컬 생성, `CompressionStream('deflate-raw')` + base64url(`z1.`) 페이로드.
- **i18n**: `deck.v17.*` 198키 + `patchnotes.v1_7_0.*` 18키를 4개 언어에 추가(총 2,246키). `patchnotes`는 1.7 카드 세트 선택.
- **버전**: Android `versionCode 9` / `versionName 1.7.0`, csproj 6종·`installer/setup.nsi` 1.7.0, 번들 스크립트 기본값 1.7.0
  (이번 릴리스에는 네이티브 설치 파일을 싣지 않습니다 — v1.6.1 그대로).
- **검증**: `scripts/v17-render-check.py` — 데스크톱 16 + 모바일 6 화면, JS 오류 0.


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
