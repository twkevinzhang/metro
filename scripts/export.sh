#!/usr/bin/env bash
# Build release executables for macOS (arm64) and Windows 10 (x86_64) into build/.
set -euo pipefail
cd "$(dirname "$0")/.."
. scripts/env.sh
if pgrep -f "$PWD/build/" >/dev/null; then
  echo "a game is running from build/; quit it first (exporting replaces its files)" >&2
  exit 1
fi
rm -rf build
mkdir -p build/macos build/windows
"$GODOT" --headless --path game --import >/dev/null 2>&1 || true
if [ "$(uname -s)" = Darwin ]; then
  "$GODOT" --headless --path game --export-release "macOS" ../build/macos/opencity.app
else
  # elsewhere Godot only writes a Mac app as a zip
  "$GODOT" --headless --path game --export-release "macOS" ../build/opencity-macos.zip
fi
"$GODOT" --headless --path game --export-release "Windows" ../build/windows/opencity.exe
(cd build/windows && zip -qr ../opencity-windows.zip .)
if [ "$(uname -s)" = Darwin ]; then
  (cd build/macos && ditto -c -k --keepParent opencity.app ../opencity-macos.zip)
  # the app people double-click lives at build/opencity.app
  ditto -x -k build/opencity-macos.zip build/
fi
scripts/check-export.sh build/*.zip
ls -lh build/*.zip
