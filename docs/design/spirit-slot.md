# The Penjaga Spirit Slot

Status: phases 1 and 2 implemented 2026-11-03. Server rules in `server/crates/content/src/spirit.rs`; world logic in
`World::spirit_action`, `spirit_on_kill`, `spirit_on_death`, `spirit_rest`, `spirit_ward` and `spirit_brand`
(`server/crates/gameserver/src/world.rs`); wire messages `Spirit`, `SpiritState`, `SpiritResult`, `SpiritRules` and
`SpiritAura`; save version 10 (`spirit`, `spirit_day`, `spirit_week`); client medallion and panel in
`Hud.EquipmentPanel` / `HudBags.SpiritPanel`, and the companion in `Game/SpiritWisp.cs`. Every name, number and rule here is Lemurian and tunable.

## 1. Lore

A **penjaga** is a guardian spirit. The old Lattice forced spirits into reactor cores; the Houses called that
engineering, and Mahes called it a crime. A freed penjaga may choose to stay with a person, but it does so as a
guest, not as a battery. The mustika is the stone it sleeps in: a quiet vessel, not an amulet, never worn and never
sold. When the bearer fights beside it, listens at the old places and keeps the weekly rite, the **ikatan** (bond)
deepens and the guest acts on its own. When the bearer is reckless, it grows **gelisah** (restless) and withdraws.

Each people has one vessel and one listening site:

| People | Vessel | Site | Gift |
|---|---|---|---|
| Atlantean | **Dwadasa Mustika** (from the Unfinished Ring) | **Weeping Core**, Reactor Hall | **Dwadasa's ward**: intercedes for a share of a blow |
| Garudhar | **Bara Mustika** (from the Cold Hearth line) | **Cold Hearth**, Ash Peak | **Bara's brand**: leaves a burn on a marked foe |

A character may never bind the other people's mustika. The vessel is a quest item with no worn stats; it stays in the
bag and is never consumed by binding, release or the rite.

## 2. Rules

### Bond and rank

Bond runs 0-100. The server maps it to a rank; the client only names the number.

| Bond | Rank | Name | Meaning |
|---|---|---|---|
| 0 | 0 | *Tidur* | dormant; no gift |
| 1-49 | 1 | **Mendengar** | the spirit listens and begins to act |
| 50-99 | 3 | **Menetap** | it settles; the gift strengthens |
| 100 | 5 | **Bernama** | it has a name; the full gift |

### How bond moves

| Act | Bond | Cadence / cap | Notes |
|---|---|---|---|
| Bind a fresh vessel | starts at **1** | 2 Mustika Grain | Site, calm and bag check; no RNG |
| Wake a sleeping vessel | keeps bond | 1 grain | Same site and checks |
| Release | bond kept | free | Toggles `bound`; the stone stays in the bag |
| Weekly rite | **+15** | once per 7-day week, 1 grain | Also clears all strain |
| Qualifying kill | **+2** | **20/account/day** | Mob level no more than 5 below the character |
| Death | **-5** | each death | Also +1 gelisah; never below 0 |

Kills by a spirit at rest, at 5 strain or at 100 bond do not count. Trivial kills (character more than 5 levels
above the mob) do not count. Bond notices appear only when the spirit reaches 50 or 100; the state message carries
every other change.

### Gelisah (strain)

Strain runs 0-5. Death adds 1. At 5 the spirit acts for nobody: no ward, no brand, no kill-bond. One strain clears
after **60 seconds out of combat**, then one per further minute. The weekly rite clears all strain at once.

### Acting

| Rank | Dwadasa ward (Atlantean) | Bara brand (Garudhar) |
|---|---|---|
| 1 (Mendengar) | 25% of a blow, 60 s cooldown | every 4 direct hits, 10%/s for 3 s |
| 3 (Menetap) | 35% of a blow, 45 s cooldown | every 3 direct hits, 10%/s for 3 s |
| 5 (Bernama) | 45% of a blow, 30 s cooldown | every 3 direct hits, 15%/s for 3 s |

The ward answers only when a blow would take the bearer **below 30% max HP**; it never prevents the hit entirely.
The brand is applied by the bearer's own direct attacks only: burn ticks, turrets and zone effects never brand. The
burn uses the existing `Burn` DoT slot and credits the bearer.

## 3. Acts and refusals

