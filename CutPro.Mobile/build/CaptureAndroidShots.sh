#!/usr/bin/env bash
# Best-effort Android emulator screenshots for Clip First, Studio Rail and Guided Steps.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="${1:-$ROOT/artifacts/android-shots}"
SDK="${ANDROID_SDK_ROOT:-${ANDROID_HOME:-$HOME/android-sdk}}"
APK="$(find "$ROOT/CutPro.Mobile/bin" -name '*Signed.apk' | head -1)"
mkdir -p "$OUT"
export ANDROID_SDK_ROOT="$SDK" ANDROID_HOME="$SDK"
export PATH="$SDK/platform-tools:$SDK/emulator:$SDK/cmdline-tools/latest/bin:$PATH"

if [[ ! -e /dev/kvm ]]; then
  echo "No KVM; skipping Android emulator screenshots" | tee "$OUT/SKIPPED.txt"
  exit 0
fi
if [[ -z "$APK" ]]; then echo "apk missing"; exit 1; fi
if [[ ! -x "$SDK/cmdline-tools/latest/bin/sdkmanager" ]] && ! command -v sdkmanager >/dev/null; then
  echo "sdkmanager missing; skipping" | tee "$OUT/SKIPPED.txt"
  exit 0
fi

# sdkmanager closes stdin; do not let pipefail treat that as a failure.
set +o pipefail
yes | sdkmanager --sdk_root="$SDK" "emulator" "platform-tools" "system-images;android-34;google_apis;x86_64" >/tmp/android-image.log || true
set -o pipefail
echo no | avdmanager create avd -n vedit -k "system-images;android-34;google_apis;x86_64" --force >/tmp/android-avd.log
"$SDK/emulator/emulator" -avd vedit -no-window -no-audio -no-boot-anim -gpu swiftshader_indirect >/tmp/android-emu.log 2>&1 &
if ! timeout 90 adb wait-for-device; then
  echo "emulator did not appear" | tee "$OUT/SKIPPED.txt"
  exit 0
fi
for i in $(seq 1 60); do
  boot="$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r' || true)"
  [[ "$boot" == "1" ]] && break
  sleep 2
done
if [[ "${boot:-}" != "1" ]]; then
  echo "emulator did not finish booting" | tee "$OUT/SKIPPED.txt"
  adb emu kill || true
  exit 0
fi
adb install -r "$APK"

ACT="$(adb shell cmd package resolve-activity --brief app.vedit.mobile | tail -1 | tr -d '\r')"
echo "activity=$ACT" | tee "$OUT/devices.txt"

for layout in C A B; do
  for mode in dark light; do
    adb shell am force-stop app.vedit.mobile || true
    adb shell am start -n "$ACT" --es VEDIT_SHOTS 1 --es VEDIT_LAYOUT "$layout" --es VEDIT_MODE "$mode" || true
    sleep 12
    mkdir -p "$OUT/$layout/$mode"
    adb exec-out screencap -p > "$OUT/$layout/$mode/home.png" || true
  done
done
adb emu kill || true
echo "android shots done"
find "$OUT" -name '*.png' | wc -l
