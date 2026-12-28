#!/usr/bin/env bash
# Put everything scripts/export-web.sh needs into WEB_TOOLS, once. export-web.sh runs this by itself.
# Only hb-subset is installed for the whole computer, with Homebrew; the .NET here is a copy of its own.
set -euo pipefail
cd "$(dirname "$0")"
tools="${WEB_TOOLS:-$HOME/.cache/opencity-web}"
sdk=10.0.405 workloads=10.0.405.2
font_url="https://raw.githubusercontent.com/google/fonts/b950a7257470b900078f2bf3223823a8602de7e1/ofl/notosanstc/NotoSansTC%5Bwght%5D.ttf"
font_sum=864727d210d54f2537bbe23b3a839436c3992af72de9322af5270897246bd44f
engine_url="https://github.com/twkevinzhang/opencity/releases/download/web-engine-f680cb4/web-engine-macos-arm64.tar.gz"
engine_sum=9dcdf44faaff37f31d103a2768e500da62d58d5675f84aec6f55f7942f9fe220
mkdir -p "$tools"
part="$(mktemp -d "$tools/part.XXXXXX")"
trap 'rm -rf "$part"' EXIT

# fetch <address> <sha-256> <file>
fetch() { curl -fL --retry 3 --progress-bar -o "$3" "$1" && echo "$2  $3" | shasum -a 256 -c --quiet -; }

if ! command -v hb-subset > /dev/null; then
  command -v brew > /dev/null || { echo "missing: hb-subset (Ubuntu: apt install libharfbuzz-bin), or Homebrew (https://brew.sh) to install it with" >&2; exit 1; }
  echo "tools: hb-subset"
  brew install harfbuzz
fi

if [ ! -f "$tools/font.ttf" ]; then
  echo "tools: Noto Sans TC"
  fetch "$font_url" "$font_sum" "$part/font.ttf"
  mv "$part/font.ttf" "$tools/font.ttf"
fi

if [ ! -x "$tools/dotnet/dotnet" ]; then
  echo "tools: .NET $sdk"
  curl -fsSL -o "$part/dotnet-install.sh" https://dot.net/v1/dotnet-install.sh
  bash "$part/dotnet-install.sh" --version "$sdk" --install-dir "$part/dotnet" --no-path
  # the engine is linked with the Emscripten of .NET 9
  DOTNET_ROOT="$part/dotnet" DOTNET_CLI_HOME="$part" DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    "$part/dotnet/dotnet" workload install wasm-tools-net9 --version "$workloads"
  mv "$part/dotnet" "$tools/dotnet"
fi

if [ ! -d "$tools/engine" ]; then
  if [ "$(uname -sm)" = "Darwin arm64" ] && echo "tools: engine" && fetch "$engine_url" "$engine_sum" "$part/engine.tar.gz"; then
    mkdir "$part/engine"
    tar -xzf "$part/engine.tar.gz" -C "$part/engine"
    mv "$part/engine" "$tools/engine"
  else
    echo "tools: no engine to download for this computer, building one"
    WEB_TOOLS="$tools" ./build-web-engine.sh
  fi
fi
