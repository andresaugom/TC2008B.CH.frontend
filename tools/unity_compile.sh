#!/bin/bash
# Compiles the Unity project in batch mode and prints only the C# errors/warnings (exit 1 on errors).
# Usage: tools/unity_compile.sh [log file]   (needs the Unity editor of README, no GUI; takes ~1 min)
set -uo pipefail
UNITY="${UNITY:-$HOME/Unity/Hub/Editor/6000.3.29f1/Editor/Unity}"
PROJECT="$(cd "$(dirname "$0")/../UnityProject" && pwd)"
LOG="${1:-${TMPDIR:-/tmp}/unity-compile.log}"
"$UNITY" -batchmode -nographics -quit -projectPath "$PROJECT" -logFile "$LOG" >/dev/null 2>&1
code=$?
grep -E "error CS|warning CS" "$LOG" | sort -u
echo "unity exit code $code (log: $LOG)"
exit $code
