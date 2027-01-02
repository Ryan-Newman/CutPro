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

ff="$app/Contents/MacOS/ffmpeg"
fp="$app/Contents/MacOS/ffprobe"
if [[ ! -x "$ff" || ! -x "$fp" ]]; then
  echo "Mounted DMG is missing bundled ffmpeg or ffprobe in Contents/MacOS." >&2
  exit 1
fi
echo "Bundled ffmpeg version:"
"$ff" -hide_banner -version
"$fp" -hide_banner -version >/dev/null
buildconf="$("$ff" -hide_banner -buildconf 2>&1 || true)"
if grep -Eq -- '--enable-(gpl|nonfree|libx264|libx265)' <<<"$buildconf"; then
  echo "Bundled ffmpeg is not an LGPL build." >&2
  exit 1
fi
if [[ ! -f "$app/Contents/Resources/COPYING.LGPLv2.1" || ! -f "$app/Contents/Resources/FFMPEG-NOTICE.txt" ]]; then
  echo "Mounted app is missing the FFmpeg LGPL notice." >&2
  exit 1
fi
linked="$(otool -L "$ff" "$fp")"
if grep -E '/opt/homebrew|/usr/local' <<<"$linked"; then
  echo "Bundled ffmpeg depends on Homebrew libraries and will not run on a clean Mac." >&2
  echo "$linked" >&2
  exit 1
fi

encode_dir="$(mktemp -d "${TMPDIR:-/tmp}/vedit-vt.XXXXXX")"
encode_out="$encode_dir/tiny.mp4"
encoder="h264_videotoolbox"
encoders="$("$ff" -hide_banner -encoders)"
if ! grep -q h264_videotoolbox <<<"$encoders"; then
  encoder="mpeg4"
fi
encode_args=(-y -v error -f lavfi -i color=c=black:s=320x180:d=0.4:r=30 -c:v "$encoder" -pix_fmt yuv420p)
if [[ "$encoder" == "h264_videotoolbox" ]]; then
  encode_args+=(-b:v 400k -allow_sw 1)
else
  encode_args+=(-q:v 5)
fi
if ! "$ff" "${encode_args[@]}" "$encode_out"; then
  if [[ "$encoder" == "h264_videotoolbox" ]]; then
    echo "VideoToolbox encode failed; retrying with the software fallback encoder mpeg4."
    encoder="mpeg4"
    "$ff" -y -v error -f lavfi -i color=c=black:s=320x180:d=0.4:r=30 -c:v mpeg4 -q:v 5 "$encode_out"
  else
    echo "Tiny encode with bundled ffmpeg failed." >&2
    exit 1
  fi
fi
if [[ ! -s "$encode_out" ]]; then
  echo "Tiny encode produced no file." >&2
  exit 1
fi
echo "Bundled ffmpeg tiny encode used $encoder ($(wc -c < "$encode_out") bytes)."
rm -rf "$encode_dir"

