# Specialist Jobs (Level 30 and 40)

Status: design v0.1. The vertical slice covers levels 1-10 only. This document fixes the shape so content tables, protocol and war design can host it later without rework.

## 1. Specialist signatures

Each people gets one signature "machine or pet" playstyle behind a job change at level 30 and a second advancement at level 40:

| Signature | What it does for the game |
|---|---|
| Mech pilot | Frontline bruiser, field and siege units |
| Summoner | Hunting power and support, scaled by summon points |
| Siege kit | Structure damage in the Chip War |

Lemurian keeps the three signatures and the 30/40 rhythm, and attaches each to a race, a story reason and a war role. The fourth race gets its own.

| Lemurian race | Lv30 specialist | Lv40 advancement | Signature kit |
|---|---|---|---|
| **Atlantean** (tech) | **Dwarapala Pilot** | **Dwarapala Colossus** | Temple-guardian-statue mech frames. *Gada* frame (close, club) and *Meriam* frame (long, cannon). |
| **Lemurian** (mystic) | **Gema-caller** | **Gema Sovereign** | **Gema**, echo-spirits shaped like temple beasts: *Makara* (guard), *Singa Barong* (striker), *Gajah Mina* (support). |
| **Garudhar** (nature) | **Pyre Sapper** | **Mountain Breaker** | **Siege Kit**: *Lahar Ram*, *Geni Ballista*, *Obor Tower*, powered by bound flame spirits. |
| **Nagari** (deep nature) | **Tide-shifter** | **Deep Warden** | Serpent form and a coral tide-wall. Spec later. |

Names borrow the visual world of Singasari and Majapahit temples (dwarapala guardians, makara water-beasts, barong masks) and the Kutai-to-Sriwijaya sea tradition. They are inspirations, not copies of sacred figures.

## 2. Why each one exists in the story

The specialist paths answer the central guilt of the setting: *what do we owe the spirits we used?*
- **Atlantean Dwarapala frames.** The old Lattice *forced* penjaga into machines. A Dwarapala frame is built around a penjaga that **chooses** to stay. This is Mahes' line from the slice: "A penjaga that chooses to stay is not a prisoner." The Lv30 rite is a conversation, not a binding.
- **Lemurian Gema.** The Gema are echoes of the dead singers of Ayu-Laras, borrowed with consent from Seruni's choir. Summoning them is a duet. Their strength rises as the player keeps the songs of the sunken halls.
- **Garudhar Siege Kits.** Garudhar distrust "dead" machines. Their kits run on bound flame spirits that are fed and honored, so the siege weapon is a living ally.

Rite quests, one per race at Lv30 and Lv40 (story beat, then the server rule it needs, same pipeline as the slice):
- Atlantean Lv30 **Covenant of the Dwarapala**: ask a penjaga in a drowned Hesperidha workshop to join you. Rule: dialogue choice sets `bond_consent`, frame unlocked.
- Lemurian Lv30 **First Echo**: hear the choir at a sunken Vein-site and choose a Gema. Rule: zone trigger plus choice, `gema_first` flag.
- Garudhar Lv30 **Oath of Ash**: forge your kit at the Cold Forge's living flame. Rule: channel plus short wave fight, `kit_forged` flag.
- Lv40 rites repeat the shape with a harder boss and a second choice (frame variant, Gema fusion, kit upgrade).

## 3. Design improvements

1. **A mode, not a dead end.** A specialist should not be weak without the machine. Here the specialist kit is a *mode*: you keep your base class bar and can mount, summon or deploy as a switch with a short transition. A solo Pilot still plays like a Lattice Gunner on foot.
2. **Each role is needed in the Tide War.** Mech = Beacon guard and frontline, Gema = healing and area control, Siege Kit = the only fast way to break a Beacon. No role can be replaced by a bigger damage number. This supports the four-way war balance note in the world bible.
3. **Fuel ties to the Veins.** Frames, Gema and kits consume *mustika* (refined Vein crystal). Heavy specialist play pushes mining, which wakes the Dreaming Vein: the existing anti-snowball loop becomes a story cost of fighting with machines.
4. **Bond level instead of a pure stat.** Every spirit in a kit has a bond level that rises when you appease it (offerings, rest, honoring) and drops when you overuse it. Higher bond improves performance and unlocks a voice line. This reuses the penjaga slot mechanic.
5. **Anti pay-to-win.** Frames, Gema and kits are earned by rite quests and crafted. Cosmetic skins are the only thing that may be sold.
6. **Cross-class stays allowed within a race,** but a character holds one specialist path at a time; changing costs a rite fee, not gold sinks that punish experimentation.

## 4. Server and client architecture notes

- Content: `content::specialist` lists the four paths, their unlock levels and race. Classes get a `tier` and `parent` when they are added.
- New skill kinds: `Summon` (spawn an owned entity), `Mount` (swap the player's state to a frame), `Deploy` (spawn a structure). None of these are implemented in the slice; skills are marked `Kind::Todo` until then.
- New entity types: **Pet** (owner id, AI follows owner), **Frame** (a player state flag with its own HP pool and skill bar), **Emplacement** (structure with HP, used by Siege Kit and Beacons).
- Protocol: append only. Candidates: `PlayerState.flags` bit for mounted, `Snapshot.pets`, `Snapshot.structures`.
- Load: pets and structures count against interest management caps (`VIEW_*`); the bot-swarm benchmark must include Gema-callers before this ships.

## 5. Open questions
1. Do Pilots keep base class skills while mounted, or swap bars? Default above: keep, with a transition.
2. How many Gema can one Gema-caller field at Lv30 versus Lv40? Suggest 1 and 2, capped by the Resonance meter.
3. Can Siege Kits damage players or only structures and mobs? Suggest low damage to players so Sappers are not pure griefers.
