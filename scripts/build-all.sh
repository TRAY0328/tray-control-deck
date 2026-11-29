#!/usr/bin/env bash
# Reproducible build used for v1.4.0 (Linux host).
# Produces, from one codebase:
#   dist/TRAY_Control_Deck_Setup.exe        dist/TRAY_Control_Deck_Setup_EN.exe
#   dist/TRAY_Control_Deck_Tablet.apk       dist/TRAY_Control_Deck_Tablet_EN.apk
#   dist/TRAY_Control_Deck_Phone.apk        dist/TRAY_Control_Deck_Phone_EN.apk
#   dist/SHA256SUMS.txt
# The English files are the same binaries/versionCode/applicationId with English as the default UI
# language; the in-app language picker still switches to Korean/Japanese/Chinese.
# Needs: .NET SDK 10, JDK 17+, Android SDK (platform 36, build-tools 36.0.0), NSIS 3 (makensis),
#       python3 (i18n scripts). Release signing: signing/keystore.properties (not in git).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

# ── 0. i18n gate: key/placeholder parity, no untranslated text, no stray Hangul literal, modules current
python3 scripts/i18n-build.py
python3 scripts/i18n-check.py

cd "$ROOT/windows"
dotnet test tests/TrayDeck.Tests -c Release
rm -rf out/app
for p in TrayDeck.Engine TrayDeck.Studio TrayDeck.SensorHelper; do
  dotnet publish "src/$p" -c Release -r win-x64 --self-contained true -p:DebugType=none -o out/app
done
mkdir -p out/app/tools && cp "$ROOT/third_party/presentmon/PresentMon.exe" out/app/tools/ && cp "$ROOT/third_party/presentmon/LICENSE.txt" out/app/tools/PresentMon-LICENSE.txt

mkdir -p "$ROOT/dist"
# Korean-first installer (all four languages selectable, Korean is the default choice)
makensis -V2 -DAPPDIR="$ROOT/windows/out/app" -DOUTFILE="$ROOT/dist/TRAY_Control_Deck_Setup.exe" "$ROOT/installer/setup.nsi"
# English edition: same binaries, English is the default choice of the language dialog
makensis -V2 -DEN_EDITION -DAPPDIR="$ROOT/windows/out/app" -DOUTFILE="$ROOT/dist/TRAY_Control_Deck_Setup_EN.exe" "$ROOT/installer/setup.nsi"

cd "$ROOT/android"
./gradlew --no-daemon :app:testTabletDebugUnitTest :app:lintTabletRelease :app:lintPhoneRelease :app:assembleTabletRelease :app:assemblePhoneRelease
# English edition: same applicationId/versionCode, DEFAULT_LANG=en (English first-run default)
./gradlew --no-daemon -PtrayDefaultLang=en :app:assembleTabletRelease :app:assemblePhoneRelease
cp app/build/outputs/apk/tablet/release/app-tablet-release.apk "$ROOT/dist/TRAY_Control_Deck_Tablet.apk"
cp app/build/outputs/apk/phone/release/app-phone-release.apk "$ROOT/dist/TRAY_Control_Deck_Phone.apk"
cp app/build/outputs/apk/tablet/release/app-tablet-release.apk "$ROOT/dist/TRAY_Control_Deck_Tablet_EN.apk"
cp app/build/outputs/apk/phone/release/app-phone-release.apk "$ROOT/dist/TRAY_Control_Deck_Phone_EN.apk"

"$ROOT/scripts/interop-test.sh"
# English rendering gate (needs Playwright + Chromium); optional so a machine without them can still build
if python3 -c "import playwright" 2>/dev/null; then
  python3 "$ROOT/scripts/i18n-render-check.py" --lang en
fi

cd "$ROOT/dist" && sha256sum TRAY_Control_Deck_Setup.exe TRAY_Control_Deck_Setup_EN.exe \
  TRAY_Control_Deck_Tablet.apk TRAY_Control_Deck_Tablet_EN.apk \
  TRAY_Control_Deck_Phone.apk TRAY_Control_Deck_Phone_EN.apk > SHA256SUMS.txt && cat SHA256SUMS.txt
