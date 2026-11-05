#!/usr/bin/env bash
# 빌드 + 서버 게임(그래픽 없음)에 Harmony·Core·동반 모드·측정용 모드만 넣어 로딩 — 동반 모드 관련 예외 0건이어야 통과.
set -euo pipefail
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1
cd "$(dirname "$0")"
dotnet run --project Tests -nologo -v q 2>&1 | tail -3 | grep -q "^PASS" || { echo "FAIL: Tests"; dotnet run --project Tests -nologo 2>&1 | tail -20; exit 1; }
dotnet build Source -c Release -nologo -v q 2>&1 | tail -3
G=$HOME/volume/modlang/rimworld-server/game
R=$(mktemp -d /tmp/claude-1000/modlang-verify.XXXX)
mkdir -p "$R/Config"
cat > "$R/Config/ModsConfig.xml" <<'X'
<?xml version="1.0" encoding="utf-8"?>
<ModsConfigData><version>1.6.4871 rev598</version><activeMods><li>brrainz.harmony</li><li>ludeon.rimworld</li><li>modlang.companion</li><li>modlang.loadprobe</li></activeMods><knownExpansions><li>ludeon.rimworld.royalty</li><li>ludeon.rimworld.ideology</li><li>ludeon.rimworld.biotech</li><li>ludeon.rimworld.anomaly</li><li>ludeon.rimworld.odyssey</li></knownExpansions></ModsConfigData>
X
(cd "$G" && timeout 300 ./RimWorldLinux -batchmode -nographics -logfile "$R/log.txt" -savedatafolder="$R" >/dev/null 2>&1) || true
grep -q "\[modLang\] ready" "$R/log.txt" || { echo "FAIL: companion did not start"; exit 1; }
grep -q "modlang-probe\] LOAD_COMPLETE" "$R/log.txt" || { echo "FAIL: load did not complete"; exit 1; }
if grep -nE "ModlangCompanion|modLang" "$R/log.txt" | grep -iE "exception|error" ; then echo "FAIL: companion errors"; exit 1; fi
echo "OK: companion loaded without errors"
