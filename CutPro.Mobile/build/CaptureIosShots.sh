#!/usr/bin/env bash
# Capture V-Edit redesign screenshots on iOS simulators.
# Prefers iPhone SE and a Pro Max. iOS 26 cannot boot the original iPhone SE,
# so the compact fallback is iPhone 16e / 17e / iPhone 17.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="${1:-$ROOT/artifacts/ios-shots}"
APP="$(find "$ROOT/CutPro.Mobile/bin" -type d -name 'CutPro.Mobile.app' | head -1)"
if [[ -z "$APP" ]]; then echo "CutPro.Mobile.app not found"; exit 1; fi
mkdir -p "$OUT"

is_udid() { [[ "$1" =~ ^[A-F0-9-]{36}$ ]]; }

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

shot_done() {
  local dest="$1" name="$2"
  [[ -f "$dest/Library/shots/$name" || -f "$dest/Documents/shots/$name" || -f "$dest/Library/Application Support/shots/$name" ]]
}

pick_device() {
  local want="$1"
  local line udid
  line="$(xcrun simctl list devices available | grep -F "$want" | grep -v 'Pro' | tail -1 || true)"
  udid="$(printf '%s\n' "$line" | sed -nE 's/.*\(([A-F0-9-]{36})\).*/\1/p')"
  if is_udid "$udid"; then printf '%s\n' "$udid"; fi
}

pick_promax() {
  local line udid
  line="$(xcrun simctl list devices available | grep -F 'Pro Max' | tail -1 || true)"
  udid="$(printf '%s\n' "$line" | sed -nE 's/.*\(([A-F0-9-]{36})\).*/\1/p')"
  if is_udid "$udid"; then printf '%s\n' "$udid"; fi
}

device_name() {
  local udid="$1"
  xcrun simctl list devices available | grep -F "$udid" | sed -E 's/^[[:space:]]*//; s/ \(.*//'
}

latest_runtime() {
  xcrun simctl list runtimes available | awk '/iOS/{print $NF}' | tail -1
}

try_create_se() {
  local runtime type created
  runtime="$(latest_runtime)"
  # Prefer SE 3rd generation; the 1st-generation type is incompatible with iOS 26.
  for type in \
    com.apple.CoreSimulator.SimDeviceType.iPhone-SE-3rd-generation \
    com.apple.CoreSimulator.SimDeviceType.iPhone-SE--3rd-generation- \
    com.apple.CoreSimulator.SimDeviceType.iPhone-SE-2nd-generation
  do
    if xcrun simctl list devicetypes | grep -Fq "$type"; then
      echo "Trying to create $type on $runtime" >&2
      created="$(xcrun simctl create "iPhone SE" "$type" "$runtime" 2>/tmp/se-create.err || true)"
      if is_udid "$created"; then printf '%s\n' "$created"; return; fi
      cat /tmp/se-create.err >&2 || true
    fi
  done
}

SE="$(pick_device 'iPhone SE')"
COMPACT_LABEL="se"
if ! is_udid "$SE"; then
  SE="$(try_create_se || true)"
fi
if ! is_udid "$SE"; then
  SE="$(pick_device 'iPhone 16e')"
  if ! is_udid "$SE"; then SE="$(pick_device 'iPhone 17e')"; fi
  if ! is_udid "$SE"; then SE="$(pick_device 'iPhone 17')"; fi
  COMPACT_LABEL="compact"
  echo "No bootable iPhone SE on this runner; using compact device $(device_name "$SE")"
fi
PRO="$(pick_promax)"
if ! is_udid "$SE"; then echo "No compact iPhone simulator"; xcrun simctl list devices available; exit 1; fi
if ! is_udid "$PRO"; then echo "No Pro Max simulator"; xcrun simctl list devices available; exit 1; fi

{
  echo "compact_label=$COMPACT_LABEL"
  echo "compact_udid=$SE"
  echo "compact_name=$(device_name "$SE")"
  echo "promax_udid=$PRO"
  echo "promax_name=$(device_name "$PRO")"
} | tee "$OUT/devices.txt"

