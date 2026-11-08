# Lemurian: Progress, Plan and Working Notes

Read this first when resuming. It is the single source of truth for "what exists, how to verify it, what is next".
Update it at the end of every work session. Last updated: 2026-11-08, after map-graphics pass 2 (Linear color space, soft shadows, terrain detail grass, height fog, SSAO retune). Test counts below are current: 241 Rust, 112 Unity EditMode.

## 1. What this is
Lemurian: a 3D MMORPG set in Sundara (a drowned Sundaland). Four races (Lemurian, Atlantean, Garudhar, Nagari);
the vertical slice builds two (Atlantean, Garudhar), levels 1-10. Unity 6 client, Rust authoritative server over UDP (bincode).
Owner asks: finish autonomously, never ask questions, use real Indonesian-kingdom themes for objects, good story, search GitHub for
technical help, write notes. Language of the game text: English. Chat language with owner: Indonesian.

## 2. How to run and verify (do these after every change)
```
cd server && cargo test --release                  # expect 241 tests passing (content 42, gameserver 161, ledger 11, protocol 10, store 10, botclient 7)
cd server && cargo build --release                 # binaries: gameserver, botclient, swarm
./target/release/gameserver &  ./target/release/botclient   # bot plays the starter line; exit code 0 = quests done
tools/questrun.sh 1 900                                    # fresh server + one bot through the whole line
./target/release/swarm 1000 40                     # benchmark: needs all bots welcomed, max_packet <= 1200
# Unity (headless):
U=/Applications/Unity/Hub/Editor/6000.6.7f1/Unity.app/Contents/MacOS/Unity
$U -batchmode -nographics -quit -projectPath client -logFile /tmp/x.log          # compile; grep "error CS"
$U -batchmode -nographics -runTests -testPlatform EditMode -testResults r.xml -projectPath client -logFile t.log   # 112 EditMode tests
$U -batchmode -nographics -quit -projectPath client -executeMethod Lemurian.EditorTools.BuildScript.BuildMac -logFile b.log  # -> build/Lemurian.app
# Visual check: LEMURIAN_AUTOPLAY=1 build/Lemurian.app/Contents/MacOS/Lemurian -screen-width 1280 -screen-height 720 -screen-fullscreen 0
#   then: screencapture -x -l <window id> shot.png   (window id via JXA CGWindowListCopyWindowInfo, owner "Lemurian")
```
Work happens in `~/dev/Lemurian` (NOT `~/Documents/GitHub/Lemurian`, which is an old iCloud copy kept as backup).

## 3. Architecture map
| Path | Role |
|---|---|
| `server/crates/protocol` | Wire messages. Variant ORDER is the wire format: append only. Golden bytes tests mirror `client/Assets/Tests/CodecTests.cs`. |
| `server/crates/content` | Data: `lib.rs` classes and skills; `story.rs` NPCs, items, quests, dialogue; `zone.rs` mobs, spawn clusters, landmarks; `specialist.rs` Lv30/40 table. |
| `server/crates/gameserver` | `world.rs` all game rules (single owner tick, no locks); `quest.rs` quest state machine; `main.rs` UDP loop and tick stats. |
| `server/crates/ledger` | Item mint/transfer journal (reward items go through it). |
| `server/crates/botclient` | `botclient` plays a class's whole starter line headlessly (talk, fight, channel, run, choose, grind, turn in); `swarm` load benchmark. `tools/questrun.sh <class>` runs one against a fresh server. |
| `client/Assets/Scripts` | `GameBootstrap` (net, input, entities, camera), `Game/*` (Art, WorldBuilder, Actors, Hud, Sfx, Vfx, Inp, GameState), `Net/*` (codec). |
| `client/Assets/Editor/BuildScript.cs` | Headless macOS build, scene creation, shader inclusion. |
| `docs/` | `story/*` (chapter 1, slice design, open questions), `lore/world-bible`, `design/specialist-jobs`, `architecture-scaling`. |

Key rules: client sends intent only; server owns position, damage, quests, loot. The client holds no content tables: the server sends zone info,
NPC list, skills and inventory after Hello. Entity ids: mobs 1_000_000+, NPCs 3_000_000+, nodes 4_000_000+. Map is +-100 m, origin = Drowned Gate.

## 4. Done (milestone log)
- M0 (commit 9601054, 8b4b126): lore, design docs, Rust slice server with interest management, rate limits, Unity scaffold.
- M0.5 (b6ba702): bot-swarm benchmark and tick-time stats.
- M1 (6de9a9d, d1fe95b, d81d0af): playable Kemuning Reach.
  - Server: protocol v2; mob AI (aggro, chase, leash, ranged); player HP, death, respawn at Gate; XP levels 1-10; gear bonuses;
    skills Rail Pulse, Overclock (buff then Charge penalty), Piercing Beam (line, 4 targets), Jamu (universal self-heal);
    NPC dialogue; quests 1001-1006 with steps Kill, Collect (drop chance), Channel (interrupt on move/hit), Reach, elite, boss;
    boss Dwadasa (adds at 60%, enrage at 30% after 90 s, credits all damagers).
  - Client: procedural world with Indonesian-kingdom architecture, models for 8 mobs and 6 NPCs, full HUD (OnGUI), procedural audio, VFX,
    server autostart, `build/Lemurian.app`.
  - Verified: E2E bot, autopilot screenshots of quest 1 through level-up, 1000-bot swarm (1000/1000 joined, max packet 1100 B).
- M2 (dc8435a .. 3100e33): multi-zone server (one `World` per zone, router in `main.rs` routes by race and only remembers a route after Welcome), Garudhar zone "Ash Peak Reach" with quests 2001-2006 (timed ridge run, forge channel then imp wave, Refugee Strand moral choice via `Choose`, consensual duel, Slag Colossus with lava pulses and safe platforms), skills for all six classes (dash, cone, burn, ground zones, glide, turret, repair, tether, shield, taunt, link), class-select screen, Ash Peak world and models, skill FX, choice dialogue. Tests walk both full quest lines; three bots from two races play at once.
- Graphics round 1 (this session, after owner feedback): URP 17.6 with bloom, ACES, grading, vignette, SMAA, SSAO, procedural sky; real Terrain (rolling hills, coast, volcano) with Poly Haven PBR textures (CC0, see `CREDITS.md`) painted by rules; box meshes with world-metre UVs so textured stone/wood tile correctly; textured temples, pier, ring; humanoid rebuilt with real proportions and level tiers (cloth, plate pieces, spiked plate); bevelled silver 9-slice HUD frames and per-skill procedural icons; camera closer (10 m, FOV 52).
- Equipment round (9399aa4 .. this commit): attire research with sources (`docs/design/attire-research.md`); 11 slots; six kingdom item families by level band (Kutai, Tarumanagara, Singasari, Sriwijaya, Gowa, Majapahit) in `content::gear`; quest rewards are worn pieces; Equip/Unequip with level, class and slot checks; bonuses only from worn gear; defense; auto-equip into empty slots; mob drops (9% normal, elites and bosses always); inventory capped at 40 and sent in chunks; `look` bytes in snapshots so everyone sees your armor.
  Client: `MeshKit` (lathe, rounded box, tapered limbs, keris/mandau/kujang blades, scale sheets, torus), `Fabric` (weave, chain, songket, rattan, bark, check textures), `Armor` (per-slot, per-kingdom pieces), `Character` (smooth body plus class weapon built from look bytes; NPCs and humanoid enemies use it too), equipment panel (C) and inventory panel (I) with Equip buttons.
- Graphics round 2a: `Creatures.cs` rebuilds nine enemies from MeshKit meshes (crystal crab with claws and back spikes, ember-eared hare, Dwarapala-style Rusted Arca with bronze crown and club, Kunang orb with spinning rings, swordfish Todak, Ash Strider bird, horned Slag Imp, bristled Magma Boar, Slag Colossus); `Flora.cs` builds curved ringed palms with drooping fronds and coconuts, mangroves with stilt roots, and ferns. NPCs and humanoid foes dress through `Character` with kingdom looks.
- Specialist jobs design (Lv30/40) in `docs/design/specialist-jobs.md` plus `content::specialist`. Not implemented on purpose.
- Gear ladder (2026-11-02): ten sets per people, a new look every five levels (`content::gear` families 0-19: cloth Lv 1-5,
  alloy Lv 6-45, carbon with lit seams Lv 46-50; stats and prices scale by tier, drops follow the mob level band).
  Look bytes repurposed: bits 4-7 = set tier + 1 in every slot, low 3 bits of the weapon byte = weapon type, bit 3 = relaxed;
  the client rebuilds `family = tier * 2 + people`. `ArmorTech` now has a ten-entry base/trim colour ramp, glow strength grows
  with the tier and plate geometry stops growing past tier 3; `Plate` paints alloy panels for tiers 1-8 and carbon twill only
  for tier 9, with per-tier tint and seam power. Verified in screenshots at Lv 3, 18, 28, 38 and 48 (pale levy dress to dark
  carbon-and-cyan cap). Seam and weapon-aura colour (`ArmorTech.GlowColor`) keeps each people's light but burns it whiter toward
  the cap, and the weapon aura thickens set by set; `content::effects` (typed item codes, material/glow/grade tables) exists but
  is not on the wire yet.
- Combat feel and names (2026-11-02): a `Hit` now swings the attacker (`ActorAnim.Lunge`) and makes the victim flinch, for mobs and NPCs
  as well as players (the same call also plays for the local player via skills). `ServerMsg::PlayerNames` (variant 19) carries the zone's
  id/name pairs, rebroadcast on join, portal attach, detach and eviction; Hello's name is trimmed, control characters dropped and capped at
  16 characters, empty becomes "Sailor". The client stores it in `GameState.Names` and draws `name  LvN` over other players. Verified with a
  two-client HUD screenshot showing "Pelaut Lv1".
- Placeholder shapes fixed (2026-11-02): the Drowned Gate keystone is a faceted shard cluster with a bound waist instead of a
  glowing egg, and every lantern, brazier and hearth uses `Fire.Build` (three lathed tongues) instead of a scaled sphere; the
  Ash Peak braziers also gained a slim post and lathed bowl. The gate lantern's flame had been 2.4 m wide.
- Zone chat (2026-11-02): `ClientMsg::Chat` and `ServerMsg::Chat` (variants 16 and 20, golden bytes mirrored in CodecTests);
  the server trims, drops control characters, caps at 120 characters and allows one line per second per character, then sends
  it to everyone in the zone (speaker included). Enter opens a chat field above the message log, Enter sends, Escape closes;
  while it is open the character stands still and no other key fires. Verified with `LEMURIAN_CHAT="Halo dari Sundara"` and a
  HUD screenshot showing "Pelaut: Halo dari Sundara".
- Dwadasa remodel (2026-11-02): the boss's magenta sphere is now an eight-sided faceted lathe core, dark crimson with a dull
  glow (`MeshKit.Facet` splits triangles so the crystal reads as cut stone, not a lamp), eight stone spurs standing out of the
  waist and two bronze binding bands; the second orbital ring is a torus with eight violet rune plates instead of a flat disc.
  Verified at the Unfinished Ring with `LEMURIAN_FOCUS="Dwadasa, the Twelfth Core"`.
- Kingdom set bonuses (2026-11-02): wearing pieces of one family pays out at 2, 3 and 5 pieces (`gear::set_bonus`:
  2 = +5% max HP, 3 = +5% HP +5% damage, 5 = +8% HP +8% damage +8% defence; the percentages apply to the worn totals).
  The server counts the most numerous family, feeds it into `max_hp`, `weapon_damage` and `defense`, and sends the result as
  `ServerMsg::SetBonus` (variant 21, golden bytes mirrored in CodecTests) with every equipment change; the equipment sheet
  shows "Sunda set: 7 pieces  +8% HP  +8% DMG  +8% DEF". The sheet also moved below the vitals bar and tightened rows so the
  whole list, the set line and all eight mastery bars fit on screen without clipping, and the quest tracker hides while it is open.
  Verified with `LEMURIAN_DEV_GEAR=9 LEMURIAN_OPEN=eq` (full Sunda set at Lv 46) and two new server tests for the steps and the
  clear-on-removal case.
- Surf along the coast (2026-11-02): `WaterKit.Surf` walks a 2 m grid over the island, keeps the cells whose corners
  straddle the waterline and lays a foam ribbon at the water's edge, following every bay without hand-placed props. The
  foam is an alpha-cut opaque shader (`Lemurian/SurfFoam`) with a tileable value-noise lace, scrolled with the swell;
  translucent white was tried first and vanished into the sun's glare on the water. The sea itself now tiles every
  18 m instead of 7 m, which removed the visible repeating diamond. New client dev switch `LEMURIAN_CAM` takes
  `yaw,pitch,dist,x,z` to park the camera on a world point for coastal screenshots.
- Dwadasa's spurs flex (2026-11-02): `Art.Ambient` gained `BendAmp` and `Phase`; a bend walks the part's tilt around a
  small circle on the shared pulse beat, so the eight stone spurs stir out of true instead of standing rigid while the core
  bobs. The core and spurs share `Phase = 0`, so the flex is one movement of the prison, not eight unrelated wobbles.
  Verified with two `LEMURIAN_SHOT` captures 1.4 s apart at the Unfinished Ring (`LEMURIAN_DEV_SPAWN="-62,-63"`,
  `LEMURIAN_CAM="180,8,16,-62,-68"`): the spur tips travel about 0.4 m between the two extremes.
- Roofs with ribs (2026-11-02): `Ruins.Meru` tiers gained eight curved ribs down the pitch, a heavy eave rim and a
  shingle ring, so the shrine crests read as built roofs instead of bare cones; new `Ruins.TieredRoof` stacks pyramids
  with gold eave boards, hip ridges and upswept corner tips, used for the Ash Peak aerie and the cold forge. Verified from
  the ring's top-down camera and the aerie at (-50, 50). Found that MeshKit's tapered capsule hangs from its origin, so
  new poles are placed by `Ruins.Rod(a, b)` instead of at midpoints.
- Footsteps by surface (2026-11-02): `TerrainBuilder.Splat` now holds the layer-weight maths the splatmap is painted
  with, so `Ground.FootAt` reads the same blend and returns grass, sand, dirt, stone or volcanic cinder under the foot;
  hubs read as stone, the beach as sand out to the dune line, and paths as packed dirt. `Sfx.Step` maps each to its own
  synthesized clip (stone keeps the crisp default step). New dev switch `LEMURIAN_FOOT="x,z"` logs the surface at that
  point. Verified with probes: (0,3) Stone, (30,18) Dirt, (94,0) Sand, (20,8) Grass.
- Cast pose (2026-11-02): a skill now plays as a cast, not a weapon lunge. The whole body gathers — chest opens, weight
  settles back, both hands (and the weapon rig, through `WeaponFx.Cast`) rise overhead — then drives forward as the spell
  lets go, with a tip flare, ring pulse and flash on release, and settles back over ~0.9 s. Gestures and idle shifts wait
  while a cast plays. New dev poses `LEMURIAN_POSE=gather` and `=release` freeze the two extremes for screenshots.
- Casts speak the weapon (2026-11-03): `WeaponFx.Cast` now branches on `WeaponRig.WType` instead of raising every weapon
  overhead. Knife flicks a jab (shield stays up), sword lifts over the shoulder and cuts down, bow levels and draws the
  string before loosing, gun comes up level and kicks on the shot, mace raises and slams, staff sweeps overhead, spear
  pulls back and thrusts. `ReleaseAt(wt)` fires the spell at each weapon's own extension, and `CastFire` marks it in kind:
  a bolt down the barrel, an arrow line off the string, a driven point off the spear, a cut arc, a ground shock, a knife
  spark or a staff bloom, with school/people colour unchanged. Verified with all seven `LEMURIAN_POSE=release` screenshots
  (side views at the outpost). New dev switch `LEMURIAN_DEV_WEAPON=<0..6>` forces one weapon type on the player for those
  shots, even when the look has no weapon byte; it also sets `HasWeapon` so the rig is posed. Clean client rebuild.
- Basic attack on Space (2026-11-03, owner: "gabisa nyerang mode basic serang spasi auto tanpa skill ya? ... kerisnya kecil
  bgt kaya nembak2 bukan nyerang ditusuk"): Space used to cast the first hostile skill, so a knife character fired skill VFX
  and read as shooting. Space is now the plain attack in the hand: `GameBootstrap.BasicAttack` resolves the selected or nearest
  mob inside the weapon's reach, turns the body to it, sends `ClientMsg::Attack` (new `NetClient.SendAttack`) and plays the
  matching swing; 1-4 stay the skills. Reach and pace mirror the server's `gear::basic_attack` table (knife 3.0 m/0.5 s,
  sword 3.5/0.8, bow 14/1.2, gun 12/0.8, mace 3.2/1.5, staff 10/1.0, spear 5.0/0.7, special 6.0/0.7, bare 8/1.0); the server
  still judges range, cooldown and damage. `ActorAnim.BasicAttack(wt)` picks the strip by weapon; a new `attack_stab` strip
  (stand → coil → thrust → guard → stand) is the knife's plain attack. The keris/badik blade grew from 0.32 m to 0.50/0.46 m
  with a wider guard, and `WeaponFx.Pose` for the knife now draws back to the hip and drives the point level (base carry is
  64°, another 26° lays it horizontal). The pose sheet no longer turns the weapon a second time during a basic swing
  (`_lunge > 0` hands the rig to `WeaponFx` only), which had doubled the rotation and pointed the blade up. Verified with
  stills at full extension on VRM and procedural bodies; new `KnifeStabCoilsBackThenDrivesIn` test (80 EditMode total, green).
