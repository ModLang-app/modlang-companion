#!/usr/bin/env bash
# 동반 모드 자가 시험 + 사고 재현을 격리 환경(컨테이너, 임시 Mods·세이브 폴더)에서 돌린다.
# 실제 게임의 Mods/·세이브·설정은 건드리지 않는다. 결과: <out>/selftest/save/modlang-selftest.json, <out>/incident/save/modlang-incident-*.json
# 사용: Tests/devtest/selftest.sh [all|selftest|incident] [out_dir]
#   selftest 는 modlang.app 읽기 전용 API(check·sort·pack.json·compatpatches)를 쓰므로 컨테이너에 네트워크를 준다. incident 는 네트워크 없음.
set -euo pipefail
H=$(cd "$(dirname "$0")" && pwd); C=$(cd "$H/../.." && pwd)
WHAT=${1:-all}
OUT=${2:-$(mktemp -d /tmp/claude-1000/modlang-selftest.XXXX)}; mkdir -p "$OUT"; OUT=$(readlink -f "$OUT")
echo "out=$OUT"

"$H/build_synth.sh" "$OUT/synth" >/dev/null

cfg() { # <file> <ids...>
  local f=$1; shift; local li=""; for i in "$@"; do li="$li<li>$i</li>"; done
  printf '<?xml version="1.0" encoding="utf-8"?>\n<ModsConfigData><version>%s</version><activeMods>%s</activeMods><knownExpansions><li>ludeon.rimworld.royalty</li><li>ludeon.rimworld.ideology</li><li>ludeon.rimworld.biotech</li><li>ludeon.rimworld.anomaly</li><li>ludeon.rimworld.odyssey</li></knownExpansions></ModsConfigData>\n' \
    "$(cat "$HOME/volume/modlang/rimworld-server/game/Version.txt" | tr -d '\r\n')" "$li" > "$f"
}

# 게임이 시작 직후(모드 로딩 전) Mono GC 에서 SIGSEGV 로 죽는 일이 드물게 있다 — 그 경우만 같은 조건으로 다시 돌린다.
run() { # <run_dir> <net> <args...>
  local R=$1 N=$2; shift 2
  cp "$R/save/Config/ModsConfig.xml" "$R/ModsConfig.pre-run.xml"
  # 앞 실행이 남긴 Prefs.xml 이 있으면 이 배치 모드 게임은 Prefs.Init(XmlInheritance 정적 생성자)에서 Mono GC SIGSEGV 로
  # 매번 죽는다(2026-11-07 실측 3/3, 없으면 0/1). 모드와 무관한 단계라 치워 두고 기본값(resetModsConfigOnCrash=True)으로 돈다.
  [ -f "$R/save/Config/Prefs.xml" ] && mv "$R/save/Config/Prefs.xml" "$R/Prefs.prev.xml"
  for try in 1 2 3; do
    "$H/run_isolated.sh" "$R" "$N" 300 "$@" >/dev/null
    if grep -q "Caught fatal signal" "$R/save/log.txt" && ! grep -q "\[modLang\]" "$R/save/log.txt"; then
      echo "   (try $try: game crashed before loading mods — retrying)"; cp "$R/save/log.txt" "$R/crash-$try.txt"
      cp "$R/ModsConfig.pre-run.xml" "$R/save/Config/ModsConfig.xml"; continue
    fi
    return 0
  done
}

prep() { # <run_dir>
  local R=$1; rm -rf "$R"; mkdir -p "$R/Mods/ModlangCompanion" "$R/save/Config"
  cp -r "$C/About" "$C/1.6" "$C/Languages" "$R/Mods/ModlangCompanion/"
  find "$R/Mods/ModlangCompanion" -name '*.pdb' -delete
  cp -r "$OUT/synth/SynthBase" "$OUT/synth/SynthAddon" "$R/Mods/"
}

table() { # <json>
  python3 -I - "$1" <<'P'
import json,sys
d=json.load(open(sys.argv[1],encoding='utf-8-sig'))
print(f"## {d['stage']}  pass={d['pass']}")
for s in d['steps']:
    print(f"{'PASS' if s['pass'] else 'FAIL'}  {s['name']:<36} {s['ms']:>6}ms  {s['detail']}")
P
}

rc=0
if [ "$WHAT" = all ] || [ "$WHAT" = selftest ]; then
  R=$OUT/selftest; prep "$R"
  cfg "$R/save/Config/ModsConfig.xml" ludeon.rimworld modlang.companion modlang.synthbase modlang.synthaddon
  run "$R" bridge -modlang-selftest
  if [ -f "$R/save/modlang-selftest.json" ]; then table "$R/save/modlang-selftest.json"; grep -q '"pass": true' "$R/save/modlang-selftest.json" || rc=1
  else echo "FAIL: no selftest result"; grep -n "modLang" "$R/save/log.txt" | tail -20; rc=1; fi
fi

if [ "$WHAT" = all ] || [ "$WHAT" = incident ]; then
  R=$OUT/incident; prep "$R"
  cfg "$R/save/Config/ModsConfig.xml" ludeon.rimworld modlang.companion modlang.synthbase modlang.synthaddon
  for st in stage1 stage2 stage3; do
    cp "$R/save/Config/ModsConfig.xml" "$R/ModsConfig.before-$st.xml"
    run "$R" none "-modlang-incident=$st"
    cp "$R/save/log.txt" "$R/log-$st.txt"
    echo "-- $st: active on disk after run: $(python3 -I -c 'import re,sys;s=open(sys.argv[1],encoding="utf-8-sig").read();a=s[s.find("<activeMods>"):s.find("</activeMods>")];print(",".join(re.findall("<li>([^<]*)</li>",a)))' "$R/save/Config/ModsConfig.xml")"
    grep -m1 "Resetting mods config" "$R/save/log.txt" | cut -c1-140 || true
    grep -m1 "Invalid type SynthAddon" "$R/save/log.txt" | cut -c1-200 || true
    if [ -f "$R/save/modlang-incident-$st.json" ]; then table "$R/save/modlang-incident-$st.json"; grep -q '"pass": true' "$R/save/modlang-incident-$st.json" || rc=1
    else echo "FAIL: no result for $st"; grep -n "modLang" "$R/save/log.txt" | tail -20; rc=1; fi
  done
fi
exit $rc
