#!/usr/bin/env bash
# Build the Android development app into build/opencity-dev.apk, signed with this computer's debug key.
# Needs the Android SDK with build-tools 36.1.0 and a JDK 17. The rest of build/ stays as it is.
set -euo pipefail
cd "$(dirname "$0")/.."
. scripts/env.sh
sdk="${ANDROID_HOME:-$HOME/Library/Android/sdk}"
jdk="${JAVA_HOME:-$(/usr/libexec/java_home -v 17)}"
key="$HOME/.android/debug.keystore"
tools="$sdk/build-tools/36.1.0"
# the only key an installed dev app accepts updates from
want=5d8d88556c9b3b5f56847637aea4a4395161e46cb1a05a6047795b8a5b3bbdd1
apk="$PWD/build/opencity-dev.apk"
for need in "$key" "$tools/apksigner" "$jdk/bin/java"; do
  [ -e "$need" ] || { echo "missing: $need" >&2; exit 1; }
done

# a home of its own, so the player's Godot settings are neither read nor changed
home="$PWD/build/godot-home"
godot="$home/Library/Application Support/Godot"
mkdir -p "$godot"
ln -sfn "$HOME/Library/Application Support/Godot/export_templates" "$godot/export_templates"
cat > "$godot/editor_settings-4.8.tres" <<EOF
[gd_resource type="EditorSettings" format=3]

[resource]
export/android/debug_keystore = "$key"
export/android/java_sdk_path = "$jdk"
export/android/android_sdk_path = "$sdk"
EOF
export NUGET_PACKAGES="${NUGET_PACKAGES:-$HOME/.nuget/packages}" JAVA_HOME="$jdk"

rm -f "$apk"
HOME="$home" "$GODOT" --headless --path game --import >/dev/null 2>&1 || true
HOME="$home" "$GODOT" --headless --path game --export-debug "Android" "$apk"
[ -f "$apk" ] || { echo "nothing was exported" >&2; exit 1; }
got="$("$tools/apksigner" verify --print-certs "$apk" | sed -n 's/^Signer #1 certificate SHA-256 digest: //p')"
if [ "$got" != "$want" ]; then
  rm -f "$apk"
  echo "signed with another key ($got); the file was removed" >&2
  exit 1
fi
echo "signed by $got"
ls -lh "$apk"
