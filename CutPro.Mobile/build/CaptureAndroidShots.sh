#!/usr/bin/env bash
# Android screenshots and export frame check. Starts an emulator only when none is already booted.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="${1:-$ROOT/artifacts/android-shots}"
SDK="${ANDROID_SDK_ROOT:-${ANDROID_HOME:-$HOME/android-sdk}}"
APK="$(find "$ROOT/CutPro.Mobile/bin" -name '*Signed.apk' | head -1)"
mkdir -p "$OUT"
export ANDROID_SDK_ROOT="$SDK" ANDROID_HOME="$SDK"
export PATH="$SDK/platform-tools:$SDK/emulator:$SDK/cmdline-tools/latest/bin:$PATH"

if [[ -z "$APK" ]]; then echo "apk missing"; exit 1; fi

booted() { adb devices | awk 'NR>1 && $2=="device" { found=1 } END { exit found?0:1 }'; }

if ! booted; then
  if [[ ! -e /dev/kvm ]]; then
    echo "No KVM and no booted emulator" | tee "$OUT/FAILED.txt"
    exit 1
  fi
  sudo chmod 666 /dev/kvm || true
  set +o pipefail
  yes | sdkmanager --sdk_root="$SDK" "emulator" "platform-tools" "system-images;android-34;google_apis;x86_64" >/tmp/android-image.log || true
  set -o pipefail
  echo no | avdmanager create avd -n vedit -k "system-images;android-34;google_apis;x86_64" --force >/tmp/android-avd.log
  "$SDK/emulator/emulator" -avd vedit -no-window -no-audio -no-boot-anim -gpu swiftshader_indirect -accel on >/tmp/android-emu.log 2>&1 &
  if ! timeout 180 adb wait-for-device; then
    echo "emulator did not appear" | tee "$OUT/FAILED.txt"
    tail -80 /tmp/android-emu.log || true
    exit 1
  fi
fi

for i in $(seq 1 90); do
  boot="$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r' || true)"
  [[ "$boot" == "1" ]] && break
  sleep 2
done
if [[ "${boot:-}" != "1" ]]; then
  echo "emulator did not finish booting" | tee "$OUT/FAILED.txt"
  exit 1
fi

adb install -r "$APK"
ACT="$(adb shell cmd package resolve-activity --brief app.vedit.mobile | tail -1 | tr -d '\r')"
echo "activity=$ACT" | tee "$OUT/devices.txt"

pull_shots() {
  local dest="$1"
  mkdir -p "$dest"
  adb shell run-as app.vedit.mobile ls files/shots >/tmp/android-shot-list.txt 2>/dev/null || true
  while read -r name; do
    [[ -z "$name" ]] && continue
    adb exec-out run-as app.vedit.mobile cat "files/shots/$name" > "$dest/$name" || true
  done < /tmp/android-shot-list.txt
}

for layout in C A B; do
  for mode in dark light; do
    adb shell am force-stop app.vedit.mobile || true
    adb shell run-as app.vedit.mobile rm -rf files/shots || true
    adb shell am start -n "$ACT" --es VEDIT_SHOTS 1 --es VEDIT_LAYOUT "$layout" --es VEDIT_MODE "$mode"
    dest="$OUT/$layout/$mode"
    for i in $(seq 1 40); do
      if adb shell run-as app.vedit.mobile test -f "files/shots/${layout}_${mode}_DONE" 2>/dev/null; then
        # layout enum names differ from the letter; accept any DONE marker
        break
      fi
      if adb shell run-as app.vedit.mobile sh -c 'ls files/shots/*_DONE >/dev/null 2>&1'; then
        break
      fi
      sleep 2
    done
    pull_shots "$dest"
    adb exec-out screencap -p > "$dest/home-framebuffer.png" || true
  done
done

adb shell am force-stop app.vedit.mobile || true
adb shell run-as app.vedit.mobile rm -rf files/export-check || true
adb shell am start -n "$ACT" --es VEDIT_EXPORT_CHECK 1
for i in $(seq 1 40); do
  if adb shell run-as app.vedit.mobile test -f files/export-check/result.txt 2>/dev/null; then
    break
  fi
  sleep 2
done
mkdir -p "$OUT/export-check"
adb exec-out run-as app.vedit.mobile cat files/export-check/result.txt > "$OUT/export-check/result.txt" || true
adb exec-out run-as app.vedit.mobile cat files/export-check/frame.png > "$OUT/export-check/frame.png" || true
echo "export check: $(cat "$OUT/export-check/result.txt" 2>/dev/null || echo missing)"
grep -q '^PASS' "$OUT/export-check/result.txt"

count="$(find "$OUT" -name '*.png' | wc -l | tr -d ' ')"
echo "android shots: $count"
if [[ "$count" -lt 8 ]]; then
  echo "Too few Android screenshots" | tee "$OUT/FAILED.txt"
  find "$OUT" -type f | head -40
  exit 1
fi
