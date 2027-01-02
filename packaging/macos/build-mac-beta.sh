#!/usr/bin/env bash
# Build the V-Edit Mac beta: .app bundle, optional Developer ID signing, DMG, and Velopack packages.
# Signing and notarization skip cleanly when their CI secrets are missing.
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
out="${1:-$root/artifacts/mac-beta}"
rid="${MAC_RID:-osx-arm64}"
# Same marketing version as the Windows editor: AppInfo, Core, and the WPF project.
version="$(sed -n 's/.*public const string Version = "\([^"]*\)".*/\1/p' "$root/CutPro.Core/AppInfo.cs" | head -1)"
core_version="$(sed -n 's/.*<Version>\([^<]*\)<\/Version>.*/\1/p' "$root/CutPro.Core/CutPro.Core.csproj" | head -1)"
win_version="$(sed -n 's/.*<Version>\([^<]*\)<\/Version>.*/\1/p' "$root/CutPro/CutPro.csproj" | head -1)"
if [[ -z "$version" || "$version" != "$core_version" || "$version" != "$win_version" ]]; then
  echo "Mac bundle version must match AppInfo ($version), CutPro.Core ($core_version), and the Windows project ($win_version)." >&2
  exit 1
fi
identity="Developer ID Application: Ryan Newman (PDYN5D22ZR)"

if [[ "$(uname -s)" != "Darwin" ]]; then
  echo "The Mac beta bundle is built on macOS. This host is $(uname -s)." >&2
  exit 1
fi

rm -rf "$out"
mkdir -p "$out/publish" "$out/stage"
publish="$out/publish"
dotnet publish "$root/CutPro.Desktop/CutPro.Desktop.csproj" \
  -c Release -r "$rid" --self-contained true \
  -p:IncludePortAudio=true \
  -o "$publish"

# LGPL ffmpeg/ffprobe. The Mac app ships arm64 only, so this build is arm64.
bash "$root/packaging/macos/build-ffmpeg-lgpl.sh"
ffmpeg_prefix="${VEDIT_FFMPEG_CACHE:-$HOME/.cache/vedit-ffmpeg-lgpl}/prefix-$(uname -m)"
cp "$ffmpeg_prefix/bin/ffmpeg" "$publish/ffmpeg"
cp "$ffmpeg_prefix/bin/ffprobe" "$publish/ffprobe"
chmod +x "$publish/ffmpeg" "$publish/ffprobe"

app="$out/stage/V-Edit.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/MonoBundle" "$app/Contents/Resources"
cp "$root/packaging/macos/Info.plist" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $version" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleVersion $version" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleName V-Edit" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleDisplayName V-Edit" "$app/Contents/Info.plist"
stamped="$(/usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$app/Contents/Info.plist")"
if [[ "$stamped" != "$version" ]]; then
  echo "CFBundleShortVersionString is $stamped, expected $version from AppInfo." >&2
  exit 1
fi
echo "Bundle name V-Edit, version $stamped."

# Contents/MacOS may hold only Mach-O executables and dylibs. Managed assemblies,
# runtimeconfig/deps JSON, and other data live in Contents/MonoBundle. Relative
# symlinks keep the .NET host looking beside itself without putting data in MacOS.
while IFS= read -r -d '' item; do
  name="$(basename "$item")"
  if file "$item" | grep -q 'Mach-O'; then
    cp "$item" "$app/Contents/MacOS/$name"
  else
    cp "$item" "$app/Contents/MonoBundle/$name"
    ln -s "../MonoBundle/$name" "$app/Contents/MacOS/$name"
  fi
done < <(find "$publish" -maxdepth 1 -type f -print0)
chmod +x "$app/Contents/MacOS/CutPro.Desktop"

while IFS= read -r -d '' item; do
  if ! file "$item" | grep -q 'Mach-O'; then
    echo "Non Mach-O file left in Contents/MacOS: $item" >&2
    exit 1
  fi
done < <(find "$app/Contents/MacOS" -type f -print0)
echo "Contents/MacOS contains only Mach-O files."

# The apphost follows the runtimeconfig symlink into Contents/MonoBundle and then
# loads libhostfxr, libhostpolicy, libcoreclr, and the other native libraries from
# that directory. Real copies keep those probes working. Contents/MacOS still
# holds only Mach-O files, so codesign --strict stays valid.
while IFS= read -r -d '' bin; do
  name="$(basename "$bin")"
  if [[ "$name" == "CutPro.Desktop" || "$name" == "ffmpeg" || "$name" == "ffprobe" ]]; then
    continue
  fi
  cp "$bin" "$app/Contents/MonoBundle/$name"
done < <(find "$app/Contents/MacOS" -type f -print0)
for tool in ffmpeg ffprobe; do
  if [[ ! -x "$app/Contents/MacOS/$tool" ]]; then
    echo "Contents/MacOS is missing bundled $tool." >&2
    exit 1
  fi
  if ! file "$app/Contents/MacOS/$tool" | grep -q 'Mach-O'; then
    echo "Bundled $tool is not a Mach-O executable." >&2
    exit 1
  fi
done
cp "$root/packaging/macos/licenses/COPYING.LGPLv2.1" "$app/Contents/Resources/COPYING.LGPLv2.1"
cp "$root/packaging/macos/licenses/FFMPEG-NOTICE.txt" "$app/Contents/Resources/FFMPEG-NOTICE.txt"
cp "$root/packaging/macos/licenses/FFMPEG-LICENSE.md" "$app/Contents/Resources/FFMPEG-LICENSE.md"
echo "Bundled LGPL ffmpeg and ffprobe in Contents/MacOS."
for lib in libhostfxr.dylib libhostpolicy.dylib libcoreclr.dylib; do
  if [[ ! -f "$app/Contents/MonoBundle/$lib" ]]; then
    echo "Contents/MonoBundle is missing $lib, which the .NET host loads beside the runtimeconfig." >&2
    exit 1
  fi
done
echo "Contents/MonoBundle contains the native libraries the host loads beside the runtimeconfig."

icon_src="$root/CutPro/Assets/CutPro.ico"
if [[ -f "$icon_src" ]] && command -v sips >/dev/null && command -v iconutil >/dev/null; then
  iconset="$out/AppIcon.iconset"
  mkdir -p "$iconset"
  sips -s format png "$icon_src" --out "$out/icon.png" >/dev/null
  for size in 16 32 64 128 256 512; do
    sips -z "$size" "$size" "$out/icon.png" --out "$iconset/icon_${size}x${size}.png" >/dev/null
  done
  iconutil -c icns "$iconset" -o "$app/Contents/Resources/AppIcon.icns" || echo "App icon conversion skipped."
fi

sign_one() {
  local target="$1"
  shift
  codesign --force --options runtime --timestamp \
    --sign "$identity" \
    --keychain "$keychain" \
    "$@" \
    "$target"
}

signed=0
keychain=""
if [[ -n "${MACOS_CERTIFICATE_P12:-}" && -n "${MACOS_CERTIFICATE_PASSWORD:-}" ]]; then
  keychain="$out/vedit-signing.keychain-db"
  cert="$out/developer-id.p12"
  # The secret is base64. Strip whitespace so a wrapped LibreSSL export still decodes.
  printf '%s' "$MACOS_CERTIFICATE_P12" | tr -d '\r\n ' | base64 -D > "$cert"
  security create-keychain -p "${MACOS_KEYCHAIN_PASSWORD:-vedit-ci}" "$keychain"
  security set-keychain-settings -lut 21600 "$keychain"
  security unlock-keychain -p "${MACOS_KEYCHAIN_PASSWORD:-vedit-ci}" "$keychain"
  security list-keychains -d user -s "$keychain" $(security list-keychains -d user | sed 's/"//g')
  security import "$cert" -k "$keychain" -P "$MACOS_CERTIFICATE_PASSWORD" -T /usr/bin/codesign -T /usr/bin/security -T /usr/bin/productsign
  security set-key-partition-list -S apple-tool:,apple:,codesign: -s -k "${MACOS_KEYCHAIN_PASSWORD:-vedit-ci}" "$keychain"
  security find-identity -v -p codesigning "$keychain"

  # Sign nested Mach-O files first. Entitlements belong on the app bundle only.
  while IFS= read -r -d '' bin; do
    if [[ "$(basename "$bin")" == "CutPro.Desktop" ]]; then
      continue
    fi
    if ! file "$bin" | grep -q 'Mach-O'; then
      continue
    fi
    sign_one "$bin"
  done < <(find "$app/Contents/MacOS" "$app/Contents/MonoBundle" -type f -print0)

  sign_one "$app" --entitlements "$root/packaging/macos/V-Edit.entitlements"
  codesign --verify --deep --strict --verbose=2 "$app"
  codesign -dv --verbose=4 "$app" 2>&1 | sed -n '1,20p'
  codesign -d --entitlements :- "$app" || true
  signed=1
  echo "Signed $app as $identity with the hardened runtime."
else
  echo "Signing skipped: missing MACOS_CERTIFICATE_P12 or MACOS_CERTIFICATE_PASSWORD."
fi

if [[ "$signed" == 1 ]]; then
  zip="$out/V-Edit-${version}-${rid}-notarize.zip"
  ditto -c -k --keepParent "$app" "$zip"
  "$root/packaging/macos/notarize.sh" "$zip" "$app"
else
  echo "Notarization skipped: the app is not signed."
fi

dmg="$out/V-Edit-${version}-${rid}.dmg"
hdiutil create -volname "V-Edit" -srcfolder "$app" -ov -format UDZO "$dmg"
echo "Wrote $dmg"

if [[ "$signed" == 1 ]]; then
  codesign --force --timestamp --sign "$identity" --keychain "$keychain" "$dmg"
  codesign --verify --strict --verbose=2 "$dmg"
  "$root/packaging/macos/notarize.sh" "$dmg" "$dmg"
  echo "spctl app:"
  spctl -a -vv --type execute "$app"
  echo "spctl dmg:"
  spctl -a -vv -t open --context context:primary-signature "$dmg"
else
  echo "Gatekeeper check skipped: the app is not signed."
fi

# Launch the app that users actually open: the copy inside the finished DMG.
# After signing, that DMG has already been notarized and stapled.
bash "$root/packaging/macos/smoke-mac-beta.sh" "$dmg"

if command -v vpk >/dev/null 2>&1 || dotnet tool list -g | grep -q vpk; then
  export PATH="$PATH:$HOME/.dotnet/tools"
  pack_args=(pack -u VEdit -v "$version" -p "$publish" -e CutPro.Desktop --packTitle "V-Edit" --packAuthors "Ryan Newman" -o "$out/velopack" -r "$rid" --bundleId app.vedit.desktop)
  if [[ "$signed" == 1 ]]; then
    pack_args+=(--signAppIdentity "$identity" --signEntitlements "$root/packaging/macos/V-Edit.entitlements" --keychain "$keychain")
    if [[ -n "${APPLE_ID:-}" && -n "${APPLE_TEAM_ID:-}" && -n "${APPLE_APP_PASSWORD:-}" ]]; then
      # vpk is pointed at the signing keychain, so the notary profile has to live there too.
      xcrun notarytool store-credentials vedit-notary --apple-id "$APPLE_ID" --team-id "$APPLE_TEAM_ID" --password "$APPLE_APP_PASSWORD" --keychain "$keychain" >/dev/null
      pack_args+=(--notaryProfile vedit-notary)
    fi
  fi
  vpk "${pack_args[@]}"
  echo "Velopack packages are in $out/velopack"
else
  echo "vpk was not found. Install it with: dotnet tool install -g vpk --version 1.2.161" >&2
  exit 1
fi

ditto -c -k --keepParent "$app" "$out/V-Edit-${version}-${rid}.app.zip"
echo "Mac beta artifacts are in $out"
