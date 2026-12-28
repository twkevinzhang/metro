#!/usr/bin/env bash
# Put Godot and its export templates where scripts/env.sh and Godot look for them, on a Mac or Linux that has neither.
set -euo pipefail
version=4.8
from="https://github.com/godotengine/godot/releases/download/$version-stable/Godot_v$version-stable_mono"
if [ "$(uname -s)" = Darwin ]; then
  app="$HOME/Applications/Godot_mono.app" data="$HOME/Library/Application Support/Godot" file=macos.arm64
  app_sum=bc0f45b37ae5ba971d2d679f6094801ed7dce044e8fe83d09079fc2d4ab5b0263a22b642e5a55c57ba5922b18028d0e52f60c13b9355bbcd8de11cf65961ef11
else
  app="$HOME/Applications/Godot_mono" data="$HOME/.local/share/godot" file=linux_x86_64
  app_sum=1f1c74707951bb597000bdeaabf5b2ce3df30db558abb5c6a8acd626893bd2cce17b53bca544e1f5ef7431e24670195220e77c236cf4c6eb84e07b0dd337ca6c
fi
templates="$data/export_templates/$version.stable.mono"
templates_sum=50110c0834c8a5bd183aba85842d6836798084f22f25874d8289f2a4605e2192b732aba35d9298deb46314765f36f8461526fa655f0660fc58495535b130992c
part="$(mktemp -d)"
trap 'rm -rf "$part"' EXIT

# fetch <address> <sha-512> <file>
fetch() { curl -fsSL --retry 3 -o "$3" "$1" && echo "$2  $3" | shasum -a 512 -c --quiet -; }

if [ ! -d "$app" ]; then
  fetch "${from}_$file.zip" "$app_sum" "$part/godot.zip"
  mkdir -p "$(dirname "$app")"
  unzip -q "$part/godot.zip" -d "$part/godot"
  if [ "$file" = linux_x86_64 ]; then
    # the program and the GodotSharp beside it
    mv "$part"/godot/*/Godot_v*.x86_64 "$part/godot/program"
    mv "$part"/godot/Godot_v*/ "$app"
    mv "$part/godot/program" "$app/godot"
  else
    mv "$part/godot/Godot_mono.app" "$app"
  fi
fi
if [ ! -d "$templates" ]; then
  fetch "${from}_export_templates.tpz" "$templates_sum" "$part/templates.zip"
  mkdir -p "$(dirname "$templates")"
  # only what this project exports to
  unzip -q "$part/templates.zip" templates/version.txt templates/icudt_godot.dat templates/macos.zip 'templates/windows_*_x86_64*.exe' 'templates/android_*.apk' -d "$part"
  mv "$part/templates" "$templates"
fi
