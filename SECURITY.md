# Security Policy

This document covers the supported versions, the threat model in one table, how certificate pinning works, how to
report a vulnerability and what residual risk remains. Implementation detail lives in
[docs/threat-model.md](docs/threat-model.md), [docs/protocol.md](docs/protocol.md) and
[docs/architecture.md](docs/architecture.md).

## 1. Supported versions

| Version | Security fixes |
|---|---|
| **1.2.x** (protocol v1) | supported |
| 1.1.x (protocol v1) | supported |
| 1.0.x | upgrade to the latest 1.2.x for fixes |
| Unreleased private builds before 1.1 | not supported |

Protocol v1 stays backward compatible; security changes are made additively inside v1. A breaking change bumps
`protocolVersion` and is called out in the release notes.

## 2. Threat model summary

Assumption: **the PC and the tablet share a LAN (private addresses), and that LAN may contain untrusted devices.** No
port is opened to the internet.

| Threat | Defence | Automated tests |
|---|---|---|
| An unauthorised device on the same Wi-Fi | TLS + SPKI pinning, device token (the server stores only its HMAC-SHA256 hash), one-time QR nonce | T004, T008 |
| A fake PC / fake mDNS responder | Discovery only yields address candidates; a mismatched `spkiSha256`/`hostId` is rejected during the TLS handshake | T009 |
| QR replay or brute force | 120 s expiry, atomic single use, reissue revokes the previous code, 10/min per IP plus a global limit, PC approval required, 50-bit short code | T006, T007 |
| Duplicate or replayed commands | `(deviceId, requestId)` UNIQUE ledger, revision check, no re-run of risky work, offline commands never stored | T046, T047, T028 |
| Arbitrary command execution | No shell endpoint on the LAN API, only tile ids registered on the PC, scripts with structured argv/working dir/timeout, URL scheme allow-list, OS-critical processes cannot be terminated | T092 |
| A hostile profile (`.traydeck`) or theme pack (`.traytheme`) | Zip-slip/absolute paths/symlinks/unknown entries/zip bombs refused, size and count limits, checksums, imported scripts/power/absolute paths/rules disabled, SVG scripts and external references refused | T081, T080 |
| Overload or a very slow client | 64 KiB messages, 60 messages/s, 4 sessions, 512-entry high-priority queue (then disconnect), 64-entry telemetry queue (drop-oldest), 15 s request headers | T092 |
| Credential theft | Windows DPAPI (CurrentUser + entropy), Android Keystore AES-GCM, log masking, auth hashes and OBS passwords stripped from backups, `httpToken` memory only | T091, T079 |
| Lock screen or privilege escalation | Engine runs `asInvoker`, refuses input on the lock/secure desktop, fails clearly on UIPI, never bypasses UAC, the sensor helper is a read-only pipe | T048, T082 |
| Lost device | Revoke on the PC: device hash deleted, session closed, `DEVICE_REVOKED` | T010 |
| Exposure to the public internet | Only private/link-local/loopback origins are accepted (middleware), firewall rules are private-profile + local subnet, no UPnP | design |

### 2.1 Certificate pinning

- On start the PC creates a **self-signed ECDSA P-256** certificate and protects the private key with DPAPI.
- The QR code (or the manual pairing data) carries `spkiSha256 = base64(SHA-256(SubjectPublicKeyInfo))`.
- The tablet's `PinnedTrustManager` compares that value with the server certificate's SPKI hash and **aborts the TLS
  handshake** on a mismatch. A discovered address belonging to an attacker cannot connect, because its certificate
  differs.
- If you reinstall or reset the PC and the key changes, the tablet shows *"The PC security key differs…"*. **Do not
  ignore that warning** — pair again only if you really changed your own PC.
- Authentication is token based; **mutual TLS (client certificates) is not used.** Server key protection (DPAPI) and
  device token storage (Keystore) are therefore the core of trust.

### 2.2 Design invariants

1. A tablet sends only `tileId` + `gesture`. Shell strings, paths and argv are never accepted from the LAN.
2. The engine runs with ordinary user rights and never bypasses UAC, UIPI or the lock screen.
3. Input made while disconnected is not stored and is not replayed after a reconnect. Anything unfinished when the
   engine restarts is `UNKNOWN_OUTCOME`.
4. An unsupported sensor reads `null` + `UNSUPPORTED`, never `0`. A security-relevant failure is never shown as
   success.
