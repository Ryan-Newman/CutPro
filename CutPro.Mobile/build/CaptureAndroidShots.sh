#!/usr/bin/env bash
# Android screenshots and export frame check. Uses an emulator that is already booted when one is present.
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

adb shell input keyevent 82 || true
adb shell wm dismiss-keyguard || true
adb install -r "$APK"
ACT="$(adb shell cmd package resolve-activity --brief app.vedit.mobile | tail -1 | tr -d '\r')"
echo "activity=$ACT" | tee "$OUT/devices.txt"

app_has() {
  local path="$1"
  adb shell run-as app.vedit.mobile sh -c "test -f '$path' && echo YES" 2>/dev/null | tr -d '\r' | grep -q YES
}

dump_debug() {
  adb shell run-as app.vedit.mobile sh -c 'ls -la files; ls -la files/shots; ls -la files/export-check' > "$OUT/app-files.txt" 2>&1 || true
  adb logcat -d -t 200 > "$OUT/logcat.txt" || true
}

pull_shots() {
  local dest="$1"
  mkdir -p "$dest"
  adb shell run-as app.vedit.mobile ls files/shots > /tmp/android-shot-list.txt 2>/dev/null || true
  while read -r name; do
    name="$(printf '%s' "$name" | tr -d '\r')"
    [[ -z "$name" || "$name" == *"No such"* ]] && continue
    adb exec-out run-as app.vedit.mobile cat "files/shots/$name" > "$dest/$name" || true
  done < /tmp/android-shot-list.txt
}

layout_name() {
  case "$1" in
    A) echo StudioRail ;;
    B) echo GuidedSteps ;;
    *) echo ClipFirst ;;
  esac
}

mode_name() {
  case "$1" in
    light) echo Light ;;
    *) echo Dark ;;
  esac
}

for layout in C A B; do
  for mode in dark light; do
    adb shell am force-stop app.vedit.mobile || true
    adb shell run-as app.vedit.mobile rm -rf files/shots || true
    dest="$OUT/$layout/$mode"
    mkdir -p "$dest"
    adb logcat -c || true
    adb shell am start -W -n "$ACT" --es VEDIT_SHOTS 1 --es VEDIT_LAYOUT "$layout" --es VEDIT_MODE "$mode"
    sleep 6
    adb shell pidof app.vedit.mobile || echo "app process is not running"
    adb logcat -d -t 120 > "$dest/launch-logcat.txt" || true
    marker="files/shots/$(layout_name "$layout")_$(mode_name "$mode")_DONE"
    ready=0
    for i in $(seq 1 45); do
      if app_has "$marker"; then ready=1; break; fi
      sleep 2
    done
    pull_shots "$dest"
    adb exec-out screencap -p > "$dest/framebuffer.png" || true
    if [[ "$ready" != "1" ]]; then
      echo "shots did not finish for $layout $mode" | tee -a "$OUT/FAILED.txt"
      adb logcat -d -t 400 > "$dest/fail-logcat.txt" || true
      dump_debug
    fi
  done
done

adb shell am force-stop app.vedit.mobile || true
adb shell run-as app.vedit.mobile rm -rf files/export-check || true
adb shell am start -W -n "$ACT" --es VEDIT_EXPORT_CHECK 1
ready=0
for i in $(seq 1 60); do
  if app_has files/export-check/result.txt; then ready=1; break; fi
  if app_has files/export-check/started.txt; then echo "export check started"; fi
  sleep 2
done
mkdir -p "$OUT/export-check"
if [[ "$ready" == "1" ]]; then
  adb exec-out run-as app.vedit.mobile cat files/export-check/result.txt > "$OUT/export-check/result.txt"
  adb exec-out run-as app.vedit.mobile cat files/export-check/frame.png > "$OUT/export-check/frame.png" || true
else
  echo "export check produced no result" | tee "$OUT/export-check/result.txt"
  dump_debug
fi
echo "export check: $(cat "$OUT/export-check/result.txt")"
grep -q '^PASS' "$OUT/export-check/result.txt"

count="$(find "$OUT" -name '*.png' ! -name 'framebuffer.png' | wc -l | tr -d ' ')"
echo "android shots: $count"
if [[ "$count" -lt 8 ]]; then
  echo "Too few Android screenshots" | tee -a "$OUT/FAILED.txt"
  dump_debug
  find "$OUT" -type f | head -40
  exit 1
fi
