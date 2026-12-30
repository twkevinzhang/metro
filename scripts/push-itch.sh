#!/usr/bin/env bash
# Put a release on https://twkevinzhang.itch.io/opencity: push-itch.sh <version> <folder of downloads> <web folder>
# The web folder is the one scripts/split-web.py has not cut up: itch.io unpacks gzip by itself, which breaks the parts.
# Needs BUTLER_API_KEY.
set -euo pipefail
version="$1" files="$2" web="$3"
game=twkevinzhang/opencity
butler_version=15.32.0
butler_sum=2335971394ef6596f95ded0833e85ee28755e13761716ef4c91d6b11f69162f5
: "${BUTLER_API_KEY:?}"
if [ ! -f "$web/index.wasm" ] || [ ! -f "$web/index.pck" ]; then echo "$web is cut up, or no web version" >&2; exit 1; fi

tools="$(mktemp -d)"
trap 'rm -rf "$tools"' EXIT
curl -fsSL --retry 3 -o "$tools/butler.zip" "https://broth.itch.zone/butler/linux-amd64/$butler_version/archive/default"
echo "$butler_sum  $tools/butler.zip" | sha256sum --check --quiet
unzip -q "$tools/butler.zip" -d "$tools"
chmod +x "$tools/butler"

push() { "$tools/butler" push "$1" "$game:$2" --userversion "$version"; }
push "$web" web
push "$files/opencity-windows.zip" windows
push "$files/opencity-macos.zip" mac
push "$files/opencity-android.apk" android
