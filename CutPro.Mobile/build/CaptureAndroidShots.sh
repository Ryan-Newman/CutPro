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
  adb shell run-as app.vedit.mobile ls "$path" 2>/dev/null | tr -d '\r' | grep -q .
}

find_app_file() {
  local name="$1"
  adb shell run-as app.vedit.mobile find . -name "$name" 2>/dev/null | tr -d '\r' | head -5
}

dump_crash() {
  local dest="$1"
  mkdir -p "$dest"
  adb logcat -b crash -d > "$dest/crash-logcat.txt" || true
  adb logcat -d -s AndroidRuntime:E DEBUG:E libc:F mono:E MonoDroid:E CRASH:E > "$dest/fatal-logcat.txt" || true
  adb logcat -d -t 400 > "$dest/logcat.txt" || true
}

dump_debug() {
  {
    adb shell run-as app.vedit.mobile pwd
    adb shell run-as app.vedit.mobile ls -la
    adb shell run-as app.vedit.mobile ls -la files
    adb shell run-as app.vedit.mobile ls -la files/shots
    adb shell run-as app.vedit.mobile ls -la files/export-check
  } > "$OUT/app-files.txt" 2>&1 || true
  dump_crash "$OUT"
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
    A) echo StudioBar ;;
    C) echo GoldGlass ;;
    *) echo ClipFeed ;;
  esac
}

mode_name() {
  case "$1" in
    light) echo Light ;;
    *) echo Dark ;;
  esac
}

for layout in B A C; do
  for mode in dark light; do
    adb shell am force-stop app.vedit.mobile || true
    adb shell pm clear app.vedit.mobile
    adb shell run-as app.vedit.mobile rm -rf files/shots || true
    dest="$OUT/$layout/$mode"
    mkdir -p "$dest"
    adb logcat -c || true
    adb logcat -b crash -c || true
    adb shell am start -W -n "$ACT" --es VEDIT_SHOTS 1 --es VEDIT_LAYOUT "$layout" --es VEDIT_MODE "$mode"
    sleep 6
    adb shell pidof app.vedit.mobile || echo "app process is not running"
    dump_crash "$dest"
    marker="files/shots/$(layout_name "$layout")_$(mode_name "$mode")_DONE"
    ready=0
    for i in $(seq 1 120); do
      if app_has "$marker"; then ready=1; break; fi
      if ! adb shell pidof app.vedit.mobile >/dev/null; then
        echo "app died during $layout $mode" | tee -a "$OUT/FAILED.txt"
        break
      fi
      sleep 2
    done
    pull_shots "$dest"
    adb exec-out run-as app.vedit.mobile cat files/preview-debug.txt > "$dest/preview-debug.txt" || true
    adb logcat -d -t 200 > "$dest/logcat-end.txt" || true
    adb exec-out screencap -p > "$dest/framebuffer.png" || true
    if [[ "$ready" != "1" ]]; then
      echo "shots did not finish for $layout $mode" | tee -a "$OUT/FAILED.txt"
      dump_crash "$dest"
      dump_debug
    fi
    if find "$dest" -name '*.error.txt' | grep -q .; then
      echo "screenshot error file for $layout $mode" | tee -a "$OUT/FAILED.txt"
      find "$dest" -name '*.error.txt' -exec cat {} \;
    fi
    if [[ -f "$dest/$(layout_name "$layout")_$(mode_name "$mode")_FAIL" ]]; then
      echo "screenshot run failed for $layout $mode" | tee -a "$OUT/FAILED.txt"
    fi
    # Ignore unrelated system IllegalStateException lines. Fail only on an app crash.
    if grep -Eq 'FATAL EXCEPTION|The specified child already has a parent' "$dest/crash-logcat.txt" "$dest/fatal-logcat.txt" 2>/dev/null; then
      echo "Android preview crash during $layout $mode" | tee -a "$OUT/FAILED.txt"
    fi
    if grep -E 'app.vedit.mobile' "$dest/fatal-logcat.txt" 2>/dev/null | grep -Eq 'FATAL EXCEPTION|AndroidRuntime'; then
      echo "Android preview crash during $layout $mode" | tee -a "$OUT/FAILED.txt"
    fi
  done
done

# Stage the real portrait clip so empty-library smoke does not use the sample sermon.
ffmpeg -y -v error -i "$ROOT/CutPro.Mobile/build/fixtures/kevin-carter-portrait.mp4" -c:v libx265 -tag:v hvc1 -c:a aac -movflags +faststart "$OUT/portrait-import.mov" || true
adb shell am start -W -n "$ACT" >/dev/null || true
sleep 2
adb shell am force-stop app.vedit.mobile || true
adb push "$OUT/portrait-import.mov" /data/local/tmp/portrait-import.mov || true
adb shell "cat /data/local/tmp/portrait-import.mov | run-as app.vedit.mobile tee files/portrait-import.mov >/dev/null" || true

