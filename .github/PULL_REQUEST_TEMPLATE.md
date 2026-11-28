## What changes

<!-- One paragraph: purpose, user impact, related issue (Closes #…) -->

## Why

<!-- Reproducible problem, evidence (log / test / screenshot), alternatives considered -->

## Type

- [ ] Bug fix
- [ ] New feature
- [ ] Protocol / schema
- [ ] Documentation
- [ ] Theme / translation
- [ ] Build, CI or dependency
- [ ] Refactor (no behaviour change)

## Verification

<!-- The commands you actually ran and their results. Never write PASS for something you did not run. -->

```
dotnet test windows/TrayControlDeck.sln -c Release        → … / …
android: :app:testDebugUnitTest :app:lintRelease           → … / …, lint 0
scripts/interop-test.sh                                    → INTEROP OK
python3 scripts/verify-i18n.py                             → 0 failure(s)
python3 scripts/sync-theme-runtime.py --check              → up to date
node scripts/hub-render-check.mjs                          → all checks passed   (Themes screen)
UI preview (Chromium)                                      → 0 JS errors
```

- [ ] I ran the checks above and wrote the results here
- [ ] A protocol change updates `protocol/fixtures/` **and both** the .NET and Kotlin tests
- [ ] New behaviour has a test, or the reason it could not have one plus a manual procedure
- [ ] Nothing unverified on real hardware is marked "complete / PASS"
- [ ] A UI change comes with a screenshot (device capture if possible)
- [ ] `docs/KNOWN_LIMITATIONS.md` and `CHANGELOG.md` are updated where relevant
- [ ] No secrets, tokens or personal data in code, logs or screenshots
- [ ] New dependencies: licence checked and the pinned version justified

## Screenshots / logs

<!-- Drag files here. Mask IPs, user names and personal data. -->
