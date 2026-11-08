# World structure: zones by level, peoples, towers, fortresses, pit bosses (v0.1)

Owner brief (Nov 1): design a world layout for four peoples (Lemurian, Atlantean, Garudhar, Nagari) and our lore (the drowned continent Sundara, the Veins, the Deep Lattice). Every name, place and number below is ours and a placeholder for tuning. Place names marked (p) are proposals.

## 1. World structure principles
- A **level ladder of places**, each place a different map: starter hub (1-10), a connected outpost (10-20), contested fortresses (20-35), a separate realm reached by airship (35-45), a hunting desert (35-40), and a volcanic end zone (45-50).
- **Each people has its own safe base**, and the bases with a **tower** are closed to other peoples (the tower destroys any intruder of another people instantly); the starter hub and outpost have no tower, so nothing is ever closed to a new player.
- **Contested ground** (fortresses) that other peoples can reach only by a long, dangerous way through a **mining and war zone**, with scheduled battles.
- **Guilds** that earn points by fighting and can own a fortress (with a guild bank NPC).
- **Pit bosses** that need dozens to hundreds of players, with loot that follows total damage and favours the people that did the most.
- Job advancement through the people's **leader NPC**.

## 2. Map ladder (our names)
| Levels | Place (p) | Who can enter | Notes |
|---|---|---|---|
| 1-10 | **The Reach** (hub): Kemuning Reach (Atlantean), Ash Peak Reach (Garudhar), Tidal Spire Reach (Lemurian), Coral Reach (Nagari) | own people only | no tower, starter quests and shops (built for two peoples) |
| 10-20 | **Pos Gapura** (outpost): a harbour-fortress reached by a portal from the Reach | own people | no tower, second shops, job-1 skills 10-20 |
| 20-35 | **Benteng Pamalayu** and **Benteng Kawi** (p), two temple-fortresses | everyone, but only on foot through the war zone for other peoples | each has a pit boss and an owner guild; the owning people's tower area is not here, the fortress is open ground |
| war zone | **Tambang Kawah** (the mining crater) | everyone | Vein mining (resource for crafting), and the scheduled war where peoples try to destroy each other's **Lattice Core** (the thing each people's power rests on) |
| 35-45 | **The Underside** (the Deep Lattice realm: the airship leaves from each fortress dock) | everyone, level 35 or more, by airship only | a different realm: every people has a walled base here WITH a tower (small shop, farming and hunting supplies); open hunting ground between the bases |
| 35-40 | **Padang Garam** (salt desert) | everyone, level 35 or more, via a portal | each people arrives by its own portal at a different spot, no guards; it is the only way on to the caldera; hunting and a pit boss |
| 45-50 | **Kaldera Toba** (p, volcanic caldera) | level 45 or more, through Padang Garam | the end zone: the hardest monsters, the strongest pit boss, the rarest drops |

Level ranges are soft: a lower-level character can enter (with a warning), the monsters simply hurt more and give less. Only the **towers** are hard walls.

## 3. People rules
- **Entering another people's base** is impossible when it has a tower: the tower is a server rule ("hostile if the intruder's people differs and the base is tower-protected"), not a monster. It has a fixed enormous damage that kills at once, with a short warning border. Hubs, outposts, fortresses, the war zone and the wild realms have no tower.
- **Leader NPCs**: each people has a leader at the hub (Atlantean: the High Warden of the Houses; Garudhar: Wirakan, already in the story; Lemurian: the Mother of the Tide Council; Nagari: the Warden of the Deep (p)). Level Up Job is done at the leader's side: the existing job masters (Ki Wiraguna, Ibu Tarini) become the leader's **voice** NPC that stands next to the leader, so the trials are checked there.
- **Chat and trade stay per people** by default (the faction war); a global market tab exists (ui-style-guide.md).

## 4. War and fortress ownership
- **Guild points**: killing in a fortress zone and its pit boss gives the guild points by damage dealt; a weekly ranking decides the **owner guild** of each fortress for the next week (it takes a share of the shop tax and holds the fortress **guild bank** NPC and a small banner effect).
- **Scheduled war** (twice a week, 40 minutes, announced a day ahead): in Tambang Kawah every people has a Lattice Core; destroying an enemy's core in the window gives that people a week-long bonus (more XP, cheaper shop tax, a title); the number of cores destroyed is the score. With four peoples there are four cores and each people can attack the other three.
- Dying in the war zone has no XP loss; there is a repair cost only.

## 5. Pit bosses
- **What**: one per fortress, per desert, per Underside, per caldera. A pit boss has an enormous HP pool and regeneration, scaled to the expected group: about 40 players for a fortress at level 40 (so a solo player can never win), 100 for the desert and the Underside, 200+ for the caldera. The pit boss also scales up slowly with how many players are fighting it (so 5 players still cannot kill it and 300 do not trivialise it).
- **Loot rights follow total damage by PEOPLE first**: the people that dealt the most total damage gets first pick of the drop pool, then the next. Inside the winning people, items go to the top damage dealers by their share (a personal roll weighted by share, with a minimum share of 0.5 percent to qualify so nobody leeches), and the people with the most **hits** get a bonus roll. Everyone who qualified gets a guaranteed consolation (kepeng and materials). A bad-luck counter guarantees a rare drop after a number of unlucky boss kills.
- **Drops**: rare items only: the high sets (Lv 20+), weapon upgrades, materials and unique cosmetics; never needed for progress, so a casual player is never locked out.
- **Server need**: the damagers list already exists (the boss credit loop); the pit boss needs an HP scaling rule, the per-people damage ledger, and the loot allocator.

## 6. What this changes in the design we already have
- Zones: today one `World` per zone and the router picks the zone by the people at Hello. We need **portals** (a message that removes the character from one world and joins it to another with its save data, then moves the router entry), several zones per people, and zones shared by all peoples.
- Levels 10-50 need content in the order of the table: monsters, quests, shops, one pit boss each. The Underside and Padang Garam are the same engine with different monsters.
- Towers are one rule: a zone defines `closed_to_others` regions; the server checks it every tick for players of another people.
- Guild system (founding, ranks, bank, points) is a prerequisite for fortress ownership.
- The Lemurian and Nagari peoples need their hubs, classes and models before the four-people war makes sense; until then the war zone runs with two peoples.

## 7. Build order (each step is tested and committed)
1. **Portals and a second zone per people** (the outpost at 10-20): character transfer between worlds, router update, Zone message, tests that nothing is lost or duplicated (items, kepeng, job state).
2. **Tower rule** and the base of one people in the Underside (a closed region), with warning and instant removal for intruders.
3. **Pit boss framework**: HP and regeneration scaling, damage ledger by player and people, loot allocator with the rules of section 5, bot tests with 50 to 200 bots.
4. **Guild basics** and fortress points.
5. **Scheduled war** and Lattice Cores.
6. Content for levels 10-50 in the order of the table; Lemurian and Nagari hubs.
