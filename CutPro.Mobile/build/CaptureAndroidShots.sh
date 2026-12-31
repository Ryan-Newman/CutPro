#!/usr/bin/env bash
# Best-effort Android emulator screenshots. Exits 0 if no emulator is available.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="${1:-$ROOT/artifacts/android-shots}"
APK="$(find "$ROOT/CutPro.Mobile/bin" -name '*-Signed.apk' | head -1)"
mkdir -p "$OUT"
if ! command -v adb >/dev/null; then echo "adb missing"; exit 0; fi
if ! adb devices | grep -q emulator; then echo "no emulator"; exit 0; fi
if [[ -z "$APK" ]]; then echo "apk missing"; exit 0; fi
adb install -r "$APK"
for layout in C A B; do
  for mode in dark light; do
    adb shell am force-stop app.vedit.mobile || true
    adb shell am start -n app.vedit.mobile/crc64*  >/dev/null 2>&1 || adb shell monkey -p app.vedit.mobile 1
    adb shell setprop debug.vedit.shots 1 || true
    sleep 8
    mkdir -p "$OUT/$layout/$mode"
    adb exec-out screencap -p > "$OUT/$layout/$mode/home.png" || true
  done
done
echo "android shots done"
