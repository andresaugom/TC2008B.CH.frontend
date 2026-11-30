#!/bin/bash
# Copies the offline study's figures (PNG) from the API repo into StreamingAssets/figures for the gallery tab (F3 2.6).
# Usage: tools/copy_figures.sh [path to TC2008B.CH.api]
set -euo pipefail
API="${1:-$HOME/git/TC2008B.CH.api}"
SRC="$API/model/results/final/figures"
DST="$(cd "$(dirname "$0")/.." && pwd)/UnityProject/Assets/StreamingAssets/figures"
[ -d "$SRC" ] || { echo "no figures at $SRC (run the study first: see the API repo's model/README)"; exit 1; }
mkdir -p "$DST"
cp "$SRC"/*.png "$DST"/
echo "copied $(ls "$DST"/*.png | wc -l) figures to $DST (open the project once so Unity imports them)"