`ClientMsg::Spirit { seq, site, action }`: action **0 bind/wake**, **1 release**, **2 weekly rite**. The server
validates, in order:

1. Alive and not channelling.
2. Out of combat for 5 seconds.
3. `site` matches the character's people (1 Weeping Core, 2 Cold Hearth).
4. The site is in this zone and the character is within node range.
5. The mustika is in the bag (bind only).
6. For bind: not already bound; the right grain price is held.
7. For rite: bound, bond below 100, week not yet used, 1 grain held.

Every refusal costs nothing, sends `SpiritResult { result: 2, text }` and a red notice. A success spends only what
the act names, and `SpiritState` follows immediately. Every completed act stirs the Vein (`vein_stir`), in step
with mining and attunement: the spirits are waking, and the world notices.

## 4. Wire format

Append-only, bincode fixint LE. `Spirit` is client tag 18; the four server messages are tags 27-30.

| Message | Fields |
|---|---|
| `Spirit` | `seq u32`, `site u16`, `action u8` |
| `SpiritState` | `vessel u32`, `bond u8`, `strain u8`, `bound bool`, `rank u8`, `ready_secs u8` |
| `SpiritResult` | `action u8`, `result u8` (1 done, 2 refused), `vessel u32`, `bond u8`, `text String` |
| `SpiritRules` | `site u16`, `bind_grains u8`, `rebind_grains u8`, `rite_grains u8`, `day_cap u8`, `week_bond u8`, `absorb [u8;3]`, `every [u8;3]`, `brand_pct [u8;3]` |
| `SpiritAura` | `id u32`, `vessel u32`, `rank u8` (vessel 0 = none) |

The three arrays hold ranks 1, 3 and 5. Rules and state are sent on join and on every zone move, so the sheet works
away from the site; the client never invents a price. `SpiritAura` is sent to the character and everyone in the 3×3
cell around them when a companion appears, changes rank or goes away, and is repeated beside the keyframe for anyone
who walks into view; the common case (nobody nearby has a spirit) sends nothing. Goldens live in
`protocol::tests::spirit_goldens` and `CodecTests`.

## 5. Client

- The equipment sheet's title row carries a **medallion** (grey asleep, pale blue Mendengar, amber Menetap, gold
  Bernama). It appears once the server reports a vessel or the bag holds a mustika.
- The medallion opens a compact panel beside the sheet: vessel name, bound/sleeping state, bond bar and rank, the
  people's gift, strain or the site hint, grain held and the next act's price, then **Bind/Wake**, **Release** and
  **Rite**. Buttons send intent only; the server decides.
- The mustika's bag tooltip names it a "Penjaga vessel" and shows its bond, rank and state, or the site to carry it
  to.
- The first binding opens the panel by itself; it can be closed with `x`.
- A small companion light circles the left shoulder while the spirit is bound and awake: pale ice for the
  Dwadasa, ember for Bara. Rank changes its size and brightness (Mendengar, Menetap, Bernama); it is decorative,
  has no collision, casts no shadow and is driven only by `SpiritAura`. Motion is local, so the network cost is one
  9-byte message per appear/rank-change/disappear and one beside each keyframe.

## 6. Save and migration

`SaveData` gains `spirit: Option<SpiritSave { vessel, bond, strain, bound, counter }>`, `spirit_day: (u32, u16)` and
`spirit_week: u32`. `SAVE_VERSION` is 10; v9, v8 and v7 saves still load with an empty spirit slot. A v9 save that
wore a mustika in an amulet slot has it stripped from the slot and a copy put in the bag; the item is never lost.

## 7. Tests

Rust: content rules (ranks, caps, effect tables, vessel and site totality), save round-trip and v9 migration, and
gameserver tests for site/grain, second spirit and wrong people, release/rebind, kill cap and save, weekly rite,
death, ward, Bara brand and dormant spirit, rest, aura on bind/release, keyframe repair and rank-change announce.
Unity: codec goldens for all four server messages and the client message. Current suite: 208 Rust, 60 Unity EditMode.

## 8. Not built (phase 2 and later)

- Voice lines and dialogue at rank-ups; the notices are text only.
- Spirit-versus-spirit encounters, appeasement offerings other than grain, and per-job spirit kits.
- A dedicated spirit tab; the sheet still lives beside the equipment panel.
- The spirit's grain burns now have `ledger` debit lines (`Currency::Grain`); balances are still world counters and
  the journal is in memory only.
