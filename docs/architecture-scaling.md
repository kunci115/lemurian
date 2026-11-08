# Scaling and the Communication Layers

Requirement (from the owner): older games struggled beyond about 1000 players and lagged badly past that. Lemurian must handle far more, including large Tide Wars, and map changes must not lag.

Status legend: **DONE** (in code and tested), **NEXT** (planned), **TARGET** (a goal, not measured yet). Every number below marked TARGET must be proven with the bot-swarm benchmark before we trust it.

## 1. Why old games hit a wall (inference)
- One process simulates a whole world, on mostly one thread.
- The server sends every player's state to every other player. Cost grows with the square of the crowd: 2x players = 4x traffic.
- Database saves and map loading happen on the same thread that runs the game, so the world freezes.
- One server handles everything: login, chat, combat, trade.

## 2. The layers, in plain words
Think of an airport. Passengers (players) talk to the check-in desk (gateway), not to the pilots. Each runway (zone server) handles its own planes. The control tower (services) coordinates things that cross runways. The records office (database) is slow, so nobody waits for it.

```
 Player's PC
 [Unity client]            sends: "I want to move left", "cast skill 101 on mob 7"
      |  UDP, encrypted     never sends: positions, damage, items
      v
 [Gateway]  (many, stateless)   login check, decrypt, rate-limit, drop junk
      |  internal fast link (QUIC/TCP)
      v
 [Zone server] (one per map / per crowd)   the only place that decides what happens
      |  - owns positions, combat, drops          tick 20x/second
      |  - sends each player ONLY nearby things
      |
      +--> [Services]  chat, party, guild, Tide War, auction, trade   (message bus)
      |
      +--> [Redis]     hot state, sessions
      +--> [Postgres]  permanent data, written by a background writer
```

Rules:
1. Client only sends intent. Server decides. (Kills most cheats.)
2. Gateway protects zone servers from floods and bad packets.
3. Zone servers never wait for the database. They push changes into a queue; a writer saves them.
4. Anything that spans maps (chat, guild, war score) is a separate service, not zone code.

## 3. How we beat the 1000-player wall
| Technique | What it fixes | Status |
|---|---|---|
| **Interest management** (spatial grid; each player only gets entities in nearby cells) | Traffic growth from O(P^2) to O(P*K) where K is nearby entities (~30) | DONE in `gameserver/world.rs`, unit-tested |
| **Packet budget**: every snapshot capped to fit one 1200-byte packet | No fragmentation, no lost snapshots in crowds | DONE (worst case 1108 bytes, tested) |
| **O(1) lookups**: mobs by id, skills by id, cooldown arrays | Per-action cost does not grow with world size | DONE |
| **Single-owner tick loop** fed by a bounded queue, no mutex | No lock contention; overload drops packets instead of freezing | DONE in `main.rs` |
| **Abuse limits**: per-player rate limit, join budget, 1200 cap, idle eviction | One cheater cannot lag everyone | DONE |
| **Delta snapshots**: only changed entities, a `gone` id list, and an optional 5-21 byte `rest` half; a full keyframe every 3 s repairs UDP loss | 3.7x less bandwidth, measured | DONE in `gameserver/world.rs`, unit-tested, merged by the client and `botclient` |
| **10 Hz staggered cadence**: each client gets 10 updates a second, halves split so each tick builds about half the views | Half the snapshot CPU per tick; the client interpolates | DONE |
| **Crowd-adaptive cadence**: past `CROWDED_PLAYERS` = 400 in one zone the stride becomes 3 (6.7 Hz instead of 10 Hz) | 27% less traffic and ~25% off the tick's build cost exactly when it matters; the client's exponential smoothing reads the older frame as a little lag, not a stutter | DONE, measured in 3.1 |
| **Distance-based LOD**: far entities at 5 Hz, near at 20 Hz | Further cut in big fights | NEXT (current cadence is uniform per zone) |
| **Gateway split**: separate gateway processes from zone processes | Connections scale independently from simulation | NEXT |
| **Many zone servers**: one process per map, spread over cores/machines | Total capacity = sum of zones, not one machine | NEXT |
| **Channels** (copies of a crowded zone) | Hard cap per copy; players pick or are balanced | NEXT |
| **Cell sharding inside one huge zone** (stripes on separate threads, border entities mirrored) | Tide War with thousands in one place | LATER |

