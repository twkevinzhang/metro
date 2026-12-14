#!/usr/bin/env bash
# Build release executables for macOS (arm64) and Windows 10 (x86_64) into build/.
set -euo pipefail
cd "$(dirname "$0")/.."
. scripts/env.sh
rm -rf build
mkdir -p build/macos build/windows
"$GODOT" --headless --path game --import >/dev/null 2>&1 || true
"$GODOT" --headless --path game --export-release "macOS" ../build/macos/opencity.app
"$GODOT" --headless --path game --export-release "Windows" ../build/windows/opencity.exe
(cd build/windows && zip -qr ../opencity-windows.zip .)
(cd build/macos && ditto -c -k --keepParent opencity.app ../opencity-macos.zip)
ls -lh build/*.zip
