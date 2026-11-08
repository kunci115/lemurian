# Equipment Upgrades: Attunement (Auric Vein economy)

Status: implemented 2026-11-03 (v0.2). Server rules in `server/crates/content/src/attune.rs`, wire messages
`Attune`/`AttuneResult`/`Grades`/`AttuneRules`/`PlayerGrades`, client strip in `HudBags.AttuneStrip`, sheen in
`GradeSheen`. Grain comes from the Pande stock, from Vein-touched mobs (Crystal Yuyu, Slag Imp 2%; elites 10%;
Slag Colossus 1-3 on every kill), and from channel-node mining (10 s hold, node rests 60 s, 20 grains/day per
account). The daily tally rides in save version 9, so a relog or restart does not refill it. Every name, item and number here is Lemurian and tunable.

## 1. Lore and naming

The Veins store sound, light and memory (`docs/lore/world-bible-v0.1.md`). A **Mustika Grain** is one refined grain of
Vein crystal, sung quiet until it holds a remembered note. It is a material, not a spirit amulet: `Dwadasa Mustika`
and `Bara Mustika` are the Penjaga/fire-bond quest items and stay separate.

| Term | Meaning |
|---|---|
| **Mustika Grain** | Stackable upgrade material (`MUSTIKA_GRAIN`), 99 per slot |
| **Attunement** | The upgrade act; a piece is "attuned" to a new note |
| **Pande Mustika** | The Vein-smith NPC who performs it (*pande* = smith) |
| **Snapped note** | Failed attempt: grain burns out, note does not take |
| **Forgetting** | +7 failure: the piece loses one grade it had learned |

A Pande does not forge the piece again. The piece remembers the hand that made it; attunement teaches one more note,
and the grain is the lesson. **Pande Wreda** (Atlantean) and **Pande Karuna** (Garudhar) work the starter outposts.

**Why failure is dangerous.** The grain is a piece of the Dreaming Vein's memory; burning one is a small erasure, and
every attempt feeds the same **Vein stir** counter as mining. A failed +7 never destroys the item (owner rule), but the
piece forgets a grade. Mass attunement is mining by another name, so the anti-snowball loop needs no second mechanic.

## 2. Material economy

| Source | Yield | Gate / cadence | Notes |
|---|---|---|---|
| Pande stock | 1 grain for **120 kepeng** | Unlimited; kepeng sink | Primary faucet |
| Vein-touched mobs | 1 grain, 2% roll | Existing loot roll; elites 10%, bosses 1-3 (**in**) | Crystal Yuyu, Slag Imp, Slag Colossus |
| Channel nodes | 1 grain per 10 s channel (**in**) | Node cooldown 60 s; **20 grains/day per account**, saved (**in**) | Reuses `Channel{secs}`; damage/movement interrupts; quest channels take priority |
| Auric ore refining (later) | 10 ore -> 1 grain | Refining fee 30 kepeng | Ties sink to the mine; not built |

The grain is the only item consumed; the target is unchanged. Kepeng burns through `ledger` with reason `attune`; the
grain burns with `attune:grain:<item_id>:<from>-><to>`. A stack is one bag entry, so the ledger would need
`burn_stack(kind, count, from, reason)` rather than 99 item burns. **Not built:** the world still burns grain and
kepeng through its own counters (`vein_stir`, `kepeng_burned`), because `ledger` tracks unique instance items and is
not wired to bag stacks; the conservation test for grain waits on that.

**Anti-snowball.** One server counter, `vein_stir: u64`, planned for Dreaming Vein boss phases: mining adds 1 per 10
ore, attunement 1 per grain burned, and the boss phase reads it. No per-player penalty, no new bar, no upgrade tax.
The Pande warns at 10k / 25k / 50k stir; channel nodes and the daily cap are the bot-facing faucet.

## 3. The mechanic

### 3.1 Target and gate
- Target must be **worn or in a bag**; `place` 0 = equipment slot 0..=10, `place` 1 = bag slot 0..=124.
- Gear only (`slot != SLOT_NONE`); rings, amulets, shields allowed. Quest items, potions, bags, junk refused.
- Pande in zone, within `INTERACT_RANGE`, alive, not channeling; one attempt per **2 s** (`attune_ready`, not saved).
- Cap `effects::UPGRADE_MAX = 7`; no attempt at +7. Refused attempt burns nothing.