- Pose sheets (2026-11-03, owner: "harusnya punya derajat2 nya dikumpulin ... kaya bikin komik yg dijadin video"): animations are
  now data, not code. `Game/PoseKit.cs` holds the collected drawings (`Poses`): every joint as degrees — spine, head, both upper
  arms (pitch/yaw/roll), elbows, wrists, hips, knees, ankles, fist open/close, crouch/step/body yaw — plus named strips (`Clips`)
  that key those drawings at 0..1 and play them through `PoseKit.Sample` with smoothstep between keys, so every stored transition
  is a soft move. Head turns are stored one drawing per side (`look_left_90` yaw +90, `look_right_90` yaw -90, also `look_up`,
  `look_down`); `fist_check` opens and closes both hands through stored intermediate keys. Skills map to a strip in
  `PoseKit.ForSkill` (base jobs by family, specialist classes by their own sheet); `ActorAnim.PlayPose`/`PlaySkillPose` play it,
  `Gesture` reuses the same strips. The `Simple` procedural path blends the whole sheet over the gait; the VRM path overlays it on
  the bones (spine, head, legs, hands even while a weapon is drawn; a two-hand rig keeps its grip IK and the sheet swings the
  weapon about the chest so hands and weapon still agree). Procedural hands gained wrist pivots, four two-bone fingers and a thumb
  (`CharacterBody.Hand`), and `CurlHands` drives them (VRM finger bones too) toward the sheet's `FistL/FistR`. Dev switches:
  `LEMURIAN_POSE=<any clip name>` freezes a strip for screenshots, `LEMURIAN_POSET=<0..1>` picks the key; old names
  (`windup/strike/gather/release/hormat/wave/cheer`) map onto the same strips. Verified with stills of cast gather/push,
  heavy sweep, shoot, head ±90, fist open→closed on both VRM and procedural bodies; 9 new PoseTests (79 EditMode total, green).
- Quest tracker reads over the world (2026-11-02): the tracker and hint line sit on a soft dark plate with an amber
  left edge (`Hud.QuestTracker`), sized from the rows it will draw (a wrapped objective line adds its second line). NPC
  and mob labels in the world used to cross the tracker's text at the Drowned Gate; the plate gives both a quiet
  backdrop. Verified with a 25 s autoplay screenshot at the gate.
- Floating text legibility (2026-11-02): names, NPC titles, mob labels, the quest tracker and the hint line are now
  drawn with a one-pixel outline all round (`Hud.TextOutlined`) instead of a single drop shadow, which vanished against
  the bright sky and the textured gate stones. Verified at the Drowned Gate (town shot, names and hint readable).
- Reconnect after a UDP gap (2026-11-02): the client says hello again from the same socket when nothing has arrived for
  three seconds, and `World::join` matches the token against a live body, moves that body to the new address and answers
  with the same id instead of creating a second character. The stale address is dropped from the router. Verified by
  pausing the server for five seconds mid-session (the client rejoined without a reload) and by the new test
  `a_reconnecting_token_takes_over_its_live_body` (142 Rust tests total).
- Join storms no longer stall the tick (2026-11-02): name arrivals and departures used to broadcast one packet per event
  to every player, so a 50-join tick queued tens of thousands of packets and spiked the tick to ~120-150 ms (once 1.3 s).
  `World` now queues the events and `flush_name_events` sends them once per tick in 40-entry chunks. The 1000-bot join
  benchmark dropped from a 15.7 ms average outbox to 2.2 ms, had zero ticks over budget, and settled at p50 4.4-5.5 ms.
  New test `a_join_storm_is_batched_not_one_broadcast_per_join` (141 Rust tests total).
- Clearer view out of combat (2026-11-02): the permanent top-right "Camera" box is gone. Its Back/Front/Left/Right/Top/
  Reset presets and the Combat/Relaxed stance button now sit at the bottom of the F1 help panel, so nothing but the
  minimap occupies the world's upper-right corner. Right-drag, arrows, Q/E and the scroll wheel still drive the camera
  directly. Help panel grew to 524 px and gained a "View" row; verified in the built Mac player with and without F1.
- Name list at scale and tick performance (2026-11-02): `ServerMsg::PlayerNames` (variant 19) became a chunked full list on
  join (`full`/`chunk`/`last`, 40 names per datagram) plus one-entry deltas when someone joins or leaves (empty name = gone),
  so 1000 names no longer overflow `MAX_PACKET` (the 1000-bot benchmark had 131k oversize packets per run, every one a name
  broadcast the clients rejected). The client applies the deltas into `GameState.Names`. Snapshot hot path: nearest-candidate
  selection via `select_nth_unstable` instead of sorting the whole neighbourhood, reused `PlayerState`/`MobState` buffers,
  `max_hp` cached once per tick per player, raw `sendto` on the socket fd (tokio's reactor bookkeeping is skipped) and a pool
  of sender threads fed by the tick loop, with the client ignoring snapshots older than the last one applied. 1000 bots,
  20 Hz snapshots: p50 4.4-5.3 ms, p99 6.7-9.6 ms, 0 oversize packets, max packet 1060 B; tick stats now log the split
  (tick / outbox / snapshots: build, encode, udp) every 5 s.
- Bag tooltip comparison (2026-11-02): hovering a piece in a bag now also shows what it would replace (the piece worn on that
  slot, first worn ring or amulet for slots 7-10) with a signed `+12 HP   -3 DEF` line in green when nothing drops and orange
  when something does, plus the worn piece's own stats. The delta wording lives in `Hud.CompareDelta` and is pinned by three
  EditMode tests (`TooltipTests`). Verified with `LEMURIAN_DEV_GEAR=5 LEMURIAN_MOUSE="1111,449"` over the spare chest:
  "Worn: Majapahit Golden Kawaca" and "+35 HP   +9 DEF" in green; a worn piece shows only "Worn".
- Character name (2026-11-02): the review step of the creator has a name field (16 characters, stored on this device as
  `char_name`, default "Pelaut"), and Hello sends it, so other clients read the chosen name. Fixed the review rows overlapping
  and a missing-row index error while there. Verified with two clients: the first named "Raka" reads as "Raka Lv1" in the other.
  `LEMURIAN_NAME` overrides it for screenshots.
- Molten lava floor (2026-11-02): the Ash Peak crater floor is no longer a flat emissive disc. `LavaKit` bakes a
  tileable basalt-crust albedo and a matching emission mask from ridged value noise (three octaves at 5/13/29 cells), so
  the high values form connected cracks; `LavaFlow` scrolls both maps and breathes the emission on a 1.7 rad/s pulse.
  `Art.Lit` and `WaterKit.VNoise` are now public so the client can build it at runtime. Verified from the crater rim
  (`LEMURIAN_CAM="0,24,34,-60,-72"`): dark crust crossed by a glowing vein network, matching the existing point-light
  and pulse. The first bake was too dim; emission went to (4.2, 1.45, 0.36) and the vein window widened to 0.22-0.74.
- Carved candi (2026-11-02): `Ruins.Candi` tiers now carry carved relief panels on every face — a stone border
  standing proud, a shadowed recess and a diamond medallion between two leaf bars — laid out in rows on wide walls
  (six panels across the 16 m Reactor Hall tiers, one on the narrow gate halves). Corner pilasters frame each tier,
  and the ground tier gets a real doorway: shadowed opening, jambs, lintel, corbelled crown, gold fascia, worn
  threshold and a guardian relief in each flank. The doorway keeps clear of the relief row, and relief recesses use
  shadowed stone rather than the doorway's black so panels read as carving, not holes. Verified at the Drowned Gate
  from both sides and the Reactor Hall from the sunlit side.
- Ambient life and soft stars (2026-11-02): a new `Ambience` kit builds a soft glow-dot texture and looping particle
  systems — warm embers (55/s, rising on a negative gravity modifier with noise drift) lift off the Ash Peak crater
  and silhouette above the rim, and 26 fireflies blink over the Glass Orchard. A new asset shader `Lemurian/GlowAdd`
  does additive, premultiplied blending so motes add light instead of covering it. The day-night stars were white
  quads with no UVs; they now use the same glow texture with per-quad UVs and are a quarter the size, so a night sky
  reads as points of light. Verified at the crater (dusk and day) and the orchard at `LEMURIAN_TIME=0.85`.
- Combat VFX round 2b (2026-11-02): bolts, bursts, rings and flashes now read as light. `Vfx.Zap` draws a jittered
  polyline as a tinted outer stroke plus a white core. Sparks are additive billboard motes (`Ambience.GlowTinted`, per-colour
  cached), not lit boxes, so they glow instead of shading. `RingPulse` is a looped `LineRenderer` shockwave with an
  additive white-texture material, and `FlashAt` pops a fading point light at impact; every damaging skill now fires one.
  Three build-only bugs surfaced while verifying: `LineRenderer.widthCurve` is in metres (the bolt was a 1 m sail, not a
  0.15 m stroke); `Shader.Find` cannot see the custom `Lemurian/GlowAdd`/`SurfFoam` shaders unless they are listed in
  GraphicsSettings' Always Included Shaders, so every procedural motes/foam material silently fell back (fixed; it also
  means water foam now actually uses its shader in builds); and the additive shader multiplies by vertex colour, which a
  mesh without a COLOR stream supplies as black — meshes now set white colours. Verified with the new `LEMURIAN_VFXTEST`
  probe (1 all, 2 burst, 3 ring, 4 bolt, 5 flash) in daylight and at night (`LEMURIAN_TIME=0.85`).
- Landmark carving round 2b (2026-11-02): the remaining landmarks now have carved entrances and framing.
  `Ruins.Gateway` (public, faces +Z) builds a stepped-jamb gate with a corbelled lintel, a diamond-stud frieze
  and a worn threshold; `Ruins.Doorway` is public so other builders can set a framed door into a wall. The aerie
  at (-50, 50) stands on a three-course stone terrace, its posts are turned `Ruins.Post` columns on stone feet
  with beams tying the tops, gilded relief parapets close the quiet sides, the approach has a studded gate, and
  the hearth sits in a curbed stone ring. The Cold Forge gets a moulded plinth, a doorway with guardian reliefs
  on the front and one side, a banded stepped chimney, tongs and bars hung by the door, and the anvil on a stone
  plinth. The Whisper Pier gets a railed walkway (posts with gold finials, top beams, hanging lanterns), a carved
  timber gate at the shore end, a gilt sheer strake and raised swept prow on the pinisi, and a rope-wrapped
  mooring bollard. Verified with class-4 shots (aerie front and side, forge front) and class-1 pier shots.
- NPC close-up check (2026-11-02): `Character.Build`'s class argument also picks the body race (classes 1-3 human,
  4-6 forge-born iron), and four NPCs had the wrong one. Empu Wirasana, Lintang and Juru Arsip Harsa (Kemuning,
  Atlantean) rendered as iron Garudhar; Pande Sutaka (Cold Forge, Garudhar) rendered as a human. All four now use
  their zone's race (`Actors.Npc`), and Pande Baskara of Pos Bara, which fell through to the human default, got his
  own Garudhar smith look. Checked by `LEMURIAN_FOCUS` close-ups of each; the rest of both NPC rosters already had
  the right classes.
- Weapon-shaped impacts (2026-11-02): the victim's side of a blow is no longer one shared spark burst. `WeaponFx.Impact`
  reads the local player's equipped weapon (`S.Equipped[5]` -> `ItemInfo.WType`) and marks the body by type: a sword
  drags a cut streak across it, a knife gives a small spark, an arrow a hard point, a gun a heavy burst with a flat
  shock, a mace throws a ground ring, a staff blooms spellfire, a spear drives sparks through the thrust line. Colour
  is the striker's race (Atlantean cyan, Garudhar ember orange) and a killing blow turns the mark gold. The old
  generic race-coloured bolt from attacker to victim is gone, so a shot or cut is not doubled up. Verified with the new
  `LEMURIAN_IMPACTTEST` probe (a number picks one type; empty lays all seven in a row) on both peoples.
- Gate, reactor and lantern detail (2026-11-02): the Drowned Gate's plain inner jambs now carry a tall relief on
  each face that frames the passage, a gilt head band and a bronze foot. The Reactor Hall's glowing ball is a
  faceted crystal spindle in a bronze cradle — waist collar, four claws grasping it from the top tier — under
  the three spinning gold rings. New `Ruins.LanternPost` builds a timber post with a braced arm and a caged paper
  lamp (metal frame bars, cap courses, finial, warm point light); the Keeper's lamp at the Gate and the six plaza
  lanterns of both outposts (`PosBuilder`, shared by Pos Gapura and Pos Bara) use it instead of a bare glowing
  ball on a stick. Verified with class-1 shots of the gate (front and angle) and the reactor.
- Cast release marks match the spell (2026-11-02): `ActorAnim.Cast` now carries the skill family (`sk.Id / 100`) into
  `WeaponFx.Cast`, so the moment the spell leaves the hand is no longer one shared burst. Mend work (2xx) washes soft
  and green with the ring at the feet and no flash; fire art (4xx and up) blooms heavier with a longer flash; arcane
  work keeps the people's colour. The body animation itself is unchanged.
- Seamed tents and a stocked stall (2026-11-02): `Ruins.Tent` now has five sewn gores — dark seam ribs that follow the
  canopy's own profile vertices, kept just proud of the cloth and set not to cast or receive shadows (a rib hugging the
  canvas otherwise stipples it with acne) — plus a cloth pennant on the pole. The outpost trader's stall gets a valance
  rail with seven hanging cloth tabs and a stocked counter: a clay jar and neck, a meal sack, a wooden bowl of fruit and
  a bolt of cloth. Verified at the Deserters' Camp and the Archive tent (seams) and with the new `LEMURIAN_POSVIEW`
  switch at Pos Gapura (stall and lantern posts). The stall is shared by both outposts.
- A lived-in outpost plaza (2026-11-02): `PosBuilder` no longer leaves the ground between the buildings bare. The gate
  halves stand on a paved apron and each inner face carries a strip of four lit rune glyphs (a candi bentar is split by
  design, so the runes are what ties the two towers into one gate). The paving is closed by 24 stone edge blocks, kept
  clear of the gate path and of the lantern posts. Off the centre a stone-lined brazier burns with logs, embers and a
  warm point light; a weapon rack by the gate holds three spears; and four stores of crates and sacks sit between the
  tents and the paving (clear of both canvas and lanterns). Banners now hang from a crossbar with a gilt head, a gold
  top band and two swallowtail strips instead of being bare rectangles. Verified at Pos Gapura and Pos Bara with
  `LEMURIAN_POSVIEW`, wide and close.
- Seated eyes and a real mouth (2026-11-02): the organic head no longer floats bead eyes off the face. Each white is
  a shallow lens flattened along the head normal, the iris a small disc inside it, and two skin folds (upper lid and a
  thin lower lid) overlap the white's rim. A proud socket ring was tried first and read as spectacles, so it was
  dropped and the shading left to the lids. The mouth is now a shaded slit between an upper and a fuller lower lip,
  with nostrils under the nose bridge. The hair cap is wider, sits a touch lower and tilts back, so its rim rides
  above the brow at the front and reaches the nape at the back instead of leaving a bald band across the skull.
  Verified close at an NPC face (class 1, `LEMURIAN_FOCUS`); a fringe of loose strands was tried and removed because
  it read as spikes over the eye.
- Base jobs and specialist skills (2026-11-03): the three base jobs (Blade, Bolt, Weave) are shared by every people and carry
  six attack skills each, three at Lv1 (`job*100+1..3`) and three at Lv27 (`+4..6`, rank 2 in the first three unlocks them);
  nothing defensive, healing or supporting is available before the specialist job. The 36 specialist skills live in
  `class*1000+7..12`: Lv30 tier 2 (`+7..9`) and Lv40 tier 3 (`+10..12`), class-locked, with `req_rank` and `req_skill`
  prerequisites. The cast gate now checks level, class, `job_tier`, prerequisite rank and cooldown; cooldowns and use
  counters are 16-slot arrays and Jamu keeps its own timer. `SelfState` gained a trailing `job_tier` byte (protocol golden
  bytes and `CodecTests` updated). In the client the skills window is two columns (base left, specialist right) with lock
  reasons, the player frame shows the specialist title at tier 2, and 45 new procedural glyphs cover the wave-2 and
  specialist skills across all six palettes. The nine specialist mechanics that had been marked `#[ignore]` are enabled
  and passing, plus new tests for wave-2 gating, cross-class refusal, Jamu timing and the 13-skill Lv40 packet. Verified
  with Lv30/tier-2 and Lv40/tier-3 screenshots for Aegis Warden, Lattice Gunner and Windrider; full workspace suite green
  (content 30, gameserver 100, ledger 7, protocol 7, store 5) and Unity 36 EditMode tests.
- Quest direction and saved names (2026-11-03): `QuestLog` now carries a world target (`x`, `y`, `radius`, appended after
  `status`; golden bytes and `CodecTests` updated). The server chooses it per step: the listening node, the next
  wind-banner, the nearest living monster of the hunted kind (or its spawn cluster when none is up), and the turn-in giver
  once ready. The HUD prints the distance in the tracker and pulses a gold target on the minimap. Character names now
  survive restarts: the name is stored in its own Postgres column (and a side map in the memory store) instead of the
  bincode blob, so version-7 saves still load; `apply_save` restores it, the name list sends it to the client, and the
  client adopts it and writes it to `PlayerPrefs`. The verification autopilot now follows the server target through all
  six starter quests, clears mobs before a channel, uses Jamu below one third HP and takes the first turn-in choice.
  Verified by playing to quest 3 at Lv10 (shard collection) and by the new target-name tests; full workspace suite green
  (content 30, gameserver 102, ledger 7, protocol 7, store 5) and Unity 36 EditMode tests.
