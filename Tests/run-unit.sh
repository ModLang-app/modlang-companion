#!/usr/bin/env bash
# 단위 시험만 — 하네스(team_start)용 자족 명령. rc 그대로 돌려준다.
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1
cd "$(dirname "$0")/.." && exec dotnet run --project Tests -nologo
