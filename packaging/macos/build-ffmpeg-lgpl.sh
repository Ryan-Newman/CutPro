#!/usr/bin/env bash
# Build a pinned LGPL ffmpeg + ffprobe for the Mac app. No GPL or nonfree codecs.
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
cache="${VEDIT_FFMPEG_CACHE:-$HOME/.cache/vedit-ffmpeg-lgpl}"
ffmpeg_version="9.1"
ffmpeg_sha="1a4d394ae63d190a526cd052eb4415c156b5c5e2df37efab41a7de0b8fde2433"
freetype_version="2.13.3"
freetype_sha="0550350666d427c74daeb85d5ac7bb353acba5f76956395995311a9c6f063289"
arch="$(uname -m)"
stamp="$cache/ffmpeg-$ffmpeg_version-freetype-$freetype_version-$arch.stamp"
prefix="$cache/prefix-$arch"

if [[ "$(uname -s)" != "Darwin" ]]; then
  echo "The LGPL Mac ffmpeg build runs on macOS. This host is $(uname -s)." >&2
  exit 1
fi

mkdir -p "$cache"

verify_sha() {
  local file="$1" expected="$2"
  local actual
  actual="$(shasum -a 256 "$file" | awk '{print $1}')"
  if [[ "$actual" != "$expected" ]]; then
    echo "Checksum mismatch for $file: $actual != $expected" >&2
    exit 1
  fi
}

fetch() {
  local url="$1" dest="$2" sha="$3"
  if [[ -f "$dest" ]]; then
    verify_sha "$dest" "$sha"
    return
  fi
  curl -fL --retry 4 --retry-delay 2 -o "$dest.partial" "$url"
  verify_sha "$dest.partial" "$sha"
  mv "$dest.partial" "$dest"
}

if [[ -x "$prefix/bin/ffmpeg" && -x "$prefix/bin/ffprobe" && -f "$stamp" ]]; then
  echo "Using cached LGPL ffmpeg at $prefix"
else
  work="$cache/build-$arch"
  rm -rf "$work" "$prefix"
  mkdir -p "$work" "$prefix"
  fetch "https://ffmpeg.org/releases/ffmpeg-${ffmpeg_version}.tar.xz" "$cache/ffmpeg-${ffmpeg_version}.tar.xz" "$ffmpeg_sha"
  fetch "https://download.savannah.gnu.org/releases/freetype/freetype-${freetype_version}.tar.xz" "$cache/freetype-${freetype_version}.tar.xz" "$freetype_sha"

  tar -xJf "$cache/freetype-${freetype_version}.tar.xz" -C "$work"
  (
    cd "$work/freetype-${freetype_version}"
    ./configure --prefix="$work/freetype-prefix" --disable-shared --enable-static \
      --without-png --without-harfbuzz --without-brotli --without-bzip2
    make -j"$(sysctl -n hw.ncpu)"
    make install
  )

  tar -xJf "$cache/ffmpeg-${ffmpeg_version}.tar.xz" -C "$work"
  (
    cd "$work/ffmpeg-${ffmpeg_version}"
    export PKG_CONFIG_PATH="$work/freetype-prefix/lib/pkgconfig"
    ./configure \
      --prefix="$prefix" \
      --disable-debug \
      --disable-doc \
      --disable-ffplay \
      --disable-gpl \
      --disable-nonfree \
      --disable-libx264 \
      --disable-libx265 \
      --disable-shared \
      --enable-static \
      --enable-videotoolbox \
      --enable-audiotoolbox \
      --enable-libfreetype \
      --extra-cflags="-I$work/freetype-prefix/include/freetype2" \
      --extra-ldflags="-L$work/freetype-prefix/lib" \
      --pkg-config-flags="--static"
    make -j"$(sysctl -n hw.ncpu)"
    make install
  )
  date -u +"%Y-%m-%dT%H:%M:%SZ" > "$stamp"
fi

ff="$prefix/bin/ffmpeg"
fp="$prefix/bin/ffprobe"
"$ff" -hide_banner -version
buildconf="$("$ff" -hide_banner -buildconf 2>&1 || true)"
echo "$buildconf"
if grep -Eq -- '--enable-(gpl|nonfree|libx264|libx265)' <<<"$buildconf"; then
  echo "LGPL ffmpeg build must not enable GPL, nonfree, libx264, or libx265." >&2
  exit 1
fi
if ! "$ff" -hide_banner -encoders 2>/dev/null | grep -q h264_videotoolbox; then
  echo "LGPL ffmpeg is missing h264_videotoolbox." >&2
  exit 1
fi
if ! "$ff" -hide_banner -encoders 2>/dev/null | grep -q hevc_videotoolbox; then
  echo "LGPL ffmpeg is missing hevc_videotoolbox." >&2
  exit 1
fi
if ! "$ff" -hide_banner -encoders 2>/dev/null | grep -Eq '[[:space:]]aac[[:space:]]'; then
  echo "LGPL ffmpeg is missing the native AAC encoder." >&2
  exit 1
fi
if ! "$ff" -hide_banner -filters 2>/dev/null | grep -q drawtext; then
  echo "LGPL ffmpeg is missing drawtext, which caption burn-in needs." >&2
  exit 1
fi
# Reject Homebrew or other non-system dylibs so the binary runs without Homebrew.
if otool -L "$ff" "$fp" | grep -E '/opt/homebrew|/usr/local' ; then
  echo "Bundled ffmpeg must not depend on Homebrew libraries." >&2
  exit 1
fi

echo "LGPL ffmpeg ready: $ff"
