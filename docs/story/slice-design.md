# Vertical Slice Design: Atlanteans and Garudhar

Scope: two races, one starter zone each, levels 1-10, three classes per race. All numbers are placeholders for tuning. Units: range in meters, cooldown (CD) in seconds, damage as a percentage of weapon damage (WD) unless stated. Time unit: server ticks are not specified here; durations are in seconds.

Story source: `chapter-01-the-drowning.md`. Pipeline per `docs/diagrams/story-pipeline.workflow.json`: story beat, canon check, feature spec, server rule, presentation, bot test, playtest. Each quest below lists the beat and the server rule it needs.

---

## Part A: Atlanteans (tech-leaning)

### Zone: Kemuning Reach
- **Look:** a terraced refuge coast built from salvaged Hesperidha towers half-sunk in a warm lagoon. Gilt crystal conduits run through mangrove roots. Bronze catwalks, glass domes with vines growing through them, rail lines on stilts.
- **Mix:** 70% tech / 30% nature. Reactors are grown; every core hums with a penjaga that players can hear through the walls.
- **Mobs (levels 1-10):**
  1. Lagoon Skitter (L1-3): crab-like scavenger drawn to crystal dust.
  2. Rusted Warden Construct (L3-5): abandoned guard machine, spirit gone sour.
  3. Lattice Wisp (L4-7): a freed penjaga fragment, erratic, ranged zaps.
  4. Mangrove Gar (L6-8): armored fish that ambushes from shallows.
  5. Ardhana Deserter (L8-10): humanoid, rogue engineer, uses turrets.
- **Five landmarks:**
  1. **The Drowned Gate:** the half-sunk entry arch of old Hesperidha; spawn and tutorial hub.
  2. **Ardhana Reactor Hall:** a working grown reactor and quest hub; Mahes' workshop.
  3. **The Glass Orchard:** a dome where crystal is cultivated like fruit; level 3-6 farming.
  4. **Whisper Pier:** dock where sailors hear Seruni's faint tone through the hulls.
  5. **The Unfinished Ring:** a ruined fragment of the western reactor ring; level 8-10 boss area (the twelfth core).

### Atlantean classes (levels 1-10)
Class unlock at level 1 (select at character creation); second skills at level 4, third at level 8.

#### 1. Lattice Gunner (ranged tech DPS)
| Skill | Lvl | CD | Range | Cost | Effect (server rule) |
|---|---|---|---|---|---|
| Rail Pulse | 1 | 1.5 | 25 | 10 Charge | Single target, 110% WD. Needs line of sight. |
| Overclock | 4 | 30 | self | 0 | +20% attack speed for 8 s. Next 3 casts after expiry cost +50% Charge. |
| Piercing Beam | 8 | 12 | 30 line | 25 Charge | Hits up to 4 targets in a line, 90% WD each, ignores 15% armor. |

#### 2. Forgewright (engineer / constructs)
| Skill | Lvl | CD | Range | Cost | Effect |
|---|---|---|---|---|---|
| Deploy Turret | 1 | 20 | 8 (place) | 15 Charge | Spawns turret, 30 s life, fires every 2 s for 60% WD at range 15. Max 1 active; recast replaces. |
| Field Repair | 4 | 15 | 12 | 20 Charge | Heals ally construct or player for 8% max HP per 1 s for 4 s. Breaks on moving more than 3 m. |
| Spirit Tether | 8 | 45 | 15 | 30 Charge | Binds a nearby mob of L <= own level +2 for 6 s: it attacks the turret first. Fails against bosses. |

#### 3. Aegis Warden (armored tank-support)
| Skill | Lvl | CD | Range | Cost | Effect |
|---|---|---|---|---|---|
| Crystal Guard | 1 | 10 | self | 0 | Absorbs damage up to 30% max HP for 5 s. Stacks no higher. |
| Taunt Pulse | 4 | 20 | 10 radius | 10 Charge | Forces mobs in radius to target caster for 3 s. Bosses ignore for 1 s only. |
| Bulwark Link | 8 | 60 | 12 | 20 Charge | Redirects 30% of one ally's incoming damage to caster for 8 s. Cannot link while below 25% HP. |

