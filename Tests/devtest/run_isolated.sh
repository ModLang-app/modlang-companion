#!/usr/bin/env bash
# 격리 실행기 — 게임 설치본은 읽기 전용, Mods 폴더·세이브 데이터 폴더는 이번 실행 전용 임시 폴더.
# 실제 게임의 Mods/·세이브·설정은 건드리지 않는다(컨테이너 안에서 game/Mods 를 임시 폴더로 덮는다).
#
# 사용: run_isolated.sh <run_dir> <net: none|bridge> <timeout_s> [game args...]
#   <run_dir>/Mods/   : 이 실행에서 보일 모드 폴더(실제 복사본)
#   <run_dir>/save/   : -savedatafolder (Config/ModsConfig.xml 은 호출자가 미리 만든다)
#   로그는 <run_dir>/save/log.txt
set -euo pipefail
RUN=$(readlink -f "$1"); NET="$2"; TMO="$3"; shift 3
G=$(readlink -f "${MODLANG_GAME:-$HOME/volume/modlang/rimworld-server/game}")
IMG=${MODLANG_IMAGE:-modlang-rimworld-xvfb:3}
[ -d "$RUN/Mods" ] && [ -d "$RUN/save" ] || { echo "need $RUN/Mods and $RUN/save" >&2; exit 2; }
name="modlang-selftest-$$-$RANDOM"
set +e
timeout --kill-after=10 "$TMO" docker run --rm --init --name "$name" \
  --network "$NET" --read-only --tmpfs /tmp:rw,size=2g \
  --cap-drop ALL --security-opt no-new-privileges --pids-limit 1024 --memory 6g \
  --user "$(id -u):$(id -g)" -e HOME=/tmp \
  -v "$G:$G:ro" -v "$RUN/Mods:$G/Mods" -v "$RUN/save:$RUN/save" \
  -w "$G" "$IMG" ./RimWorldLinux -batchmode -nographics -logfile "$RUN/save/log.txt" -savedatafolder="$RUN/save" "$@" \
  >/dev/null 2>&1
rc=$?
set -e
docker kill "$name" >/dev/null 2>&1 || true
echo "rc=$rc"
