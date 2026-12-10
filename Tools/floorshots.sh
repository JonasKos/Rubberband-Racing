#!/usr/bin/env bash
# Floor shots (M6k): enters Play mode on the open Floor scene, takes the fixed bedroom shots into Logs/FloorShots/latest,
# then leaves Play mode. Usage: Tools/floorshots.sh
set -e
cd "$(dirname "$0")/.."
unity command editor.playmode start >/dev/null
sleep 10
OUT=$(unity command script eval --code 'return RubberbandRacing.Dev.FloorShots.Run();' 2>&1 | tail -1)
echo "Shots into $OUT"
sleep 14
unity command editor.playmode stop >/dev/null
ls "$OUT"
