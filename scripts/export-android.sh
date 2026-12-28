#!/usr/bin/env bash
# Build the Android development app into build/opencity-dev.apk, signed with this computer's debug key.
# With "release": the released app into build/opencity-android.apk, signed with the key that Godot's own
# GODOT_ANDROID_KEYSTORE_RELEASE_PATH, _USER and _PASSWORD name; scripts/set-version.py comes first.
# Needs the Android SDK with build-tools 36.1.0 and a JDK 17. The rest of build/ stays as it is.
set -euo pipefail
cd "$(dirname "$0")/.."
. scripts/env.sh
sdk="${ANDROID_HOME:-$HOME/Library/Android/sdk}"
jdk="${JAVA_HOME:-$(/usr/libexec/java_home -v 17)}"
if [ "$(uname -s)" = Darwin ]; then
  data="Library/Application Support/Godot" settings="$data"
else
  data=.local/share/godot settings=.config/godot
fi
key="$HOME/.android/debug.keystore"
tools="$sdk/build-tools/36.1.0"
# the only key an installed dev app accepts updates from
want=5d8d88556c9b3b5f56847637aea4a4395161e46cb1a05a6047795b8a5b3bbdd1
apk="$PWD/build/opencity-dev.apk"
mode=debug
if [ "${1:-}" = release ]; then
  mode=release
  # the only key an installed released app accepts updates from
  want=8899ec626bd06562d39cd392f5f06df6d4e536f71e0f00e7387e3be26b7f39c2
  apk="$PWD/build/opencity-android.apk"
  key="${GODOT_ANDROID_KEYSTORE_RELEASE_PATH:?}"
fi
for need in "$key" "$tools/apksigner" "$jdk/bin/java"; do
  [ -e "$need" ] || { echo "missing: $need" >&2; exit 1; }
done

# a home of its own, so the player's Godot settings are neither read nor changed
home="$PWD/build/godot-home"
mkdir -p "$home/$data" "$home/$settings"
ln -sfn "$HOME/$data/export_templates" "$home/$data/export_templates"
cat > "$home/$settings/editor_settings-4.8.tres" <<EOF
[gd_resource type="EditorSettings" format=3]

[resource]
export/android/debug_keystore = "$HOME/.android/debug.keystore"
export/android/java_sdk_path = "$jdk"
export/android/android_sdk_path = "$sdk"
EOF
unset XDG_DATA_HOME XDG_CONFIG_HOME
export NUGET_PACKAGES="${NUGET_PACKAGES:-$HOME/.nuget/packages}" JAVA_HOME="$jdk"

rm -f "$apk"
HOME="$home" "$GODOT" --headless --path game --import >/dev/null 2>&1 || true
HOME="$home" "$GODOT" --headless --path game "--export-$mode" "Android" "$apk"
[ -f "$apk" ] || { echo "nothing was exported" >&2; exit 1; }
scripts/check-export.sh "$apk" || { rm -f "$apk"; exit 1; }
got="$("$tools/apksigner" verify --print-certs "$apk" | sed -n 's/^Signer #1 certificate SHA-256 digest: //p')"
if [ "$got" != "$want" ]; then
  rm -f "$apk"
  echo "signed with another key ($got); the file was removed" >&2
  exit 1
fi
echo "signed by $got"
ls -lh "$apk"