### 3.2 Chance, cost and outcome
`tier = gear::family_tier(item.family)`, 0..=9. `fee = ceil(base_fee * (100 + 25 * tier) / 100)`;
`grains = base_grains + tier / 3` (integer division). The target is never consumed.

| Attempt | Success | Grains | Fee (base) | Stat bonus | Failure |
|---|---|---|---|---|---|
| +1 | 100% | 1 | 40 | +4% | - |
| +2 | 100% | 1 | 80 | +8% | - |
| +3 | 100% | 2 | 140 | +12% | - |
| +4 | 100% | 2 | 220 | +16% | - |
| +5 | 60% | 3 | 380 | +20% | Grain + fee lost; item stays |
| +6 | 40% | 4 | 650 | +25% | Grain + fee lost; item stays |
| +7 | 25% | 6 | 1100 | +30% | Grain + fee lost; item drops to **+5** |

Safe path to +4: 6 grains + 480 kepeng before tier scaling. A tier-9 +7 attempt is 9 grains + 3,575 kepeng, roughly
70 grains and 30k kepeng in expectation. **+4 is the practical target; +7 is a capstone.** Tune the fee first, not
the chance. Failure never destroys the item; +5/+6 are material-only, and only a failed +7 forgets a grade (never
below +5).

### 3.3 Does the grade transfer?
No. The grade belongs to the **item instance**, not the slot. Replacing a set piece leaves the attuned piece in the bag
with its grade; the new piece starts at +0. No transfer fee, no salvage; sale returns unmodified base sell price (a
grade premium is an owner decision). Set bonuses apply **after** upgrading: sum upgraded stats, then apply 2/3/5.

### 3.4 How grade shows on the character
`effects.rs` already defines the mapping and the sheen, so no new art is needed:

| Upgrade | 0-1 | 2-3 | 4-5 | 6 | 7 |
|---|---|---|---|---|---|
| `Grade` | `None` | `D` | `C` | `B` | `A` |
| Sheen | none | strength 0.25, flicker 3.0 | env, scroll 0.2, strength 0.4 | env, scroll 0.5, strength 0.6 | env, scroll 1.0, strength 0.85 |
| Stat bonus | +0 / +4% | +8% / +12% | +16% / +20% | +25% | +30% |

`effect_index(item.level, upgrade) = 1 + set_tier * 5 + grade`. The `+n` number is UI text; the visible glow is the
`Grade` sheen. The client learns it exactly as follows:
- **Self:** `ServerMsg::Grades { equip: Vec<u8>, bag: Vec<u8> }`, sent on join and after any inventory, equipment or
  attunement change. `equip` is 11 entries, `bag` one per bag slot (<=125). The client draws `+n` in tooltips and the
  equipment panel.
- **Other players:** `ServerMsg::PlayerGrades { id: u32, grades: [u8; 7] }`, sent on entering view and when worn
  grades change. Seven bytes match the seven look slots; the client maps each byte through `Grade` and `sheen`.
  `PlayerState.WIRE_BYTES` and snapshots are unchanged.
- **Rules:** `ServerMsg::AttuneRules` carries chances, grains, fees and stat percentages, so the client shows the next
  chance and display stats without hardcoding a rule. The server remains the authority.

## 4. Character power

Formula: `upgraded = ceil(base * (100 + pct) / 100)`, applied to `bonus_max_hp`, `bonus_damage` and `defense`; `gear.rs` values are unchanged, and no new stat exists.

| Piece (existing base) | Base | +4 | +7 | Next tier base | Read |
|---|---|---|---|---|---|
| Kutai War-Arms (t0 sword) | 6 dmg | 7 (+1) | 8 (+2) | 13 (t1) | +7 is ~60% of a tier; starter gear is disposable |
| Majapahit War-Arms (t2 sword) | 22 dmg | 26 (+4) | 29 (+7) | 31 (t3) | +7 nearly equals a new t3 weapon |
| Auric Tide War-Arms (t9 sword) | 114 dmg | 133 (+19) | 149 (+35) | none (cap) | +4 is ~1 tier; +7 is the capstone |
| Majapahit Golden Kawaca (t2 upper) | 79 HP / 22 def | 92 / 26 | 103 / 29 | 114 / 31 (t3) | +7 is ~90% of the next tier |