- Bandwidth: delta snapshots (2026-11-03). Clients still get a full `Snapshot` (a keyframe) on join, on a token reconnect
  from a new socket, on `attach` after a portal, and every 3 s (`KEYFRAME_TICKS` 60) to repair UDP loss. In between they
  get `SnapshotDelta` (protocol tag 22): only entities whose quantized position (centimetres, `i16`) or hp changed, a
  `gone` id list for what left the view, and an optional `rest` half (player max_hp/level/class/look/app, mob
  max_hp/kind/state) sent only when one of those differs. Entries are 11 bytes without rest, not 2-byte positions.
  Update-rate LOD is a flat 10 Hz cadence (`SNAPSHOT_TICKS` 2), staggered by entity id so each tick builds about half the
  clients' views. Nearest-selection ties break on entity id so a crowd does not make deltas churn. The client merges a
  full snapshot by sweeping entities it did not see (destroying them) and a delta by applying entries and forgetting the
  `gone` ids; `botclient` merges deltas the same way. Measured (`swarm 1000 20`, one zone): 362 MB / ~18 MB/s before ->
  98.9 MB / ~4.0 MB/s after, 3.66x less, 1000 of 1000 welcomed, max packet 1060 B, oversize 0, ~9.2k packets/s, tick
  p50 ~7 ms, p99 12-14 ms. New tests: two byte-cost tests (a walking entry is exactly 47 bytes on the wire total, a state
  change adds 5) and keyframe/delta/gone tests. Full workspace suite green (content 30, gameserver 108, ledger 7,
  protocol 8, store 5 = 158) and Unity 38 EditMode tests, including a mob-delta golden shared with C#.
- Specialist trials (2026-11-03): twelve Lv30/Lv40 trial quests in `story::TRIALS` (ids 3001-3006 and 3101-3106),
  one pair per class. `Step::Cast` is a new objective kind: a trial can ask for a skill by id, and `World::cast`
  reports only casts that passed range, cooldown and resource checks. Trials are gated by class, job tier (2 opens
  the vocation trial, 3 the mastery trial) and level 30/40; the class masters Larasati (Lattice), Sena (Aegis) and
  the existing Mahes/Bhaswara/Jayanti/Sutaka give and take them. Lv30 trials use the base/class kit; Lv40 trials
  ask for the tier-3 skills (1010-1012 and their parallels) so the mastery trial actually exercises the mastery
  kit. New nodes: Fractured Conduit, Gate Keystone, Crater Vent. Rewards are amulet sigils 9401-9412 (30/40
  versions). Advancing a job now points the player at their trial master. The same `Dialogue` wire message carries them,
  so no protocol or client change was needed. The Lv40 Aegis trial omits Bulwark Link because there is no friendly
  ward entity to link with yet; that step waits on a ward summon. Verified with an end-to-end test (reach, two landed
  Raking Lines, six kills, turn-in pays the sigil through the ledger) plus tier/level gating, refused-cast and
  datagram-fit tests. Full workspace suite green (content 30, gameserver 113, ledger 7, protocol 8, store 5 = 162).
- Attunement, the first equipment upgrade path (2026-11-03): `content::attune` holds the shared tables (`MAX` 7,
  per-step chances 100/100/100/100/60/40/25, grain costs, Pande fees, stat percentages 4-30), scaled by the piece's
  family tier (`grains(next,tier)`, `fee(next,tier)`). Grade is per instance: bag stacks carry `grade`, worn pieces
  carry it in a parallel `equip_grades: [u8; 11]`, and a +7 failure drops the piece to +5. New protocol messages:
  `Attune` (client tag 17), `AttuneResult` 23, `Grades` 24 (self: worn + bag), `AttuneRules` 25 (sent once on join so
  tooltips work away from the smith) and `PlayerGrades` 26 (observers see only attuned players). Save version 8 (now 9, after the mining tally) keeps
  grades across restarts; version-7 and version-8 readers migrate old saves. The Pande Mustika NPCs Wreda (Kemuning) and Karuna
  sell grain and attune at the counter. Client: the Pande shop grows a target strip under bag 1 (cycle worn pieces or
  bag items, shows next chance, grains held/needed and fee, refuses with the reason), bag cells and the equipment
  sheet show `+n` and scaled stats, tooltips add attuned lines, and a two-ring `GradeSheen` turns under any attuned
  character (silver-blue D, gold C, amber B, white-gold A) for self and other players. Bugs found while shooting it:
  the equipment sheet read `GradeAt(slot, 0)` (slot passed as the place) so only the head looked attuned; fixed to
  `GradeAt(0, slot)`. Dev switches `LEMURIAN_DEV_GRAIN`, `LEMURIAN_DEV_GRADE` and `LEMURIAN_DEV_KEPENG` let a still
  show any grade. A held note flares the wearer's ring and a snapped one gutters red. The `probe` bot takes
  `LEMURIAN_ATTUNE=<npc>,<place>,<index>`; a live run burned 40 kepeng and one grain and came back `+1`, printing
  the new `Grades` and wallet, so the whole wire path is verified outside the tests. Full workspace suite green (content 36, gameserver 128, ledger 7, protocol 9, store 7 = 187) and
  Unity 44 EditMode tests; verified against a live Pande with a screenshot of every piece at +4, with the bag, shop and strip laid out at
  1280x720 and 1920x1080. Vein-touched mobs
  (Crystal Yuyu, Slag Imp, Slag Colossus) now carry grain: 2% on commons, 10% on elites, and the colossus always
  pays 1-3, so the material also flows from play.
- Vein mining (2026-11-03): a node with no quest waiting on it now answers a 10 s channel (`World::mine_node`,
  `MINE_SECS`) and yields one Mustika Grain (`mine_done`), feeding the same `vein_stir` counter as attunement. A mined
  node rests 60 s (`node_ready`) and each account draws at most 20 grains a day (`grain_day`, keyed by token). Any
  movement, damage or death breaks the channel as before; a quest channel still takes priority and pays its quest,
  never grain. The daily tally rides in save version 9 (`grain_day`: Unix day + count), with a version-8 reader, so
  a relog cannot mine past the cap; a new day resets it. Tests
  `a_quiet_node_yields_grain_once_a_minute_and_stops_at_the_daily_cap` (yield, rest, cap),
  `moving_breaks_a_vein_channel_without_yielding_grain` and `the_daily_mining_tally_survives_the_save` cover it.
- Attunement audit fixes (2026-11-03): a read-only audit found eight issues, six fixed:
  (1) a burned grain stack used to compact the bag *before* the grade was written, so the index could land on a
  neighbouring piece (a cheap +5/+7 on the wrong item); the burn now empties the stack in place and compaction
  happens after the write (`a_burned_grain_stack_does_not_shift_the_attunement_target`).
  (2) worn grades lived only in `equip_grades`, so unequipping forgot them; the bag copy now stays in step on attune,
  equip, shield drop and unequip (`an_attuned_worn_piece_keeps_its_grade_when_taken_off`).
  (3) the attunement strip appeared at every trader and plain clicks stopped selling; `Shop` now carries `pande`,
  the client gates the strip on it, and closing a shop keeps the cached rules so tooltips keep their percentages.
  (4) selling, using or turning in an item shifts bag slots; those paths now resend `Grades` with `Inventory`
  (`removing_a_bag_stack_resends_the_grade_list_in_step_with_the_bag`).
  (5) the client priced attempts from the item level, not the server's gear tier; `ItemInfo` carries `tier` (protocol
  and codec goldens updated, Unity test covers the level-30/tier-1 sigil case).
  (6) the strip's bag target is re-found by item id after every `Inventory`, so a sale cannot leave it pointing at a
  different piece. Also: the attunement cooldown now answers with a refusal text instead of dropping the click, and
  attuning is refused while channelling. Not fixed: grain and fees still burn through the world counters rather than
  `ledger::Ledger` (the ledger tracks instance items and is not wired to bags), and two copies of one item id still
  share one grade on load — a unique instance id is needed before player trading.
- Vein node visuals (2026-11-03): every listening node is now a real place in the world, built from primitives
  (`VeinNode.cs`) from the server's node list: a broken basalt collar, 7-11 emissive crystal shards whose layout is
  seeded from the node id, a faint light ring in the ground, circling motes and a pulsing point light, so a player can
  see where the ten-breath channel goes before pressing F. The old bespoke Weeping Core orb inside `WorldBuilder` was
  buried in the Reactor Hall's solid candi tiers, and the Weeping Core (62,34) and Fractured Conduit (56,28) server
  coordinates sat inside that same building; both moved to the courtyard at (60,43) and (52,43) (tests teleport to
  the new spots), and the duplicate client orb was removed. Ash Peak's Cold Hearth keeps its own stone-bowl-and-ember
  art and is skipped by `VeinNode`, so no two visuals fight at one coordinate. Verified with screenshots at both
  courtyard nodes and at the Gate Keystone; the prompt reads `[F] Listen to the Weeping Core` beside the cluster.
  Listening nodes also get a Vein-teal cross on the minimap, so a mining stop can be found before the prompt range.
  Suite still content 36, gameserver 128, ledger 7, protocol 9, store 7 = 187; Unity 46 (two `VeinNodeTests`:
  one cluster per node with the Cold Hearth skipped, and every cluster on its server coordinate).
- Penjaga spirit slot, phase 1 (2026-11-03): the twelfth slot beside the eleven worn ones, per
  `docs/design/spirit-slot.md`. `content::spirit` owns every number: bond 0-100 with ranks at 1/50/100
  (Mendengar/Menetap/Bernama), qualifying kills +2 capped at 20/account/day, death -5 and +1 gelisah, one strain
  cleared per minute of calm, weekly rite +15 and clears strain, bind 2 grain / wake 1 / rite 1. Dwadasa
  (Atlantean) wards 25/35/45% of a blow below 30% HP every 60/45/30 s; Bara (Garudhar) brands every 4/3/3 direct
  hits for 10/10/15% of the hit per second for 3 s. The mustika is a quest item, never worn, sold or consumed;
  bind/wake/release/rite only toggle state, and every refusal spends nothing. Wire: `Spirit` (client 18),
  `SpiritState`/`SpiritResult`/`SpiritRules` (server 27-29), rules and state sent on join and every zone move; save
  version 10 adds `spirit`, `spirit_day` and `spirit_week` (v9/v8/v7 still load; a worn mustika in a v9 save is
  moved to the bag, never lost). Client: a rank-coloured medallion in the equipment sheet opens a compact panel
  with the bond bar, the people's gift, grain held, prices and Bind/Wake, Release and Rite buttons; the mustika
  tooltip names it a Penjaga vessel and shows its bond.
- Penjaga spirit slot, phase 2 (2026-11-03): the visible companion. `SpiritAura { id, vessel, rank }` (server 30)
  tells the character and the 3x3 cells around them when a companion appears, changes rank or goes away; the
  keyframe repeats it beside `PlayerGrades` so someone walking into view is repaired, and the common case costs
  zero packets. Bind, release, rite, a kill or death that crosses a rank boundary and the relog keyframe all
  announce. Client: `Game/SpiritWisp.cs` draws a small shadowless light orbiting the left shoulder, pale ice for
  Dwadasa (9206) and ember for Bara (9308), with size/brightness by rank; it is decorative, server-driven and
  survives a body re-dress. Tests: content 39, gameserver 142, ledger 8, protocol 10, store 9 = 208; Unity 60
  (codec golden for `SpiritAura`, bind/release announce, keyframe repair, rank-change announce). Not built: voice
  lines, spirit kits and a dedicated tab; spirit acts still stir the world's `vein_stir` counter, not the ledger.
- Gear icons per set (2026-11-03): `ItemIcons` now carries one palette per gear family (all 20, in `gear.rs` order)
  instead of collapsing later sets onto six colours. Six silhouette rows still keep the art cheap, but the palette
  and trim now tell Kutai from Kediri from Auric Tide at a glance; cache keys include the true family, so two sets
  that share a shape no longer share an icon. Checked with `hudshot` at families 0, 8 and 18; `ItemIconsTests`
  proves all twenty families hash to different images and every slot draws instead of falling back to loot.
- Drag and drop (2026-11-03): gear can be pulled from a bag cell and dropped on its row in the equipment sheet,
  and a worn piece can be pulled off its row and dropped on any open bag window to unequip. `GameState.DragBag` /
  `DragSlot` hold the client-side drag; `Hud.ItemFitsSlot` owns the row mapping (0-6 exact, a ring on either ring
  row, an amulet on either amulet row) so an incompatible row refuses with a log line. Valid rows glow gold while a
  bag piece is in hand, the bag window glows while a worn piece is in hand, and a ghost icon follows the cursor.
  Clicks still work unchanged, so a short click equips/uses as before; the shop does not start drags. `TooltipTests`
  pins the row mapping. Verified with `hudshot` and `LEMURIAN_DRAG=bag,7` over the spare chest (ghost and Upper row
  outlined); no automated event-level drag test yet.
- Bag rearrangement (2026-11-03): any bag stack can be dragged onto another occupied cell of any open bag window
  to swap the two positions; the target cell glows gold and bag tooltips stay quiet while a drag is held so they do
  not cover the drop target. `ClientMsg::MoveItem { seq, from, to }` is tag 19; `World::move_item` checks both
  indices, swaps, and re-sends `Inventory` and `Grades` positional data. Order is part of the save. `CodecTests`
  pins the golden bytes and a gameserver test proves the swap and rejects stale/self drops. Verified with
  `hudshot` (`LEMURIAN_DRAG=bag,0`, cursor pinned over the third cell).
- Assignable hotbar (2026-11-03): twelve slots; drag a learned skill from the Skills window (or any bar slot) onto
  another slot to place or move it. The hovered slot glows, a skill ghost follows the cursor, keys 1-4 cast the first
  four slots and clicking any slot casts it. `HotbarLayout` resolves the saved order against the server's skill list
  (unknown or duplicate ids are dropped, new skills fill free slots), swaps instead of duplicating on a move, and
  `PlayerPrefs` keeps the arrangement per client; the server never sees the layout. `HotbarTests` covers fill,
  reorder, swap, bounds and storage. Verified with `hudshot` and `LEMURIAN_DRAG=skill,101` over an empty slot.
- NPC work stations (2026-11-03): the four Drowned Gate NPCs now stand beside a trade rather than bare ground —
  Nyai Sarimah's four-post booth with a flared cloth roof, gilt eave, loaded counter, jar rack and crates; Pande
  Wreda's stone-block anvil with a bronze horn and hammer, a hooped quench barrel and a tool rack; Ki Sena's spear
  rack with two rimmed, bossed shields leaning on it; Dyah Adhisti's sloped lectern with paper, a scroll and a lit
  candle. Decorative only (no colliders), placed just off the server's NPC coordinates; checked with `gameshot`
  from inside the plaza.
- Landmark dressing (2026-11-03): the Glass Orchard is now three bronze-kerbed planting beds with low balustrades,
  crystal-fruit trees built from leaning trunks and glowing shard clusters, bronze cloche cages over saplings and
  lanterns at the kerb; the Unfinished Ring gained a paved floor, a bronze outer ring, rune spokes, rubble at broken
  pillars, a fallen lintel in the missing arc and a faceted, slowly turning shard crown in place of the old pink
  sphere; the Deserters Camp gained a cook tripod with pot and ladle, a loose crate pile, barrel, sacks, bedrolls
  and a hide lean-to; the Archive Tent gained a scroll shelf with pigeonholes, a record chest, a four-legged table
  and a reading lamp; the Whisper Pier deck received lashed cargo crates, a barrel, rope coils and a net bundle.
  `Ruins.Meru` also gained wider wall drums and shallower eaves so its tiers read as a shrine, not stacked plates.
  Checked with `gameshot` from inside each landmark.
- Pinisi and roadside dressing (2026-11-03): the Whisper Pier schooner's flat cube sails are replaced by
  `MeshKit.Sail`, a tapered gaff sail whose belly billows along X and which is duplicated with reversed winding and
  a 1 cm offset so the cloth is lit and visible from both tacks; the hull gained deck planks, side strakes,
  gunwales, deck seams, cabin roofs, a gilt stern ridge, a stern lantern and a rope coil. Every painted road now
  carries deterministic roadside props (milestone steles, cairns, driftwood, leaning fence runs, a broken handcart,
  wayside shrines with an ember and dropped cargo), placed by `Roadside` off the road centre lines and skipping the
  flooded lowland and landmark aprons. The Whisper Pier deck also gained long plank seams, cross joints, a darker
  replacement board here and there, curb beams and iron mooring cleats, so it no longer reads as one textured slab.
  Checked with `gameshot` on roads 1-3, both sides of the pinisi and along the pier deck.
  Lit, double-sided sails are cream and burnt orange; the unlit side still reads flat at grazing angles.
- Flooded terraces (2026-11-03): the fourteen random teal discs that pretended to be flooded lowland around the
  Drowned Gate are gone; three stone-rimmed basins (`FloodedTerrace`) now hold dark water just under the kerb, with
  a few paving blocks still standing in them. They read as the sea-taken lower terrace instead of paint splotches.
- Ground and grove pass (2026-11-03): palms no longer read as flat green cards. `MeshKit.PalmFrond` cuts a
  serrated pinnate silhouette out of the blade strip, and `Flora.Palm` mixes full drooping fronds with shorter,
  lifted young ones, so a crown is not one flat skirt. Open ground got a ground-cover carpet: `GroundCover` scatters
  grass meadows around the hub, lets `TerrainBuilder.FootAt` decide green tufts vs dune grass and skips paved
  ground, and welds every tuft (`MeshKit.GrassTuft`) and pebble drift into per-chunk meshes with `MeshKit.Merge`,
  so the whole carpet costs a few dozen draw calls instead of thousands of renderers. The portal light column is
  now six stacked bands fading from alpha 0.12 to 0.014 with height, so its silhouette is a glow rather than a
  glass funnel with a hard outline. Foliage also moves: `Wind` rocks a palm's crown joint, a mangrove's canopy
  joint and whole ferns on two offset sine waves phased from their world position, so a grove does not pulse in
  unison while the trunks and stilt roots stay planted. `Flora.Banana` adds a worked garden ring near the hub
  (fleshy stems, broad paddle leaves and a hanging bunch, on their own swaying crown), and palm and
  mangrove wood switched from the sawn-plank texture to plain warm bark so the built ring bands read instead of
  lumber. Roads are kept mostly clear of weeds (`Foot.Dirt` rejects 80 percent). Verified from ground level with
  `gameshot` (two shots a second apart differ on the frond edges); Unity EditMode 60/60 still green.
