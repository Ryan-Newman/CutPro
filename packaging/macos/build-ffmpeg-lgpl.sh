#!/usr/bin/env bash
# Build a pinned LGPL ffmpeg + ffprobe for the Mac app. No GPL or nonfree codecs.
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
cache="${VEDIT_FFMPEG_CACHE:-$HOME/.cache/vedit-ffmpeg-lgpl}"
ffmpeg_version="9.1"
ffmpeg_sha="1a4d394ae63d190a526cd052eb4415c156b5c5e2df37efab41a7de0b8fde2433"
freetype_version="2.13.3"
freetype_sha="0550350666d427c74daeb85d5ac7bb353acba5f76956395995311a9c6f063289"
harfbuzz_version="11.5.1"
harfbuzz_sha="972a60a8d274d49e70361da6920c3a73dfb0fb4387f6c6811906a47ba634d8a1"
arch="$(uname -m)"
stamp="$cache/ffmpeg-$ffmpeg_version-freetype-$freetype_version-harfbuzz-$harfbuzz_version-$arch-system-dylibs.stamp"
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
  fetch "https://github.com/harfbuzz/harfbuzz/releases/download/${harfbuzz_version}/harfbuzz-${harfbuzz_version}.tar.xz" "$cache/harfbuzz-${harfbuzz_version}.tar.xz" "$harfbuzz_sha"

  tar -xJf "$cache/freetype-${freetype_version}.tar.xz" -C "$work"
  (
    cd "$work/freetype-${freetype_version}"
    # Do not pick up Homebrew pkg-config files. zlib comes from the macOS SDK.
    export PKG_CONFIG_LIBDIR="$work/empty-pkgconfig"
    mkdir -p "$PKG_CONFIG_LIBDIR"
    ./configure --prefix="$work/freetype-prefix" --disable-shared --enable-static \
      --without-png --without-harfbuzz --without-brotli --without-bzip2
    make -j"$(sysctl -n hw.ncpu)"
    make install
  )

  # FFmpeg 9 drawtext needs both libfreetype and libharfbuzz.
  if ! command -v meson >/dev/null || ! command -v ninja >/dev/null; then
    brew install meson ninja
  fi
  tar -xJf "$cache/harfbuzz-${harfbuzz_version}.tar.xz" -C "$work"
  (
    cd "$work/harfbuzz-${harfbuzz_version}"
    export PKG_CONFIG_PATH="$work/freetype-prefix/lib/pkgconfig"
    export PKG_CONFIG_LIBDIR="$PKG_CONFIG_PATH"
    meson setup build --prefix="$work/harfbuzz-prefix" --default-library=static --buildtype=release \
      -Dglib=disabled -Dgobject=disabled -Dcairo=disabled -Dicu=disabled \
      -Dfreetype=enabled -Dcoretext=disabled -Ddocs=disabled -Dtests=disabled \
      -Dutilities=disabled -Dbenchmark=disabled
    meson compile -C build
    meson install -C build
  )

  tar -xJf "$cache/ffmpeg-${ffmpeg_version}.tar.xz" -C "$work"
  (
    cd "$work/ffmpeg-${ffmpeg_version}"
    export PKG_CONFIG_PATH="$work/harfbuzz-prefix/lib/pkgconfig:$work/freetype-prefix/lib/pkgconfig"
    # Homebrew's pkg-config path would otherwise autodetect X11/XCB and link those dylibs.
    export PKG_CONFIG_LIBDIR="$PKG_CONFIG_PATH"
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
      --enable-libharfbuzz \
      --disable-libxcb \
      --disable-libxcb-shm \
      --disable-libxcb-shape \
      --disable-libxcb-xfixes \
      --disable-xlib \
      --disable-sdl2 \
      --extra-cflags="-I$work/freetype-prefix/include/freetype2 -I$work/harfbuzz-prefix/include/harfbuzz" \
      --extra-ldflags="-L$work/harfbuzz-prefix/lib -L$work/freetype-prefix/lib" \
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
encoders="$("$ff" -hide_banner -encoders)"
filters="$("$ff" -hide_banner -filters)"
if ! grep -q h264_videotoolbox <<<"$encoders"; then
  echo "LGPL ffmpeg is missing h264_videotoolbox." >&2
  exit 1
fi
if ! grep -q hevc_videotoolbox <<<"$encoders"; then
  echo "LGPL ffmpeg is missing hevc_videotoolbox." >&2
  exit 1
fi
if ! grep -Eq '[[:space:]]aac[[:space:]]' <<<"$encoders"; then
  echo "LGPL ffmpeg is missing the native AAC encoder." >&2
  exit 1
fi
if ! grep -q drawtext <<<"$filters"; then
  echo "LGPL ffmpeg is missing drawtext, which caption burn-in needs." >&2
  exit 1
fi
# Reject Homebrew or other non-system dylibs so the binary runs without Homebrew.
linked="$(otool -L "$ff" "$fp")"
echo "$linked"
if grep -E '/opt/homebrew|/usr/local' <<<"$linked"; then
  echo "Bundled ffmpeg must not depend on Homebrew libraries." >&2
  exit 1
fi

echo "LGPL ffmpeg ready: $ff"
