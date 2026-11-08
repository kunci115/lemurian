#!/bin/bash
# Run the starter line for several classes, one fresh world each, and record how far each got.
# Sequential on purpose: every run needs the single UDP port and a clean world.
# usage: tools/questmatrix.sh [seconds] [class...]   (default 1200, classes 1 2 3 4 5 6)
set -u
HERE="$(cd "$(dirname "$0")/.." && pwd)"
SECS="${1:-1200}"
shift || true
CLASSES=("$@")
[ ${#CLASSES[@]} -eq 0 ] && CLASSES=(1 2 3 4 5 6)

mkdir -p /tmp/questmatrix
SUMMARY=/tmp/questmatrix/summary.txt
: >"$SUMMARY"
for c in "${CLASSES[@]}"; do
  echo "class $c: start $(date '+%H:%M:%S')"
  "$HERE/tools/questrun.sh" "$c" "$SECS" >/tmp/questmatrix/class-$c.log 2>&1
  status=$?
  last="$(grep -E '^finished' "/tmp/questmatrix/class-$c.log" | tail -1)"
  finished="$(grep -c -E '^finished' "/tmp/questmatrix/class-$c.log")"
  printf 'class %s: exit %s, %s/6 finished%s\n' "$c" "$status" "$finished" "${last:+ ($last)}" | tee -a "$SUMMARY"
  echo "class $c: end $(date '+%H:%M:%S')"
done
echo "---"
cat "$SUMMARY"