- Banners and faces (2026-11-03): the hub avenues got five cloth banners (`Game/Banners.cs`) on turned timber
  poles, each a `MeshKit.Banner` sheet with a swallow-tail hem whose vertices `BannerWave` flexes on two sine
  waves, phased by position, pinned at the hoist; teal, crimson and festive ochre mark the three faction moods.
  Faces were rebuilt after a close-up review: eyes were pointed Egg lenses whose tip poked through the lid and hid
  the iris behind the white, so they are now flattened EyeBall spheroids with a separate iris disc, a pupil disc
  and a specular pin; the nose lost 3.5 cm and gained a wider root; the mouth moved up off the pinched chin onto
  the wide jaw as one dark line with a lower lip (the coloured upper lip read as a moustache); the jaw profile
  keeps width through the mandible instead of meeting at a point, and the ears sit on the skin line at
  0.112 rather than inside the skull. Verified with close-up `gameshot` crops. Garments move too: `ClothSway`
  drifts a kain's hem in and out on two slow waves (weight squared from the waist so the belt stays put), phased
  from world position and applied to every `MeshKit.Skirt` in `Armor.Lower` and `Attire.Lower`; the tumpal hem
  band rides the same wave in rigid mode (`All`), so the border never drifts off its skirt. Two shots a second
  apart differ on the hem. Unity EditMode 60/60 green.
- Gulls and a generated meadow (2026-11-03): `Wildlife.Birds` puts two flocks of procedural gulls over the hub
  and the coast. Each bird is a capsule body, a head, a tail blade and two curved-blade wings on pivots;
  `BirdFlight` orbits a centre at a per-bird radius, speed and height, heads along the tangent, banks into the
  turn, bobs on a slow sine and flaps in bursts between glides. Two shots a second apart differ across the sky
  band. Terrain layer 0 for the living island is no longer the aerial `aerial_grass_rock` photo (its baked
  boulders and bare soil read as green mould at a five-metre tile): `TerrainBuilder.BuildGrass` generates a
  tileable 256 albedo and normal from value-noise patches, a fine blade streak field at integer frequencies,
  dry clumps and bare-earth scuffs, over a 6 m tile. The sand, dirt and rock layers are unchanged.
- A gamelan under the world (2026-11-03): `Music` synthesizes a 24-second bed at startup, in the same
  procedural-audio spirit as `Sfx`: two detuned low drones, a gong at the loop head and midpoint, a kempul
  answering at 6 s and 18 s, and a sparse saron melody over a D-E-G-A-B pentatonic. Struck notes carry an
  inharmonic bronze spectrum (partials at 2.76x and 5.40x). Every note's tail that runs past the end is
  wrapped into the buffer start, and the drone uses only frequencies that complete whole cycles in 24 s, so
  the loop joint is inaudible. Volume is 0.42 on its own source, under the existing master slider.
- War under the gamelan (2026-11-03): a second `Music` source holds an 8-second combat loop — a low fifth drone,
  a frame drum on most of sixteen half-second beats (a pitch-dropping body tone plus a noise skin slap) and a
  minor-pentatonic ostinato (D F G A C) where the drum pattern has air. It is silent until a blow I deal or
  take (`OnHit` in `GameBootstrap`) calls `Music.Tense()`, and a fight between others within 18 m does the same,
  so a raid down the beach is audible; it rises over a few seconds and lets go eight seconds after the last hit.
  Peak is 0.35 and the
  loop seam is under the mean sample-to-sample difference (checked by replicating the synthesis in Python).
- Faces that blink (2026-11-03): `Blink` closes the eyes of every procedurally built character — NPCs, mobs and
  the player's own procedural body — for a tenth of a second every two to five seconds. It finds the eye parts
  (`EyeW`, `Iris`, `Pupil`, `Catch`) at Start, asks each one where world-up lies in its local frame (the lathed
  eyes are turned 90 degrees and the catchlight ball is not), and squashes that axis to 6%. The lid drops in a
  third of the blink and lifts over the rest; a hash of the character's position seeds the rhythm and the next
  interval, so a crowd never blinks in unison. `LEMURIAN_BLINK=1` holds the eyes shut for a screenshot; the
  open/shut pair on Nyai Sarimah confirmed it. The VRM player body still does not blink (its eyes are baked
  into the skinned mesh), and the player's default hair style is the model's own bangs, which sit over the eyes.
- A world map (2026-11-03): `M` opens the whole zone over the game, where the minimap reaches only a hundred
  steps. The panel is a 200-unit square with a quarter grid, gold landmark diamonds, white people squares with
  names (quest givers gold), red beast dots, teal vein crosses, pulsing gold quest rings, other players in cyan,
  and the player as a white dot with a short facing line. Labels flip to the left of their dot near the right
  edge, are clamped inside the panel and are dropped rather than overprinted when they collide, which untangled
  the trader row at the Gate; the dots stay, so a crowded map still tells you where everyone is. `Escape` closes
  it, and `LEMURIAN_OPEN=map` opens it for HUD captures (`map2` shows the Gate plaza with every NPC placed).
- NPCs that watch you (2026-11-03): `Gaze` turns an NPC's head toward the local player within 5.5 m, at most 40
  degrees of yaw and 16 of pitch, aiming at the chest so nobody stares at the ground. The turn eases at the same
  rate both ways and returns to the NPC's own posture when the player leaves; it only runs when the player is in
  front of the shoulder line, because a neck that rotates backwards reads as broken. `GameBootstrap` hands the
  component the player's transform each frame and attaches it to every NPC it spawns. The Nyai Sarimah close-up
  shows her facing the camera with the player standing off to her side.
- Headcloth over the crown (2026-11-03): the Tarumanagara iket (`Armor.Head` case 1) was a 9 cm dome whose apex
  sat below the skull, so Nyai Sarimah stood with a bald pink patch above her blue wrap. The dome is now 11.8 cm
  tall and 13.2 cm wide, seated a little lower, under the same bronze torus and knotted tail; the `gameshot`
  close-up shows cloth to the crown line.
- Creator hair choice includes the model's own (2026-11-03): `Appearance.HairStyleChoices` prepends "Own" to the six
  procedural cuts, and the creator selector and its summary read that list directly, so byte 0 (the model's own
  hair, what old characters and bots carry) is now a visible, selectable option instead of being labelled
  "Cropped". The six cuts keep their numbers. Screenshot check: "Own" shows the VRM's baked fringe, which hangs
  over the eyes; the default new character is still "Cropped".
- Currency journal (2026-11-03): every kepeng credit/debit and every grain credit/burn now appends a line to the
  `ledger` journal (`Entry::Credit` / `Entry::Debit` with `Currency::Kepeng` or `Currency::Grain`). Kepeng goes
  through `mint_kepeng`/`burn_kepeng` (purses, sales, quests, shop buys, attunement fees, starter purse); grain
  enters through `add_item_why` at mining, Vein-touched drops, shop purchases and quest rewards, and leaves at
  attunement and the spirit bind/rite. Balances still live on the character and in its save; the journal is the
  audit trail, and zero-amount entries are skipped. The in-memory `kepeng_minted - kepeng_burned == wallets`
  invariant still passes, and `every_kepeng_and_grain_change_leaves_a_journal_line` checks both currencies.
  Journal is still a `Vec` in memory (no async writer or DB table yet); loading a save restores balances without
  writing credit lines, because that is not new money.
- Both starter lines proven end to end (2026-11-03): a headless `botclient` run finished Atlantean 6/6 (900 s
  ceiling, dev level 10, exit 0) and Garudhar 6/6 (1500 s ceiling, done in 9 m 20 s, exit 0): Oath of the Stone,
  Ash on the Wind's three banners, the Cold Forge channel and its waking imp wave, Refugee Strand's moral fork
  (`strand_choice`, "Bury the dead"), the Rim duel (the duelist yields; Gowa Rim-Dueler's Sash, 900 XP), and the
  Slag Colossus with both phase transitions, the 20 s lava pulse, the stone-platform shelter and the hand-in
  (Bara Mustika, 1600 XP). The run also settled several bot truths: a channel node needs a 20 m guard ring (a
  chaser entering a 14 m ring made the bot walk, which breaks the thread), a choice quest's hand-in arrives as
  dialogue `action` 3 and must be answered with `Choose`, a duel cannot kill so fleeing from it only lets the
  duelist heal at home, any body within 6 m of the current step is fought before the mark, and a duel ground
  must stand at least 2 m outside every camp's `radius + aggro` and off the walking corridor (the clansman camp
  moved to (-80, 5); test `duel_grounds_stand_clear_of_every_camps_aggro` pins the rule).
- Item instances (2026-11-03): every bag entry now carries a per-character `uid` (`ItemStack.uid`, allocated from
  `Player::next_uid`, never 0), so two copies of one definition are two pieces everywhere. The wire addresses a
  piece by uid: `ItemInfo.uid` after `id`, `Equip { uid }`, `UseItem { uid }`, `Sell { npc, uid, count }` and
  `Attune { npc, uid }`; golden bytes moved in both `protocol` and `CodecTests.cs`. Worn gear keeps its definition
  ids in `equipment` and gains the parallel `equip_uid` (plus `equip_grades`), so combat, look, set and mastery
  paths are untouched; unequip writes the bag grade back through the worn uid, never "first entry with this id".
  Save version 11 (`items: (def, count, grade, uid)`, `equipment: (def, uid, grade)`, `next_uid`) with a
  three-version read window 8/9/10: older layouts synthesize distinct uids in list order and pair each worn
  definition with the first unclaimed copy. The client's `Equipped` array now holds uids (`ItemAt`, `ByUid`,
  `FirstWornGear` compare uids), and `botclient probe` prints each piece's uid beside its grade so a restart can
  prove grades stayed on their pieces. Tests: `duplicate_grades_survive_save_and_restore_on_the_same_uids`,
  `equipping_a_duplicate_moves_only_that_uid`, `attuning_a_worn_duplicate_raises_only_its_uid`,
  `selling_one_duplicate_leaves_the_other_untouched_and_a_replay_sells_nothing`,
  `duplicate_definitions_keep_their_own_grade_through_a_save`,
  `version_ten_saves_load_with_distinct_uids_and_a_paired_worn_slot`, client `UidTests` (2). Design:
  `docs/design/item-instances.md`.
- Journal tail and async writer (2026-11-03): the ledger's in-memory journal is now a bounded `VecDeque`
  (`JOURNAL_KEEP = 16_384`) that counts what it trims, and `MemLedger::with_sink` runs any `JournalSink` on a
  dedicated `ledger-journal` thread through a bounded queue: `push` uses `try_send`, so a full queue drops that
  copy (counted) instead of stalling the tick. `JsonlSink` appends one escaped JSON object per line; the
  gameserver installs it when `LEMURIAN_JOURNAL_PATH` is set (queue 4096) and otherwise stays in memory.
  `journal_stats()` returns `(trimmed, dropped)`. Tests: `the_journal_tail_is_bounded_and_counts_what_it_trims`,
  `the_jsonl_sink_writes_off_thread_and_escapes_text`. No DB table yet.
- Player trading (2026-11-03): a direct two-player exchange, server-authoritative end to end (`docs/design/trade.md`).
  `protocol` appends seven `ClientMsg` variants (`TradeInvite/Accept/Offer/Withdraw/Kepeng/Lock/Cancel`, tags 20-26)
  and three `ServerMsg` (`TradeInvite`, `TradeState` with mirrored `TradeLine` lists, `TradeClosed`) with goldens
  both ways and a mirrored decoder in `Protocol.cs`. `world` holds `trades`/`invites` and enforces the whole rule
  set: invite within 3 m and fresh for 20 s, offer at most 8 live, unworn, non-quest bag pieces by uid, any change
  clears both locks, and a commit that re-validates alive/range/ownership/kepeng/bag-room (`fits_after`), moves
  each piece into the receiver under a fresh uid, transfers kepeng by debit+credit, journals every piece as the
  new `ledger::Entry::Pass { item, from, from_uid, to, to_uid, trade_id }`, then tells both sides. Walking past
  6 m, death, disconnect, cancel or a 3 minute ceiling closes the window and moves nothing. Client: invitation
  banner with Accept/Decline, a two-pane window (4x2 offer grid, kepeng field, lock/unlock, cancel), drag a bag
  piece onto your pane to offer and click it to withdraw, a "Trade" button on the player target frame, Esc leaves
  the table. Dev: `LEMURIAN_TRADE=<name>` fabricates a table for HUD captures. Tests:
  `a_trade_swaps_the_named_duplicates_and_journals_both_halves`, `a_change_after_a_lock_clears_it_and_commits_nothing`,
  `walking_away_or_dying_closes_the_window_and_moves_nothing`, `worn_and_quest_pieces_cannot_be_offered`,
  `a_trade_hands_over_lines_that_name_both_sides_uids`, client `TradeMessagesMatchTheRustGoldens` and
  `DecodeTradeStateAndClosed`.
- Party system (2026-11-03): a four-seat group, session-only and server-authoritative (`docs/design/party.md`).
  `protocol` appends three `ClientMsg` variants (`PartyInvite`, `PartyAccept`, `PartyLeave`, tags 27-29) and two
  `ServerMsg` (`PartyInvite`, `PartyState` with `Vec<PartyMember>` carrying id/name/hp/max_hp/level/class, tags
  34-35) with goldens both ways and a mirrored decoder in `Protocol.cs`. `world` holds `parties` (members in join
  order, `members[0]` leads) and `party_invites`: only the leader may invite, the target must be alive and free, an
  invite dies after 20 s, the party takes four, and accept re-checks the leader and the seats. Leaving (or idle
  eviction, or a portal detach) hands leadership to the next member and removes the party when the last seat empties;
  `Player::party` follows a `swap_remove`d party's new slot. `credit_kill` now pays party members within 40 m the same
  XP and quest credit (and spirit bond) while loot, weapon mastery, the road trial and the boss damager rule stay as
  they were. The roster rides to every member on change and once a second for HP. Client: `HudParty.cs` draws the
  roster under the minimap (leader diamond, 3 / 4 count, HP bars, x to leave), an invitation banner below the trade
  one, a Party button on a selected player's frame, P to invite, Y/N to answer, Backspace to leave. Dev:
  `LEMURIAN_PARTYTEST=1` seeds a roster and an invitation for HUD stills; two clients on one machine can form a real
  party with `LEMURIAN_PARTYINVITE=<name>` (invites that player once, after joining) and `LEMURIAN_PARTYAUTO=1`
  (accepts every invitation) — verified with Aria inviting Bima into a 2 / 4 roster, 2026-11-03. Tests:
  `a_party_forms_and_shares_the_kill` (XP in range, no loot to the member, no credit at 45 m),
  `leaving_hands_the_party_up_and_empties_it`, `only_the_leader_invites_and_the_party_holds_four`, client
  `PartyMessages` and `DecodePartyInviteAndRoster` (70 EditMode green, 154 gameserver green in a 234-test suite).
  Two real clients on one machine formed a live roster (`LEMURIAN_PARTYINVITE`/`LEMURIAN_PARTYAUTO`), which also
  caught a stale `server/target/release/gameserver` silently dropping the new tags.

- Skinned limbs (2026-11-03, graphics round 2c): `SkinKit.cs` makes the thigh/shin and sleeve/forearm tubes
  `SkinnedMeshRenderer`s, with the rings above each joint handing their weight to the shin/forearm bone and reaching
  it fully at the seam, so a walk, run or cast folds one continuous surface instead of two rigid capsules meeting at
  an angle. The bind pose comes from the bones' rest transforms, the tube's joint end is closed with a weighted disc,
  and plates, boots, gloves, hands, feet, weapons, torso and head stay rigid on their pivots (Garudhar iron bodies
  stay fully rigid). Verified with `LEMURIAN_POSE=walk|run|gather` close-ups and an armoured NPC close-up
  (`gameshot skinwalk/skinrun/skingather/npc`): no cracks, no separated rings. Still open: cross-fading whole poses
  (walk→run→strike), torso/waist skinning, and cloth beyond the trailing hems.

- Class matrix under GM multipliers (2026-11-03): `QUESTRUN_GM=1 tools/questmatrix.sh 900 2 3 5 6` played both starter lines
  for the four remaining classes with speed x3 and XP x10. Classes 2, 5 and 6 finish 6/6 (`The Unfinished Ring`, and
  `The Gliding Rim` twice) in 12, 3.5 and 8.7 minutes. Class 3 timed out at 4/6 with the bot still at "Defeat Ardhana Deserters
  5/8"; rerun at a 1500 s ceiling (`tools/questmatrix.sh 1500 3`, 10:55:36-11:14:08) finishes **6/6** — `Rising Water`,
  `The Weeping Core`, `Twelve Cores`, `Whisper Pier`, `House Debts`, `The Unfinished Ring`, with `done: quests=6/6
  hits=465 kills=27 still_open=[]` — so the 4/6 was pacing (the desert walk plus that kill count), not a broken step.
  Every class now completes both starter lines under GM.
  The mirror-tree server work (item instances and player trading) was copied back to the main tree afterwards and
  `cargo test --workspace` passes all 231 tests.
- Blows land in the camera (2026-11-03): `GameBootstrap.ShakeCam` sets a decaying jolt that `UpdateCamera` applies as
  Perlin offsets along the camera's own right and up axes, so the strongest blow wins and overlapping hits do not stack.
  Taking a hit shakes 5.5 cm plus a little per point of damage; landing one nudges 3 cm and a kill 7.5 cm.
- A struck body flashes (2026-11-03): `HitFlash` tints every renderer of the victim toward warm white for 0.16 s
  (squared falloff, 0.8 for a hit and 1.0 for a kill) through a `MaterialPropertyBlock`, so shared materials are never
  touched and only the body that was hit lights up. It tints both `_BaseColor` (URP Lit) and `_Color` (MToon). The
  driver is added lazily by `HitFlash.Fire` from `GameBootstrap.OnHit`, and `LEMURIAN_FLASHTEST` (`1` nearest body,
  `me` the player) holds it lit for stills.