bundle_name="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleName' "$app/Contents/Info.plist")"
display_name="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleDisplayName' "$app/Contents/Info.plist")"
bundle_version="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$app/Contents/Info.plist")"
root="$(cd "$(dirname "$0")/../.." && pwd)"
expected_version="$(sed -n 's/.*public const string Version = "\([^"]*\)".*/\1/p' "$root/CutPro.Core/AppInfo.cs" | head -1)"
echo "Bundle CFBundleName=$bundle_name CFBundleDisplayName=$display_name CFBundleShortVersionString=$bundle_version"
if [[ "$bundle_name" != "V-Edit" || "$display_name" != "V-Edit" ]]; then
  echo "Mac bundle name must be V-Edit." >&2
  exit 1
fi
doc_types="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleDocumentTypes' "$app/Contents/Info.plist" 2>/dev/null || true)"
if ! grep -q 'public.movie' <<<"$doc_types" || ! grep -q 'mp4' <<<"$doc_types" || ! grep -q 'Editor' <<<"$doc_types"; then
  echo "Info.plist must declare movie document types so V-Edit appears in Open With." >&2
  echo "$doc_types" >&2
  exit 1
fi
if [[ -z "$expected_version" || "$bundle_version" != "$expected_version" ]]; then
  echo "CFBundleShortVersionString is $bundle_version, expected $expected_version from AppInfo." >&2
  exit 1
fi

echo "Smoke test: $bin --selftest"
log="$(mktemp "${TMPDIR:-/tmp}/vedit-smoke.XXXXXX")"
set +e
# Hide Homebrew so the self-test has to use the bundled ffmpeg.
PATH="/usr/bin:/bin:/usr/sbin:/sbin" "$bin" --selftest >"$log" 2>&1 &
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

if [[ "$code" -ne 0 ]]; then
  echo "Smoke test failed with exit $code. The stapled app did not start." >&2
  rm -f "$log"
  exit 1
fi
if ! grep -q 'ffmpeg=.*/Contents/MacOS/ffmpeg' "$log"; then
  echo "Self-test did not report the bundled ffmpeg." >&2
  rm -f "$log"
  exit 1
fi
if grep -q 'ffmpeg=not found' "$log"; then
  echo "Self-test reported ffmpeg missing even though it is bundled." >&2
  rm -f "$log"
  exit 1
fi
if ! grep -q '9:16 caption export burned the caption' "$log"; then
  echo "Self-test did not confirm a 9:16 export with burned-in captions." >&2
  rm -f "$log"
  exit 1
fi
if ! grep -q 'macOS Guided Script tour has no Ctrl' "$log"; then
  echo "Self-test did not confirm the macOS tour text avoids Ctrl." >&2
  rm -f "$log"
  exit 1
fi
rm -f "$log"

open_dir="$(mktemp -d "${TMPDIR:-/tmp}/vedit-open.XXXXXX")"
open_media="$open_dir/open-short.mp4"
open_result="$open_dir/open-result.txt"
"$ff" -y -v error -f lavfi -i color=c=blue:s=320x180:d=0.6:r=30 -pix_fmt yuv420p "$open_media"
echo "Smoke test: launch with a file argument"
set +e
PATH="/usr/bin:/bin:/usr/sbin:/sbin" VEDIT_OPEN_RESULT="$open_result" "$bin" --open-check "$open_media" >"$open_dir/arg.log" 2>&1 &
pid=$!
elapsed=0
while kill -0 "$pid" 2>/dev/null; do
  if (( elapsed >= 60 )); then
    kill "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
    echo "Open-file argument launch timed out." >&2
    cat "$open_dir/arg.log" >&2 || true
    exit 1
  fi
  sleep 1
  elapsed=$((elapsed + 1))
done
wait "$pid"
code=$?
set -e
if [[ "$code" -ne 0 || ! -f "$open_result" ]] || ! grep -q "clip=$open_media" "$open_result"; then
  echo "Launching with a file argument did not import the clip." >&2
  cat "$open_dir/arg.log" >&2 || true
  cat "$open_result" >&2 || true
  exit 1
fi
echo "File argument imported $open_media"

rm -f "$open_result"
echo "Smoke test: open event"
set +e
open -n --env "VEDIT_OPEN_RESULT=$open_result" -a "$app" --args --open-check "$open_media"
elapsed=0
while [[ ! -f "$open_result" && "$elapsed" -lt 60 ]]; do
  sleep 1
  elapsed=$((elapsed + 1))
done
set -e
if [[ ! -f "$open_result" ]] || ! grep -q "clip=$open_media" "$open_result"; then
  echo "Opening the app with a file did not import the clip." >&2
  cat "$open_result" >&2 || true
  exit 1
fi
echo "Open event imported $open_media"
rm -rf "$open_dir"
echo "Mac beta smoke test passed."
