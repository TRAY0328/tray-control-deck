## 무엇을 바꾸나요

<!-- 한 문단으로: 변경 목적, 사용자 영향, 관련 이슈(Closes #…) -->

## 왜 필요한가요

<!-- 재현 가능한 문제, 근거(로그·테스트·스크린샷), 검토한 대안 -->

## 변경 유형

- [ ] 버그 수정
- [ ] 새 기능
- [ ] 프로토콜 / 스키마
- [ ] 문서
- [ ] 테마 / 번역
- [ ] 빌드 · CI · 의존성
- [ ] 리팩터링 (동작 변화 없음)

## 검증

<!-- 실제로 실행한 명령과 결과. 실행하지 않은 것은 PASS로 적지 마세요. -->

```
dotnet test windows/TrayControlDeck.sln -c Release        → 57 / 57
android: :app:testDebugUnitTest :app:lintRelease           → 10 / 10, lint 0
scripts/interop-test.sh                                    → INTEROP OK
UI 미리보기 (Chromium)                                     → JS 오류 0
```

- [ ] 위 테스트를 실행했고 결과를 적었습니다
- [ ] 프로토콜 스키마를 바꿨다면 `protocol/fixtures/`와 **.NET·Kotlin 양쪽 테스트**를 갱신했습니다
- [ ] 새 동작에 테스트를 추가했거나, 추가하지 못한 이유와 수동 절차를 적었습니다
- [ ] 실기기에서 확인하지 못한 동작을 "완성/PASS"로 표기하지 않았습니다
- [ ] UI 변경은 스크린샷(가능하면 실기기)을 첨부했습니다
- [ ] `docs/KNOWN_LIMITATIONS.md` · `CHANGELOG.md`에 반영할 내용이 있으면 반영했습니다
- [ ] 비밀·토큰·개인정보가 코드·로그·스크린샷에 없습니다
- [ ] 새 의존성의 라이선스와 버전 고정 이유를 확인했습니다

## 스크린샷 / 로그

<!-- 필요 시 첨부. 개인정보·토큰은 가려 주세요. -->

## 체크리스트

- [ ] [CONTRIBUTING.md](../CONTRIBUTING.md)의 규칙을 따랐습니다
- [ ] [CODE_OF_CONDUCT.md](../CODE_OF_CONDUCT.md)를 준수합니다
- [ ] 기여 내용을 [MIT License](../LICENSE)로 배포하는 데 동의합니다
