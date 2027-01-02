#!/usr/bin/env bash
# Launch the stapled V-Edit.app from the finished DMG and fail if the .NET host does not start.
set -euo pipefail

dmg="${1:-}"
if [[ -z "$dmg" || ! -f "$dmg" ]]; then
  echo "Smoke test needs the Mac beta DMG path." >&2
  exit 1
fi

mnt="$(mktemp -d "${TMPDIR:-/tmp}/vedit-dmg.XXXXXX")"
cleanup() {
  hdiutil detach "$mnt" -quiet >/dev/null 2>&1 || hdiutil detach "$mnt" -force >/dev/null 2>&1 || true
  rmdir "$mnt" >/dev/null 2>&1 || true
}
trap cleanup EXIT

hdiutil attach "$dmg" -nobrowse -readonly -mountpoint "$mnt" >/dev/null
app="$mnt/V-Edit.app"
bin="$app/Contents/MacOS/CutPro.Desktop"
if [[ ! -x "$bin" ]]; then
  echo "Mounted DMG is missing $bin" >&2
  exit 1
fi
if [[ ! -f "$app/Contents/MonoBundle/libhostpolicy.dylib" ]]; then
  echo "Mounted app is missing Contents/MonoBundle/libhostpolicy.dylib" >&2
  exit 1
fi

echo "Smoke test: $bin --selftest"
log="$(mktemp "${TMPDIR:-/tmp}/vedit-smoke.XXXXXX")"
set +e
"$bin" --selftest >"$log" 2>&1 &
pid=$!
elapsed=0
while kill -0 "$pid" 2>/dev/null; do
  if (( elapsed >= 180 )); then
    kill "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
    echo "Smoke test timed out after 180s." >&2
    cat "$log" >&2 || true
    rm -f "$log"
    exit 1
  fi
  sleep 1
  elapsed=$((elapsed + 1))
done
wait "$pid"
code=$?
set -e
cat "$log"
rm -f "$log"

if [[ "$code" -ne 0 ]]; then
  echo "Smoke test failed with exit $code. The stapled app did not start." >&2
  exit 1
fi
echo "Mac beta smoke test passed."
