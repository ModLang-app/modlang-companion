#!/usr/bin/env bash
# /v1 응답 표본 다시 만들기(T-022) — web 골든 시험이 pipeline 의 실제 게시 코드로 만든 스냅샷을 띄워 응답을 여기에 쓴다.
# 사용: companion/Tests/Samples/regen.sh   (MODLANG_WEB_DIR·MODLANG_PIPELINE_DIR 로 다른 위치 지정 가능)
# 끝나면 `git diff Tests/Samples` 로 바뀐 모양을 보고 동반 모드 시험(dotnet run --project Tests)을 돌린다.
set -euo pipefail
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
MODLANG="$(cd "$HERE/../../.." && pwd)"
WEB="${MODLANG_WEB_DIR:-$MODLANG/web}"
export MODLANG_PIPELINE_DIR="${MODLANG_PIPELINE_DIR:-$MODLANG/pipeline}"
export MODLANG_WRITE_COMPANION_SAMPLES="$HERE"
PY="$WEB/.venv/bin/python"; [ -x "$PY" ] || PY="$HOME/volume/modlang/web/.venv/bin/python"   # 워크트리엔 venv 가 없다
cd "$WEB"
"$PY" -m pytest -q -p no:cacheprovider tests/test_contract_golden.py -k companion_samples
ls -1 "$HERE"/*.json
