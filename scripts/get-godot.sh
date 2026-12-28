#!/usr/bin/env bash
# Put Godot and its export templates where scripts/env.sh and Godot look for them, on a Mac that has neither.
set -euo pipefail
version=4.8
app="$HOME/Applications/Godot_mono.app"
templates="$HOME/Library/Application Support/Godot/export_templates/$version.stable.mono"
from="https://github.com/godotengine/godot/releases/download/$version-stable/Godot_v$version-stable_mono"
app_sum=bc0f45b37ae5ba971d2d679f6094801ed7dce044e8fe83d09079fc2d4ab5b0263a22b642e5a55c57ba5922b18028d0e52f60c13b9355bbcd8de11cf65961ef11
templates_sum=50110c0834c8a5bd183aba85842d6836798084f22f25874d8289f2a4605e2192b732aba35d9298deb46314765f36f8461526fa655f0660fc58495535b130992c
part="$(mktemp -d)"
trap 'rm -rf "$part"' EXIT

# fetch <address> <sha-512> <file>
fetch() { curl -fsSL --retry 3 -o "$3" "$1" && echo "$2  $3" | shasum -a 512 -c --quiet -; }

if [ ! -d "$app" ]; then
  fetch "${from}_macos.arm64.zip" "$app_sum" "$part/godot.zip"
  mkdir -p "$(dirname "$app")"
  ditto -x -k "$part/godot.zip" "$part/godot"
  mv "$part/godot/Godot_mono.app" "$app"
fi
if [ ! -d "$templates" ]; then
  fetch "${from}_export_templates.tpz" "$templates_sum" "$part/templates.zip"
  mkdir -p "$(dirname "$templates")"
  # only what this project exports to
  unzip -q "$part/templates.zip" templates/version.txt templates/icudt_godot.dat templates/macos.zip 'templates/windows_*_x86_64*.exe' 'templates/android_*.apk' -d "$part"
  mv "$part/templates" "$templates"
fi
