#!/bin/bash
# Launch build/Lemurian.app with dev switches and screenshot its window.
# usage: tools/shot.sh name class "x,z" level "yaw,pitch,dist" outdir [autoplay 0|1]
# Needs the server binary built and the app built (see client/README.md). Uses kill -9: a plain pkill leaves a stale window.
HERE="$(cd "$(dirname "$0")/.." && pwd)"; APP="$HERE/build/Lemurian.app"
pkill -9 -f MacOS/Lemurian; pkill -9 -f release/gameserver; sleep 3
env LEMURIAN_CLASS=$2 LEMURIAN_DEV_SPAWN="$3" LEMURIAN_DEV_LEVEL=$4 LEMURIAN_CAM="$5" LEMURIAN_HELP=0 LEMURIAN_AUTOPLAY=${7:-0} \
  "$APP/Contents/MacOS/Lemurian" -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile "/tmp/lemurian-player-$1.log" > /dev/null 2>&1 &
echo $! > /tmp/lemurian-app.pid
sleep 16; WID=""; for k in 1 2 3 4 5 6 7 8; do WID=$(osascript -l JavaScript "$HERE/tools/winpid.js" 2>&1); [ -n "$WID" ] && break; sleep 2; done
mkdir -p "$6"; screencapture -x -l "$WID" "$6/$1.png"; echo "$1 window=$WID"
