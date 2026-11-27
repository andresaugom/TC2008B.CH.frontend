#!/bin/bash
# Regenerates the whitebox scene and prefabs in batch mode (needs the Unity editor, no GUI).
# Usage: tools/build_unity_scene.sh [path to Unity editor binary]
set -euo pipefail
UNITY="${1:-$HOME/Unity/Hub/Editor/6000.3.29f1/Editor/Unity}"
PROJECT="$(cd "$(dirname "$0")/../UnityProject" && pwd)"
LOG="${TMPDIR:-/tmp}/unity-build-scene.log"
"$UNITY" -batchmode -nographics -projectPath "$PROJECT" -executeMethod Electoral.EditorTools.SceneBuilder.ImportTmpEssentials -logFile "$LOG"
"$UNITY" -batchmode -nographics -quit -projectPath "$PROJECT" -executeMethod Electoral.EditorTools.SceneBuilder.BuildAll -logFile "$LOG"
echo "done, log: $LOG"
