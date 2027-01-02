#!/usr/bin/env bash
# Launch the stapled V-Edit.app from the finished DMG and fail if the .NET host does not start.
set -euo pipefail

assert_import_ui() {
  local result="$1"
  local shot="$2"
  local label="$3"
  if ! grep -q '^screen=Home$' "$result" || ! grep -q '^file=kevin-carter-interview.mp4$' "$result"; then
    echo "Import step after $label did not show the opened file name." >&2
    cat "$result" >&2 || true
    exit 1
  fi
  if ! grep -q '^thumbnailKind=frame$' "$result"; then
    echo "Import step after $label did not show a real video thumbnail." >&2
    cat "$result" >&2 || true
    exit 1
  fi
  local colors
  colors="$(sed -n 's/^thumbnailColors=//p' "$result" | head -1)"
  if [[ -z "$colors" || "$colors" -lt 24 ]]; then
    echo "Import thumbnail after $label looks like a placeholder ($colors colors)." >&2
    cat "$result" >&2 || true
    exit 1
  fi
  if ! grep -q '^samples=none$' "$result" || ! grep -q '^windowControls=1$' "$result" || ! grep -q '^customTrafficLights=0$' "$result"; then
    echo "Import step after $label still shows sample projects or extra window controls." >&2
    cat "$result" >&2 || true
    exit 1
  fi
  if ! grep -q 'kevin-carter-interview.mp4' "$result" || ! grep -q '320×240' "$result"; then
    echo "Import step after $label did not show the file name and display resolution." >&2
    cat "$result" >&2 || true
    exit 1
  fi
  if grep -q 'Try a sample' "$result" || grep -q 'Ready:' "$result"; then
    echo "Import step after $label still shows a sample link or a repeated Ready label." >&2
    cat "$result" >&2 || true
    exit 1
  fi
  if ! grep -q 'Download transcription model' "$result"; then
    echo "Import step after $label did not offer the transcription model download." >&2
    cat "$result" >&2 || true
    exit 1
  fi
  if [[ ! -s "$shot" ]]; then
    echo "Import step after $label did not save a screenshot." >&2
    exit 1
  fi
  echo "Import UI after $label shows kevin-carter-interview.mp4 with a real thumbnail."
}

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
shot_dir="$(cd "$(dirname "$dmg")" && pwd)/smoke-shots"
mkdir -p "$shot_dir"
# CC0 talking-head interview by Kevin Carter, pinned so the smoke test opens a real video.
cc0_url="https://upload.wikimedia.org/wikipedia/commons/6/62/Kevin_Carter_Interview_Q5_Landscape-Portrait_2010.ogv"
cc0_sha="4a57bf4ea529cc8fa660724471a3216ee6acb27b2f21beeda714bf84ccfc77c1"
cc0_src="$open_dir/kevin-carter-interview.ogv"
open_media="$open_dir/kevin-carter-interview.mp4"
open_result="$open_dir/open-result.txt"
curl -fsSL -A "V-Edit-ci/1.0 (https://github.com/Ryan-Newman/CutPro)" -o "$cc0_src" "$cc0_url"
echo "$cc0_sha  $cc0_src" | shasum -a 256 -c
if ! "$ff" -y -v error -i "$cc0_src" -c:v mpeg4 -q:v 3 -an "$open_media"; then
  echo "Could not decode the pinned CC0 talking-head clip." >&2
  exit 1
fi
probe="$("$fp" -v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0 "$open_media")"
if [[ "$probe" != "320,240" ]]; then
  echo "Pinned talking-head clip probed as $probe, expected 320x240." >&2
  exit 1
fi

echo "Smoke test: empty home list"
home_result="$open_dir/home-result.txt"
set +e
PATH="/usr/bin:/bin:/usr/sbin:/sbin" VEDIT_OPEN_RESULT="$home_result" VEDIT_OPEN_SHOT="$shot_dir/home-empty.png" "$bin" --home-check >"$open_dir/home.log" 2>&1 &
pid=$!
elapsed=0
while kill -0 "$pid" 2>/dev/null; do
  if (( elapsed >= 60 )); then
    kill "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
    echo "Home check timed out." >&2
    cat "$open_dir/home.log" >&2 || true
    exit 1
  fi
  sleep 1
  elapsed=$((elapsed + 1))
done
wait "$pid"
code=$?
set -e
if [[ "$code" -ne 0 || ! -f "$home_result" ]] || ! grep -q '^samples=none$' "$home_result" || ! grep -q '^windowControls=1$' "$home_result" || ! grep -q '^customTrafficLights=0$' "$home_result"; then
  echo "Home list still shows sample projects or extra window controls." >&2
  cat "$open_dir/home.log" >&2 || true
  cat "$home_result" >&2 || true
  exit 1
fi
if grep -Eiq 'Grace in the Storm|Youth Night recap|Easter invite|Try a sample' "$home_result"; then
  echo "Home check text still contains a sample project name." >&2
  cat "$home_result" >&2 || true
  exit 1
fi
echo "Home list has no sample projects and one set of window controls"