### Atlantean 6-quest starter line: "The Lattice We Built"

Each quest: beat, then the server rule it needs.

1. **Rising Water** (L1). Beat: Prologue/Sundering; the player wakes at the Drowned Gate and finds the lights still on in a sunk city.
   - Server rule: tutorial instance flag. Account-bound `quest_state`, one-time instance of the Gate area per character, kill 5 Lagoon Skitters, reward 100 XP + starter weapon. Quest completes server-side on kill count; client only displays.
2. **The Weeping Core** (L2). Beat: penjaga bound into reactors; Mahes asks the player to listen at a core.
   - Server rule: interact-node with proximity check (<= 3 m) and a 10 s channel; interrupted by damage. Grants 1 `penjaga_lore` item flag.
3. **Twelve Cores** (L4). Beat: Mahes freed eleven; the player fetches three conduit shards to free another.
   - Server rule: drop table from Rusted Warden Constructs, 25% per kill, per-player loot (no sharing); quest-item stack cap 3. Drop is character-bound.
4. **Whisper Pier** (L6). Beat: Seruni's echo.
   - Server rule: zone-trigger volume; entering it plays a one-time audio cue and unlocks an NPC dialogue branch. Trigger fires once per character; server records `echo_heard` flag.
5. **House Debts** (L8). Beat: Atlantean denial; Ardhana Deserters hold records proving the Lattice's role.
   - Server rule: kill 8 Ardhana Deserters, then loot a "Ledger" from a named elite (respawn 5 min, per-character instanced loot window of 60 s). Ledger sets `canon_ledger_found`.
6. **The Unfinished Ring** (L10). Beat: the twelfth core; the player faces its scream.
   - Server rule: party-optional boss instance (1-4 players), boss phases at 100/60/30% HP. Phase 2 spawns 3 Lattice Wisps; Phase 3 enrages after 90 s. Reward: first `penjaga` slot item, unlocks Tide War tutorial hook.

---

## Part B: Garudhar (nature-leaning)

### Zone: Ash Peak Reach
- **Look:** basalt terraces climbing a smoking volcano, rope bridges between aeries, geothermal forges venting steam into pine and fern. Banners of red-dyed bark cloth. Fire-lit stone with no glass or chrome.
- **Mix:** 25% tech / 75% nature. "Living" tech only: forge-hearths with bound flame spirits, beast-bonded mounts.
- **Mobs:**
  1. Cinder Hare (L1-3): small fire-touched herd animal.
  2. Ash Strider (L3-5): long-legged bird, charges.
  3. Slag Imp (L4-7): fire elemental, ranged lobbing.
  4. Magma Boar (L6-8): armored beast, knockback charge.
  5. Rebel Clansman (L8-10): humanoid, duel challenge AI.
- **Five landmarks:**
  1. **The Oath Stone:** a basalt monolith where Garudhar swear; spawn and tutorial hub.
  2. **Wirakan's Aerie:** the warchief's high hall; main quest hub.
  3. **The Cold Forge:** a geothermal forge gone silent; level 4-7 area.
  4. **Refugee Strand:** a beach where Atlantean ships were turned away; wreckage and graves.
  5. **The Gliding Rim:** the crater edge for wind-courses and glide training; level 8-10 boss area.

### Garudhar classes (levels 1-10)
Skills at levels 1, 4, 8.

#### 1. Emberblade (melee burst)
| Skill | Lvl | CD | Range | Cost | Effect |
|---|---|---|---|---|---|
| Flame Cut | 1 | 2 | 3 | 8 Heat | 120% WD, applies Burn: 10% WD per 1 s for 3 s. |
| Oathstrike | 4 | 20 | 6 dash | 15 Heat | Dashes to target, 160% WD. Stuns 1 s if target below 30% HP. |
| Pyre Cleave | 8 | 15 | 4 cone 120 deg | 25 Heat | Hits up to 5 targets, 100% WD, +30% vs burning targets. |