run_one() {
  local udid="$1" size="$2" layout="$3" mode="$4"
  xcrun simctl boot "$udid" 2>/dev/null || true
  xcrun simctl bootstatus "$udid" -b
  xcrun simctl uninstall "$udid" app.vedit.mobile 2>/dev/null || true
  xcrun simctl install "$udid" "$APP"
  SIMCTL_CHILD_VEDIT_SHOTS=1 SIMCTL_CHILD_VEDIT_LAYOUT="$layout" SIMCTL_CHILD_VEDIT_MODE="$mode" \
    xcrun simctl launch --terminate-running-process "$udid" app.vedit.mobile -VEDIT_SHOTS 1 -VEDIT_LAYOUT "$layout" -VEDIT_MODE "$mode" || true
  local dest=""
  dest="$(xcrun simctl get_app_container "$udid" app.vedit.mobile data)"
  local shots=""
  for i in $(seq 1 90); do
    if shot_done "$dest" "$(layout_name "$layout")_$(mode_name "$mode")_DONE" || shot_done "$dest" "$(layout_name "$layout")_$(mode_name "$mode")_FAIL"; then
      break
    fi
    sleep 2
  done
  for cand in "$dest/Library/shots" "$dest/Documents/shots" "$dest/Library/Application Support/shots"; do
    if [[ -d "$cand" ]]; then shots="$cand"; break; fi
  done
  mkdir -p "$OUT/$size/$layout/$mode"
  if [[ -n "$shots" ]]; then
    cp -R "$shots/." "$OUT/$size/$layout/$mode/" || true
  fi
  xcrun simctl io "$udid" screenshot "$OUT/$size/$layout/$mode/_framebuffer.png" || true
  if ! ls "$OUT/$size/$layout/$mode/"*"_DONE" >/dev/null 2>&1; then
    echo "shots did not finish for $size $layout $mode" | tee -a "$OUT/FAILED.txt"
  fi
  if find "$OUT/$size/$layout/$mode" -name '*.error.txt' | grep -q .; then
    echo "screenshot error file for $size $layout $mode" | tee -a "$OUT/FAILED.txt"
  fi
  if ls "$OUT/$size/$layout/$mode/"*"_FAIL" >/dev/null 2>&1; then
    echo "screenshot run failed for $size $layout $mode" | tee -a "$OUT/FAILED.txt"
  fi
  xcrun simctl terminate "$udid" app.vedit.mobile 2>/dev/null || true
}

run_smoke() {
  local udid="$1" size="$2" layout="$3" mode="$4"
  xcrun simctl boot "$udid" 2>/dev/null || true
  xcrun simctl bootstatus "$udid" -b
  xcrun simctl uninstall "$udid" app.vedit.mobile 2>/dev/null || true
  xcrun simctl install "$udid" "$APP"
  local data=""
  data="$(xcrun simctl get_app_container "$udid" app.vedit.mobile data)"
  if [[ -f "$OUT/portrait-import.mov" ]]; then
    mkdir -p "$data/Documents"
    cp "$OUT/portrait-import.mov" "$data/Documents/portrait-import.mov"
  fi
  SIMCTL_CHILD_VEDIT_SMOKE=1 SIMCTL_CHILD_VEDIT_LAYOUT="$layout" SIMCTL_CHILD_VEDIT_MODE="$mode" \
    xcrun simctl launch --terminate-running-process "$udid" app.vedit.mobile -VEDIT_SMOKE 1 -VEDIT_LAYOUT "$layout" -VEDIT_MODE "$mode" || true
  local dest=""
  dest="$(xcrun simctl get_app_container "$udid" app.vedit.mobile data)"
  local shots=""
  for i in $(seq 1 90); do
    if shot_done "$dest" "smoke_$(layout_name "$layout")_DONE" || shot_done "$dest" "smoke_$(layout_name "$layout")_FAIL"; then
      break
    fi
    sleep 2
  done
  for cand in "$dest/Library/shots" "$dest/Documents/shots" "$dest/Library/Application Support/shots"; do
    if [[ -d "$cand" ]]; then shots="$cand"; break; fi
  done
  mkdir -p "$OUT/$size/smoke/$layout/$mode"
  if [[ -n "$shots" ]]; then
    cp -R "$shots/." "$OUT/$size/smoke/$layout/$mode/" || true
  fi
  xcrun simctl io "$udid" screenshot "$OUT/$size/smoke/$layout/$mode/_framebuffer.png" || true
  if ! ls "$OUT/$size/smoke/$layout/$mode/"*"_DONE" >/dev/null 2>&1; then
    echo "empty smoke did not finish for $size $layout $mode" | tee -a "$OUT/FAILED.txt"
  fi
  if find "$OUT/$size/smoke/$layout/$mode" -name '*.error.txt' | grep -q .; then
    echo "empty smoke wrote an error file for $size $layout $mode" | tee -a "$OUT/FAILED.txt"
    find "$OUT/$size/smoke/$layout/$mode" -name '*.error.txt' -exec cat {} \;
  fi
  xcrun simctl terminate "$udid" app.vedit.mobile 2>/dev/null || true
}

