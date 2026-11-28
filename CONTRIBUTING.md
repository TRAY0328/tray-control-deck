# Contributing to TRAY Control Deck

Thanks for taking the time to help. This page covers the development environment, repository rules, how to change the
protocol schema, the PR checklist, and how to contribute **themes** and **translations**.

- Code of conduct: [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)
- Security problems: use the private path in [SECURITY.md](SECURITY.md), never a public issue.
- Licence: contributions are accepted under the [MIT License](LICENSE) (inbound = outbound).

---

## 1. What you can contribute

| Kind | How |
|---|---|
| Bug report | [Bug report](.github/ISSUE_TEMPLATE/bug_report.yml) — include build SHA-256, OS/device, steps, log |
| Feature request | [Feature request](.github/ISSUE_TEMPLATE/feature_request.yml) — describe the problem and alternatives first |
| Real-device verification | Add results and evidence for T001–T095 from [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md) in a PR |
| Code | Core, Windows, Android, Studio, installer — follow the rules below |
| Themes | A theme JSON (format v2) + screenshots + contrast check ([section 8](#8-theme-contributions)), or a `.traytheme` pack |
| Translation | Korean/English UI strings, `docs/README_EN.md`, error text ([section 9](#9-translation-contributions)) |
| Documentation | Typos, unclear steps, missing troubleshooting — only what you actually reproduced |

**Not welcome:** marking an unverified feature "complete", invented numbers/reviews/download counts, a LAN endpoint that
runs arbitrary shell strings, bypassing UAC or the lock screen, adding an outside server/account/cloud sync, or making
tests pass by disabling them.

## 2. Development environment

| Tool | Version | Note |
|---|---|---|
| .NET SDK | **10.0.x** (verified with 10.0.404) | self-contained publish on runtime 10.0.15 |
| JDK | **17+** (verified with OpenJDK 21) | Gradle 8.14.3 |
| Android SDK | platform **36**, build-tools **36.0.0** | minSdk 29, targetSdk 36 |
| NSIS | **3** (`makensis`) | Windows installer |
| PowerShell | 7 recommended | Windows scripts |
| Node.js | 20+ (verified with 22) | only for `verify-i18n.py`'s JS checks, `i18n-smoke.mjs`, `hub-render-check.mjs` |
| Python | 3.10+ | `scripts/verify-i18n.py`, `scripts/sync-theme-runtime.py` (no other toolchain needed) |

Windows apps can be built on Linux (`EnableWindowsTargeting` is on). Android emulators do not run without KVM, so UI
changes are checked on a real device or with the Chromium preview scripts.

### First build

```bash
git clone https://github.com/traydev0328/tray-control-deck.git
cd tray-control-deck

# Everything: tests → Windows publish → NSIS → Android test/lint/APK → interop → SHA256SUMS
scripts/build-all.sh

# Fast loop
dotnet test windows/TrayControlDeck.sln -c Release
scripts/interop-test.sh
( cd android && ./gradlew :app:testDebugUnitTest :app:lintRelease )
python3 scripts/verify-i18n.py
python3 scripts/sync-theme-runtime.py --check
node scripts/hub-render-check.mjs
```

```powershell
# Windows
.\scripts\test-all.ps1
.\scripts\build-windows.ps1 -Configuration Release -Runtime win-x64
.\scripts\build-android.ps1
.\scripts\package.ps1
.\scripts\verify-release.ps1
```

### UI preview without a device

```bash
node windows/ui-preview/shoot.js      # Studio screens with mock data (Chromium)
node android/ui-preview/shoot.js      # player screens with mock data
node scripts/i18n-smoke.mjs           # both i18n runtimes and dictionaries
node scripts/hub-render-check.mjs     # Themes screen: hub cards, search, filters, installed badge
```

## 3. Repository boundaries and design rules

- `TrayDeck.Core` is cross-platform (net10.0) and must not reference Windows-only APIs. Anything OS-specific goes
  behind `IPlatform` in `TrayDeck.Platform.Windows`.
- The Studio page has **no network**. All engine work goes through the WebView host bridge → named pipe. A feature
  that needs the internet (for example the theme hub) is implemented in the engine.
- The engine never executes arbitrary strings from the LAN: a tablet sends a tile id and a gesture, nothing else.
- The engine keeps `asInvoker`; no UAC/UIPI/lock-screen bypass, ever.
- New UI text is added as Korean source strings wrapped in `i18n('…')` (Studio/player) or `L10n.T("…")` (C#) and must
  come with English text — `verify-i18n.py` fails otherwise.
- Built-in themes are data, not code: add `themes/builtin/<n>-<id>.json`, then run
  `python3 scripts/sync-theme-runtime.py` so both apps bundle it.

## 4. Protocol schema changes

1. Change `protocol/*.schema.json` and add/adjust a fixture in `protocol/fixtures/`.
2. Update both the .NET tests (`windows/tests/TrayDeck.Tests`) and the Kotlin tests (`android/app/src/test`); they
   must parse the same fixture.
3. Keep protocol version `1` for compatible additions; a breaking change needs an ADR in `CHANGELOG.md` and a new
   `protocolVersion`.
4. Update `docs/protocol.md` in the same PR.

## 5. Branches and commits

- Branch from `main`: `feat/<short>`, `fix/<short>`, `docs/<short>`, `theme/<id>`, `i18n/<scope>`.
- Commit messages follow Conventional Commits: `feat(studio): theme hub search`, `fix(engine): keep hub cache on
  timeout`, `docs(readme): english main`.
- One concern per commit; do not mix formatting-only changes with behaviour changes.

## 6. Code style

- C#: file-scoped namespaces, nullable enabled, `dotnet format` clean, no new warnings.
- JS: ES modules, no bundler, no dependency for the Studio/player UI; text through `i18n()`; no network from the page.
- Kotlin: ktlint-compatible formatting, no new dependencies without a licence note.
- Keep comments about *why*, not *what*; do not restate a loop in a comment.

## 7. Tests and verification

Run before a PR:

```bash
dotnet test windows/TrayControlDeck.sln -c Release
( cd android && ./gradlew :app:testDebugUnitTest :app:lintRelease )
scripts/interop-test.sh
python3 scripts/verify-i18n.py
python3 scripts/sync-theme-runtime.py --check
node scripts/hub-render-check.mjs
```

- Add a test for new behaviour. If a test is genuinely impossible, say why in the PR and leave a fixture or a manual
  procedure instead.
- Code that cannot run here (Windows APIs) still needs compile verification **and** a device checklist entry. Never
  write PASS for something you did not run.
- UI changes: Chromium preview with zero JS errors, plus a screenshot if possible.
- Performance numbers need the environment (CPU, OS, network). Loopback RTT is not LAN performance.

## 8. Theme contributions

Themes are `themes/builtin/*.json` files (format v2, schema in `themes/schema/theme.schema.json`) — or a
`.traytheme` pack for the store. See [themes/README.md](themes/README.md) for every field and effect name.

```jsonc
{
  "themeId": "my-theme",
  "name": "MY THEME",
  "tokens": { "background": "#0B1020", "surface": "#141B2E", "surfaceAlt": "#1D2740",
              "text": "#F2F5FA", "textDim": "#98A3B8", "accent": "#4F7EFF",
              "success": "#3CCB7F", "warning": "#F5B23C", "danger": "#F2545B",
              "radius": 18, "spacing": 10, "shadow": 2, "glow": false, "fontScale": 1, "light": false },
  "motion": { "pageTransition": "slide", "durationMs": 220, "press": "ripple" },
  "fx":     { "background": "aurora", "intensity": 0.6, "speed": 1.0, "overlay": "none" },
  "tile":   { "surface": "glass", "shape": "rounded", "border": 1, "iconStyle": "tint", "blur": 14 }
}
```

Checklist:

- [ ] `text`/`textDim` contrast on `background`/`surface` is **WCAG AA (4.5:1)** or better
- [ ] white text on `accent` is 4.5:1 or better (buttons)
- [ ] `light: true` is used for light themes, and night brightness/contrast are not inverted
- [ ] `rgb`/`glow` never flicker (no more than 3 changes per second)
- [ ] the theme loads in the Themes screen without validation errors, and the `.traytheme` round trip works
- [ ] two screenshots (tablet landscape, phone portrait) plus the contrast numbers in the PR
- [ ] no third-party logos, characters or paid fonts

## 9. Translation contributions

- **Documents:** `docs/README_KO.md` and `docs/README_EN.md` keep the same section order; change both in one PR.
- **App strings:** add the Korean source string, then run `python3 scripts/sync-lang.py` and
  `python3 scripts/build-lang.py`; `verify-i18n.py` must report 0 failures. English lives in
  `scripts/lang-en.by-key.json` (hand-kept, key → English).
- **Android resources:** `values/` is English, `values-ko/` Korean; `values-en/` repeats the English default so a
  translator sees the pair. Keys and `%1$s`-style placeholders must match.
- Identifiers, command names, paths and error codes are not translated — only their descriptions.
- Tone: short and exact. Words like "perfect", "always" or "100%" only with evidence.
- After translating, check the screen at 360 px width for clipping.

## 10. PR checklist

Copy this into the PR body:

- [ ] One paragraph on the purpose and the user impact
- [ ] Linked issue (`Closes #…`)
- [ ] `dotnet test` passing
- [ ] Android unit tests passing, lint errors 0
- [ ] `scripts/interop-test.sh` → `INTEROP OK`
- [ ] `python3 scripts/verify-i18n.py` → 0 failures (if any UI text changed)
- [ ] Protocol schema change → fixture, both test suites and an ADR updated
- [ ] Test added for new behaviour, or the reason it could not be plus a manual procedure
- [ ] UI change → Chromium preview with 0 JS errors + screenshot
- [ ] No secrets, tokens or personal data in code, logs or screenshots
- [ ] Nothing unverified is described as PASS/complete
- [ ] `docs/KNOWN_LIMITATIONS.md` / `CHANGELOG.md` updated where relevant
- [ ] No licence problem (new dependency: record licence and why the version is pinned)

## 11. Releases and the signing key

- Release signing needs `signing/keystore.properties` + `signing/tray-release.jks`. **Never commit them.**
- Do not create a new key to work around a missing one — ask the owner. A different key cannot update an existing
  install.
- Never print keys or passwords, not even in a log.
- Every release produces `dist/SHA256SUMS.txt` and is published with the tests that were actually run.

## 12. Contact

- Questions and bugs: GitHub Issues
- Security: [SECURITY.md](SECURITY.md) (private)
- Code of conduct violations: contact the repository owner privately.

---

## 한국어 안내 (Korean)

아래는 같은 내용의 한국어 원문입니다. 영어 본문과 충돌하면 영어 본문이 기준입니다.

# 기여 안내

TRAY Control Deck에 관심을 가져 주셔서 고맙습니다. 이 문서는 **개발 환경, 브랜치·커밋 규칙, 프로토콜 스키마 변경 절차, PR 체크리스트, 테마·번역 기여 방법**을 정리합니다.

- 행동 강령: [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)
- 보안 취약점: 공개 이슈가 아니라 [SECURITY.md](SECURITY.md)의 비공개 절차를 사용하세요.
- 라이선스: 기여하는 코드는 [MIT License](LICENSE)로 배포되는 것에 동의하는 것으로 간주합니다(inbound = outbound).

---

## 1. 기여할 수 있는 것

| 종류 | 방법 |
|---|---|
| 버그 제보 | [Bug report](.github/ISSUE_TEMPLATE/bug_report.yml) — 빌드 SHA-256, OS/기기, 재현 절차, 로그 포함 |
| 기능 제안 | [Feature request](.github/ISSUE_TEMPLATE/feature_request.yml) — 해결하려는 문제와 대안을 먼저 적어 주세요 |
| 실기기 검증 | [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md)의 T001–T095 체크리스트 결과와 증거를 PR로 추가 |
| 코드 | Core·Windows·Android·Studio·설치 프로그램. 아래 규칙을 따라 주세요 |
| 테마 | 프로필 테마 토큰 JSON + 스크린샷 + 대비 검사 결과 ([8장](#8-테마-기여)) |
| 번역 | `docs/README_EN.md`, 홈페이지 `/en/` 문구, 오류 문구 ([9장](#9-번역-기여)) |
| 문서 | 오타·모호한 설명·빠진 문제 해결 절차. 실제로 재현한 내용만 적어 주세요 |

**환영하지 않는 것**: 검증되지 않은 기능을 "완성"으로 표기하는 변경, 가짜 수치·후기·다운로드 수, LAN API를 통한 임의 셸 실행, UAC/잠금 화면 우회, 외부 서버·계정·클라우드 동기화 추가, 기존 테스트를 끄거나 건너뛰어 통과시키는 변경.

## 2. 개발 환경

### 2.1 공통 요구 사항

| 도구 | 버전 | 비고 |
|---|---|---|
| .NET SDK | **10.0.x** (검증: 10.0.404) | 런타임 10.0.15 기준으로 자체 포함 게시 |
| JDK | **17 이상** (검증: OpenJDK 21) | Gradle 8.14.3 |
| Android SDK | platform **36**, build-tools **36.0.0** | minSdk 29, targetSdk 36 |
| NSIS | **3** (`makensis`) | Windows 설치 프로그램 |
| PowerShell | 7 권장 | Windows 스크립트 |
| Node.js | 22 LTS, pnpm 9 | 홈페이지(`website/`) 작업 시에만 |

Linux에서도 Windows 앱을 빌드할 수 있습니다(`EnableWindowsTargeting`). Android 에뮬레이터는 KVM이 없는 환경에서 실행되지 않으므로, UI 변경은 실기기 또는 Chromium 미리보기로 확인해야 합니다.

### 2.2 첫 빌드

```bash
git clone https://github.com/traydev0328/tray-control-deck.git
cd tray-control-deck

# 전체: 테스트 → Windows publish → NSIS → Android test/lint/APK → 상호운용 → SHA256SUMS
scripts/build-all.sh

# 빠른 반복
dotnet test windows/TrayControlDeck.sln -c Release
scripts/interop-test.sh
( cd android && ./gradlew :app:testDebugUnitTest :app:lintRelease )
```

```powershell
# Windows
.\scripts\test-all.ps1
.\scripts\build-windows.ps1 -Configuration Release -Runtime win-x64
.\scripts\build-android.ps1
.\scripts\package.ps1
.\scripts\verify-release.ps1
```

### 2.3 UI 미리보기(실기기 없이)

HTML UI는 모의 데이터로 Chromium에서 렌더링해 레이아웃과 JS 오류를 확인할 수 있습니다. 이 미리보기는 **배포물에 포함되지 않으며**, 스크린샷에도 "미리보기"라고 표시해야 합니다.

```bash
node windows/ui-preview/shoot.js   # evidence/studio-preview/*.png
node android/ui-preview/shoot.js   # evidence/ui-preview/*.png
```

Playwright/Chromium 경로가 다르면 `CHROMIUM_PATH` 환경변수를 사용합니다.

### 2.4 홈페이지

```bash
cd website
pnpm install
TRAY_CONTROL_DECK_DIR=.. pnpm build    # 본체를 ../ 로 지정 (website/가 본체 저장소 안에 있는 경우)
node scripts/check-dist.mjs
pnpm serve & BASE_URL=http://127.0.0.1:4322 node tests/verify.mjs
```

## 3. 저장소 경계와 설계 규칙

| 위치 | 규칙 |
|---|---|
| `windows/src/TrayDeck.Core` | **크로스 플랫폼(net10.0)**. Windows API·P/Invoke를 넣지 마세요. OS 기능은 `IPlatform` 뒤에 둡니다. Linux CI에서 실제 TLS·SQLite·동기화 E2E가 돌아야 합니다. |
| `windows/src/TrayDeck.Platform.Windows` | Windows 전용 구현만. 다른 프로젝트가 이 프로젝트를 참조하지 않게 합니다. |
| `windows/src/TrayDeck.Studio` | WPF 호스트 + `ui/`(HTML). HTML은 `postMessage`로만 호스트와 통신하고, 엔진 IPC는 호스트가 대신 호출합니다. `ui/`에서 네트워크 요청을 만들지 마세요. |
| `android/app/src/main/assets/ui` | 로컬 HTML/CSS/JS. CSP `connect-src 'none'`과 요청 가로채기를 유지해야 합니다. 네트워크·TLS·Keystore는 전부 네이티브 코드 담당입니다. |
| `protocol/` | 스키마와 fixture가 단일 진실 원천. 4장의 절차를 따릅니다. |
| `installer/` | NSIS 3. 관리자 권한은 설치/제거에만, 엔진은 `asInvoker`. |

**절대 규칙**

1. 가짜 데이터·가짜 성공·가짜 진행률을 만들지 않습니다. 센서 미지원은 `0`이 아니라 `null` + `UNSUPPORTED`입니다.
2. 태블릿은 `tileId` + `gesture`만 보냅니다. 임의 명령·셸 문자열 엔드포인트를 추가하지 않습니다.
3. 끊긴 동안의 명령을 저장하거나 재연결 후 자동 실행하지 않습니다. 크래시 후 미완료 명령은 `UNKNOWN_OUTCOME`입니다.
4. 엔진은 일반 사용자 권한으로 실행합니다. UAC·UIPI·잠금 화면 우회를 추가하지 않습니다.
5. 외부 서버·클라우드·회원가입을 추가하지 않습니다.
6. 의존성 버전을 바꾸면 이유를 `CHANGELOG.md`의 ADR에 기록합니다.

## 4. 프로토콜 스키마 변경 규칙

프로토콜은 **v1**이며, 태블릿과 PC가 서로 다른 버전으로 업데이트되는 상황을 전제로 합니다.

1. **스키마가 먼저**: `protocol/*.schema.json`을 수정하고, 같은 PR에서 `protocol/fixtures/`에 성공·실패 fixture를 추가합니다. .NET과 Kotlin 테스트가 **같은 fixture**를 파싱해야 합니다.
2. **v1에서는 가산적 변경만**: 새 필드는 선택(optional)으로 추가하고, 기존 필드의 의미·타입·기본값을 바꾸지 않습니다. 필수 필드 추가·이름 변경·삭제는 `protocolVersion`을 올리는 별도 PR입니다.
3. **enum 확장**: 알 수 없는 값을 받는 쪽은 거부가 아니라 무시/기본값 처리 규칙을 먼저 정하고 테스트합니다. 알 수 없는 `type`은 거부합니다(현재 동작).
4. **오류 코드**: `windows/src/TrayDeck.Core/Protocol/ErrorCodes.cs`와 Android의 대응 표를 함께 수정하고, 한국어/영어 문구·해결 방법·재시도 가능 여부를 채웁니다. 모든 오류에 `correlationId`를 포함합니다.
5. **상호운용 필수**: `scripts/interop-test.sh`가 페어링 → 동기화(영상 자산) → 센서 → 명령 → RTT → 재연결을 실제 TLS로 통과해야 합니다.
6. **마이그레이션 기록**: 호환성 영향(이전 태블릿/PC가 어떻게 동작하는지)을 PR 설명과 `CHANGELOG.md` ADR에 적습니다.

실제 스키마 검사는 `TrayDeck.Tests`의 `ProtocolTest`와 Android `ProtocolTest`가 담당합니다. 새 fixture는 **양쪽 테스트에 모두 등록**해야 하며, 한쪽만 통과하는 변경은 머지하지 않습니다.

## 5. 브랜치·커밋 규칙

### 브랜치

| 이름 | 용도 |
|---|---|
| `main` | 배포 가능한 상태. 직접 force-push 금지, 리뷰 후 머지 |
| `feat/<짧은-설명>` | 기능 |
| `fix/<짧은-설명>` | 버그 수정 |
| `docs/<짧은-설명>` | 문서 |
| `web/<짧은-설명>` | 홈페이지 |
| `chore/<짧은-설명>` | 빌드·의존성 |

- 한 PR은 한 가지 목적. 리팩터링과 기능 변경을 섞지 않습니다.
- 커밋은 논리 단위로 나누고, 빌드가 깨지는 커밋을 남기지 않습니다.
- 실기기 검증 결과는 코드 PR과 분리해 `evidence/`에 추가하는 PR로 보내는 것을 권장합니다.

### 커밋 메시지 — Conventional Commits

```
<type>(<scope>): <요약 50자 이내>

왜 바꿨는지, 무엇이 달라지는지, 어떻게 검증했는지.
호환성 영향이 있으면 명시.
```

- type: `feat` `fix` `docs` `test` `refactor` `perf` `build` `ci` `chore` `revert`
- scope: `core` `windows` `engine` `studio` `android` `protocol` `installer` `docs` `web` `evidence` `build`
- 예:
  - `fix(android): API 30 getDisplay() 호출을 DisplayManager 로 교체`
  - `feat(protocol): telemetry.delta 에 spectrum 선택 필드 추가`
  - `docs(security): 인증서 고정 실패 시 동작 보강`
- 본문은 한국어 또는 영어 모두 가능합니다. 한 커밋 안에서 섞지 마세요.

## 6. 코드 스타일

- **C#**: nullable 활성, `async`/`await` 우선, UI 스레드 블로킹 금지, 공개 API에 XML 주석 권장. `dotnet format` 결과를 커밋에 포함하세요.
- **Kotlin**: 공식 스타일(4 spaces, trailing comma), `StateFlow`는 `collectAsState`로 구독, lint 오류 0 유지.
- **HTML/CSS/JS(Studio·Player·웹)**: 외부 CDN 금지, 인라인 `<script>` 금지(사이트 CSP `script-src 'self'`), 애니메이션은 `transform`/`opacity` 중심, `prefers-reduced-motion` 존중.
- **로그**: 비밀번호·토큰·인증 해시·개인 경로를 남기지 않습니다. `Redaction` 테스트를 통과해야 합니다.
- 새 사용자 문구는 한국어와 영어를 함께 넣고, 오류 문구에는 **원인 + 해결 방법**을 적습니다.

## 7. 테스트와 검증

PR 전에 실행:

```bash
dotnet test windows/TrayControlDeck.sln -c Release          # 57개
( cd android && ./gradlew :app:testDebugUnitTest :app:lintRelease )
scripts/interop-test.sh                                      # INTEROP OK
```

- 새 동작에는 테스트를 추가합니다. "테스트가 어렵다"면 그 이유를 PR에 적고, 최소한 fixture 또는 수동 절차를 남깁니다.
- Windows API처럼 이 환경에서 실행할 수 없는 코드는 **컴파일 검증**과 **실기기 체크리스트 항목**을 함께 추가합니다. 실행하지 않은 것을 PASS로 적지 않습니다.
- UI 변경은 Chromium 미리보기에서 JS 오류 0을 확인하고, 가능하면 실기기 스크린샷을 첨부합니다.
- 성능 수치는 측정 환경(CPU, OS, 네트워크)과 함께 기록합니다. 루프백 RTT를 LAN 성능으로 표기하지 않습니다.

## 8. 테마 기여

테마는 프로필 문서의 `themes[]` 항목입니다(별도 파일 형식이 아닙니다).

```json
{
  "themeId": "my-theme",
  "name": "MY THEME",
  "tokens": {
    "background": "#0B1020", "surface": "#141B2E", "surfaceAlt": "#1D2740",
    "text": "#F2F5FA", "textDim": "#98A3B8",
    "accent": "#4F7EFF", "success": "#3CCB7F", "warning": "#F5B23C", "danger": "#F2545B",
    "radius": 18, "spacing": 10, "shadow": 2,
    "glow": false, "rgb": false, "outline": false, "fontScale": 1, "light": false
  },
  "motion": { "pageTransition": "slide", "durationMs": 220, "pressScale": 0.96 }
}
```

체크리스트:

- [ ] `text`/`textDim`이 `background`/`surface` 위에서 **WCAG AA(4.5:1)** 이상
- [ ] `accent` 위의 흰 글자 대비 4.5:1 이상(버튼)
- [ ] `light: true`이면 라이트 테마로, 야간 밝기·대비가 반대로 뒤집히지 않는지 확인
- [ ] `rgb`/`glow`는 깜빡임을 만들지 않음(초당 3회 이상 변화 금지)
- [ ] `pageTransition`은 `slide` `fade` `spring` `parallax` `flip` 중 하나
- [ ] 스크린샷 2장(태블릿 가로, 폰 세로)과 대비 계산 결과를 PR에 첨부
- [ ] 타사 로고·캐릭터·유료 폰트를 쓰지 않음

## 9. 번역 기여

- **문서**: `docs/README_KO.md`와 `docs/README_EN.md`는 같은 구조(A–H 절)를 유지합니다. 한쪽만 고치면 다른 쪽도 같은 PR에서 맞춰 주세요.
- **홈페이지**: `/`(한국어)와 `/en/`(영어)가 같은 컴포넌트를 공유합니다. 문구는 `src/lib/i18n.ts`와 `src/lib/content/`에 모여 있으니, 코드가 아니라 데이터를 고칩니다.
- **앱 문구**: 식별자·명령 이름·경로는 번역하지 않습니다. 오류 코드는 그대로 두고 설명만 번역합니다.
- **톤**: 짧고 정확하게. "완벽", "무조건", "100%" 같은 보장 표현은 검증 근거가 있을 때만 사용합니다.
- 번역 후 해당 언어 화면에서 잘림·가로 넘침이 없는지 360px 폭에서 확인합니다.

## 10. PR 체크리스트

PR 본문에 아래를 복사해 채워 주세요.

- [ ] 변경 목적과 사용자 영향을 한 문단으로 설명했다
- [ ] 관련 이슈를 연결했다(`Closes #...`)
- [ ] `dotnet test` 57/57 통과
- [ ] Android 단위 테스트 10/10 · lint 오류 0
- [ ] `scripts/interop-test.sh` → `INTEROP OK`
- [ ] 프로토콜 스키마를 바꿨다면 fixture·양쪽 테스트·ADR를 함께 갱신했다
- [ ] 새 동작에 테스트를 추가했거나, 추가하지 못한 이유와 수동 절차를 적었다
- [ ] UI 변경은 Chromium 미리보기 JS 오류 0 + 스크린샷(가능하면 실기기)
- [ ] 비밀·토큰·개인정보가 코드·로그·스크린샷에 없다
- [ ] 검증하지 않은 동작을 PASS/완성으로 표기하지 않았다
- [ ] `docs/KNOWN_LIMITATIONS.md`·`CHANGELOG.md`에 해당하면 반영했다
- [ ] 라이선스상 문제가 없다(새 의존성은 라이선스와 버전 고정 이유 기록)

## 11. 릴리스와 서명 키

- 릴리스 서명은 `signing/keystore.properties` + `signing/tray-release.jks`가 있어야 합니다. **저장소에 포함하지 않습니다.**
- 키가 없으면 새 키를 만들지 말고 소유자에게 요청하세요. 다른 키로 서명하면 기존 설치본을 업데이트할 수 없습니다.
- 키·비밀번호를 커밋하거나 로그에 출력하지 마세요.
- 릴리스마다 `dist/SHA256SUMS.txt`를 생성하고, 실제 실행한 테스트 결과와 함께 게시합니다.

## 12. 문의

- 일반 질문·버그: GitHub Issues
- 보안: [SECURITY.md](SECURITY.md) (비공개)
- 행동 강령 위반: 저장소 소유자에게 비공개로 알려 주세요.
