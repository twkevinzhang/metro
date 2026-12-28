# Source this: . scripts/env.sh
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$HOME/.dotnet/tools:$PATH"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
if [ "$(uname -s)" = Darwin ]; then
  export GODOT="$HOME/Applications/Godot_mono.app/Contents/MacOS/Godot"
else
  export GODOT="$HOME/Applications/Godot_mono/godot"
fi
