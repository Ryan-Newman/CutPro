#!/usr/bin/env bash
# Notarize a zip or DMG when Apple credentials are present. Missing credentials skip cleanly.
# Usage: notarize.sh <zip-or-dmg> [path-to-staple]
set -euo pipefail

target="${1:-}"
staple_path="${2:-$target}"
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

if [[ "$target" == *.app ]]; then
  echo "notarytool cannot submit a bare .app. Submit a zip or DMG." >&2
  exit 1
fi

if ! command -v xcrun >/dev/null 2>&1; then
  echo "xcrun was not found. Notarization needs macOS." >&2
  exit 1
fi

echo "Submitting $(basename "$target") for notarization with team $team_id."
result="$(xcrun notarytool submit "$target" \
  --apple-id "$apple_id" \
  --team-id "$team_id" \
  --password "$password" \
  --wait \
  --output-format json)"
echo "$result"

id="$(python3 -c 'import json,sys; print(json.load(sys.stdin).get("id",""))' <<<"$result")"
status="$(python3 -c 'import json,sys; print(json.load(sys.stdin).get("status",""))' <<<"$result")"
echo "Notarization submission ID: ${id:-unknown}"
echo "Notarization status: ${status:-unknown}"

if [[ "$status" != "Accepted" ]]; then
  if [[ -n "$id" ]]; then
    xcrun notarytool log "$id" --apple-id "$apple_id" --team-id "$team_id" --password "$password" || true
  fi
  echo "Notarization did not succeed for $(basename "$target")." >&2
  exit 1
fi

xcrun stapler staple "$staple_path"
xcrun stapler validate "$staple_path"
echo "Stapled $staple_path"
