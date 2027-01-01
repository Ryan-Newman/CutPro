#!/usr/bin/env bash
# Notarize a Mac artifact when Apple credentials are present. Missing credentials skip cleanly.
set -euo pipefail

target="${1:-}"
apple_id="${APPLE_ID:-}"
team_id="${APPLE_TEAM_ID:-}"
password="${APPLE_APP_PASSWORD:-}"

missing=()
[[ -n "$apple_id" ]] || missing+=("APPLE_ID")
[[ -n "$team_id" ]] || missing+=("APPLE_TEAM_ID")
[[ -n "$password" ]] || missing+=("APPLE_APP_PASSWORD")

if ((${#missing[@]})); then
  echo "Notarization skipped: missing ${missing[*]}."
  exit 0
fi

if [[ -z "$target" || ! -e "$target" ]]; then
  echo "Notarization target is missing: ${target:-<none>}" >&2
  exit 1
fi

if ! command -v xcrun >/dev/null 2>&1; then
  echo "xcrun was not found. Notarization needs macOS." >&2
  exit 1
fi

echo "Submitting $(basename "$target") for notarization with team $team_id."
xcrun notarytool submit "$target" \
  --apple-id "$apple_id" \
  --team-id "$team_id" \
  --password "$password" \
  --wait

if [[ "$target" == *.app ]]; then
  xcrun stapler staple "$target"
elif [[ "$target" == *.dmg ]]; then
  xcrun stapler staple "$target"
fi
