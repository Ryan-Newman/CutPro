#!/usr/bin/env bash
# Build the V-Edit Mac beta: .app bundle, optional Developer ID signing, DMG, and Velopack packages.
# Signing and notarization skip cleanly when their CI secrets are missing.
set -euo pipefail

root="$(cd "$(dirname "$0")/../.." && pwd)"
out="${1:-$root/artifacts/mac-beta}"
rid="${MAC_RID:-osx-arm64}"
version="$(sed -n 's/.*public const string Version = "\([^"]*\)".*/\1/p' "$root/CutPro.Core/AppInfo.cs" | head -1)"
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

app="$out/stage/V-Edit.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp "$root/packaging/macos/Info.plist" "$app/Contents/Info.plist"
# Keep the bundle version locked to AppInfo.
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $version" "$app/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleVersion $version" "$app/Contents/Info.plist"
cp -R "$publish/." "$app/Contents/MacOS/"
chmod +x "$app/Contents/MacOS/CutPro.Desktop"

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

signed=0
if [[ -n "${MACOS_CERTIFICATE_P12:-}" && -n "${MACOS_CERTIFICATE_PASSWORD:-}" ]]; then
  keychain="$out/vedit-signing.keychain-db"
  cert="$out/developer-id.p12"
  echo "$MACOS_CERTIFICATE_P12" | base64 --decode > "$cert"
  security create-keychain -p "${MACOS_KEYCHAIN_PASSWORD:-vedit-ci}" "$keychain"
  security set-keychain-settings -lut 21600 "$keychain"
  security unlock-keychain -p "${MACOS_KEYCHAIN_PASSWORD:-vedit-ci}" "$keychain"
  security import "$cert" -k "$keychain" -P "$MACOS_CERTIFICATE_PASSWORD" -T /usr/bin/codesign
  security set-key-partition-list -S apple-tool:,apple:,codesign: -s -k "${MACOS_KEYCHAIN_PASSWORD:-vedit-ci}" "$keychain"
  codesign --force --deep --options runtime --timestamp \
    --entitlements "$root/packaging/macos/V-Edit.entitlements" \
    --sign "$identity" \
    --keychain "$keychain" \
    "$app"
  codesign --verify --deep --strict "$app"
  signed=1
  echo "Signed $app as $identity."
else
  echo "Signing skipped: missing MACOS_CERTIFICATE_P12 or MACOS_CERTIFICATE_PASSWORD."
fi

dmg="$out/V-Edit-${version}-${rid}.dmg"
hdiutil create -volname "V-Edit" -srcfolder "$app" -ov -format UDZO "$dmg"
echo "Wrote $dmg"

if [[ "$signed" == 1 ]]; then
  "$root/packaging/macos/notarize.sh" "$app"
  "$root/packaging/macos/notarize.sh" "$dmg"
else
  echo "Notarization skipped: the app is not signed."
fi

if command -v vpk >/dev/null 2>&1 || dotnet tool list -g | grep -q vpk; then
  export PATH="$PATH:$HOME/.dotnet/tools"
  pack_args=(pack -u VEdit -v "$version" -p "$publish" -e CutPro.Desktop --packTitle "V-Edit" --packAuthors "Ryan Newman" -o "$out/velopack" -r "$rid" --bundleId app.vedit.desktop)
  if [[ "$signed" == 1 ]]; then
    pack_args+=(--signAppIdentity "$identity" --signEntitlements "$root/packaging/macos/V-Edit.entitlements")
    if [[ -n "${APPLE_ID:-}" && -n "${APPLE_TEAM_ID:-}" && -n "${APPLE_APP_PASSWORD:-}" ]]; then
      xcrun notarytool store-credentials vedit-notary --apple-id "$APPLE_ID" --team-id "$APPLE_TEAM_ID" --password "$APPLE_APP_PASSWORD" >/dev/null
      pack_args+=(--notaryProfile vedit-notary)
    fi
  fi
  vpk "${pack_args[@]}"
  echo "Velopack packages are in $out/velopack"
else
  echo "vpk was not found. Install it with: dotnet tool install -g vpk --version 1.2.161" >&2
  exit 1
fi

# ditto keeps the bundle structure in the uploaded zip.
ditto -c -k --keepParent "$app" "$out/V-Edit-${version}-${rid}.app.zip"
echo "Mac beta artifacts are in $out"
