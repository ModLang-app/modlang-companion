#!/usr/bin/env bash
# 합성 시험 모드 빌드 — <out>/SynthBase, <out>/SynthAddon 에 모드 폴더를 만든다.
# 사용: build_synth.sh <out>
set -euo pipefail
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1
H=$(cd "$(dirname "$0")" && pwd); OUT=$(readlink -f "$1"); 
mkdir -p "$OUT"
for m in SynthBase SynthAddon; do rm -rf "$OUT/$m"; cp -r "$H/synth/$m" "$OUT/$m"; mkdir -p "$OUT/$m/1.6/Assemblies"; done
B=$(mktemp -d /tmp/claude-1000/synthbuild.XXXX)
cp -r "$H/synth/src/." "$B/"
dotnet build "$B/SynthBase" -c Release -nologo -v q -p:SynthOut="$OUT/SynthBase/1.6/Assemblies/" >/dev/null
dotnet build "$B/SynthAddon" -c Release -nologo -v q -p:SynthOut="$OUT/SynthAddon/1.6/Assemblies/" \
  -p:SynthBaseDll="$OUT/SynthBase/1.6/Assemblies/SynthBase.dll" >/dev/null
dotnet build "$B/SynthAddonDefOfs" -c Release -nologo -v q -p:SynthOut="$OUT/SynthAddon/1.6/Assemblies/" \
  -p:SynthBaseDll="$OUT/SynthBase/1.6/Assemblies/SynthBase.dll" -p:SynthAddonDll="$OUT/SynthAddon/1.6/Assemblies/SynthAddon.dll" >/dev/null
rm -rf "$B"; find "$OUT" -name '*.pdb' -delete
ls "$OUT"/*/1.6/Assemblies
