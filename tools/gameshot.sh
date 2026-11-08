#!/bin/bash
# In-game screenshot of the 3D view (no window capture needed; works with the display asleep). The HUD is not included. Set REBUILD=1 to rebuild the player first.
# usage: tools/gameshot.sh name class "x,z" level "yaw,pitch,dist" outdir [gear family] ["focus name"]
HERE="$(cd "$(dirname "$0")/.." && pwd)"; APP="$HERE/build/Lemurian.app"
# The app is NOT rebuilt by default: set REBUILD=1 after changing client code, or the last build is used.
# (Forgetting this once meant screenshots showed an old HUD; see PROGRESS working notes.)
if [ "${REBUILD:-0}" = "1" ]; then
  UNITY="${UNITY:-/Applications/Unity/Hub/Editor/6000.6.7f1/Unity.app/Contents/MacOS/Unity}"
  "$UNITY" -batchmode -quit -projectPath "$HERE/client" -executeMethod Lemurian.EditorTools.BuildScript.BuildMac \
    -logFile /tmp/lemurian-build.log > /dev/null 2>&1 || { echo "client build failed (see /tmp/lemurian-build.log)"; exit 1; }
fi
pkill -9 -f MacOS/Lemurian; pkill -9 -f gameserver; sleep 2
mkdir -p "$6"; rm -f "$6/$1.png"
env LEMURIAN_CLASS=$2 LEMURIAN_DEV_SPAWN="$3" LEMURIAN_DEV_LEVEL=$4 LEMURIAN_CAM="$5" LEMURIAN_HELP=0 LEMURIAN_DEV_GEAR=$7 LEMURIAN_FOCUS="$8" LEMURIAN_SHOT="$6/$1.png,${SHOTAT:-9}" \
  "$APP/Contents/MacOS/Lemurian" -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile "/tmp/lemurian-shot-$1.log" > /dev/null 2>&1 &
PID=$!
for i in $(seq 1 40); do sleep 1; [ -f "$6/$1.png" ] && break; kill -0 $PID 2>/dev/null || break; done
sleep 1; pkill -9 -f MacOS/Lemurian; pkill -9 -f gameserver
[ -f "$6/$1.png" ] && echo "$1 ok" || echo "$1 FAILED"