TARGET capacity (to be measured): one zone process ~1000 players at 20 Hz with tick under 10 ms; one gateway ~5000 connections; a cluster of 20 zones + 4 gateways ~20,000 online. The war zone gets its own scaling path (cell sharding) since all four races converge there.

### 3.1 Measured (2026-11-03, `swarm 1000 20`, one zone, one machine)

| Build | 20 s of traffic | Steady rate | Tick p50 / p99 |
|---|---|---|---|
| Full snapshots at 20 Hz | 362 MB | ~18 MB/s | ~7 / 12-14 ms |
| Full-entry deltas, 10 Hz staggered | 177.8 MB | ~8.9 MB/s | ~7 / 12-14 ms |
| Compact deltas (quantized positions, optional rest), 10 Hz | 98.9 MB | ~4.0 MB/s | ~7 / 12-14 ms |
| Compact deltas, crowd-adaptive cadence (6.7 Hz above 400/zone) | 76.1 MB | ~3.1 MB/s | 6.1-6.6 / 9.4-9.6 ms |
| ... same, plus direct grid indexing, squared-distance view build, and a vector (not hashed) per-client seen cache | 76.1 MB | ~3.1 MB/s | 5.7-6.5 / 7.7-9.2 ms |

1000 of 1000 bots welcomed, max packet 1060 B, zero oversize, ~8.9k packets/s.

Soak (same build, `swarm 1000 120`): the first 5 s bucket is the join storm (p99 23 ms), then p99 falls to 8.7 ms and
settles around 5.5-6.1 ms as the crowd spreads out; RSS stays flat at 51.0-51.2 MB for two minutes, 320 MB sent
(~2.7 MB/s), still zero oversize packets. Snapshot build fell from 6.2-6.9 ms to 3.6-3.8 ms per tick and encode stays ~0.24 ms, so the p99 target (< 10 ms) holds with margin under a 1000-bot one-zone swarm. The last cut came from keeping each client's "last sent" records in a short `Vec` instead of a `HashMap`: at 18 players + 30 mobs a linear id scan is cheaper than hashing, and the delta path allocates nothing in steady state. Bandwidth is no longer the binding limit; the tick's own CPU (mob AI plus per-client view building) is. Delta traffic is bounded by how many entities actually move, so the next wins are cheaper view building and staggered AI, not smaller packets. The 6.7 Hz tradeoff only applies to a zone that is already crowded; normal zones keep 10 Hz.

## 4. Map changes without lag
Old problem: leaving a map meant disconnect/reload and a slow load.
Plan:
1. The client stays connected to the **same gateway** the whole time. No reconnect.
2. When you approach a map edge, the client **pre-downloads** the next zone's assets from the CDN in the background.
3. The destination zone is **pre-warmed**: it receives your character state (position, buffs, cooldowns) *before* you cross.
4. At the border the gateway flips your routing from zone A to zone B in one message. Zone A forgets you. You see a short fade, not a loading screen.
5. If zone B is full or down, you stay in A and are told why. Nothing is lost because the move is a two-step handoff (B accepts, then A releases).

## 5. How to prove it (benchmark plan)
- `criterion` micro-benchmarks: `World::tick` at P = 100 / 1k / 5k, snapshot build per client, `handle(Cast)`.
- Bot swarm: 1000 headless bots, 20 Hz input, 10% casting, 5 minutes. Record server CPU, p99 tick time, bytes/s out, max packet size, memory. Run at 100 first, then 1000, to confirm growth is linear and not quadratic.
- Pass targets: tick p99 under 10 ms at 1000 bots; max packet at most 1200 bytes; memory flat over time.

## 6. Roadmap for this document
1. Bot-swarm benchmark binary (`server/crates/botswarm`).
2. ~~Delta snapshots + update-rate LOD~~ DONE: keyframes every 3 s, compact deltas, 10 Hz staggered cadence (3.7x measured), and a crowd-adaptive 6.7 Hz stride above 400 players/zone (a further 27% off, p99 under 10 ms at 1000 bots).
   Distance-based near/far LOD remains open.
3. Tick CPU: cheaper view building (reuse the grid result, skip unchanged cells) and staggered mob AI.
4. Split `gateway` crate out of `gameserver`; internal protocol between them.
5. Multi-zone process with handoff.
6. Ledger journal to an async writer (it is an unbounded in-memory Vec today).
7. War-zone cell sharding after measuring a single zone's real limit.
