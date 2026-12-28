#!/usr/bin/env bash
# Build the Godot that scripts/export-web.sh exports with, into WEB_TOOLS/engine. get-web-tools.sh downloads one built by this and runs this only if it cannot.
# Godot has no web export for C#. godotengine/godot#118976 links the engine into the game's own .NET build instead,
# so the C# is compiled to WebAssembly ahead of time. It was closed unmerged, hence one fixed commit, used as it is.
# Runs on a Mac or Linux. Needs git, uv, a C++ compiler (on a Mac, Apple's command line tools) and, in WEB_TOOLS, dotnet/, which get-web-tools.sh puts there.
set -euo pipefail
commit=f680cb44eb18c9b354678a487e43e07efb56d9be
tools="${WEB_TOOLS:-$HOME/.cache/opencity-web}"
jobs="${WEB_JOBS:-4}"
engine="$tools/engine" work="$tools/engine-build" packs="$tools/dotnet/packs"
sdk="$(ls -d "$packs"/Microsoft.NET.Runtime.Emscripten.3.1.56.Sdk.*/9.* 2>/dev/null | tail -1 || true)"
[ -d "$sdk" ] || { echo "missing: $packs/Microsoft.NET.Runtime.Emscripten.3.1.56.Sdk.* (dotnet workload install wasm-tools-net9)" >&2; exit 1; }
for need in git uv clang; do command -v "$need" > /dev/null || { echo "missing: $need" >&2; exit 1; }; done
# the packs of one version, whatever the kind of computer
pack() { ls -d "$packs"/Microsoft.NET.Runtime.Emscripten.3.1.56."$1".*/"${sdk##*/}"/tools; }
mkdir -p "$work"
log="$work/build.log"
trap 'rc=$?; [ $rc = 0 ] || { grep -E "error:|Error [0-9]|undefined reference" "$log" | sed "s/.*undefined reference/undefined reference/" | cut -c1-300 | sort -u | head -40; echo "engine build failed, see $log"; } >&2' EXIT
: > "$log"

src="$work/godot"
if [ "$(git -C "$src" rev-parse HEAD 2>/dev/null || true)" != "$commit" ]; then
  echo "engine: fetching the source"
  mkdir -p "$src"
  git -C "$src" init -q
  git -C "$src" fetch -q --depth 1 https://github.com/NoctemCat/godot "$commit"
  git -C "$src" checkout -q --force FETCH_HEAD
fi
[ -x "$work/venv/bin/scons" ] || { uv venv -q --python 3.12 "$work/venv"; VIRTUAL_ENV="$work/venv" uv pip install -q scons==4.11.1; }

# .NET's own Emscripten, or the two halves do not link; its cache comes read-only, so a copy is used
if [ ! -d "$work/cache" ]; then
  cp -R "$(pack Cache)/emscripten/cache" "$work/cache.new"
  chmod -R u+w "$work/cache.new"
  mv "$work/cache.new" "$work/cache"
fi
cat > "$work/emscripten.config" <<CFG
LLVM_ROOT='$(pack Sdk)/bin'
BINARYEN_ROOT='$(pack Sdk)'
NODE_JS='$(pack Node)/bin/node'
CACHE='$work/cache'
FROZEN_CACHE=False
CFG

cd "$src"
common=(module_mono_enabled=yes scu_build=yes "-j$jobs")
echo "engine: compiling for the browser (a quarter of an hour or more, once)"
EM_CONFIG="$work/emscripten.config" EM_CACHE="$work/cache" EMSDK_PYTHON="$work/venv/bin/python" \
  PATH="$(pack Sdk)/emscripten:$(pack Sdk)/bin:$(pack Node)/bin:$work/venv/bin:$PATH" \
  nice scons platform=web target=template_release library_type=static_library lto=none disable_crash_handler=yes threads=no "${common[@]}" >> "$log" 2>&1
echo "engine: compiling the editor that exports (about as long, once)"
# it never draws anything, so it goes without the parts that need more to build
if [ "$(uname -s)" = Darwin ]; then without=(metal=no angle=no); else without=(wayland=no module_raycast_enabled=no); fi
PATH="$work/venv/bin:$PATH" nice scons target=editor vulkan=no accesskit=no "${without[@]}" "${common[@]}" >> "$log" 2>&1

echo "engine: its C# side"
export HOME="$work/home" DOTNET_CLI_HOME="$work/home" DOTNET_ROOT="$tools/dotnet" PATH="$tools/dotnet:$PATH" NUGET_PACKAGES="$tools/nuget" DOTNET_CLI_TELEMETRY_OPTOUT=1
rm -rf "$engine.new"
mkdir -p "$HOME" "$engine.new/feed"
editor="$(ls bin/godot.*.editor.*.mono)"
"$editor" --headless --generate-mono-glue modules/mono/glue >> "$log" 2>&1
"$work/venv/bin/python" modules/mono/build_scripts/build_assemblies.py --godot-output-dir ./bin --push-nupkgs-local "$engine.new/feed" >> "$log" 2>&1
cp "$editor" "$engine.new/godot"
cp -R bin/GodotSharp "$engine.new/"
cp bin/godot.web.template_release.wasm32.nothreads.mono.zip "$engine.new/web.zip"
cp LICENSE.txt COPYRIGHT.txt "$engine.new/"
# whole or not at all: export-web.sh takes the folder as a finished engine
rm -rf "$engine"
mv "$engine.new" "$engine"
echo "engine: ready in $engine ($work, only needed to build it again, may be deleted)"
