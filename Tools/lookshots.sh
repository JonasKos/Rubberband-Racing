#!/usr/bin/env bash
# Look shots: drives the listed TrackLab tracks on the autopilot and saves the fixed camera shots
# (chase_start, wide, aerial, horizon, chase_mid) into the folder. Usage: Tools/lookshots.sh [outDir] [tracks] [car]
set -e
cd "$(dirname "$0")/.."
DIR="${1:-Logs/LookShots/latest}"; TRACKS="${2:-0,3}"; CAR="${3:-false}"
rm -f "$DIR/done.txt"
for i in $(seq 1 12); do
  OUT=$(unity command script eval --timeout 120 --code "return RubberbandRacing.EditorTools.LookShotsTool.Run(\"$DIR\", \"$TRACKS\", $CAR);" 2>&1 | tail -1)
  case "$OUT" in *"isn't reachable"*|*"unity pipeline editors"*|*"did not complete"*) sleep 5;; *) break;; esac
done
case "$OUT" in ERROR*|"") echo "$OUT"; exit 1;; esac
for i in $(seq 1 100); do [ -f "$DIR/done.txt" ] && break; sleep 3; done
[ -f "$DIR/done.txt" ] || { echo "Timed out"; exit 1; }
cat "$DIR/done.txt"; ls "$DIR"
