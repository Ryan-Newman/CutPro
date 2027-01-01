#!/usr/bin/env bash
# Capture V-Edit redesign screenshots on iOS simulators.
# Prefers iPhone SE and a Pro Max. If the runner has no SE, uses the compact
# iPhone that is installed (16e / 17e / iPhone 17) and records that in devices.txt.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="${1:-$ROOT/artifacts/ios-shots}"
APP="$(find "$ROOT/CutPro.Mobile/bin" -type d -name 'CutPro.Mobile.app' | head -1)"
if [[ -z "$APP" ]]; then echo "CutPro.Mobile.app not found"; exit 1; fi
mkdir -p "$OUT"

pick_device() {
  local want="$1"
  xcrun simctl list devices available | awk -v w="$want" 'index($0,w){print}' | tail -1 | sed -E 's/.*\(([A-F0-9-]+)\).*/\1/'
}

device_name() {
  local udid="$1"
  xcrun simctl list devices available | awk -v id="$udid" 'index($0,id){print}' | sed -E 's/^[[:space:]]*//; s/ \(.*//'
}

latest_runtime() {
  xcrun simctl list runtimes available | awk '/^iOS /{print $NF}' | tail -1
}

ensure_se() {
  local udid
  udid="$(pick_device 'iPhone SE')"
  if [[ -n "$udid" ]]; then echo "$udid"; return; fi
  local runtime type
  runtime="$(latest_runtime)"
  type="$(xcrun simctl list devicetypes | awk '/iPhone SE/{print $NF}' | tr -d '()' | tail -1)"
  if [[ -n "$runtime" && -n "$type" ]]; then
    echo "Creating iPhone SE simulator on $runtime ($type)" >&2
    xcrun simctl create "iPhone SE" "$type" "$runtime" || true
  fi
  pick_device 'iPhone SE'
}

SE="$(ensure_se)"
COMPACT_LABEL="se"
if [[ -z "$SE" ]]; then
  SE="$(pick_device 'iPhone 16e')"
  [[ -z "$SE" ]] && SE="$(pick_device 'iPhone 17e')"
  [[ -z "$SE" ]] && SE="$(pick_device 'iPhone 17 ')"
  COMPACT_LABEL="compact"
  echo "No iPhone SE on this runner; using compact device $(device_name "$SE")"
fi
PRO="$(pick_device 'iPhone 17 Pro Max')"
[[ -z "$PRO" ]] && PRO="$(pick_device 'iPhone 16 Pro Max')"
[[ -z "$PRO" ]] && PRO="$(pick_device 'Pro Max')"
if [[ -z "$SE" ]]; then echo "No compact iPhone simulator"; xcrun simctl list devices available; exit 1; fi
if [[ -z "$PRO" ]]; then echo "No Pro Max simulator"; xcrun simctl list devices available; exit 1; fi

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
  for i in $(seq 1 45); do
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
  xcrun simctl io "$udid" screenshot "$OUT/$size/$layout/$mode/_framebuffer.png" || true
  xcrun simctl terminate "$udid" app.vedit.mobile 2>/dev/null || true
}

for size_udid in "${COMPACT_LABEL}:$SE" "promax:$PRO"; do
  size="${size_udid%%:*}"
  udid="${size_udid##*:}"
  for layout in C A B; do
    for mode in dark light; do
      echo "shots $size $layout $mode on $(device_name "$udid")"
      run_one "$udid" "$size" "$layout" "$mode"
    done
  done
  xcrun simctl shutdown "$udid" 2>/dev/null || true
done

count="$(find "$OUT" -name '*.png' | wc -l | tr -d ' ')"
echo "Wrote $count screenshots under $OUT"
if [[ "$count" -lt 8 ]]; then
  echo "Too few screenshots captured"
  find "$OUT" -type f | head -50
  exit 1
fi
