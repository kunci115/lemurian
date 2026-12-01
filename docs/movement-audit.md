# Audit: client movement, prediction and interpolation (ticket #1)

Read from the code on branch `tasklane/1`. Nothing was compiled or run in Unity.

## What exists
- **Other entities**: `GameBootstrap.UpdateEntities` samples `SnapshotTrack` at `Time.time - 0.125 s`
  (2.5 server ticks at 20 Hz). Linear interpolation, at most 0.12 s of extrapolation, history cleared on a jump > 3 units.
  This already meets the "about 100 ms buffer" criterion. Animation speed comes from the interpolated velocity.
- **Local player**: `HandleInput` sends the direction with `_net.SendInput(dir.x, dir.y)`. The body is only eased
  toward the last server position (`localK`, rate 24/s). **There is no client-side prediction and no reconciliation.**
  Movement therefore waits one round trip. The body snaps when the gap is over 30 units.
- **Server** (`world.rs`): authoritative, direction clamped to length 1, `SPEED * RUN_MULT`, no acceleration.
  Position is 2D; the client sets height via `Ground.Y`.
- **SSAO**: the feature is present and `m_Active: 1` in `Lemurian_Renderer.asset`. Its settings were not tuned.
- `PostFx.Apply` still lacks depth of field, white balance and film grain.

## What is missing (not done in this change)
1. Local prediction: run the same speed rule on the client, keep a buffer of inputs with sequence numbers,
   and correct to the server position only when the error exceeds a threshold. Needs the server to echo the last
   processed input sequence in the player delta (protocol change).
2. Acceleration/deceleration and smooth body turning (server and client must share the rule, or prediction drifts).
3. Foot IK on slopes and anti-sliding, spring-arm camera with collision, sprint FOV.
4. Extra PostFx, which must be compiled and tuned against the project's URP version.
5. Z axis, jump and swim: a protocol change, only if the design needs it.

## Decisions needed from the team
Imported assets versus the README's "all procedural" rule, art style, whether jump/swim are wanted,
and whether the HUD move to UI Toolkit belongs in this ticket.
