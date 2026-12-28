#!/usr/bin/env bash
# check-export.sh <file>...: fail unless each exported zip or apk holds the game's own code.
# When the C# does not compile, Godot still writes the file and calls the export a success.
set -euo pipefail
for file in "$@"; do
  list="$(unzip -l "$file")"
  if ! grep -q 'OpenCity\.Sim\.dll' <<< "$list"; then
    echo "$file has no game in it" >&2
    find "$(dirname "$0")/../build" "$HOME/.local/share/godot/mono" "$HOME/Library/Application Support/Godot/mono" \
      -name msbuild_issues.csv -exec grep -h '^error' {} + 2>/dev/null | cut -c1-400 | sort -u | head -20 >&2
    exit 1
  fi
done