Full-character check, sword at level 11: base 40; t2 weapon total 62, +4 total 66, +7 total 69; t3 is 71. A +4 is a
visible milestone (+6.5% damage) but t3 is still better, so it is not mandatory. At level 50, t9 +7 is 267 vs 232
unaattuned and 215 for t8: a capstone. Armour uses the same percentages on HP/defence; set percentages apply last.

## 5. Server authority and protocol

Every attempt runs in the tick handler, all-or-nothing: validate (`seq`, alive, range, cooldown, gear, grade < 7,
grains >= need, kepeng >= fee), burn fee via the world's `burn_kepeng(..., "attune")` counter, burn grains from the bag
(the ledger `burn_stack` entry is still a TODO, §2),
roll server RNG, apply grade, send. Failed validation mutates nothing; the client never sends a roll or a grade.

**Rate limit:** 40 ticks (2 s) per character, plus existing monotonic `seq` and alive check. The 20-grains/day channel
cap limits the faucet; the fee limits the sink; neither is client-enforced.

**Protocol (append-only; existing indices and golden bytes unchanged):**

| Variant | Fields | Notes |
|---|---|---|
| `ClientMsg::Attune` | `seq: u32, npc: u16, place: u8, index: u8` | Tag 17. `place` 0 worn / 1 bag |
| `ServerMsg::AttuneResult` | `item: u32, grade: u8, result: u8, text: String` | Tag 23. 1 success, 2 fail, 3 downgrade, 4 refused |
| `ServerMsg::Grades` | `equip: Vec<u8>, bag: Vec<u8>` | Tag 24. Full state after change |
| `ServerMsg::AttuneRules` | `chances: [u8; 8], grains: [u8; 8], fees: [u32; 8], pct: [u8; 8]` | Tag 25. Sent on Pande interact |
| `ServerMsg::PlayerGrades` | `id: u32, grades: [u8; 7]` | Tag 26. Enter view / grade change |

Golden example: `Attune { seq: 7, npc: 13, place: 0, index: 5 }` = `11000000` `07000000` `0d00` `00` `05` (bincode
little-endian, enum tag `u32`). Add that hex and the four server variants to `server/crates/protocol/src/lib.rs`
(`mod golden`) and `client/Assets/Tests/CodecTests.cs`; mirror structs in `client/Assets/Scripts/Net/Protocol.cs`.
`Inventory`, `Equipment` and `PlayerState` do not change. Two later compat fields were appended (goldens updated):
`ItemInfo.tier: u8` carries `gear::family_tier` so the client prices attempts from the server's tier rather than the
item level, and `ServerMsg::Shop.pande: bool` lets the client show the attunement strip only at a Vein-smith. Both are
append-only; older fields keep their indices.

## 6. Persistence

Current save stores `items: Vec<(u32,u32)>` (id, count) and `equipment: Vec<u32>` (ids), so a grade has nowhere to
live. Changes:
- `Player.items: Vec<(u32,u32)>` -> `Vec<ItemStack { id: u32, count: u32, grade: u8 }>`; gear never stacks, so one
  grade per bag entry is exact. `Player.equipment: [u32; 11]` -> `[GearRef { id: u32, grade: u8 }; 11]`.
- `SaveData.items` -> `Vec<(u32,u32,u8)>`; `SaveData.equipment` -> `Vec<(u32,u8)>`. Fallback: keep old vectors and
  add parallel `bag_grades: Vec<u8>` / `equip_grades: Vec<u8>`, but the tuple avoids desync after bag compaction.
- Bump `SAVE_VERSION` 7 -> 8. **The current loader drops any version mismatch**, so a v7 reader is mandatory: read
  old tuples, pad `grade = 0`, continue. Without it, every existing character is deleted on deploy.
  *(Built as planned; the mining tally later took the version to 9 with a v8 reader, so both migrations now exist.)*
- Validate on load (clamp `0..=UPGRADE_MAX`, zero non-gear, keep invalid-id drop); `to_save`/`apply_save` carry the
  grade. `refresh_look` is unchanged (no free bits); grade rides in `Grades` / `PlayerGrades`.

