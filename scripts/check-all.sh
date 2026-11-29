#!/usr/bin/env bash
# Every check for the language support that can run in this environment.
#
#   bash scripts/check-all.sh
#
# 1. verify-i18n.py   keys, placeholders, dictionaries, resources, C# map (always runs)
# 2. sync-theme-runtime.py --check   theme runtime + built-in bundle copies are in sync (always runs)
# 3. node --check     real ES-module syntax check of every UI module (skipped without node)
# 4. i18n-smoke.mjs   loads both i18n runtimes and switches language for real (skipped without node)
# 5. hub-render-check renders the Themes screen headlessly: hub cards, search, filters, installed badge
# 6. ui-lang-check    Chromium screenshots of ko → en → ko (skipped without a usable browser)
#
# `dotnet test` and `./gradlew testDebugUnitTest` are not runnable here (no dotnet, JDK or Gradle);
# their tests are windows/tests/TrayDeck.Tests/LocalizationTests.cs and
# android/app/src/test/java/com/tray/controldeck/L10nTest.kt.
set -u
cd "$(dirname "$0")/.." || exit 1
NODE=$(command -v node || true)
[ -z "$NODE" ] && [ -x /workspace/work/node24/bin/node ] && NODE=/workspace/work/node24/bin/node
fail=0

echo "== 1. static verification"
python3 scripts/verify-i18n.py || fail=1

echo "== 1b. theme runtime / built-in bundle in sync"
python3 scripts/sync-theme-runtime.py --check || fail=1

if [ -z "$NODE" ]; then
  echo "== 2-6. node checks skipped: no node found"
  exit $fail
fi

echo "== 2. ES module syntax check"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
n=0
for f in windows/src/TrayDeck.Studio/ui/*.js windows/src/TrayDeck.Studio/ui/i18n/*.js windows/src/TrayDeck.Studio/ui/fx/*.js \
         android/app/src/main/assets/ui/*.js android/app/src/main/assets/ui/i18n/*.js android/app/src/main/assets/ui/fx/*.js; do
  rel=${f#*/}; out="$tmp/$(echo "$rel" | tr '/' '_' | sed 's/\.js$/.mjs/')"
  sed -E "s|from '(\.[^']+)\.js'|from '\1.mjs'|g" "$f" > "$out"
  if ! "$NODE" --check "$out"; then echo "FAIL $f"; fail=1; fi
  n=$((n + 1))
done
echo "  checked $n modules"

echo "== 3. i18n runtime smoke test"
"$NODE" scripts/i18n-smoke.mjs || fail=1

echo "== 4. Themes screen headless render (online theme hub)"
"$NODE" scripts/hub-render-check.mjs || fail=1

echo "== 5. browser language check (screenshots)"
"$NODE" scripts/ui-lang-check.mjs || fail=1

echo
[ $fail -eq 0 ] && echo "ALL CHECKS PASSED" || echo "SOME CHECKS FAILED"
exit $fail