# Empty-library smoke: saved Untitled project, 2 clips, 0 Shorts, no sample seeding.
adb shell am force-stop app.vedit.mobile || true
adb shell pm clear app.vedit.mobile
adb shell am start -W -n "$ACT" --es VEDIT_SMOKE 1 --es VEDIT_LAYOUT B --es VEDIT_MODE dark >/dev/null
sleep 4
adb shell am force-stop app.vedit.mobile || true
for layout in B A C; do
 for mode in dark light; do
  dest="$OUT/smoke/$layout/$mode"
  mkdir -p "$dest"
  adb shell am force-stop app.vedit.mobile || true
  adb shell run-as app.vedit.mobile rm -rf files/shots || true
  adb logcat -c || true
  adb logcat -b crash -c || true
  adb shell am start -W -n "$ACT" --es VEDIT_SMOKE 1 --es VEDIT_LAYOUT "$layout" --es VEDIT_MODE "$mode"
  marker="files/shots/smoke_$(layout_name "$layout")_DONE"
  ready=0
  for i in $(seq 1 90); do
    if app_has "$marker"; then ready=1; break; fi
    if app_has "files/shots/smoke_$(layout_name "$layout")_FAIL"; then break; fi
    if ! adb shell pidof app.vedit.mobile >/dev/null; then
      echo "app died during empty smoke $layout" | tee -a "$OUT/FAILED.txt"
      break
    fi
    sleep 2
  done
  pull_shots "$dest"
  dump_crash "$dest"
  if [[ "$ready" != "1" ]]; then
    echo "empty smoke did not finish for $layout" | tee -a "$OUT/FAILED.txt"
  fi
  if find "$dest" -name '*.error.txt' | grep -q .; then
    echo "empty smoke wrote an error file for $layout" | tee -a "$OUT/FAILED.txt"
    find "$dest" -name '*.error.txt' -exec cat {} \;
  fi
  if ! adb shell pidof app.vedit.mobile >/dev/null; then
    echo "app died during empty smoke $layout $mode" | tee -a "$OUT/FAILED.txt"
  fi
 done
done

adb shell am force-stop app.vedit.mobile || true
adb shell pm clear app.vedit.mobile
test "$(sha256sum "$ROOT/CutPro.Mobile/build/fixtures/kevin-carter-q5.ogv" | awk '{print $1}')" = "4a57bf4ea529cc8fa660724471a3216ee6acb27b2f21beeda714bf84ccfc77c1"
ffmpeg -y -v error -i "$ROOT/CutPro.Mobile/build/fixtures/kevin-carter-portrait.mp4" -c:v libx265 -tag:v hvc1 -c:a aac -movflags +faststart "$OUT/portrait-import.mov"
adb shell am start -W -n "$ACT" >/dev/null
sleep 2
adb shell am force-stop app.vedit.mobile || true
adb push "$OUT/portrait-import.mov" /data/local/tmp/portrait-import.mov
adb shell "cat /data/local/tmp/portrait-import.mov | run-as app.vedit.mobile tee files/portrait-import.mov >/dev/null"
dest="$OUT/import"
mkdir -p "$dest"
adb shell am start -W -n "$ACT" --es VEDIT_IMPORT 1 --es VEDIT_LAYOUT B --es VEDIT_MODE dark --es VEDIT_IMPORT_FILE /data/user/0/app.vedit.mobile/files/portrait-import.mov
ready=0
for i in $(seq 1 60); do
  if app_has files/shots/import_ClipFeed_DONE; then ready=1; break; fi
  if app_has files/shots/import_ClipFeed_FAIL; then break; fi
  if ! adb shell pidof app.vedit.mobile >/dev/null; then
    echo "app died during import smoke" | tee -a "$OUT/FAILED.txt"
    break
  fi
  sleep 2
done
pull_shots "$dest"
if [[ "$ready" != "1" ]]; then echo "import smoke did not finish" | tee -a "$OUT/FAILED.txt"; fi
if find "$dest" -name '*.error.txt' | grep -q .; then
  echo "import smoke wrote an error file" | tee -a "$OUT/FAILED.txt"
  find "$dest" -name '*.error.txt' -exec cat {} \;
fi
if [[ ! -f "$dest/import_ClipFeed_wave.txt" ]]; then
  echo "import smoke wrote no waveform" | tee -a "$OUT/FAILED.txt"