5. No outside server, cloud or account is added to the product. (The theme hub is an optional read-only download from
   the project's own static site; it is https-only, size-capped, and every file still goes through the pack importer.
   The product keeps working with the hub unreachable.)

## 3. Reporting a vulnerability

**Do not open a public issue.** Use one of the private channels:

- GitHub **Private vulnerability reporting / Security Advisory**:
  <https://github.com/traydev0328/tray-control-deck/security/advisories/new>
  (repository *Security* tab → *Report a vulnerability*)
- If that is not possible, contact the repository owner privately through GitHub.

Please include:

- affected version (build SHA-256) and component (Engine / Studio / Android / installer / protocol)
- reproduction steps or a PoC (minimal if possible)
- what an attacker gains, and the preconditions (same LAN? physical access? a malicious profile file?)

We aim to acknowledge a report within 7 days. Please give us time to ship a fix before public disclosure.

### 3.1 In scope

- The LAN protocol, pairing, TLS pinning, device revocation
- The IPC boundary between Studio and Engine, and the WebView bridges (Studio page, Android player)
- Profile/theme pack import (`.traydeck`, `.traytheme`), asset handling, the backup/restore path
- The installer and the update path
- The online theme hub client (URL handling, redirects, size limits, hash verification)

### 3.2 Out of scope

- Attacks that require an already-administrator account or code execution on the PC
- Physical access to an unlocked device, or a device the user paired themselves
- Denial of service that only affects the local machine's own configuration
- Third-party components (report upstream: LibreHardwareMonitor, PresentMon, NAudio, OkHttp, …)
- Feature requests and "hardening ideas" without a demonstrated impact

## 4. Known residual risk

- **Wake-on-LAN is unauthenticated by design.** Anyone on the same LAN can send a magic packet to a known MAC.
- **No mutual TLS.** A stolen device token is usable until you revoke the device on the PC.
- **The Windows installer is not code signed.** Verify the SHA-256 from the release before running it.
- **Same-LAN attackers can see that the service exists** (mDNS advertisement and an open TCP port on the private
  profile). They cannot connect without the pinned certificate and a valid token.
- Real-device behaviour (WebView2 versions, Android vendor builds) is still unverified; see
  [docs/KNOWN_LIMITATIONS.md](docs/KNOWN_LIMITATIONS.md).

## 5. Deployment guidance

- Use a private/family network profile; never expose port 43728 through a router.
- Revoke a device you no longer use (Studio → Connect · devices → Disconnect).
- Keep the PC's Windows and the tablet's WebView/Chrome up to date.
- Treat `.traydeck` and `.traytheme` files from strangers as untrusted input; the importer will refuse obviously
  hostile content, but a theme can still be ugly, and an imported profile's scripts stay disabled until you enable
  them.

## 6. Licence

Security reports and fixes are handled under the [MIT License](LICENSE).

---

## 한국어 (Korean)

아래는 같은 내용의 한국어 원문입니다. 영어 본문과 충돌하면 영어 본문이 기준입니다.

# 보안 정책

이 문서는 TRAY Control Deck의 **지원 범위, 위협 모델 요약, 인증서 고정 동작, 취약점 제보 절차, 알려진 잔여 위험**을 정리합니다. 구현 세부는 [docs/threat-model.md](docs/threat-model.md), [docs/protocol.md](docs/protocol.md), [docs/architecture.md](docs/architecture.md)를 참고하세요.

## 1. 지원 범위

| 버전 | 보안 수정 |
|---|---|
| **1.1.x** (프로토콜 v1) | 지원 |
| 1.0.x | 보안 수정은 최신 1.1.x로 안내 |
| 1.1.x 이전의 비공개 빌드 | 지원하지 않음 |

프로토콜 v1은 하위 호환을 유지하며, 보안 관련 변경도 v1 안에서 가산적으로 처리하는 것을 원칙으로 합니다. 호환성을 깨는 변경은 `protocolVersion`을 올리고 릴리스 노트에 명시합니다.

## 2. 위협 모델 요약

전제: **PC와 태블릿은 같은 LAN(사설 주소)에 있고, 그 LAN에는 신뢰할 수 없는 기기가 있을 수 있습니다.** 인터넷에는 어떤 포트도 열지 않습니다.

