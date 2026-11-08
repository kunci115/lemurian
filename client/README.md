# Lemurian Unity client

Unity 6 (tested on 6000.6.7f1). `GameBootstrap` builds the whole world at runtime from primitives: no scene art needed.

## Play (fastest)
```
cd server && cargo build --release        # once
open build/Lemurian.app                    # after building the player (below)
```
The game starts the local server by itself (`server/target/release/gameserver`) and connects.

## Play from the Unity Editor
1. Unity Hub -> Add project from disk -> select this `client/` folder (Unity 6).
2. Open `Assets/Scenes/Main.unity` and press Play. The server starts automatically.

## Controls
WASD move, right mouse drag camera, scroll zoom, left click target / talk, Tab nearest enemy,
1 Rail Pulse, 2 Overclock (Lv4), 3 Piercing Beam (Lv8), 4 or H Jamu, E talk / use core,
Enter accept, Esc close, I inventory, L quest log, F1 help.

## Build the macOS player
```
Unity -batchmode -nographics -quit -projectPath client \
  -executeMethod Lemurian.EditorTools.BuildScript.BuildMac -logFile build.log
```
Output: `build/Lemurian.app`.

## Tests
Window > General > Test Runner > EditMode: `CodecTests` must pass (wire format matches Rust golden bytes).

## Env
`LEMURIAN_HOST` server address (default 127.0.0.1), `LEMURIAN_SERVER_BIN` path to the server binary,
`LEMURIAN_AUTOPLAY=1` verification autopilot that plays quest 1 by itself.
