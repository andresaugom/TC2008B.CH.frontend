#!/bin/bash
# Runs the PlayMode tests (needs the API on :5000). Usage: tools/unity_playmode.sh [filter] [results.xml] [log]
# Set ELECTORAL_SHOTS_DIR to also write screenshots (needs a display). Without a display add -nographics via UNITY_ARGS.
set -uo pipefail
UNITY="${UNITY:-$HOME/Unity/Hub/Editor/6000.3.29f1/Editor/Unity}"
PROJECT="$(cd "$(dirname "$0")/../UnityProject" && pwd)"
FILTER="${1:-}"; RES="${2:-${TMPDIR:-/tmp}/unity-play.xml}"; LOG="${3:-${TMPDIR:-/tmp}/unity-play.log}"
args=(-batchmode -projectPath "$PROJECT" -runTests -testPlatform PlayMode -testResults "$RES" -logFile "$LOG")
[ -n "$FILTER" ] && args+=(-testFilter "$FILTER")
"$UNITY" "${args[@]}" ${UNITY_ARGS:-} >/dev/null 2>&1
code=$?
grep -E "error CS" "$LOG" | sort -u
grep -oE 'result="[A-Za-z]+"' "$RES" 2>/dev/null | head -1
grep -E "<test-case" "$RES" 2>/dev/null | sed -E 's/.*name="([^"]+)".*result="([^"]+)".*/\2  \1/' 
echo "unity exit code $code (log: $LOG, results: $RES)"
exit $code