## 7. Client UI

Host in **`HudBags.cs`** as a three-row strip under the 5x5 grid, drawn while the Pande's shop is open and
`AttuneRules` has arrived. No new window; reuse the guide's `Frame`, `Fill`, `Text`, `Button`, 11-unit minimum text.

| Row | Contents |
|---|---|
| Target | `[<] Worn: Weapon +3 [>]` cycles worn slots; bag gear is selected by left-click (gold outline); Shift-click still sells |
| Cost | `Next +4: 100%   2 grains (6 owned)   480 kepeng`; at max `Already +7` |
| Action | `Attune`; disabled with hover reason when no grain, no kepeng, out of range, dead, or +7 |

Per attempt: `Attune` disables, sends `ClientMsg::Attune`; `AttuneResult` updates grade and strip, `Grades` refreshes
tooltips, `SelfState` refreshes max HP if worn. `Notice` kind 0 on success ("The note holds. Majapahit War-Arms is now
+5."), kind 4 on failure ("The grain burns out. The note slips: +4.") and downgrade ("The piece forgets itself: +5.").
Success pulses the sheen; failure flickers the icon ~300 ms. No bounce, no full-screen animation. `PlayerGrades`
drives other characters' sheen; no number floats over their heads. Tooltips add `+n` in gold plus an "Attuned +n"
line, with display stats from `AttuneRules.pct` (display only; server owns the number).

## 8. Test plan

**Content / rules**
- `chance_table_boundaries`: 4 -> 100, 5 -> 60, 6 -> 40, 7 -> 25, 8 -> 0; `grade_for(0..8)` matches `effects.rs`;
  `UPGRADE_MAX == 7`. `cost_scales_with_tier` (0 vs 9); `stat_bonus_ceiling_and_set_order` (ceil, set % after sum).

**World / authority**
- `safe_grades_never_fail_even_with_a_failing_rng` (+1..+4 consume exact table amounts).
- `no_attempt_without_grain_or_kepeng`: no mutation, no ledger entry.
- `failed_risky_attempt_burns_material_and_keeps_the_item`: +5 fail spends 3 grains / 380 kepeng, grade stays +4.
- `failed_plus_seven_forgets_one_grade`: +6 -> +5, item not destroyed, no second roll.
- `wrong_target_max_grade_range_and_rate_limit_are_refused`: quest item, consumable, +7, far, dead, 2 s repeat all
  leave state untouched; `worn_and_bagged_targets_both_work`; `ledger_counts_conserved` (minted = bag + burned).

**Persistence / protocol**
- `grades_round_trip_through_save` (+5 bag, +3 worn); `v7_save_loads_with_zero_grades` (pads, no deletion).
- `protocol_golden_attune_and_grades`: five variants, Rust + C# same hex; `Grades` fits `MAX_PACKET`.

**Client**
- `HudBags` strip: empty, normal, disabled, success, failure, downgrade; longest name and 6-digit kepeng at 1280x720
  and 1920x1080. Sheen at +2/+4/+6/+7 on wearer and another player via `PlayerGrades`.

**End-to-end:** buy 6 grains, +1..+4 succeed, force +5 fail (weapon still +4, grain/kepeng gone), restart, log in:
+4 persists, second character sees sheen, no grain duplicated.

## 9. Open questions for the owner

1. **Smith or Vein site?** Recommend Pande NPC now (reuses `Interact`/trader); site-forging later.
2. **Failed +6 forgets too?** Recommend no: only +7 downgrades; +5/+6 loss is material-only.
3. **Per-item or transferable?** Recommend per-item; transferable makes gear swaps free.
4. **Sell upgraded gear at base value?** Recommend yes for v1; a premium needs a cap.
5. **Confirm cost curve:** `fee * (100 + 25*tier)/100`, `grains + tier/3`; lower the 25 first if +7 is too steep.
6. **One grain or two?** Recommend one `Mustika Grain` shared with future specialist fuel.
7. **Gate +7 behind a boss drop?** Recommend no for v1; 25% and the fee already gate it.
8. **Observers see sheen only, no `+n`?** Recommend yes.
