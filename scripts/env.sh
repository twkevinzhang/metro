# Source this: . scripts/env.sh
# the .NET already chosen, or else the one asdf installed, or else ~/.dotnet
if [ -z "${DOTNET_ROOT:-}" ]; then
  DOTNET_ROOT="${ASDF_DATA_DIR:-$HOME/.asdf}/installs/dotnet/10.0.405"
  [ -x "$DOTNET_ROOT/dotnet" ] || DOTNET_ROOT="$HOME/.dotnet"
fi
export DOTNET_ROOT
export PATH="$DOTNET_ROOT:$HOME/.dotnet/tools:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
if [ "$(uname -s)" = Darwin ]; then
  export GODOT="$HOME/Applications/Godot_mono.app/Contents/MacOS/Godot"
else
  export GODOT="$HOME/Applications/Godot_mono/godot"
fi
