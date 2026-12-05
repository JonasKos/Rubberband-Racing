#!/usr/bin/env bash
# Dive check: plays a quick bot round in the open Editor, records the band → car transition frame by frame and
# prints the report's summary. Output (report.txt, overview.png, swap.png, flag_K.png, frames/) in Logs/DiveCheck/latest.
# Usage: Tools/divecheck.sh [bots]
set -e
cd "$(dirname "$0")/.."
BOTS="${1:-2}"
# The Editor may be busy (domain reload after a compile): retry for up to a minute.
for i in $(seq 1 12); do
  OUT=$(unity command script eval --timeout 120 --code "return RubberbandRacing.EditorTools.DiveCheck.Run(\"Logs/DiveCheck/latest\", $BOTS);" 2>&1 | tail -1)
  case "$OUT" in *"isn't reachable"*|*"unity pipeline editors"*|*"did not complete"*) sleep 5;; *) break;; esac
done
case "$OUT" in ERROR*|"") echo "$OUT"; exit 1;; esac
echo "Recording into $OUT (takes ~1 min)..."
for i in $(seq 1 120); do
  [ -f "$OUT/report.txt" ] && break
  sleep 3
done
[ -f "$OUT/report.txt" ] || { echo "Timed out waiting for $OUT/report.txt"; exit 1; }
sed -n '/^Per-frame log/q;p' "$OUT/report.txt"