#### 2. Windrider (mobility / glide striker)
| Skill | Lvl | CD | Range | Cost | Effect |
|---|---|---|---|---|---|
| Updraft Leap | 1 | 8 | 12 | 10 Heat | Leaps 12 m, 90% WD on landing, 1 s of safe fall. |
| Glide | 4 | 25 | self | 0 | Allows gliding for up to 6 s; drains 15 stamina per s. Cannot attack while gliding. Cancel on damage. |
| Talon Dive | 8 | 18 | 20 | 20 Heat | Dive from glide for 180% WD; if started above 8 m height, +25% damage. |

#### 3. Pyre-caller (ranged fire caster)
| Skill | Lvl | CD | Range | Cost | Effect |
|---|---|---|---|---|---|
| Spark Hurl | 1 | 1.5 | 20 | 10 Heat | 105% WD, travel time 0.4 s; can miss moving targets. |
| Ember Ward | 4 | 25 | 10 radius | 20 Heat | Ground zone for 8 s; allies inside gain +10% fire resist, enemies take 25% WD per s. |
| Storm of Cinders | 8 | 40 | 25 | 35 Heat | 6 hits over 3 s, 70% WD each in 5 m radius. Cast time 1 s, interrupted by stun. |

### Garudhar 6-quest starter line: "The Sea Took Them"

1. **Oath of the Stone** (L1). Beat: Garudhar identity, honor oath; wake at the Oath Stone.
   - Server rule: tutorial instance, `oath_taken` flag, kill 6 Cinder Hares; reward 100 XP + starter weapon. Kill credit server-authoritative.
2. **Ash on the Wind** (L2). Beat: Wirakan reads the mountain's shaking.
   - Server rule: timed escort-free scout run: reach 3 waypoints within 120 s. Server validates waypoint timestamps; failure resets without penalty.
3. **The Cold Forge** (L4). Beat: forges fed by the Veins; the heat is failing.
   - Server rule: interact-node with a 5 s channel, then spawn a wave of 4 Slag Imps (instanced to the player's party). Wave clear sets `forge_relit`; forge becomes a 20 min rest buff (+5% HP regen).
4. **Refugee Strand** (L6). Beat: Jayanti's argument; the player finds graves.
   - Server rule: zone-trigger plus choice dialogue: "Bury the dead" or "Take the salvage". Choice is stored in `strand_choice` (permanent per character); each choice yields different reward items (Honor Token vs 80 gold). No gameplay penalty for either.
5. **Duel at the Rim** (L8). Beat: honor duels; a Rebel Clansman challenges the player for the right to speak to Wirakan.
   - Server rule: consensual duel mode, 1v1, arena radius 15 m, 3-minute cap, no death penalty, HP floored at 1 in duel. Winner credited; draws are allowed. Declined duel is a re-offer after 30 s.
6. **The Gliding Rim** (L10). Beat: the First Spark; Wirakan sends the player to the Ash Peak Straits.
   - Server rule: glide-course plus boss instance (1-4 players). Boss "Slag Colossus" has 3 phases (100/65/30%); gliding platforms must be reached to dodge a lava pulse every 20 s. Reward: first `fire_bond` slot item and Tide War tutorial hook.

---

## Shared server rules the slice needs (summary)
- Per-character quest flags (`oath_taken`, `echo_heard`, `strand_choice`, `canon_ledger_found`, etc.): server-owned, versioned.
- Kill credit and loot: per-player, server-authoritative; quest items are character-bound.
- Interact-node with channel and interrupt: shared across both zones.
- Instanced boss with phases (HP thresholds) and party size 1-4.
- Duel mode with no death penalty.
- Resource types: Charge (Atlantean), Heat (Garudhar), regenerating 2 per s out of combat.
- Both L10 quests grant a spirit slot item, per the Penjaga mechanic in the world bible.
