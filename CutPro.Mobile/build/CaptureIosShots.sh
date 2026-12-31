#!/usr/bin/env bash
# Capture V-Edit redesign screenshots on iOS simulators (SE + Pro Max, A/B/C, dark/light).
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="${1:-$ROOT/artifacts/ios-shots}"
APP="$(find "$ROOT/CutPro.Mobile/bin" -type d -name 'CutPro.Mobile.app' | head -1)"
if [[ -z "$APP" ]]; then echo "CutPro.Mobile.app not found"; exit 1; fi
mkdir -p "$OUT"

pick_device() {
  local want="$1"
  xcrun simctl list devices available | awk -v w="$want" 'index($0,w){print}' | head -1 | sed -E 's/.*\(([A-F0-9-]+)\).*/\1/'
}

SE="$(pick_device 'iPhone SE')"
PRO="$(pick_device 'iPhone 16 Pro Max')"
if [[ -z "$PRO" ]]; then PRO="$(pick_device 'iPhone 15 Pro Max')"; fi
if [[ -z "$PRO" ]]; then PRO="$(pick_device 'Pro Max')"; fi
if [[ -z "$SE" ]]; then echo "No iPhone SE simulator"; xcrun simctl list devices available; exit 1; fi
if [[ -z "$PRO" ]]; then echo "No Pro Max simulator"; xcrun simctl list devices available; exit 1; fi

run_one() {
  local udid="$1" size="$2" layout="$3" mode="$4"
  xcrun simctl boot "$udid" 2>/dev/null || true
  xcrun simctl bootstatus "$udid" -b
  xcrun simctl uninstall "$udid" app.vedit.mobile 2>/dev/null || true
  xcrun simctl install "$udid" "$APP"
  SIMCTL_CHILD_VEDIT_SHOTS=1 SIMCTL_CHILD_VEDIT_LAYOUT="$layout" SIMCTL_CHILD_VEDIT_MODE="$mode" \
    xcrun simctl launch --terminate-running-process "$udid" app.vedit.mobile -VEDIT_SHOTS 1 -VEDIT_LAYOUT "$layout" -VEDIT_MODE "$mode" || true
  local dest
  dest="$(xcrun simctl get_app_container "$udid" app.vedit.mobile data)"
  local shots=""
  for i in $(seq 1 40); do
    if [[ -f "$dest/Library/shots/${layout}_${mode}_DONE" || -f "$dest/Documents/shots/${layout}_${mode}_DONE" || -f "$dest/Library/Application Support/shots/${layout}_${mode}_DONE" ]]; then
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
  # also grab a live simulator framebuffer of the last screen
  xcrun simctl io "$udid" screenshot "$OUT/$size/$layout/$mode/_framebuffer.png" || true
  xcrun simctl terminate "$udid" app.vedit.mobile 2>/dev/null || true
}

for size_udid in "se:$SE" "promax:$PRO"; do
  size="${size_udid%%:*}"
  udid="${size_udid##*:}"
  for layout in C A B; do
    for mode in dark light; do
      echo "shots $size $layout $mode"
      run_one "$udid" "$size" "$layout" "$mode"
    done
  done
  xcrun simctl shutdown "$udid" 2>/dev/null || true
done

echo "Wrote screenshots under $OUT"
find "$OUT" -name '*.png' | wc -l
