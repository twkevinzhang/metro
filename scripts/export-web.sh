#!/usr/bin/env bash
# Build the browser version into build/web. See it with: python3 scripts/serve-web.py
# Godot 4.8 has no web export for C#; the community build of 4.7.2 (ComplexRobot/godot-dotnet-web-export) has, with .NET 9.
# So a copy of the project is turned into a 4.7.2 one and exported; the project itself is not touched.
# Needs hb-subset, Noto Sans TC and, in WEB_TOOLS: godot/ (the editor), dotnet/ (an SDK with the wasm-tools workload for .NET 9),
# feed/ (the packages that come with the editor) and templates/4.7.2.stable.mono/.
set -euo pipefail
cd "$(dirname "$0")/.."
tools="${WEB_TOOLS:-$HOME/.cache/opencity-web}"
font="${WEB_FONT:-$HOME/Library/Fonts/NotoSansTC-VariableFont_wght.ttf}"
godot="$(ls -d "$tools"/godot/*.app/Contents/MacOS/Godot)"
for need in "$godot" "$tools/dotnet/dotnet" "$tools/feed" "$tools/templates/4.7.2.stable.mono" "$font"; do
  [ -e "$need" ] || { echo "missing: $need" >&2; exit 1; }
done
work="$PWD/build/web-src" out="$PWD/build/web" home="$PWD/build/web-home"
mkdir -p "$work" "$out" "$home/Library/Application Support/Godot"
# what was imported and compiled last time stays, which makes the next export quick
rsync -a --delete --exclude .godot --exclude bin --exclude obj --exclude '*.uid' game sim modules "$work/"
ln -sfn "$tools/templates" "$home/Library/Application Support/Godot/export_templates"

cd "$work"
# a browser lends no Chinese font: take along the characters the game writes
cat $(find game/Scripts sim modules -name '*.cs' -not -path '*/obj/*') | LC_ALL=C tr -d '\000-\037' > "$home/text.txt"
hb-subset "$font" --text-file="$home/text.txt" --unicodes+=20-7e,3000-303f,ff00-ffef --variations=wght=400 --name-IDs='*' --output-file=game/assets/web-font.ttf

find sim modules game -name '*.csproj' -not -path '*/obj/*' -print0 | xargs -0 perl -0pi -e '
  s/net10\.0/net9.0/g; s/Godot\.NET\.Sdk\/4\.8\.0/Godot.NET.Sdk\/4.7.2/;
  s/(<TargetFramework>[^\n]*\n)/$1    <LangVersion>latest<\/LangVersion>\n/ unless /LangVersion/'
perl -pi -e 's/"4\.8", "C#"/"4.7", "C#"/' game/project.godot
echo '{}' > game/Program.cs
# the editor sets the framework in the project file back, so what the web needs is imported last
roots="$(ls modules | sed 's/.*/    <TrimmerRootAssembly Include="&" \/>/')"
cat > game/web.props <<XML
<Project>
  <PropertyGroup>
    <TargetFramework>net9.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <JsonSerializerIsReflectionEnabledByDefault>true</JsonSerializerIsReflectionEnabledByDefault>
  </PropertyGroup>
  <ItemGroup>
    <TrimmerRootAssembly Include="System.Private.CoreLib" />
    <TrimmerRootAssembly Include="System.Runtime" />
    <TrimmerRootAssembly Include="OpenCity.Sim" />
    <TrimmerRootAssembly Include="OpenCity.Game" />
$roots
  </ItemGroup>
</Project>
XML
perl -pi -e 's/<\/Project>/  <Import Project="web.props" Condition=" \x27\$(GodotTargetPlatform)\x27 == \x27web\x27 " \/>\n<\/Project>/' game/OpenCity.Game.csproj
cat > nuget.config <<XML
<configuration>
  <packageSources><clear /><add key="feed" value="$tools/feed" /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources>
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

variant/extensions_support=false
variant/thread_support=true
vram_texture_compression/for_desktop=true
vram_texture_compression/for_mobile=true
html/canvas_resize_policy=2
html/focus_canvas_on_start=true
dotnet/include_scripts_content=false
dotnet/include_debug_symbols=false
dotnet/embed_build_outputs=true
CFG

# a home of its own, so the player's Godot settings are neither read nor changed
export HOME="$home" DOTNET_CLI_HOME="$home" DOTNET_ROOT="$tools/dotnet" PATH="$tools/dotnet:$PATH" NUGET_PACKAGES="$tools/nuget" DOTNET_CLI_TELEMETRY_OPTOUT=1
rm -f "$out/index.pck"
"$godot" --headless --path game --import > "$home/import.log" 2>&1 || true
"$godot" --headless --path game --export-release Web "$out/index.html" > "$home/export.log" 2>&1 || true
if [ ! -f "$out/index.pck" ] || grep -q 'Failed to build\|Failed to export' "$home/export.log"; then
  grep -E 'ERROR|error' "$home/export.log" | sort -u | head -20 >&2
  find "$home/Library/Application Support/Godot/mono" -name msbuild_issues.csv -exec grep -h '^error' {} + 2>/dev/null | cut -c1-300 | sort -u | head -20 >&2
  exit 1
fi
ls -lh "$out"