- Boots scuff the ground (2026-11-03): the player raises `Vfx.Dust` motes on every non-stone step, tinted to the
  surface (`DustTint`: sand, dirt, ash, grass), and nearby mobs within 20 m raise two motes every 0.42 s with no sound
  so a camp fight is not a stampede. Dust motes use their own low gravity (`Spark.G`, 1.1 m/s² against a spark's 9) so
  they hang and spread instead of raining. Step cadence now follows distance covered — `(0.85 + 0.08*speed)/speed`
  clamped to 0.18-0.5 s — so a run patters faster than a walk. Checked with `LEMURIAN_AUTOWALK` stills: pale puffs
  trail the trailing boot on grass; the first pass was invisible and the tint was raised (additive motes need more than
  the surface albedo).
- Kains and drapes trail the walk (2026-11-03): `ClothSway` and `Drape` measure the wearer's root velocity (the root,
  not the pelvis, so the gait's swing is not mistaken for travel), smooth it, and shift the hem or tip against travel
  by 1.1-1.6 cm per m/s, capped at 6-8 cm so the cloth cannot leave the body, with a small speed lift in the skirt.
  The idle breathing wave is unchanged.
- Procedural bodies bend at the knee and elbow (2026-11-03): `Character.Build` hands its `Shin` and `Fore` pivots to `ActorAnim`
  as `KneeL`/`KneeR`/`LLower`/`RLower` (the Ash Strider does the same), and `Simple` drives them: shin flexion follows the same
  `Knee` curve the VRM rig uses, arms carry a 12-46 degree elbow, and the body rises over the planted leg instead of over the
  widest stride. Idle procedural bodies also get a slow head look-around (`ActorAnim.HeadBase`), and `Gaze` lays its
  player-tracking turn on top of that posture instead of replacing it. Unity EditMode stays 68/68.

- World-boss pit slice, steps 1-5 (2026-11-08): the two world bosses are now open-world pit encounters scaled for
  40+ players (`docs/design/world-structure.md` §5). **Content:** `PitDef` on `MobDef` (hp per player, participants,
  min group, regen and under-manned regen, arena radius, active window, minimum share, rare and bonus slots, bad-luck
  kills). Dwadasa base 18 000 HP, +900 per active player, arena 60 m, 4 rares; Slag Colossus 22 000 / +900, arena
  70 m, 5 rares; both min group 20, 0.5 %/s regen (3 %/s under-manned), 0.5 % minimum loot share. The per-player
  figure was first guessed at 1 800/2 200 for a 35 DPS player and then measured down: sustained kit DPS is bounded
  by FP regen (2/s in combat against 8-25 FP skills), so a geared level-10 player holds about 20 DPS, not 35.
  **Protocol:** mob HP and max HP are `u32` (23 B mob state, 13 B delta, 7 B rest), `MobRest` carries packed
  phase/enrage, new `MobCast` telegraph message, `Zone.arena`. Both golden-byte tests updated; server, client and
  bots must deploy atomically (no version handshake). **Server:** per-player damage ledger (damage, hits, last
  tick) plus per-race totals replaces the 8-damager cap; grow-only HP scaling recomputed once a second from
  players active inside the arena, and also on the first blow from a new contributor so a synchronized alpha
  strike cannot delete a base-HP spawn before the once-a-second tick counts it (found by the 100-bot load run:
  300 casts in a few ticks killed the 22 000 HP Colossus with `participants=0`); continuous regen in combat;
  arena leash and arena-range hit rejection; `pit_pulse` (renamed from `lava_pulse`) emits `MobCast` with a 3 s
  warning and shelters on the safe platforms. **Loot:** one `pit_loot` per
  kill instead of a full boss drop for every damager — consolation (kepeng + grain) for every qualifier at 0.5 % or
  the race's top dealer, weighted rares without replacement, bonus rares to top hit counts, and a bad-luck guarantee
  on the fifth unlucky kill (`Player::pit_luck`, session only). **Client:** top-centre boss bar with phase pips,
  enrage state and add count, growing ground telegraph from `MobCast`, arena ring, phase banner with camera shake and
  a short hit-stop, and Kemuning's four safe platforms drawn as stones matching the server coordinates. Tests: 169
  gameserver green (new pit scaling, alpha-strike scaling, loot, bad-luck, arena and pulse tests; quest-line bot
  assertion 5/6 by owner decision), 101 EditMode green.

- World-boss pit slice, step 6 — `pitbot` load test (2026-11-08): the bot steering helpers moved to a
  `botclient` library crate (quest-line bot still green) and a new `pitbot <bots> <seconds> [kind]` binary drives
  one UDP socket per bot, retries Hello through the 50-per-tick join guard, merges full snapshots and deltas like
  the game client, camps the stone that shelters from the pulse (centre when the kit reaches from it, nearest
  edge when only the edge reaches, chase for melee kits), presses the whole base kit, drinks Jamu under 70 %,
  backs off under 30 %, and counts hits/damage/kills/pulses/rares, boss max HP growth and shrinks. Measured with
  `LEMURIAN_DEV_LEVEL=10 LEMURIAN_DEV_GEAR=5 LEMURIAN_DEV_WTYPE=3`: 5 bots / 120 s — no kill, HP never falls
  below 18 000 (3 %/s under-manned regen out-heals it); 50 bots / 150 s — one kill in ~51 s, `max_hp` grows
  18 000 → 63 000, 6 rares, no shrink; 200 bots / 180 s — `participants=200`, `max_hp=198 000`, one kill, tick
  p99 2.8 ms; 100 bots / 180 s on the Slag Colossus (kind 14) — `participants=100`, 22 000 → 112 000, one kill,
  7 rares. The server logs one `pit kill zone=… kind=… participants=… max_hp=… contributors=… qualifiers=…
  rares=…` line per kill for the harness. Steps 7-8 (weapon polish, graphics pass 2) still open.

- World-boss pit slice, step 7 — weapon-holding polish (2026-11-08): one `WeaponProfile` per class is now the
  single source of truth (two-hand flag, primary hand, rest/stow TRS, off-hand `Grip2`, per-hand `HandGrip` for
  fist/index/thumb, trail width, attack clip), replacing the scattered `wtype` switches in `WeaponKit`,
  `Character`, `VrmBody` and `ActorAnim`. Sockets have names (`Socket_Weapon_R`, `Socket_Weapon_L`,
  `Socket_Sheath_Back`, `Socket_Sheath_Hip`) and are reused on rebuild instead of stacked; socket scale comes from
  body height, `Clamp(height/1.7, .85, 1.15)`. A hand weapon is built at the socket and a hidden copy waits at the
  stow mount (`StanceItem`/`SheathItem`); a rig weapon moves between the chest carry and the back pose instead of
  disappearing, and bodies spawn stowed then draw 0.22 s later. The sword is one-handed again for both the client
  profile and the server `two_handed` rule (shield stays), while knife/shield/rest of the classes keep their
  two-hand carries. Rig bodies solve both hands with the two-bone IK and a per-class grip mode (hilt at the chest,
  mixed shaft, hanging carry); procedural bodies get the same off-hand solve through a wrist `HandAnchor`. Bow is
  the one left-handed class: the rig turns toward the aim point, the string nock pulls back 0.22 m over the draw,
  and a nocked arrow (shaft, head, fletching) appears at a fifth of the draw and vanishes at the loose. Type 7
  (`WT_SPECIAL`) gained a profile, raised port carry, `Tip` anchor, aura, attack/cast timelines and its own sound.
  `Pose.BlendMask` formalises gait-vs-action masking (trunk, arms, head weights) and `AttachSocket` resolves prop
  anchors (hands, forearms, head, chest, back, hip, weapon tip/muzzle) without hunting transforms by name.
  Weapon visuals are cached per `(type, family, fx)` and attack strips stretch to the server cooldown. Fixed the
  `CreatorStage.KitLook` weapon-byte off-by-one. New EditMode `WeaponKitTests` (11 cases) cover the profile table,
  reach clamp, socket reuse, stow mount choice, body scale and blend mask: 112/112 green. Verified with stills on
  all eight classes (sword one-handed, staff/spear/mace/special two-handed, bow draw with nocked arrow, knife with
  shield, bow stowed across the back out of combat).

- Map-graphics pass 2, step 8 (2026-11-08): Linear color space, soft shadows, runtime terrain detail grass,
  height fog, SSAO, stars and scatter density.
  - **Linear** (`ProjectSettings.m_ActiveColorSpace: 1`) with the URP HDR path and ACES, which is what the
    pipeline was authored for; the shot set (day/dusk/night) was re-tuned after the switch rather than before.
  - **Soft shadows** enabled (`m_SoftShadowsSupported: 1`); the sun asks for `LightShadows.Soft` above 2° of
    elevation, and `Lemurian_URP.m_ShadowDistance` is now the one owner of the distance (HUD no longer writes it).
  - **Terrain detail** (`TerrainBuilder.BuildDetail`): four `GrassTuft` prototypes (9/12/7/8 blades, 0.26-0.46 m)
    in four greens plus a dry-dune variant, `SetDetailResolution(512, 16)` over the 300 m terrain (0.586 m cells),
    vertex-lit instanced prototypes at 55 m. Density is `grass w0 × patch noise × hub falloff`, so the tufts thin
    out past ~40 m from the hub instead of stopping at a hard radius, and the layer skips cells under the sea plane
    (`y < -0.8`) so no grass grows out of open water. The ash zone builds no detail layer. `Terrain.drawInstanced`
    stays **false** — with it on, the runtime terrain + script material combination renders nothing at all.
  - **Height fog** (`Lemurian/HeightFog` + `HeightFog.cs` + URP `FullScreenPassRendererFeature` on
    `Lemurian_Renderer`, injected before post): exponential height density integrated in closed form along the
    view ray (`D·exp(-(y-base)/k)`), plus a thin distance term, distance capped at 420 m so the 1.6 km sea plane
    cannot saturate, and the sky left to the skybox by skipping pixels whose depth is 0. `DayNight` writes the
    horizon colour and the day factor every frame; the ash zone holds a fixed warm dust palette (there is no
    `DayNight` there); the creator stage disables it. The pass does **not** fetch the color buffer: it
    alpha-blends the mist (`Blend SrcAlpha OneMinusSrcAlpha`, `ColorMask RGB`), which is the same
    `lerp(scene, fog, amount)` without the color copy. That is because under Render Graph here the feature's
    source texture samples as a uniform grey (proved with a solid-red, depth, UV and color-buffer debug pass) —
    with `fetchColorBuffer: 0` the pass is also cheaper. `RenderSettings.fogDensity` dropped to 0.0007 (0.0012 in
    the ash zone) so the built-in fog no longer doubles the haze, and the dead `fogEndDistance` HUD line is gone.
  - **SSAO** retuned from radius 0.035 / intensity 3 to radius 0.8 / intensity 2 for a 300 m world.
  - **Stars** stay as the single soft-quad mesh: the sky shader draws no stars of its own, so there is nothing to
    de-duplicate; the 0.45-1.5 m quads read as points at 720p (checked at night).
  - **Scatter density**: plant shapes are now built once per kind and shared (`Flora.Shapes`): five trunk
    segments modelled one metre long and stretched on each instance, five ring tori, the two frond lengths, the
    coconut lathe, two mangrove crowns, six banana-blade variants and the fern blade. Before, each of the 150
    palms minted its own ~24 meshes and every mangrove/banana/fern its own set. The scatter budget went from 150
    to 260 plants over 2,400 tries, and `FarCull` switches a whole plant's renderers off past 165 m and back on
    inside 95 m — hysteresis so nothing strobes on the line, checks staggered per plant by position, and the
    renderer list gathered on the first frame because the pieces are attached after the component.
  - Verified with `gameshot` at day, dusk, night and in `Pos Bara` (ash), plus a fog-mask debug pass showing the
    haze rising with distance and never touching the sky, and palm/grove close-ups (`gfx_palm2`, `gfx_scatter3`)
    after the scatter cache. Unity EditMode 112/112 green.

## 5. Known gaps and bugs (fix or schedule)
1. Visuals still below our target. The procedural bodies (every NPC and mob, and the player when `LEMURIAN_NOVRM` is set) now fold at real joints: the shin and forearm pivots are handed to `ActorAnim`, so the stride bends the knee on the swing leg, carries a soft elbow, and the body rises over the planted leg instead of over the widest stride; idle bodies look around on their own slow cycle (`ActorAnim.HeadBase`, which `Gaze` builds its player-tracking turn on top of). Kains and drapes now trail the walk (`ClothSway`/`Drape` follow the root's velocity), a struck body flashes white (`HitFlash`) and boots scuff dust; what is still missing is real skeletal skinning, so sleeves, sashes and scarves hold their shape and there is no blending between poses. Environment detail is in for the Drowned Gate, Reactor, outpost plazas, the four Gate NPC work stations, the Glass Orchard, Unfinished Ring, Deserters Camp, Archive Tent, Whisper Pier and its pinisi, and the six painted roads; the Gate towers (`Ruins.Candi`: moulded base/body/cornice tiers, reliefs, doorway, pilasters, bell finial), lantern posts (`Ruins.LanternPost`: bronze collar, ferrule, turned ring) and the pier (`WhisperPier`: seams, replacement boards, curb beams, iron cleats, rails, cargo, lanterns, carved gateway) are detailed too. Footsteps follow the surface (sand, grass, dirt, stone, volcanic cinder) and the gamelan raises a war layer while blows land.
2. Equipment: drag and drop is in for bag to worn, worn to bag and bag-to-bag rearrangement (the order is saved); the Penjaga spirit slot is in (phases 1-2: rules, panel and a visible companion; no voice lines). Upgrading (attunement) and Pande selling are in. Gear icons are procedural and now per-set (20 family palettes over six silhouettes). Tooltips compare against the worn piece and kingdom sets pay at 2/3/5 pieces. Kepeng and grain changes are journaled in `ledger`; the journal tail is bounded and an optional JSONL sink writes off-thread (`LEMURIAN_JOURNAL_PATH`), with no DB table yet. Items now have per-character instance ids, so duplicate copies keep their own grade through save, wire and UI.
3. Tick at 1000 bots is p50 5.7-6.5 ms, p99 7.7-9.2 ms, so the < 10 ms target holds with margin under a 1000-bot one-zone
   swarm (the join storm no longer blows the budget either: name arrivals/departures are batched once per tick, so the
   1000-join benchmark has zero ticks over 40 ms). Delta snapshots plus a 10 Hz staggered cadence cut the 1000-bot 20 s
   run from 362 MB (~18 MB/s) to 98.9 MB (~4 MB/s steady); a crowd-adaptive stride (6.7 Hz once a zone passes 400
   players) and a leaner view build (direct grid indexing, squared distance, and a vector seen cache) bring it to
   76.1 MB, snapshot build 3.6-3.8 ms, encode 0.24 ms, max packet 1060 B, zero oversize. A 120 s soak holds RSS
   flat at 51.0-51.2 MB; after the join-storm bucket (p99 23 ms) p99 settles at 5.5-6.1 ms. Next scaling cost is still the tick's own CPU (mob AI and per-client view building).
4. Both starter lines are proven end to end by the headless `botclient` (see the milestone log); what is still
   unchecked is the UI a human sees. The Unity client has only been exercised through quest 1 (autopilot): the
   channel bar, the pier echo, the duel banner/yield line and the lava-pulse warning/shelter still need a play
   check by the owner. The class matrix under the GM multipliers now finishes all six classes 6/6: 2, 5 and 6 did so
   at a 900 s ceiling, and the class-3 rerun at 1500 s (10:55-11:14) finished all six quests — its earlier 4/6 was
   pacing (the desert walk plus the deserter count), not a broken step. The play check that still needs a human is
   the client UI on the second half of each line, not whether the line is completable.
5. Persistence is Postgres only (no sqlite). Reconnect is in: a silent UDP gap makes the client say hello again and the server resumes the live body by token, but only for the same server run (a restart without a database starts everyone fresh).
6. HUD uses OnGUI; the world map is in (key M) and trading has a window (target a player, press Trade). A party forms with invite/accept, a roster with HP, and shared kill/quest credit within 40 m (`docs/design/party.md`); there is no party chat channel. Equipment drag and drop exists, including bag-to-bag rearrangement; window repositioning does not. Zone chat exists (plain text, one line every second).
7. Dev switches exist, never ship them enabled. Server: `LEMURIAN_DEV_SPAWN`, `LEMURIAN_DEV_LEVEL`, `LEMURIAN_DEV_GEAR` (also drops one unworn next-tier chest in the bag, for tooltip screenshots), `LEMURIAN_DEV_GRADE` (0-7 on every worn piece), `LEMURIAN_DEV_GRAIN` (Mustika Grain count), `LEMURIAN_DEV_KEPENG` (wallet) and `LEMURIAN_DEV_SPIRIT` (bond 0-100; puts the people's mustika in the bag and binds it for spirit screenshots and probes), and the headless-test multipliers `LEMURIAN_GM=1` with `LEMURIAN_GM_SPEED` (default 3, 1-20) and `LEMURIAN_GM_XP` (default 10, 1-1000), which scale player movement and every XP award so a verification run is not spent walking or grinding; `QUESTRUN_GM=1` passes them through `tools/questrun.sh`. Client: `LEMURIAN_CLASS`, `LEMURIAN_CAM` (`yaw,pitch,dist` or `yaw,pitch,dist,x,z` to park the camera on a world point), `LEMURIAN_HELP`, `LEMURIAN_AUTOPLAY`, `LEMURIAN_OPEN` (`inv,eq,quest,auto,skills,map` opens those panels at start), `LEMURIAN_FOCUS`, `LEMURIAN_BLINK` (1 holds NPC eyes shut for a blink comparison), `LEMURIAN_MOUSE` (pins the cursor at virtual canvas x,y so hover-only UI can be shot), `LEMURIAN_DRAG` (`bag,index`, `slot,index` or `skill,id` holds a drag open for screenshots), `LEMURIAN_SHOT`, `LEMURIAN_CHAT`, `LEMURIAN_TRADE` (`<name>` fills the trade window from the bag for a still), `LEMURIAN_VFXTEST` (1 all VFX, 2 burst, 3 ring, 4 bolt, 5 flash), `LEMURIAN_FLASHTEST` (`1` holds the hit flash on the nearest body, `me` on the player, for stills), `LEMURIAN_AUTOWALK` (walks the body forward on its own so footfall dust and cloth trail can be caught in a still), `LEMURIAN_IMPACTTEST` (a weapon type 0-6 picks one hit mark, empty lays out all seven), `LEMURIAN_DEV_WEAPON` (0-6 forces that weapon type on the player, for cast and attack stills), `LEMURIAN_POSE` (`walk`, `run`, `windup`, `strike`, `gather`, `release`, `dead`, `hormat`, `wave`/`cheer`, or any `PoseKit` clip name such as `cast`, `attack_light`, `attack_heavy`, `attack_thrust`, `attack_shoot`, `ward`, `cast_mend`, `look_left`, `look_right`, `look_up`, `look_down`, `fist_check`: freezes a pose for screenshots; `LEMURIAN_POSET` 0..1 picks the time in the strip), `LEMURIAN_POSVIEW` (`gapura` or `bara` builds that outpost set in the current zone for a still), `LEMURIAN_PARTYTEST` (seeds a roster and an invitation so the party HUD can be shot alone), `LEMURIAN_PARTYINVITE` (invites the named player once after joining; two clients on one machine, for a real roster) and `LEMURIAN_PARTYAUTO` (`1` accepts every party invitation, answering the other side of that check).

## 5b. Owner feedback (graphics and equipment), 2026-11-01
The owner compared the client with a 2010-era reference point: textured rolling terrain, detailed armored characters, a camera close enough to see them, ornate silver HUD frames and skill icons. Our flat-shaded primitives look worse. New top priorities:
1. Graphics foundation: URP with bloom/tonemapping/grading, real Terrain with PBR textures (Poly Haven, CC0), textured structures, closer camera.
2. Equipment system with modular visible armor: `docs/design/equipment.md`.
3. Ornate HUD frames and procedural skill icons.

## 6. Roadmap (do in this order)
1. Graphics round 2b: faces now have seated eyes with iris, pupil and specular pin, a short nose, a single mouth line over a lower lip, a mandible with width, and ears on the skin line; they are still primitives with no expression and flat tab ears, but they blink (`Blink`, every two to five seconds) and NPCs turn their heads to watch a nearby player (`Gaze`). The player's VRM body can choose "Own" hair in the creator, whose baked fringe hangs over the eyes; the default is the procedural Cropped cut, and the VRM body's eyes cannot blink until the model is edited. Kains drift with `ClothSway`, and while walking their hems trail the body; sleeves, sashes and scarves are still rigid. The outpost gate, tents, stall, plaza props, lanterns, the four Gate NPC stations the orchard, ring, camp, archive, pier cargo and the six painted roads with their roadside props are detailed. Environment detail is largely done — the Gate towers, lantern posts and pier are no longer stepped boxes — and the procedural bodies now bend at the knee and elbow (the shin and forearm pivots feed `ActorAnim`) with an idle head look-around and trailing hems; what remains is real skinning — cloth that deforms with the limb under it, and blending between poses — which needs a skinned rig rather than more pivots. The orchardist's hat no longer has hair tufts through the brim: `Character.Build` takes `showHair`, and Empu Wirasana is built without hair under the wide hat (checked with `gameshot` close-ups).
2. Equipment polish: per-set gear icons are in (20 family palettes over six silhouettes). Attunement and every grain source (Pande stock, Vein-touched drops, vein mining, daily cap saved) are in, listening nodes are visible crystal outcrops (Weeping Core and Fractured Conduit moved out of the Reactor Hall's solid tiers), and the Penjaga / fire-bond spirit slot is in phases 1-2 (`docs/design/spirit-slot.md`), drag and drop is in for equipment (bag to worn, worn to bag and bag to bag), and player trading is done server to UI (`docs/design/trade.md`). Kepeng and grain changes now leave ledger journal lines; the journal tail is bounded and `LEMURIAN_JOURNAL_PATH` turns on an off-thread JSONL sink. Item instance ids are done (`docs/design/item-instances.md`: per-character uid, save v11, uid-addressed equip/attune/sell), which unblocks trading.
3. Scaling: delta snapshots, keyframes and a 10 Hz staggered cadence are done (3.7x less bandwidth). Next is tick CPU:
   cheaper interest management and staggered mob AI, then a second zone process once one world is full.
4. Persistence is already Postgres (`store`, `DATABASE_URL`), not sqlite, and the chosen name now survives a restart. Remaining: prove resume after a real server restart (same-run token reconnect and DB load both exist). Attempted 2026-11-03: Docker Desktop cannot start its backend on this machine (`accept ... httpproxy.sock: too many open files`; launchd `maxfiles` soft limit is 256), so the live-DB proof waits for a working Postgres. The in-memory save/load path is already covered by `saved_characters_come_back_with_progress_gear_mastery_and_flags`.
5. Lemurian and Nagari races; Tide War prototype. Specialist jobs (Lv30/40) and their twelve trial quests are
   implemented per `docs/design/advanced-jobs.md`; the frame/Siege layered kit and per-job art are still open.
6. Party system, smallest fair set: invite/accept with server-side party state (cap 4, inviter = leader), shared
   kill and quest credit for members in range, and a roster with HP — **done** 2026-11-03 (`docs/design/party.md`).
   Still open on this line: a party chat channel, and tuning boss pressure for a full group. The slice design keeps
   both L10 finales party-optional (1-4 players), so tune boss pressure before making a group required; boss damage
   already credits every player who damaged it.

## 7. Working notes (lessons, so they are not relearned)
- `cargo build --release -p botclient --bins` builds `probe`, which joins with `LEMURIAN_TOKEN=<decimal>` (plus
  `LEMURIAN_CLASS`) and prints what the server restored (SelfState, items, quest log, wallet, bags, equipment,
  grades); use it to compare a character before and after a restart. `LEMURIAN_ATTUNE=<npc>,<place>,<index>` makes
  it send one attunement after the first SelfState, so a live upgrade can be checked without the client. `LEMURIAN_MINE=<node>`
  sends one node interact instead; run the server with `LEMURIAN_DEV_SPAWN=<node x>,<node y>` first (a live run at the
  Weeping Core yielded a grain after the 10 s hold, confirmed by the probe's notices and inventory).
  `LEMURIAN_SPIRIT=<0|1|2>` sends bind/wake, release or the weekly rite once `SpiritRules` arrives; run the server with
  `LEMURIAN_DEV_SPIRIT=<bond>` and `LEMURIAN_DEV_SPAWN=<site x>,<site y>` first. A live run at the Weeping Core bound
  the Dwadasa Mustika (ikatan 1, bound) and a second at bond 63 said the rite (ikatan 78, grain spent), with the
  `SpiritState`/`SpiritResult` lines printed by the probe. The probe also prints `spirit aura id/vessel/rank`, so a
  live companion can be checked without the client.
- Quest verification without the client: `tools/questrun.sh <class> [seconds]` builds, starts a fresh server, and
  runs one bot through that race's line; exit 0 means all six quests finished in one run. `tools/questmatrix.sh
  [seconds] [class...]` runs several classes in sequence and writes `/tmp/questmatrix/summary.txt`. Both kill any
  running gameserver (one UDP port, clean world), so never run them while a bot or a screenshot is using the server.
  `QUESTRUN_LEVEL=<n>` starts the server at that level for a late-quest check; that proves the step, not the pacing.
- `hudshot.sh` and `gameshot.sh` launch the **existing** `build/Lemurian.app`, not a fresh one: after any client change
  set `REBUILD=1` or the screenshots show the old HUD (this cost a long false-alarm hunt where the server was right and
  the stale app was wrong). The tools now say so and can rebuild. The same trap sits on the other side: the app spawns
  (or the scripts use) `server/target/release/gameserver`, which is only as new as the last `cargo build --release`.
  After a wire change, rebuild the release server before any two-client check — a stale binary silently drops unknown
  ClientMsg tags (`bincode` decode returns `None`), which looked exactly like "the invite is never sent".
- Git identity: author email must be `rino.alpin@gmail.com` (never the account email). Commits end with the Co-Authored-By line from the session reminder.
- The Unity editor install was once corrupted by a full disk (missing Frameworks/Info.plist). Fixed by reinstall in Unity Hub. Check `df -h` first when anything times out.
- `~/Documents` is iCloud-synced: with a full disk, files become "dataless" and reads time out. Keep the repo in `~/dev`.
- `git rebase --abort` was denied by the permission classifier; the owner ran it. Do not retry denied destructive commands; ask the owner to run them.
- `ps` RSS for the server is misleading on macOS; do not report memory from it.
- bincode layout: enum tag u32, String/Vec length u64, u16/u8 raw. Hex of a u32: write little-endian (3000001 = c1c62d00).
- Unity 6: `GetInstanceID` is obsolete; scripts need `Lemurian.asmdef` so the test assembly can see them; use `FindFirstObjectByType`.
- Unity CLI at `~/.unity/bin/unity` exists but driving a live editor needs the `com.unity.pipeline` package; headless batch mode + player build + screenshots is what we use.
- Tests for `World` private API live inside `world.rs` (`mod tests`), they teleport the player and call `hit_mob` directly.
- Screenshots: when the Mac display is asleep or locked, OS window capture fails ("could not create image from window", window not onscreen). Use `tools/gameshot.sh name class "x,z" level "yaw,pitch,dist" outdir [gear family] ["focus name"]`: it renders the 3D view from inside the game (`LEMURIAN_SHOT`), HUD excluded; `LEMURIAN_FOCUS` locks the camera on a named NPC or mob (it can still be blocked by walls). Window capture: `tools/shot.sh name class "x,z" level "yaw,pitch,dist" outdir` launches `build/Lemurian.app` with dev switches and captures its window by PID (kill apps with `kill -9`; a plain `pkill` leaves the old window listed and later captures fail). Helpers are in `tools/` (window lookup by PID via JXA).
- URP assets are created from script (`Lemurian/Create URP Assets`), so the pipeline has no default terrain material: `TerrainBuilder` assigns `Universal Render Pipeline/Terrain/Lit` explicitly (magenta terrain otherwise). Shaders found by name at runtime must be listed in `BuildScript.IncludeShaders`.
- Poly Haven API: `https://api.polyhaven.com/files/<id>` gives direct URLs (`Diffuse`/`nor_gl` at `1k`/`jpg`); textures load via `Resources/Tex/<id>_d.jpg` and `_n.jpg` (normal maps set by `Editor/TextureImport.cs`).
- Never open a file for writing before reading it in the same expression (`open(p,"w").write(open(p).read())` truncates it). Seen once with `tools/gameshot.sh`.
- Unity 6: `Object.GetInstanceID()` is an error (CS0619): use names or your own ids for cache keys.
- Naming: take inspiration from old Indonesian kingdoms (memory `naming-indonesian-history`). No real sacred figures.
- Water (round 2b): `Game/Water.cs` WaterKit.Plane = procedural tileable ripple albedo + linear normal map on URP Lit, scrolled by WaterFlow via MaterialPropertyBlock. Lesson: normal map texture must be created linear (`Texture2D(.., true, true)`); Lit smoothness above ~0.5 plus bright albedo blew the sea out to neon cyan. Still flat colour: Lagoon disc (Ghost), Ash Peak sea, no foam yet.
- Day-night (round 2b): `Game/DayNight.cs` on the Kemuning sun, 12 min cycle, sun arc + warm dusk + dim blue night, star dome, lagoon dimmed. `LEMURIAN_TIME=0..1` freezes the phase for shots (0.25 noon, 0.5 dusk, 0.75 midnight). Ash Peak keeps its fixed ember sky. Known: sand shows a bright grazing-angle sheen at night; stars are small squares.
- Poses (round 2b): `ActorAnim` attack = wind-up (arm up, lean back) then strike; `Die()`/`Dead` topples the visual backwards (players on server Died, mobs removed at <=25% HP linger 1.3 s while falling). Not yet eyeballed in a screenshot (needs a mid-fight capture); autopilot run clean.
- Ruins (round 2b): `Game/Ruins.cs` lathe pillars (plinth, entasis shaft, rune collar, bracket capital), broken stumps with fallen drum, carved lintels; used by the Unfinished Ring and Dwadasa ring segments. Meru crests now carry ribs and a heavy rim, and `Ruins.TieredRoof` gives halls tiered pyramids with eave boards, hip ridges and upswept tips (Ash Peak aerie, cold forge). Remaining: carved reliefs on the drums, doorways.
- Round 2b buildings: `Ruins.Meru` (tiered flared roofs), `Ruins.Tent` (canopy, door, trim, ropes) now used by the Ring, Deserters camp, Archive tent. Still blocky: Gate towers (stepped boxes + pyramid caps), Reactor/Lantern props, pier. Flooded-lowland discs darkened to match the new sea.
- Gate (round 2b): `Ruins.Candi` moulded tiers + niches + bell finial for the Drowned Gate halves; shoal pillars now `Ruins.Pillar`. Still blocky: Reactor, lantern posts, pier, Ash Peak buildings.
- Reactor hall now `Ruins.Candi` terraces; workshop uses `Ruins.Post` + `Ruins.Roof`. Candi cornice sits inside the wall so tier tops stay stone. Still plain: pier planks/bollards, Glass Orchard ribs, lantern posts, Ash Peak buildings.
- Races look different without armor (owner feedback): `Game/CharacterBody.cs`. Atlantean classes 1-3 = Human; Garudhar classes 4-6 = Iron "forge-born" living metal, visor face, ember core, plated limbs; Elf body (long swept ears, slender, long hair) built for the Lemurian race, selectable now with `LEMURIAN_RACE=1` for shots, not yet bound to any class/NPC. Lore reading: Garudhar "do not trust a machine that never lived", so their iron bodies are grown and alive, not built. Camera: right-drag orbit (pitch -25..88), scroll zoom 1.6..45 m.
- Owner decision: do NOT ship third-party character assets; Quaternius packs (CC0) kept only as a proportion reference in `assets-src/` (gitignored) and an extracted copy in the session scratchpad. Reference notes: ~7.5 heads tall, V-taper torso, broad deltoids, brow ridge and jaw defined, layered hair chunks. Bodies stay procedural (`CharacterBody.cs`: muscle-bulge limbs, pecs, spiky hair tufts, bigger eyes). Honest gap: still doll-like next to the reference (face detail, hair, armor layering, dynamic pose).
- VRoid pipeline (owner-made character): `StreamingAssets/Characters/Atlantean_Male.vrm` (VRM 1.0 from VRoid Studio 2.16, made via screen automation: `osascript -l JavaScript` CGEvent clicks + `screencapture`, needs Accessibility permission for the host app). Loaded by our own `GlbLoader.cs` + `MiniJson.cs` (no UniVRM: git packages were refused by the permission classifier, and not needed). VRoid materials are KHR_materials_unlit so they load as URP Unlit and `VrmTint` scales them with `DayNight.Day`. `VrmBody.cs` builds the player (hips-height scaling, A-pose relax, ActorAnim.WorldSwing). `LEMURIAN_NOVRM=1` forces the procedural body. License on the VRM is VRoid default (creator only, non-commercial): owner must decide before any release.
- VRM integration (round 2): armor and weapon ride on pivots parented to VRM bones (`VrmBody` + `Character.Dress`), template parsed once and cloned (`VrmBody.Instance`), only players use it (`allowVrm`), NPCs keep the procedural body. Gaps: armor is boxy over the anime body and the weapon pose needs tuning; one body only (male, blond); no female/elf VRM yet; walk/attack animation on the VRM not eyeballed (autopilot 45 s clean, 0 exceptions); 36k polygons per player (use VRoid "Reduce Polygons" if crowds lag).
- VRoid bodies are now NAKED bases (owner rule: armor is attached in-game, never baked into the model). `Atlantean_Male.vrm` (bronze skin, dark hair, teal eyes) and `Garudhar_Male.vrm` (warm-brown skin, crimson mane, ember eyes) are used for classes 1-3 and 4-6. Backups for editing: `assets-src/vroid/garudhar_male_base.vroid`, `scratch_longhair.vroid` (the Atlantean base was not saved as .vroid). VRoid screen automation helpers live in the session scratchpad only (`vc.sh`, `click.js`, `scroll.js`): click via CGEvent, scroll via CGEventCreateScrollWheelEvent, hex colours typed into the colour field, Cmd+Shift+G in save dialogs for paths. REMEMBER: rebuild the app after adding a .vrm (StreamingAssets are copied at build). Open: Lemurian and Nagari bodies, female variants, front-view check of armor on the anime body, `LEMURIAN_POSE` shots of walk/attack.
- Armor fit on VRM bodies (`VrmBody.Fit`): measured VRoid bones (hips y=1.0, shoulders x=+-0.15 y=1.40, upper arm 0.22, knee 0.565, head 1.54) against the procedural rig the armor kit was sized for (shoulders +-0.28, upper arm 0.28). Each armor pivot is scaled per body part (torso 0.80/0.88/0.80, thigh 0.82/0.91, shin 0.80, upper arm 0.72/0.80, forearm 0.75/0.85); weapons keep their size. Movement rule: every armor piece is a child of exactly one bone and never crosses a joint (helm: head, upper: chest + upper arms, vambrace/glove: forearm, skirt: hips, greave/boot: shin), so it follows the animation rigidly. Debug: `LEMURIAN_BONEDBG=1` logs bone positions. Still to tune: boots are wide flat blocks, skirt hem clips when legs swing, torso scales sit rigid over the spine (no spine bend).
- Camera: right/middle-drag now uses cursor-position delta (axis fallback), arrow keys orbit, HUD box under the minimap with Back/Front/Left/Right/Top/Reset presets (`GameBootstrap.SetView`). Not yet seen on screen (shots exclude the HUD).
- Armor progression (owner rule): the look follows the armor level and a new set arrives every 5 levels. Sets: Lv 1-5 (Kutai / Tarumanagara) = deliberately primitive Nusantara dress (bark, rattan, linen); Lv 6-10 (Singasari / Sriwijaya) = alloy plates with glowing conduits; Lv 11+ (Gowa / Majapahit) = full advanced Vein-crystal / geothermal tech (sun-ray crowns, energy sashes, heat fins). Server: `gear.rs` family levels 1/6/11, `drop_for` bands <=5, <=10, else; quest item Gowa Sash moved to family 2. Client: `ArmorTech.cs` (used for families >= 2; `LEMURIAN_OLDARMOR=1` forces the old look). Lore note: both peoples are technologically advanced (Atlanteans crystal tech, Garudhar geothermal living metal); the primitive set is only the starter levy kit. Tests: 92 server tests pass; `xp_into_level` no longer panics above the level cap.
- Still open on armor: chest does not bend with the spine, shield has no tech version yet (only a glow hook), boots/skirt only just redone (tasset per thigh, no cloth skirt).
- Character flow built (docs/design/character-flow.md): Title (+account box, PLAY) -> Choose your people -> character check (`POST /api/character`; exists = card with Enter/Delete, else creator) -> Creator (Job, Body, Face and hair, Review; live 3D preview on `CreatorStage`, drag to turn) -> story pages (Continue/Skip) -> world at Lv 1 in the starter kit. Appearance is 7 bytes (gender, skin, hair colour, eye colour, height, build, hair style; 0 = model's own) sent in `Hello`, saved, broadcast in `PlayerState.app`; `VIEW_PLAYERS` lowered to 18 so snapshots stay under 1200 bytes. Hair styles are procedural SHORT styles (`HairKit`, owner: long hair breaks head armor); no hair is drawn under a helmet (a "hide helmet" option is still to do). New persisted characters get the first-set kit + the job's weapon. Dev: `LEMURIAN_SCREEN=race|creator:<step>:<race>` + `LEMURIAN_APP=g,s,h,e,ht,b,hs` + `LEMURIAN_SHOT` for 3D shots of the stage (HUD panels are not in those shots, never verified on screen yet). Female models do not exist yet (button says "Female (soon)"); needs VRoid models Atlantean_Female / Garudhar_Female.
- Female bodies: `Atlantean_Female.vrm` and `Garudhar_Female.vrm` made in VRoid (naked base, same skin tones, no hair: hair is procedural), chosen when `app[gender] == 1`. Armor Fit factors were tuned on the male models, not yet re-tuned for female proportions. Creator and people/title screens were checked live on screen (title, four peoples, job, body, face and hair); not yet checked on screen: review step, story pages, existing-character card, delete, sign in/register boxes in use. Still missing: Lemurian and Nagari models and classes.
- Step 1 of docs/design/economy-progression.md built: 5 bag buttons (bottom right), 25-slot bag windows (5x5) with stacks to 99, one owned bag at the start (bags 2-5 locked until the shop step), consumables (HP/FP potions S/M, energy tonic; per-kind 4 s cooldown; refused when it would be wasted), FP as the one skill pool (100 + 4 per level; was `resource`), Energy (100; Shift to run = 1.55x speed costing 12/s, exhausted below 0 until 25), top-left status block with HP/FP/Energy, HP-only bars over every player's head, new characters start with 10 HP + 10 FP potions. Keys: I toggles bag 1 (second press closes all), 5/6/7 quick-use HP/FP/energy, Esc closes bags. Protocol: `Run`, `UseItem`, `Bags`, `SelfState.max_fp/energy`, `ItemInfo.usable`; save version 3 (older dev saves are ignored). Tests: 79 gameserver, 24 Unity. Not yet: kepeng and shops (step 2), potion drops, bag item icons, drag to move items, stamina shown for other players (never by design).
- Step 2 of docs/design/economy-progression.md built: kepeng (u64 in saves, version 4; starter purse 30), `World::mint_kepeng/burn_kepeng` keep journal totals (`kepeng_minted - kepeng_burned == what players hold`, tested; the item `ledger` crate is not used for money yet), loot tables (`content::loot`: 2 junk drops per common mob, unique ones for elites/bosses, 5 percent potions, kepeng purses 25 percent of kills, gear as before), junk items 9701+, traders Nyai Sarimah (Atlantean, id 11) and Pande Rangga (Garudhar, id 12) = apothecary + armourer + general in one (potions, bags 2-5 for 150/600/2000/6000, first-set armor, shield and one weapon of each type), `Buy`/`Sell` messages (sell pays 25 percent of the ask, quest items and worn gear cannot be sold), client trader window (`HudShop.cs`), click an item in an open bag to sell while the window is open (Shift = whole stack). Dev: `LEMURIAN_OPENSHOP=<npc id>`. Tests: 83 gameserver, 27 Unity. Not built: buy-back list, item quality (Worn/Common/Fine), separate apothecary/armourer NPCs, item icons, drag and drop, potions on the hotbar.
- Auto-potion macro (key Y, `HudAuto.cs`): switch + percent threshold (5-95, steps of 5) for HP, FP and Energy; below it the client sends `UseItem` for the best potion of that kind (medium when much is missing), one try per 4.3 s, settings saved on the device (PlayerPrefs). Modelled on classic macro menus (Y / Ctrl+Y). Dev: `LEMURIAN_AUTOON=1`, `LEMURIAN_OPEN=auto`. Camera: Q / E turn the camera, F is now interact.
- Step 3 (part): skill ranks. Server: `content::rank_for/next_rank_uses/rank_effect/rank_cost` (ranks 1-7 at 30/90/190/340/560/860 total uses, +12 percent effect and +6 percent cost per rank), per-skill `skill_uses` saved (save version 5), a use counts only against a monster from 5 levels below to 3 above the caster (self and area skills: nearest awake monster within 15 m), `SkillInfo.rank/uses/next` in the Skills message. Client: Skills window [K] (rank pips, progress bar with exact counts, FP cost and cooldown, weapon mastery bars) and "R<n>" on hotbar slots. Tests: 84 gameserver, 27 Unity. Still to do for step 3: three more basic skills per job (levels 10-25), guard growth, rotation macro, skills drag to hotbar.
- AUTOPILOT MODE (owner asleep, "gausah nanya"): order of work = skills (done: ranks) -> UI polish per docs/design/ui-style-guide.md (fonts OFL, item icons, hover states, UI sounds, draggable windows) -> level cap 50 + Level Up Job as far as content allows. Keep committing small; update this file after each step.
- UI polish (docs/design/ui-style-guide.md): OFL fonts Marcellus (headings) and Lato (body) in Resources/Fonts (credited in CREDITS.md), procedural item icons (`ItemIcons.cs`: potions, armor silhouettes per slot tinted by kingdom, weapons per type, shields, rings, amulets, satchels, loot), bronze button skin with hover and pressed states, UI click and open sounds. Dev tool: `tools/hudshot.sh` captures the screen WITH the OnGUI interface from inside the game (works with the display asleep; env LEMURIAN_OPEN=inv,auto,skills, LEMURIAN_OPENSHOP=<npc>). Still open on the style guide: draggable and remembered windows, rebindable keys, Esc menu, ornament motifs (tumpal, kawung, sulur), item quality colours.
- Level cap is now 50 (`story::MAX_LEVEL`, `XP_TO_LEVEL` is a const-built table: the hand-tuned first 10 levels, then steps of `1100 * (l/9)^1.5`; level 50 starts near 330 thousand XP; tune with play tests). There is NO content above level 10 yet (mobs, zones, quests), so levels 11-50 are reachable only with grey-monster XP or `LEMURIAN_DEV_LEVEL`.
- Level Up Job built (server `content::job`, `World::job_status/advance_job`, protocol `JobAdvance` and `Job`, client `HudJob.cs`): job masters Ki Wiraguna (Atlantean, id 13) and Ibu Tarini (Garudhar, id 14), tier 2 at level 30 (mastery 6 of the style, ranked skills, 60 road kills) and tier 3 at level 40 (mastery 12, 120 kills); style = the allowed weapon type with the most mastery; tiers 2 and 3 lock equipping to that weapon type; advancing takes off a mismatching weapon. Save version 6. Caveats: the Trial of the Craft asks for min(4 or 5, number of skills the job has) because each job still has only 3 skills; the Trial of the Road is a kill count, not a story quest yet; advancing gives no new skills yet (branch skill packages are future work).
- (Superseded by the delta-snapshot benchmark below.) Benchmark after the economy, skills and job work (`swarm 1000 30`): 1000 of 1000 bots welcomed, max packet 1060 B, tick p50 about 12 ms and p99 14-27 ms in one zone (target p99 under 10 ms is still NOT met; roadmap item 3: delta snapshots, cheaper interest management, staggered mob AI). Snapshot size is the hard limit: `VIEW_PLAYERS` 18.
- Verified at the end of this stretch: 85 gameserver, 21 content, 7 ledger/store, 6 protocol tests; 29 Unity EditMode tests; autopilot 40 s clean; bot e2e quest run with Postgres persistence.
- Portals (docs/design/world-structure.md step 1) built: `content::zone::Portal` (walk into the ring and stand one second; soft level gate with a message; arrival spot outside the return ring plus a 4 s lock so nobody bounces), two outpost zones Pos Gapura (id 2, Atlantean) and Pos Bara (id 3, Garudhar) for levels 10-20 with new monsters 15-20, loot, a trader each (ids 15 and 16) and a portal back; each hub got a portal at (18, 12) (from level 8). Server: `World::take_transfers/detach/attach` move the whole `Player` (items, kepeng, ranks, job, quests) between worlds; the router (`main.rs`) updates its route; saves carry the zone (save version 7) so a login resumes in the outpost; every portal is also sent as a landmark named "Portal: ..." (the client draws `PortalGate` for it). Client: `BuildWorldOnce(zone, landmarks)` tears the old scene down and builds the new one (`PosBuilder`, `TerrainBuilder.Build(ash, outpost)`), new monster kinds reuse hub shapes at another size with a glow. Tests: 87 gameserver, 21 content, 29 Unity; e2e: character walked into the portal, arrived, saved and resumed in the outpost after relogin. Next in the world plan: tower rule (step 2), pit boss framework (step 3).
- The game now opens as a maximised window (`FullScreenMode.MaximizedWindow`, default 1920x1080) unless a size is given on the command line; test scripts keep passing explicit sizes.

- Gait rewrite (`ActorAnim`, VRM bodies; owner: "movement ga human, apalagi pas megang mace"): the step rate follows the real ground speed (`ActorAnim.Speed` from the entity updater; 5.5 m/s = jog, 8.5 = sprint), shins are posed absolutely as thigh pitch + knee flexion (`Knee()`: fold on the swing, give on landing) so the knee never bends backwards, body bob at the running phase (highest with the legs apart), pelvis turns and dips with the swinging leg, spine and chest lean into the run and counter-twist the shoulders, elbows carried bent, head kept level, feet partly levelled, on/off blended over 0.15 s, idle breathing. The old "fighting stance at 0.3 weight while moving" (a limp) is gone: the kuda-kuda only applies while standing still with a drawn two-handed weapon (back leg now nearly straight). Two-handed rigs (mace, sword, staff...) ride on the chest pivot: lean, twist and sway with the trunk, so the weapon moves with the body. Dev: `LEMURIAN_POSE=walk|run` with `LEMURIAN_PHASE=<rad>` freezes any point of the cycle. Verified with 4-phase side strips (relaxed and mace), run and idle shots, autopilot 45 s clean. Not done: foot IK (feet still slide a little at speed), weight shift at idle, turning animation.
- Title screen: the account box in the corner was replaced by PLAY + Sign in / Register buttons under it and a centred dialog (`AuthDialog`); UI scale now uses min(height/720, width/1280) so wide or narrow windows keep every panel on screen; people cards shrink to fit.
- Store: a save whose first byte is an older `SAVE_VERSION` is skipped (was decoded and reported as "corrupt save", which left the owner's old character stuck on "waiting for the server").
- Owner feedback round on movement: (1) standing with a drawn two-handed weapon no longer steps a foot forward: the ready stance is feet shoulder-width, a small stagger (L -12, R +8), knees soft, hips 4 cm down; (2) attacks move the whole body (`ActorAnim.AttackBody` keyed to the same 0..1 time as `WeaponFx.Pose`: shoulders wind up and come through, trunk leans, knees take the weight, a short step in; mace 0.5 s, knife 0.31 s, others 0.38-0.45 s), the weapon swing is applied in the character frame (`Euler(de) * Euler(BaseEuler)`); (3) two-handed grips were inside the torso (the left grip of the mace and sword sat at x +0.05..0.09, z 0.06..0.09, i.e. in the belly on the right side, so the left arm folded through the shirt): rest poses are now defined by two hand positions, right hand high in front of the chest, left hand lower on the left (`WeaponKit.RestPose` + `Along(dir)`); (4) hands close around the shaft: `ActorAnim.CalibrateHands` measures each hand's finger / knuckle-line / palm frame on the model at build time, `SolveGrip` runs the IK twice so the shaft passes through the palm (not the wrist bone) and turns the hand thumb-to-head, palm-to-body; the left hand's fingers curl with the opposite sign (mirrored bones). Dev: `LEMURIAN_FOCUSY=<m>` aims the camera at another height for close-ups. Verified with close-ups (mace front/left, sword front), windup/strike poses, autopilot 40 s clean. Open: hand roll on the bow string and gun fore-grip (left as before), no hand pose for the shield grip.
- Weapon carries after the owner's live review: shaft weapons (mace, staff, spear) use the port-arms rule: the hand at the LOWER end grips from above (palm down), the hand at the upper end from below (palm up), fingers forward so the wrists continue the forearms (`SolveGrip` mode 1; shaft up-left = right hand over / left under, up-right = the reverse); the mace now rests over the left shoulder (head up-left, right hand low, left hand higher, grips 0.35 apart), the staff grips are 0.66 apart (about 30 percent of the staff left at each end: a 20/20 split is beyond the arms' reach on this body), spear 0.45. The sword is carried in the right hand at the side, point down and back ("dijinjing"), the arm swings with the walk, left arm free; its attack lifts over the shoulder and cuts diagonally down across (absolute pose in `WeaponFx.Pose`). Ready stance: elbows up and out (IK poles), trunk 6 deg forward, pelvis 5 deg, knees soft, hips 7 cm down and 6 cm back. Dev: `LEMURIAN_FOCUSY`. Open: knife+shield hands, bow string hand, gun hands untouched.
- Starter dress rebuilt (`Attire.cs`, owner: "design bajunya dirombak, jelek bgt"; the Lv 1-5 sets were a rounded box with a stone-like texture and fat capsule trousers): a sleeveless baju lathed to the trunk profile (waist in, chest out, shoulders rounded, round collar), placket with bronze buttons (Tarumanagara) or hornbill bands and a bead necklace (Kutai), a selempang sash as a tilted elliptical ring from the right shoulder to the left hip, woven belt with a bronze plate or a red sash knot, a short wrapped kain over the hips with a tumpal hem (`Fabric.Tumpal`), fitted leggings per leg with a calf-shaped shin sleeve set behind the bone, cord wraps or a rattan vambrace, thin strap sandals, cloth shoulder caps. Fixed: the shin trousers were parented to `leg.Find("Shin")`, which does not exist on VRM bodies (they ended up at the world origin); `Armor.Lower` now takes the shin pivots. Heroic build (`Physique.cs`, owner showed a V-shaped body): vertices are re-shaped in the bind pose about each humanoid bone's origin (chest 1.12-1.18 wide, neck 1.2, upper arms 1.4 girth, forearms 1.3, thighs 1.15, calves 1.12, waist 0.96), so no bone is scaled and nothing shears at the joints; the armor pivots multiply their Fit by the same girth. `LEMURIAN_SLIM=1` shows the untouched body. Standing easy now opens the shoulders (upper arms 9 deg out, 3 deg back, elbows 14 deg) instead of hanging stiff. Verified: front and back of both peoples, walk cycle with the kain, clean log. Still the old look: sets 2-5 (`Armor`/`ArmorTech`), helmets, shields; female bodies not re-checked with the new fit.
- Clothing template, second pass (owner: "bajunya masih kegedean, harus ngikutin bentuk badan"; "yang wanita lebih ketat, bukan V-shape"): garments are now SHELLS cut from the body mesh itself (`Shell.cs`): the body's own triangles in a region (chosen by humanoid-bone weights and bind-pose height) are pushed 7-11 mm out along their normals and skinned to the same bones, so the baju, the tumpal hem strip, the Kutai hornbill bands and the leggings follow the figure exactly in every pose (knees bend, chest twists, bust covered). Cylindrical UVs in metres so the weaves tile like the lathe pieces; band strips take `vBase` so their motif starts at the strip's bottom. Decorations stay as lathe/box pieces on the pivots (collar, placket, buttons, sash ring, belt and plate, kain, shoulder caps, cords, sandals); `Attire.Female` shrinks those to the woman's figure. `Physique` has a women's table: hourglass (waist 0.9, hips 1.05, shoulders and chest as modelled, limbs barely toned). `Attire.Shells(m, upperFam, lowerFam, female)` runs from `VrmBody` after `Dress`. Verified: male and female of both peoples, front/back/three-quarter close-ups, walk cycle, autopilot clean. Known: a woman wearing the iket headcloth shows no hair (hair is hidden under any head item; headcloths should let it through), sets 2-5 still use the old lathe/box pieces on the heroic body (next: cut them as shells too, per-level materials as the owner described: carbon and glowing seams by Lv 50).
- Chest fixes after the owner's title-screen shot (male Garudhar "had breasts" and two holes in the vest): (1) the heroic chest is wide, not deep (chest/upperChest depth 1.02/1.03, was 1.07/1.10: depth on the sternum read as a bust); (2) the holes were the VRoid bust spring bones (non-humanoid, classified "Other") dropping the chest triangles from the shell: `Shell` now gives a secondary bone the part of its nearest humanoid ancestor, and the trunk test accepts up to 55 percent upper-arm weight (the shoulder caps cover the arm holes); (3) hair shows under the starter headcloths (iket, rattan cap): only families >= 2 (real helmets) hide it. Server: `Store::connect` times out after 5 s; a hung Docker proxy (TCP accepted, Postgres silent) used to hang the server forever at startup, so the client sat on "Waiting for the server". Found because the local `lemurian-postgres` container stopped answering (Docker daemon unresponsive); until Docker is restarted the game runs without persistence.
- Client study of a reference build written down (owner asked to study it in detail for character and item management and why its graphics look good): folder map and file formats of that engine (MESH08 part meshes on a 3ds Max Biped, .bn/.ani, DDS tiers, BSP + lightmap packs, Chef material/particle/effect scripts), the five-slot part-replacement body (naked part = item 255), per-set/per-class texture naming, the full animation vocabulary (peace/combat 8-direction sets, combat stand per weapon type, every skill per weapon type, monster peace/war state list), item code + effect-per-upgrade tables, weapon glow thresholds per level, grade sheen as a material layer, data-table split, key map; and a nine-point list of what Lemurian adopts next (part-replacement sets, 1024² textures with alpha masks, item/effect tables, animation vocabulary, baked lighting, effect scripts, icon atlases, tables by concern, sound per source). Data tables themselves were encrypted and were not read; no assets copied.
- Steps 1-6 from the client study, built after the owner's "gas 1-6":
  1. Sets 2-5 are body-region REPLACEMENTS (`Attire.ShellsTech` + `Shell`): plate/greave/gauntlet/sabaton shells cut from the body mesh with `ArmorTech.Skinned` removing the old boxy pieces (decorations, pauldrons, belt, tassets, helms stay as pivot pieces).
  2. Texture-first materials (`Plate.cs`): generated 512 sheets, kind 0 brushed alloy panels, kind 1 carbon twill, glow seams on tile borders; the seams are drawn as an UNLIT overlay material on the same submesh (URP strips the Lit emission variant from builds, so a Lit `_EmissionMap` showed nothing); `SeamPulse` breathes the overlay alpha; Atlantean seams cyan, Garudhar ember. Tier 2 (Gowa/Majapahit) = carbon with lit seams: the Lv 50 look; the per-level mapping lives in `content::effects` (`set_tier`, `material_for`: cloth Lv 1-5, alloy 6-45, carbon 46+).
  3. `content/src/effects.rs`: typed item code (`type << 24 | id`, type byte = armor slot / weapon type / consumable / bag / junk / quest), `glow_stage(wtype, level)` thresholds per weapon type, upgrade grades None/D/C/B/A with sheen parameters (env, scroll, flicker period, strength), `effect_index(level, upgrade)` + `effect(index)`; 5 tests. Not yet sent over the wire or used by the client (the client still picks looks by family); wiring needs an upgrade field on items.
  4. Animation vocabulary (`ActorAnim`): gestures Z hormat / B wave / G cheer (weapon hidden while they play, `LEMURIAN_POSE=hormat|wave|cheer`), idle variety (weight shift, look around, shoulder roll every 5-11 s), NPC/monster idle sway offset by seed, monster flinch on hit (`Flinch`, triggered when a mob's HP drops). Not built: 8-direction strafe/back-walk (our character turns to face where it moves), per-skill poses per weapon type, peace/war monster state sets.
  5. World light: sky reflection (`DefaultReflectionMode.Skybox`, probe refreshed every 4 s, intensity follows the day) so metal armor and water reflect the sky; glossy water material. Lightmap baking is NOT possible with our runtime-built world (the scene is generated in code, nothing to bake in the editor); contact shadows and SSAO remain a to-do (URP renderer feature).
  6. `FxScript.cs` + `StreamingAssets/Fx/*.fx` (levelup, heal, coin): a text format for particle effects (num, live_time, shape, gravity, speed, start_scale/color, `time` keys with alpha/scale/color) played by `FxScript.Play`; `HudOptions.cs` option window [O] (view distance, FOV, volume, shadows, AA, saved in PlayerPrefs); per-weapon-type sounds (`w_knife` ... `w_spear`, played at the strike moment); Z/B/G/O added to the help panel. Not built: item icon atlas (icons stay per-item procedural textures), per-skill sound sets, more `.fx` files for skills.
- Muscle sculpt on the VRM body (`Anatomy.cs`), after the owner's note that a naked reference body shows visible muscle striations while ours looked like bare sticks, and then "pastikan proposional, kalo ada bicep brarti tricep dll itu harus disesuaikan, cari referensi orang berotot ga ada yg jendol2 cacad, bicep tidak akan muncu kalo tangan tidak menekuk": the body's own vertices are displaced along their normals by a sum of broad ellipsoidal bells placed from the humanoid bone origins in the T-pose (chest ≈ y 1.18 z −0.02, spine 1.05, upperChest 1.30, arms along x), and the vertex normals are re-aimed by the field's tangent gradient so the relief catches the sun; it runs before `Physique`, so the heroic build scales the muscles with the limb under them, and before `Attire.Shells`, so clothes inherit them. Masses are deliberately broad and overlapping (pecs, abs + grooves, linea alba, obliques, lats, traps, clavicles, erectors, SCM, glutes; deltoid cap blended into a continuous upper-arm mass with a mild front/back bias instead of separate biceps/triceps peaks — the bind pose has straight arms, so there is no flexed peak; forearm, quads/hamstrings/adductors, rectus lines, vastus medialis, calf + split, kneecap). `Gain` 3.0 and crease depths of 3-9 mm keep it smooth; women use k 0.5 / chest 0.3 for an athletic figure. `SkinSheen` raises the unlit VRoid skin smoothness to 0.3 so the form has a highlight. `LEMURIAN_NOANATOMY=1` disables it, `LEMURIAN_SLIM=1` still skips the heroic build. An earlier pass had a deltoid/upper-arm step ("jendol") that showed in the back view: fixed by overlapping the deltoid (radius 0.085 at x 0.030) with the arm masses (radius 0.125 at x 0.095/0.105). Verified with front/back/side close-ups, a 5 m gameplay still (silhouette still muscular, no lumps), female front (athletic, no bumps) and the Lv 6 gold set (no clipping). Open: no striation texture (form only, the unlit skin has no normal map), procedural NPC bodies unchanged, and the sculpt is static — a bent arm gets no extra biceps peak.
- Face and speech (owner: "idung juga blm ada", "mulut juga", "mouthnya harus bisa ngmong ketika llm ngeluarin suara nanti"): the head skin lives on the **Body** mesh (the Face mesh is only eyes, lashes, teeth and the mouth interior — proved with `LEMURIAN_FACEDBG` at z≈−0.02, while the body band at y 1.55-1.64 reaches z 0.106-0.140), so `Anatomy.FaceBlobs` now appends to the **body** blob list, anchored on the head bone (runtime head origin (0, 1.5344, 0.0272)): a bridge, a tip and two alae (the nose), an under-nose crease, a philtrum, an upper lip, a mouth-line crease and a lower lip, then the chin. Displacements are 1-5 mm so the profile reads as a nose and the front view keeps a soft bump; the head is not re-topologised, so no seams open. Talking: a small in-house driver, `Mouth` (abstract `Say(text, seconds)`, `StopTalk()`, `SpeakLevel(0..1)`), with two implementations — `VrmFace` (VRM morphs `Fcl_MTH_A/I/U/E/O`, `Fcl_MTH_Close`, `Fcl_EYE_Close_L/R`; a syllable rhythm from the text, vowel picked per character, blink every 2-5 s) and `JawMouth` (procedural NPC heads: the dark mouth line grows and the lower lip drops); `Mouth.Of(actor)` finds the driver. `GameBootstrap.SpeakNpc` feeds both `Dialogue` lines and the new `Speech` message. NPC-LLM seam: `ClientMsg::Ask` → `world.ask` (alive, in `INTERACT_RANGE`, NPC in the zone, one per chat cooldown, `clean_chat`) → `gameserver/src/speech.rs` (`persona` + a deterministic in-character fallback, `secs` from the word count) → `ServerMsg::Speech { npc, speaker, text, secs, voice }`; golden bytes tagged 0x1e / 0x24 in Rust and C#, plus `asking_an_npc_answers_with_speech_in_range_only`. Design, provider and TTS phases in `docs/design/npc-llm.md`. Libraries considered instead of hand-rolling: **uLipSync** (MIT, audio → visemes, the closest drop-in), OVRLipSync (needs the Oculus runtime and a consent flow), SALSA and Rhubarb (text → visemes, paid/complex); the built-in driver stays the default so the game speaks without a service, and `SpeakLevel` is already the hook any of them plugs into, so the swap touches one file and no protocol. The audio path itself is built too (`Voice.cs`): `Speech.voice` names `StreamingAssets/Voice/<key>` (wav/ogg/mp3/aiff, cached per key), the clip plays in 3D from the NPC and its RMS opens the mouth; a missing clip, a load error or a silent device falls back to text timing (rhythm when no device), verified end to end with a locally generated Indonesian `say` clip (`peak rms 0.198 (audio driven)`), so a TTS step only has to write files and name them. Night was nearly black: added a moon directional (0.34 intensity, cold colour), a flat blue night ambient, higher sky exposure at night and night fog, verified readable. Walk-and-shoot parallel feet: the stance pose was being blended in while moving; it is now weighted by `_move` down to 0.10, so the gait is not stomped. Tests: 238 Rust (content 42, gameserver 158, ledger 11, protocol 10, store 10, botclient 7), 82 Unity EditMode.

- Visemes and the LLM provider (owner: "pergerakan mulutnya harus bener ya, coba kamu check opensource gmn mereka melakukan pelafalan a i u e o"): the mouth is now driven by a text timeline, not a per-character rhythm. `Visemes.cs` lowercases the line, gives each vowel one of five shapes with a duration, closes the lips on m/b/p, glides diphthongs (the first vowel of a pair holds 0.55 of the joint slot) and scales the timeline to the spoken length; `Visemes.Sample` binary-searches it. 5 `VisemeTests` pin the mapping, the stop closures, the duration and the empty-line case. **Which mesh is the face**: a render test (hide one mesh, shoot) proved the **Face (merged)** mesh draws the whole head — hiding it removes the face entirely, hiding **Body (merged)** leaves the face intact — so the previous note that the head skin lives on the Body mesh was wrong; parsing the GLB confirms the 57 `Fcl_MTH_*` / `Fcl_EYE_*` targets sit on Face, and Body has zero. A trial `LipMorph` wrote runtime blendshapes onto Body and moved 190 chest/neck verts with no visible change; it was removed. The VRM's own vowel morphs, measured from the glTF target accessors: A drops the jaw 16 mm, O 24 mm, U 10 mm (but pulls the lips flat instead of parting them), E 8 mm + 12 mm of spread, I only 5 mm + 9 mm of spread — so i/u words read as a closed mouth. Fix in `VrmFace`: `jaw = A + 0.20·I + 0.65·U + 0.15·E` feeds the A morph as a base openness under the vowel's own shape, U is applied at 0.55 and O at 0.80 (the source O opens wider than A). Verified with `LEMURIAN_TALK=1 LEMURIAN_VISEME=A|I|U|E|O` stills (A tall/wide, E wide with teeth, I wide and thin, U small and round, O rounded) and with a spoken line captured at 6.6/7.2/7.8/8.4/9 s, each frame a different shape. `tools/gameshot.sh` grew `SHOTAT` (default 9) so those frames can be timed; the character only appears around 6.5 s, so earlier shots show terrain. **LLM provider done**: `gameserver/src/llm.rs` (reqwest on Tokio, `LEMURIAN_LLM_URL` / `_MODEL` / `_KEY` / `_TIMEOUT` 2-30 s, one call per player via `llm_pending`, `sanitize` caps at 320 chars at a word boundary, timeout/error/empty reply falls back to `speech::reply`); `world.ask` marks the NPC talking and the tick drains the answer channel into `World::deliver_speech`. Verified against a local fake OpenAI-compatible server: provider log shows the persona + question, client log shows `SPEECH Nyai Sarimah: I am Nyai Sarimah, keeper of the Kemuning stalls... (7.7s)` and the mouth moves. Chat UI: walking up to an NPC and pressing Enter sends `Ask` (5 m, `S.ChatNpcId`), Esc closes, the chat box names the NPC. Tests: 241 Rust (content 42, gameserver 161, ledger 11, protocol 10, store 10, botclient 7), 88 Unity EditMode (the jaw-base blend has its own test).
- Procedural characters (owner: "di unreal engine bisa programmatic movement kaya dari struktur tulang gitu, di unity ini possible ga buat ngelakuin; kamu bikin tools gitu untuk bikin karakter2 3d"): yes, and it is the same idea as a UE Control Rig — bones are plain Transforms and the engine skins from bone weights, so a skeleton can be built and posed at runtime with no imported model. `Game/CharacterForge.cs` builds a humanoid from anthropometric fractions of height (`HumanoidDef`, per-segment overrides), names the bones like the VRM/procedural rigs so gait/armor/mouth code attaches without special cases (`ForgedRig.Find`), hangs rigid pelvis/ribcage/neck/head pieces plus `SkinKit.Limb` tubes whose last ring shares weight with the child bone (the elbow/knee folds one surface), and exposes `TwoBoneIk` (law of cosines + pole vector, returns false and stretches straight when out of reach). Seven `ForgeTests` pin proportions, overrides, hierarchy, the hand landing on an IK target, the unreachable case, the knee bending toward the pole, and weights summing to one. **Bug it exposed**: `SkinKit.Limb` collected `BoneWeight`s but never assigned `mesh.boneWeights`, so every vertex was silently pinned to bone 0 and elbows/knees never bent — on the forged body and on the existing procedural NPCs alike; one line fixes both, and the skin test now asserts the weight array matches the vertex count and that a ring is genuinely shared. Verified in-engine with `LEMURIAN_FORGE="x,z[,height]"` (a dev hook in `BuildWorldOnce` that stands a forged figure there and poses it by IK: hips dropped, feet re-planted, one arm reaching), screenshots at 160°/-12°/4.4 m and 95°/-6°/2.0 m show flexed knees, a bent elbow and continuous skin across both. Ankle now lands at 0.039·h above the ground (hips 0.530·h minus thigh+shank), so a 1.8 m figure stands on the floor instead of 2 mm under it. **Repo study** (`github.com/IT-Kamianets/3d-unity-character`, MIT, studied by a subagent): it is a 6-file locomotion motor for an existing skinned model, not a character generator — nothing to adopt for generation; three ideas worth keeping for later are its `CharacterController.minMoveDistance = 0` fix (ours is server-driven, no CharacterController, so moot today), its re-raycast-beside-the-contact trick for true surface normals on step edges, and its fixed-step command/state-snapshot pair for client prediction (relevant when the client starts predicting movement; today the server simply reports positions). Tests: 241 Rust, 95 Unity EditMode.
- Smooth remote movement (owner pointed at a Unity MMORPG repo whose characters glide): the client used to ease every body toward the newest server position, so between 20 Hz packets each body crept toward a fixed point, slowed, then lurched when the next packet arrived, and its walk speed was measured from the frame delta. `Game/SnapshotTrack.cs` now keeps a short history of server positions stamped on arrival and `UpdateEntities` renders everyone except the local player `SnapshotTrack.RenderDelay` (0.125 s, 2.5 ticks) in the past, linearly interpolating between the two packets that bracket that time; velocity comes from the same pair, so animation speed is the server's own walking speed and a frame hitch cannot modulate the walk cycle. Past the newest packet it extrapolates for at most 0.12 s and then holds with zero velocity; a jump over 3 m in one packet clears the history (portal, respawn) instead of sliding across the map; one point falls back to the old ease. The local player keeps a direct ease at a shorter time constant (24 vs 14) because added delay is felt. Six `SnapshotTests` pin the timing rules. The studied repo itself (`notaspacecowboy/unity-mmorpg`) is an incomplete, unlicensed, client-authoritative demo — dead reckoning and fixed-step `MovePosition` were its whole trick — so only the buffered-interpolation idea transferred. Also studied `suriyun-mmorpg/UnityMultiplayerARPG_UMA`: an addon for a paid closed kit, no world/lighting/movement code; its transferable ideas are an indexed appearance blob persisted as a BLOB, bone-name socket attachment, queuing appearance that arrives before the rig exists, and distance-tiered animation update rates. Tests: 241 Rust, 101 Unity EditMode.
- Map look pass 1 (owner: "gmn mapnya bisa lebih bagus ... map kita jelek"): the sky is now our own shader, `Resources/SkyboxLemurian.shader` — a three-colour view-direction gradient (zenith/horizon/ground), two drifting fbm cloud layers, sparse hashed stars, and a sun disc plus halo aligned to the directional light with a moon disc at night; `PostFx.Sky` creates it (procedural sky kept as fallback) and `DayNight` drives zenith/horizon/ground/cloud-tint/exposure from night, day and dusk colour keys blended by sun elevation and |elevation| (dusk weight peaks at the horizon), with the fog colour pulled half-way toward the horizon so distant terrain dissolves into the same band. Ground was reading as white-green static: the path layer (`brown_mud_leaves_01`) and every non-ash terrain layer were remapped at 0.85 brightness and washed out under the sun, and the grass blade sine ran at 160 cycles over 256 texels (below one texel per stripe, so the mip chain averaged it to speckle). Grass is now 512² with ~15 cm stripes, the dirt slot uses `dry_ground_rocks`, and layer remaps are 0.50-0.62. Water lost the painted crest lines and dropped from smoothness 0.92/metallic 0.15 to 0.74/0.05 with `_BumpScale` 0.45 (pixel-sized specular sparks over the whole bay). Verified with day/dusk/night stills at 160°/-12°/4.4 m; build clean.
