#!/usr/bin/env bash
# Build the browser version into build/web. See it with: python3 scripts/serve-web.py
# Godot has no web export for C#, so a copy of the project is turned into one for the engine of scripts/build-web-engine.sh,
# which compiles the C# to WebAssembly. What is needed is fetched the first time and kept; the project itself is not touched.
set -euo pipefail
cd "$(dirname "$0")/.."
tools="${WEB_TOOLS:-$HOME/.cache/opencity-web}"
WEB_TOOLS="$tools" scripts/get-web-tools.sh
engine="$tools/engine" font="$tools/font.ttf"
work="$PWD/build/web-src" out="$PWD/build/web" home="$PWD/build/web-home"
mkdir -p "$work" "$home"
# what was imported and compiled last time stays, which makes the next export quick
rsync -a --delete --exclude .godot --exclude bin --exclude obj --exclude '*.uid' game sim modules "$work/"

cd "$work"
# a browser lends no Chinese font: take along the characters the game writes
cat $(find game/Scripts sim modules -name '*.cs' -not -path '*/obj/*') | LC_ALL=C tr -d '\000-\037' > "$home/text.txt"
hb-subset "$font" --text-file="$home/text.txt" --unicodes+=20-7e,3000-303f,ff00-ffef --variations=wght=400 --name-IDs='*' --output-file=game/assets/web-font.ttf

find sim modules game -name '*.csproj' -not -path '*/obj/*' -print0 | xargs -0 perl -0pi -e '
  s/net10\.0/net9.0/g; s/Godot\.NET\.Sdk\/4\.8\.0/Godot.NET.Sdk\/4.7.0-beta/;
  s/(<TargetFramework>[^\n]*\n)/$1    <LangVersion>latest<\/LangVersion>\n/ unless /LangVersion/'
perl -pi -e 's/"4\.8", "C#"/"4.7", "C#"/' game/project.godot
# the editor sets the framework in the project file back, so what the web needs is imported last
roots="$(ls modules | sed 's/.*/    <TrimmerRootAssembly Include="&" \/>/')"
cat > game/web.props <<XML
<Project>
  <PropertyGroup>
    <TargetFramework>net9.0</TargetFramework>
    <EnableDynamicLoading>false</EnableDynamicLoading>
    <RunAOTCompilation>true</RunAOTCompilation>
    <JsonSerializerIsReflectionEnabledByDefault>true</JsonSerializerIsReflectionEnabledByDefault>
  </PropertyGroup>
  <ItemGroup>
    <TrimmerRootAssembly Include="OpenCity.Sim" />
$roots
  </ItemGroup>
</Project>
XML
perl -pi -e 's/<\/Project>/  <Import Project="web.props" Condition=" \x27\$(GodotTargetPlatform)\x27 == \x27web\x27 " \/>\n<\/Project>/' game/OpenCity.Game.csproj
cat > nuget.config <<XML
<configuration>
  <packageSources><clear /><add key="feed" value="$engine/feed" /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources>
  <packageSourceMapping>
    <packageSource key="feed"><package pattern="Godot*" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
XML
cat > game/export_presets.cfg <<CFG
[preset.0]

name="Web"
platform="Web"
runnable=true
export_filter="all_resources"
include_filter=""
exclude_filter=""
export_path=""
script_export_mode=2

[preset.0.options]

custom_template/release="$engine/web.zip"
variant/extensions_support=false
variant/thread_support=false
vram_texture_compression/for_desktop=true
vram_texture_compression/for_mobile=true
html/canvas_resize_policy=2
html/focus_canvas_on_start=true
dotnet/include_scripts_content=false
dotnet/include_debug_symbols=false
dotnet/embed_build_outputs=false
CFG

# a home of its own, so the player's Godot settings are neither read nor changed
export HOME="$home" DOTNET_CLI_HOME="$home" DOTNET_ROOT="$tools/dotnet" PATH="$tools/dotnet:$PATH" NUGET_PACKAGES="$tools/nuget" DOTNET_CLI_TELEMETRY_OPTOUT=1
# Godot asks a login shell for PATH, and on a Mac that puts a .NET in /usr/local/bin before this one
for profile in .zprofile .bash_profile; do echo "export PATH='$tools/dotnet':\"\$PATH\"" > "$home/$profile"; done
rm -rf "$out"
mkdir -p "$out"
"$engine/godot" --headless --path game --import > "$home/import.log" 2>&1 || true
"$engine/godot" --headless --path game --export-release Web "$out/index.html" > "$home/export.log" 2>&1 || true
if [ ! -f "$out/index.wasm" ] || [ ! -f "$out/index.pck" ] || grep -q 'Failed to build\|Failed to export' "$home/export.log"; then
  grep -E 'ERROR|error' "$home/export.log" | sort -u | head -20 >&2
  find "$home/Library/Application Support/Godot/mono" -name msbuild_issues.csv -exec grep -h '^error' {} + 2>/dev/null | cut -c1-300 | sort -u | head -20 >&2
  exit 1
fi
ls -lh "$out"