| 위협 | 방어 | 자동 시험 |
|---|---|---|
| 같은 Wi‑Fi의 비인가 기기 | TLS + SPKI 고정, 기기 토큰(서버는 HMAC-SHA256 해시만 저장), 1회용 QR nonce | T004, T008 |
| 가짜 PC/mDNS 서버 | 검색 결과는 주소 후보일 뿐. `spkiSha256`·`hostId` 불일치 시 TLS 단계에서 거부 | T009 |
| QR 재사용·무차별 시도 | 120초 만료, 원자적 1회 소비, 재발급 시 이전 폐기, IP별 10회/분 + 전역 제한, PC 승인 필수, 단기 코드 50-bit | T006, T007 |
| 중복·재생 명령 | `(deviceId, requestId)` UNIQUE 원장, revision 검사, 위험 작업 재실행 금지, 오프라인 명령 미적재 | T046, T047, T028 |
| 임의 명령 실행 | LAN API에 셸 엔드포인트 없음, PC에 등록된 `tileId`만, 스크립트는 구조화 argv·작업 폴더·timeout, URL scheme 허용 목록, OS 핵심 프로세스 종료 금지 | T092 |
| 악성 프로필(.traydeck) | zip-slip·절대 경로·심볼릭 링크·알 수 없는 항목·압축 폭탄 거부, 크기·개수 제한, 체크섬, 가져온 스크립트·전원·절대 경로·규칙 기본 비활성, SVG 스크립트/외부 참조 거부 | T081, T080 |
| 과부하·느린 클라이언트 | 메시지 64 KiB, 초당 60개, 세션 4개, 고우선 큐 512(초과 시 종료), 텔레메트리 큐 64(drop-oldest), 요청 헤더 15초 | T092 |
| 자격증명 유출 | Windows DPAPI(CurrentUser + entropy), Android Keystore AES-GCM, 로그 마스킹, 백업에서 인증 해시·OBS 비밀번호 제거, `httpToken` 메모리 전용 | T091, T079 |
| 잠금 화면·권한 상승 | 엔진 `asInvoker`, 잠금/보안 데스크톱 입력 거부, UIPI 감지 후 명확한 실패, UAC 우회 없음, 센서 도우미는 읽기 전용 파이프 | T048, T082 |
| 기기 분실 | PC에서 즉시 철회: 기기 해시 삭제 + 세션 종료 + `DEVICE_REVOKED` | T010 |
| 공용 인터넷 노출 | 사설/링크로컬/루프백 원본만 허용(미들웨어), 방화벽 규칙은 개인 프로필·로컬 서브넷, UPnP 없음 | 설계 |

### 2.1 인증서 고정(pinning)

- PC는 시작 시 **ECDSA P-256 자체 서명 인증서**를 만들고 DPAPI로 개인 키를 보호합니다.
- QR(또는 수동 연결 정보)에는 `spkiSha256 = base64(SHA-256(SubjectPublicKeyInfo))`가 들어갑니다.
- 태블릿의 `PinnedTrustManager`는 이 값과 서버 인증서의 SPKI 해시를 비교하고, 다르면 **TLS 핸드셰이크를 거부**합니다. 검색된 주소가 공격자여도 인증서가 다르면 연결되지 않습니다.
- PC를 재설치·초기화해 키가 바뀌면 태블릿은 “PC 보안 키가 다릅니다”를 표시합니다. **경고를 무시하고 진행하지 말고**, 정말 본인 PC가 바뀐 경우에만 다시 페어링하세요.
- 인증은 기기 토큰 기반이며 **상호 TLS(클라이언트 인증서)는 사용하지 않습니다.** 따라서 서버 키 보호(DPAPI)와 기기 토큰 저장(Keystore)이 신뢰의 핵심입니다.

### 2.2 설계 불변식

1. 태블릿은 `tileId` + `gesture`만 보냅니다. 셸 문자열·경로·argv를 LAN에서 받지 않습니다.
2. 엔진은 일반 사용자 권한으로 실행하며 UAC·UIPI·잠금 화면을 우회하지 않습니다.
3. 끊긴 동안의 입력은 저장하지 않고, 재연결 후 자동 실행하지 않습니다. 크래시 후 미완료 명령은 `UNKNOWN_OUTCOME`입니다.
4. 센서 미지원은 `0`이 아니라 `null` + `UNSUPPORTED`입니다. 보안 관련 실패를 성공으로 표시하지 않습니다.
5. 외부 서버·클라우드·계정을 추가하지 않습니다.