echo "Smoke test: launch with a file argument"
set +e
PATH="/usr/bin:/bin:/usr/sbin:/sbin" VEDIT_OPEN_RESULT="$open_result" VEDIT_OPEN_SHOT="$shot_dir/import-argument.png" "$bin" --open-check "$open_media" >"$open_dir/arg.log" 2>&1 &
pid=$!
elapsed=0
while kill -0 "$pid" 2>/dev/null; do
  if (( elapsed >= 90 )); then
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
assert_import_ui "$open_result" "$shot_dir/import-argument.png" "file argument"
echo "File argument imported $open_media"

rm -f "$open_result"
echo "Smoke test: open event"
set +e
open -n --env "VEDIT_OPEN_RESULT=$open_result" --env "VEDIT_OPEN_SHOT=$shot_dir/import-open-event.png" -a "$app" --args --open-check "$open_media"
elapsed=0
while [[ ! -f "$open_result" && "$elapsed" -lt 90 ]]; do
  sleep 1
  elapsed=$((elapsed + 1))
done
set -e
if [[ ! -f "$open_result" ]] || ! grep -q "clip=$open_media" "$open_result"; then
  echo "Opening the app with a file did not import the clip." >&2
  cat "$open_result" >&2 || true
  exit 1
fi
assert_import_ui "$open_result" "$shot_dir/import-open-event.png" "open event"
echo "Open event imported $open_media"

portrait_media="$open_dir/kevin-carter-portrait.mp4"
# Crop the real talking head to an upright portrait frame, store those pixels sideways,
# and tag the display rotation so playback shows the face upright at 240×320.
sideways="$open_dir/kevin-carter-sideways.mp4"
upright="$open_dir/kevin-carter-upright.mp4"
if ! "$ff" -y -v error -i "$open_media" -vf "crop=180:240:70:0,scale=240:320" -c:v mpeg4 -q:v 3 -an "$upright" \
  || ! "$ff" -y -v error -i "$upright" -vf transpose=1 -c:v mpeg4 -q:v 3 -an "$sideways" \
  || ! "$ff" -y -v error -display_rotation 90 -i "$sideways" -c copy "$portrait_media"; then
  echo "Could not build a portrait display clip from the real talking head." >&2
  exit 1
fi
rm -f "$open_result"
echo "Smoke test: portrait display rotation"
set +e
PATH="/usr/bin:/bin:/usr/sbin:/sbin" VEDIT_OPEN_RESULT="$open_result" VEDIT_OPEN_SHOT="$shot_dir/import-portrait.png" "$bin" --open-check "$portrait_media" >"$open_dir/portrait.log" 2>&1 &
pid=$!
elapsed=0
while kill -0 "$pid" 2>/dev/null; do
  if (( elapsed >= 90 )); then
    kill "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
    echo "Portrait import launch timed out." >&2
    cat "$open_dir/portrait.log" >&2 || true
    exit 1
  fi
  sleep 1
  elapsed=$((elapsed + 1))
done
wait "$pid"
code=$?
set -e
if [[ "$code" -ne 0 || ! -f "$open_result" ]] || ! grep -q '^resolution=240×320$' "$open_result"; then
  echo "Portrait clip did not report display size 240×320." >&2
  cat "$open_dir/portrait.log" >&2 || true
  cat "$open_result" >&2 || true
  exit 1
fi
portrait_thumb="$(sed -n 's/^thumbnail=//p' "$open_result" | head -1)"
thumb_size="$("$fp" -v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0 "$portrait_thumb")"
thumb_w="${thumb_size%,*}"
thumb_h="${thumb_size#*,}"
if [[ -z "$thumb_w" || -z "$thumb_h" || "$thumb_h" -le "$thumb_w" ]]; then
  echo "Portrait thumbnail is not taller than it is wide ($thumb_size)." >&2
  exit 1
fi
portrait_ref="$open_dir/kevin-carter-portrait-ref.png"
if ! "$ff" -y -v error -i "$portrait_media" -ss 1 -frames:v 1 -vf "scale=320:320:force_original_aspect_ratio=decrease" "$portrait_ref"; then
  echo "Could not decode the upright portrait reference frame." >&2
  exit 1
fi
portrait_ssim="$("$ff" -v info -i "$portrait_thumb" -i "$portrait_ref" -lavfi ssim -f null - 2>&1 | sed -n 's/.*All:\([0-9.]*\).*/\1/p' | tail -1)"
if [[ -z "$portrait_ssim" ]] || ! awk -v s="$portrait_ssim" 'BEGIN { exit !(s+0 >= 0.90) }'; then
  echo "Portrait thumbnail does not match the upright display frame (SSIM ${portrait_ssim:-missing})." >&2
  exit 1
fi
if grep -q 'Try a sample' "$open_result" || grep -q 'Ready:' "$open_result" || ! grep -q 'Download transcription model' "$open_result"; then
  echo "Portrait import page still repeats status text or hides the model download." >&2
  cat "$open_result" >&2 || true
  exit 1
fi
if [[ ! -s "$shot_dir/import-portrait.png" ]]; then
  echo "Portrait import did not save a screenshot." >&2
  exit 1
fi
echo "Portrait import shows a $thumb_size thumbnail at 240×320."
rm -rf "$open_dir"
echo "Mac beta smoke test passed."