run_import() {
  local udid="$1" size="$2"
  xcrun simctl boot "$udid" 2>/dev/null || true
  xcrun simctl bootstatus "$udid" -b
  xcrun simctl uninstall "$udid" app.vedit.mobile 2>/dev/null || true
  xcrun simctl install "$udid" "$APP"
  local video="$OUT/portrait-import.mov"
  if [[ ! -f "$video" ]]; then
    test "$(shasum -a 256 "$ROOT/CutPro.Mobile/build/fixtures/kevin-carter-q5.ogv" | awk '{print $1}')" = "4a57bf4ea529cc8fa660724471a3216ee6acb27b2f21beeda714bf84ccfc77c1"
    if ffmpeg -hide_banner -encoders 2>/dev/null | grep -q hevc_videotoolbox; then
      ffmpeg -y -v error -i "$ROOT/CutPro.Mobile/build/fixtures/kevin-carter-portrait.mp4" -c:v hevc_videotoolbox -tag:v hvc1 -c:a aac "$video"
    else
      ffmpeg -y -v error -i "$ROOT/CutPro.Mobile/build/fixtures/kevin-carter-portrait.mp4" -c:v libx265 -tag:v hvc1 -c:a aac "$video"
    fi
  fi
  local data=""
  data="$(xcrun simctl get_app_container "$udid" app.vedit.mobile data)"
  mkdir -p "$data/Documents"
  cp "$video" "$data/Documents/portrait-import.mov"
  SIMCTL_CHILD_VEDIT_IMPORT=1 SIMCTL_CHILD_VEDIT_LAYOUT=B SIMCTL_CHILD_VEDIT_MODE=dark SIMCTL_CHILD_VEDIT_IMPORT_FILE="$data/Documents/portrait-import.mov" \
    xcrun simctl launch --terminate-running-process "$udid" app.vedit.mobile -VEDIT_IMPORT 1 -VEDIT_LAYOUT B -VEDIT_MODE dark -VEDIT_IMPORT_FILE "$data/Documents/portrait-import.mov" || true
  local dest=""
  dest="$(xcrun simctl get_app_container "$udid" app.vedit.mobile data)"
  for i in $(seq 1 60); do
    if shot_done "$dest" "import_ClipFeed_DONE" || shot_done "$dest" "import_ClipFeed_FAIL"; then break; fi
    sleep 2
  done
  local shots=""
  for cand in "$dest/Library/shots" "$dest/Documents/shots" "$dest/Library/Application Support/shots"; do
    if [[ -d "$cand" ]]; then shots="$cand"; break; fi
  done
  mkdir -p "$OUT/$size/import"
  if [[ -n "$shots" ]]; then cp -R "$shots/." "$OUT/$size/import/" || true; fi
  if ! ls "$OUT/$size/import/"*"_DONE" >/dev/null 2>&1; then
    echo "import smoke did not finish for $size" | tee -a "$OUT/FAILED.txt"
  fi
  if find "$OUT/$size/import" -name '*.error.txt' | grep -q .; then
    echo "import smoke wrote an error file for $size" | tee -a "$OUT/FAILED.txt"
    find "$OUT/$size/import" -name '*.error.txt' -exec cat {} \;
  fi
  if [[ ! -f "$OUT/$size/import/import_ClipFeed_wave.txt" ]]; then
    echo "import smoke wrote no waveform for $size" | tee -a "$OUT/FAILED.txt"
  fi
  python3 - "$OUT/$size/import" "$video" <<'PY' || echo "imported frames are still sample art on $size" | tee -a "$OUT/FAILED.txt"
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
    brown = sum(1 for r, g, b in pixels if r > 40 and r < 90 and g < 70 and b < 50)
    print(f"{shot.name} dist={dist:.1f} brown={brown} avg={avg}")
    if dist > 90 or brown > len(pixels) * 0.35:
        failed = True
if failed:
    sys.exit(1)
PY
  xcrun simctl terminate "$udid" app.vedit.mobile 2>/dev/null || true
}

test "$(shasum -a 256 "$ROOT/CutPro.Mobile/build/fixtures/kevin-carter-q5.ogv" | awk '{print $1}')" = "4a57bf4ea529cc8fa660724471a3216ee6acb27b2f21beeda714bf84ccfc77c1"
if ffmpeg -hide_banner -encoders 2>/dev/null | grep -q hevc_videotoolbox; then
  ffmpeg -y -v error -i "$ROOT/CutPro.Mobile/build/fixtures/kevin-carter-portrait.mp4" -c:v hevc_videotoolbox -tag:v hvc1 -c:a aac "$OUT/portrait-import.mov"
