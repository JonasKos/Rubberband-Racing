#!/usr/bin/env bash
# Performance check: plays a bot round in the open Editor, holds the 8 cars on the grid and measures every graphics
# preset (CPU/GPU frame times, batches, triangles, screenshots). Output in Logs/PerfCheck/latest.
# Usage: Tools/perfcheck.sh [bots]
set -e
cd "$(dirname "$0")/.."
BOTS="${1:-7}"
for i in $(seq 1 12); do
  OUT=$(unity command script eval --timeout 120 --code "return RubberbandRacing.EditorTools.PerfCheck.Run(\"Logs/PerfCheck/latest\", $BOTS);" 2>&1 | tail -1)
  case "$OUT" in *"isn't reachable"*|*"unity pipeline editors"*|*"did not complete"*) sleep 5;; *) break;; esac
done
case "$OUT" in ERROR*|"") echo "$OUT"; exit 1;; esac
echo "Measuring into $OUT (takes ~1.5 min)..."
for i in $(seq 1 100); do
  [ -f "$OUT/report.txt" ] && break
  sleep 3
done
[ -f "$OUT/report.txt" ] || { echo "Timed out waiting for $OUT/report.txt"; exit 1; }
cat "$OUT/report.txt"
