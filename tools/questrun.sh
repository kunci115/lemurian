#!/bin/bash
# Headless proof that a race's whole starter quest line can be played: a fresh server, one bot, every quest.
# The bot talks, accepts, hunts, channels nodes, chooses at moral forks, grinds levels when the line gates it,
# and hands in; exit 0 means all six quests of that people were finished in one run.
# usage: tools/questrun.sh class [seconds]   (class 1-3 Atlantean, 4-6 Garudhar; default 1 and 1800)
# QUESTRUN_LEVEL=<n> starts the server with LEMURIAN_DEV_LEVEL so a late quest can be exercised without
# the grind; the run then proves the step mechanics, not the pacing.
# QUESTRUN_GM=1 starts the server with LEMURIAN_GM (speed x3, XP x10) so a verification run is not spent
# walking and grinding; override with LEMURIAN_GM_SPEED / LEMURIAN_GM_XP. Development only.
set -u
HERE="$(cd "$(dirname "$0")/.." && pwd)"
CLASS="${1:-1}"
SECS="${2:-1800}"
cd "$HERE/server" || exit 1
cargo build -q -p gameserver -p botclient || { echo "build failed"; exit 1; }
# A fresh world per run: the line starts at its first giver, not wherever a previous bot left off.
pkill -9 -f '/target/debug/gameserver' 2>/dev/null
sleep 1
env -u DATABASE_URL RUST_LOG=warn ${QUESTRUN_LEVEL:+LEMURIAN_DEV_LEVEL=$QUESTRUN_LEVEL} ${QUESTRUN_GM:+LEMURIAN_GM=1} ./target/debug/gameserver >/tmp/questrun-server.log 2>&1 &
SRV=$!
for _ in $(seq 1 100); do
  lsof -nP -iUDP:7777 2>/dev/null | grep -q gameserver && break
  sleep 0.1
done
LOG="/tmp/questrun-bot-$CLASS.log"
LEMURIAN_CLASS="$CLASS" LEMURIAN_SECS="$SECS" ./target/debug/botclient >"$LOG" 2>&1
STATUS=$?
grep -E '^(finished|done:)' "$LOG" | tail -8
kill "$SRV" 2>/dev/null
exit $STATUS