else
  ffmpeg -y -v error -i "$ROOT/CutPro.Mobile/build/fixtures/kevin-carter-portrait.mp4" -c:v libx265 -tag:v hvc1 -c:a aac "$OUT/portrait-import.mov"
fi

for size_udid in "${COMPACT_LABEL}:$SE" "promax:$PRO"; do
  size="${size_udid%%:*}"
  udid="${size_udid##*:}"
  for layout in B A C; do
    for mode in dark light; do
      echo "shots $size $layout $mode on $(device_name "$udid")"
      run_one "$udid" "$size" "$layout" "$mode"
    done
  done
  data=""
  xcrun simctl boot "$udid" 2>/dev/null || true
  xcrun simctl bootstatus "$udid" -b
  data="$(xcrun simctl get_app_container "$udid" app.vedit.mobile data 2>/dev/null || true)"
  if [[ -n "$data" && -f "$OUT/portrait-import.mov" ]]; then
    mkdir -p "$data/Documents"
    cp "$OUT/portrait-import.mov" "$data/Documents/portrait-import.mov"
  fi
  for layout in B A C; do
    for mode in dark light; do
      echo "empty smoke $size $layout $mode on $(device_name "$udid")"
      run_smoke "$udid" "$size" "$layout" "$mode"
    done
  done
  echo "import smoke $size on $(device_name "$udid")"
  run_import "$udid" "$size"
  xcrun simctl shutdown "$udid" 2>/dev/null || true
done

# Burn-in check on the Pro Max simulator: export a dark clip and inspect one frame.
xcrun simctl boot "$PRO" 2>/dev/null || true
xcrun simctl bootstatus "$PRO" -b
xcrun simctl uninstall "$PRO" app.vedit.mobile 2>/dev/null || true
xcrun simctl install "$PRO" "$APP"
SIMCTL_CHILD_VEDIT_EXPORT_CHECK=1 xcrun simctl launch --terminate-running-process "$PRO" app.vedit.mobile -VEDIT_EXPORT_CHECK 1 || true
dest="$(xcrun simctl get_app_container "$PRO" app.vedit.mobile data)"
result=""
for i in $(seq 1 40); do
  for cand in "$dest/Documents/export-check/result.txt" "$dest/Library/export-check/result.txt" "$dest/Library/Application Support/export-check/result.txt"; do
    if [[ -f "$cand" ]]; then result="$cand"; break; fi
  done
  [[ -n "$result" ]] && break
  result="$(find "$dest" -name result.txt -path '*export-check*' | head -1 || true)"
  [[ -n "$result" ]] && break
  sleep 2
done
mkdir -p "$OUT/export-check"
if [[ -z "$result" ]]; then
  echo "iOS export check produced no result" | tee "$OUT/export-check/result.txt"
  exit 1
fi
cp "$result" "$OUT/export-check/result.txt"
cp "$(dirname "$result")/frame.png" "$OUT/export-check/frame.png" || true
echo "export check: $(cat "$OUT/export-check/result.txt")"
grep -q '^PASS' "$OUT/export-check/result.txt"
xcrun simctl terminate "$PRO" app.vedit.mobile 2>/dev/null || true
xcrun simctl shutdown "$PRO" 2>/dev/null || true

python3 - "$OUT" <<'PY' || echo "iOS screenshots still show sample art" | tee -a "$OUT/FAILED.txt"
import subprocess, sys, pathlib
root = pathlib.Path(sys.argv[1])
uploads = sorted(root.glob("*/*/*/*_upload.png"))
frames = sorted(list(root.glob("*/*/*/*_home.png")) + list(root.glob("*/*/*/*_import.png")) + list(root.glob("*/*/*/*_editor.png")) + list(root.glob("*/*/*/*_results.png")))
if len(uploads) < 12 or not frames:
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

count="$(find "$OUT" -name '*.png' | wc -l | tr -d ' ')"
echo "Wrote $count screenshots under $OUT"
if [[ "$count" -lt 8 ]]; then
  echo "Too few screenshots captured"
  find "$OUT" -type f | head -50
  exit 1
fi
if [[ -f "$OUT/FAILED.txt" ]]; then
  echo "iOS capture reported failures:"
  cat "$OUT/FAILED.txt"
  exit 1
fi