fi
python3 - "$dest" "$OUT/portrait-import.mov" <<'PY' || echo "imported frames are still sample art" | tee -a "$OUT/FAILED.txt"
import subprocess, sys, pathlib
root = pathlib.Path(sys.argv[1])
video = sys.argv[2]
ref = subprocess.check_output([
    "ffmpeg", "-v", "error", "-ss", "1", "-i", video,
    "-vf", "scale=24:32,format=rgb24", "-frames:v", "1", "-f", "rawvideo", "-",
])
ref_px = list(zip(ref[0::3], ref[1::3], ref[2::3]))
ref_avg = tuple(sum(c[i] for c in ref_px) / len(ref_px) for i in range(3))
shots = [
    root / "import_ClipFeed_home_imported.png",
    root / "import_ClipFeed_autoclip.png",
    root / "import_ClipFeed_editor.png",
    root / "import_ClipFeed_results.png",
]
failed = False
for shot in shots:
    if not shot.exists():
        print("missing", shot)
        failed = True
        continue
    raw = subprocess.check_output([
        "ffmpeg", "-v", "error", "-i", str(shot),
        "-vf", "crop=iw*0.46:ih*0.16:iw*0.27:ih*0.22,scale=24:32,format=rgb24",
        "-frames:v", "1", "-f", "rawvideo", "-",
    ])
    pixels = list(zip(raw[0::3], raw[1::3], raw[2::3]))
    avg = tuple(sum(c[i] for c in pixels) / len(pixels) for i in range(3))
    dist = sum(abs(avg[i] - ref_avg[i]) for i in range(3))
    # Sample sermon art is flat brown/beige blocks, not a talking-head frame.
    brown = sum(1 for r, g, b in pixels if r > 40 and r < 90 and g < 70 and b < 50)
    print(f"{shot.name} dist={dist:.1f} brown={brown} avg={avg}")
    if dist > 90 or brown > len(pixels) * 0.35:
        failed = True
if failed:
    sys.exit(1)
PY

adb shell am force-stop app.vedit.mobile || true
adb shell run-as app.vedit.mobile rm -rf files/export-check || true
adb logcat -c || true
adb logcat -b crash -c || true
adb shell am start -W -n "$ACT" --es VEDIT_EXPORT_CHECK 1
ready=0
result_path=""
for i in $(seq 1 60); do
  if app_has files/export-check/result.txt; then ready=1; result_path="files/export-check/result.txt"; break; fi
  found="$(find_app_file result.txt | grep export-check | head -1 || true)"
  if [[ -n "$found" ]]; then ready=1; result_path="$found"; break; fi
  if app_has files/export-check/started.txt; then echo "export check started"; fi
  sleep 2
done
mkdir -p "$OUT/export-check"
dump_crash "$OUT/export-check"
if [[ "$ready" == "1" ]]; then
  adb exec-out run-as app.vedit.mobile cat "$result_path" > "$OUT/export-check/result.txt"
  frame_path="$(dirname "$result_path")/frame.png"
  adb exec-out run-as app.vedit.mobile cat "$frame_path" > "$OUT/export-check/frame.png" || true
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

# Screenshot runs import the real clip. Sample art must not appear, and the upload card must be captured.
python3 - "$OUT" <<'PY' || echo "Android screenshots still show sample art" | tee -a "$OUT/FAILED.txt"
import subprocess, sys, pathlib
root = pathlib.Path(sys.argv[1])
uploads = sorted(root.glob("*/*/*_upload.png"))
frames = sorted(list(root.glob("*/*/*_home.png")) + list(root.glob("*/*/*_import.png")) + list(root.glob("*/*/*_editor.png")) + list(root.glob("*/*/*_results.png")))
if len(uploads) < 6 or not frames:
    print("missing upload or frame screenshots", len(uploads), len(frames))
    sys.exit(1)
failed = False
for shot in frames:
    raw = subprocess.check_output([
        "ffmpeg", "-v", "error", "-i", str(shot),
        "-vf", "scale=32:48,format=rgb24",
        "-frames:v", "1", "-f", "rawvideo", "-",
    ])
    pixels = list(zip(raw[0::3], raw[1::3], raw[2::3]))
    brown = sum(1 for r, g, b in pixels if r > 40 and r < 90 and g < 70 and b < 50)
    print(f"{shot.relative_to(root)} brown={brown}/{len(pixels)}")
    if brown > len(pixels) * 0.35:
        failed = True
if failed:
    sys.exit(1)
PY

# Editor live preview must show the sample video, not a black player surface.
python3 - "$OUT" <<'PY' || echo "Android editor preview is black" | tee -a "$OUT/FAILED.txt"
import subprocess, sys, pathlib
root = pathlib.Path(sys.argv[1])
shots = sorted(root.glob("*/*/*editor.png"))
if not shots:
    print("no editor screenshots")
    sys.exit(1)
failed = False
for shot in shots:
    # Look through the upper half for a non-black video picture. Layouts place the preview differently.
    yavg = 0
    for y in ("0.12", "0.22", "0.32"):
        raw = subprocess.check_output([
            "ffmpeg", "-v", "error", "-i", str(shot),
            "-vf", f"crop=iw*0.28:ih*0.07:iw*0.36:ih*{y},scale=32:16,format=rgb24",
            "-frames:v", "1", "-f", "rawvideo", "-",
        ])
        yavg = max(yavg, (sum(raw) / len(raw)) if raw else 0)
    debug = shot.parent / "preview-debug.txt"
    extra = debug.read_text().strip() if debug.exists() else "no-debug"
    print(f"{shot.relative_to(root)} previewRGB={yavg:.1f} {extra}")
    if yavg < 28:
        failed = True
if failed:
    sys.exit(1)
PY
if [[ -f "$OUT/FAILED.txt" ]]; then
  echo "Android capture reported failures:"
  cat "$OUT/FAILED.txt"
  exit 1
fi