## 3. 취약점 제보

**공개 이슈로 제보하지 마세요.** 다음 비공개 경로를 사용해 주세요.

- GitHub **Private vulnerability reporting / Security Advisory**: <https://github.com/traydev0328/tray-control-deck/security/advisories/new>
  (저장소의 *Security* 탭 → *Report a vulnerability*)
- 비공개 제보가 어려우면 저장소 소유자에게 GitHub를 통해 비공개 메시지로 연락해 주세요.

포함하면 좋은 정보:

- 영향받는 버전(빌드 SHA-256)과 구성요소(Engine/Studio/Android/installer/protocol)
- 재현 절차 또는 PoC (가능하면 최소 재현)
- 공격자 위치(같은 LAN / 로컬 사용자 / 악성 프로필 파일 등)
- 영향(정보 노출, 권한 상승, 명령 실행, 서비스 거부 등)
- 로그·스크린샷(개인정보·토큰은 가린 뒤)

**처리**: 개인 프로젝트로 보장된 SLA는 없습니다. 확인되는 대로 회신하고, 수정이 준비되면 릴리스 노트와 `CHANGELOG.md`에 기록합니다. 공개 시점은 수정 릴리스 이후로 협의합니다. 보상금(Bug Bounty)은 운영하지 않습니다.

### 3.1 범위

**포함**: 프로토콜·페어링·TLS 고정, 명령 원장/재실행, 프로필 가져오기, 설치 프로그램, 업데이트, 로그/백업의 비밀 노출, Android WebView 경계(CSP·요청 가로채기), Studio WebView2 경계, 권한 상승.

**제외**: 물리적 접근이 필요한 공격, 이미 장악된 PC/태블릿, 서드파티 구성요소 자체의 취약점(해당 프로젝트에 제보), WOL 매직 패킷을 같은 LAN에서 보낼 수 있는 특성, 코드 서명이 없어 발생하는 평판 경고(SmartScreen), 사용자가 직접 만든 스크립트·매크로의 의도된 동작.

### 3.2 안전한 연구

- 본인이 소유한 기기와 네트워크에서만 시험하세요.
- 다른 사람의 기기·네트워크를 대상으로 하지 마세요.
- 데이터를 파괴하거나 서비스를 중단시키는 시험은 하지 마세요.
- 선의의 연구에는 법적 조치를 취하지 않습니다. 다만 위 범위를 벗어난 행위는 보호하지 않습니다.

## 4. 알려진 잔여 위험

- **코드 서명 없음**: Windows 설치 파일은 서명되지 않아 SmartScreen 경고가 뜰 수 있습니다. 배포처의 SHA-256과 대조하세요.
- **WOL**: 같은 LAN의 누구나 매직 패킷을 보낼 수 있습니다(WOL의 특성). 깨어난 뒤에는 인증된 연결만 허용됩니다.
- **상호 TLS 미사용**: 서버 키가 유출되면(예: PC 관리자 권한 탈취) 고정이 무력화될 수 있습니다. 이는 이미 PC가 장악된 상황입니다.
- **실기기 미검증**: 잠금 화면·UAC·방화벽·WebView2·Keystore 동작은 코드와 자동 테스트로만 확인되었습니다. 실기기 검증 전에는 보안 주장을 최소화해 읽어 주세요.
- **서드파티**: LibreHardwareMonitor(MPL-2.0), PresentMon(MIT), .NET/AndroidX 등은 각 프로젝트의 보안 정책을 따릅니다. 목록: [LICENSES/THIRD_PARTY_NOTICES.md](LICENSES/THIRD_PARTY_NOTICES.md).

## 5. 배포·운영 권고

- 신뢰하는 LAN(집)에서만 사용하고, Windows 네트워크 프로필을 **개인**으로 두세요.
- 공유기의 **AP/클라이언트 격리**를 켜면 기기끼리 연결되지 않습니다. 필요할 때만 끄세요.
- 공용 Wi‑Fi에서는 사용하지 마세요.
- 모르는 `.traydeck` 파일을 가져오지 말고, 가져온 뒤에는 스크립트·전원·자동화를 **직접 검토**한 뒤 활성화하세요.
- 태블릿을 잃어버리면 PC Studio에서 즉시 **연결 해제(인증 철회)** 하세요.

## 6. 라이선스

이 정책은 [MIT License](LICENSE)로 배포되는 프로젝트에 적용됩니다.
