# Advanced Jobs: Skill Progression Spec (v0.1)
Status: implemented (server rules, protocol byte, client UI). Source: `docs/story/slice-design.md`, `docs/lore/world-bible-v0.1.md`,
`docs/design/economy-progression.md`, and `server/crates/content/src/{lib,job,specialist}.rs`.
Base jobs stay attack-only; defence, healing, control and support unlock only with the specialist job.
All numbers are tuning starting points. Names are Lemurian and original.
## 1. ID map, data model, save and protocol
### 1.1 ID bands
Base skills keep `job * 100 + n`; the Lv27 wave is `n = 4..6`. Specialist skills take a separate band,
`class * 1000 + n` with `n = 7..12` (tier 2 at Lv30 is `7..9`, tier 3 at Lv40 is `10..12`). All ids fit u16.

| Class | Job | Lv1 basics | Lv27 wave | Specialist I (Lv30) | Specialist II (Lv40) |
|---|---|---|---|---|---|
| 1 Lattice Gunner | Bolt | 201-203 | 204-206 | 1007-1009 | 1010-1012 |
| 2 Forgewright | Weave | 301-303 | 304-306 | 2007-2009 | 2010-2012 |
| 3 Aegis Warden | Blade | 101-103 | 104-106 | 3007-3009 | 3010-3012 |
| 4 Emberblade | Blade | 101-103 | 104-106 | 4007-4009 | 4010-4012 |
| 5 Windrider | Bolt | 201-203 | 204-206 | 5007-5009 | 5010-5012 |
| 6 Pyre-caller | Weave | 301-303 | 304-306 | 6007-6009 | 6010-6012 |

Wave 2 is shared by both peoples of a job. Specialist skills are class-locked: a Lattice Gunner never
sees Windrider skills even though both are Bolt.
### 1.2 `SkillDef` additions and lookup
```rust
pub struct SkillDef {
    // ... existing id, job, name, level, cooldown_ms, range, cost, wd_pct, kind, area, duration_ms, tick_ms
    pub class: u8,           // 0 = shared base skill; 1..=6 = that class only
    pub tier: u8,            // 1 = basic job (wave 1 and 2); 2 = specialist Lv30; 3 = specialist Lv40
    pub req_rank: u8,        // required rank in each listed base skill (1 = no rank requirement)
    pub req_skill: [u16; 3], // base ids that must all reach req_rank; 0 = unused slot
}
```

`SKILLS` becomes 18 entries, 6 per job in this exact order:
`101..106, 201..206, 301..306`. `SPECIALIST_SKILLS` is 36 entries in class-major order:
`1007..1012, 2007..2012, ..., 6007..6012`.

```rust
pub fn skill(id: u16) -> Option<&'static SkillDef> {
    if id < 1000 {
        let (job, n) = ((id / 100) as usize, (id % 100) as usize);
        if job == 0 || !(1..=6).contains(&n) { return None; }
        SKILLS.get((job - 1) * 6 + (n - 1)).filter(|s| s.id == id)
    } else {
        let (class, n) = ((id / 1000) as usize, (id % 100) as usize);
        if !(1..=6).contains(&class) || !(7..=12).contains(&n) { return None; }
        SPECIALIST_SKILLS.get((class - 1) * 6 + (n - 7)).filter(|s| s.id == id)
    }
}
```

Rank slot is `slot(id) = (id % 100) as usize`: 1..6 base, 7..12 specialist, 0 reserved for the basic attack.
`Jamu` (id 900) is handled before lookup.
### 1.3 Save, slots and wire impact
- Grow `Player.skill_uses` and `Player.cooldowns` from `[...; 8]` to `[...; 16]`. Change every current
  `.min(7)` on a skill slot (cast, `train_skill`, `job_status`, `send_skills`) to `.min(15)`, or all
  specialist ranks collapse onto slot 7.
- **Jamu collision:** `Jamu` uses `cooldowns[4]`, which is now base skill 104. Move it to a dedicated
  `jamu_ready: u64` and leave slot 0 for the basic attack.
- `SaveData.skill_uses` is a length-prefixed `Vec<u32>`, so 8-entry saves deserialize into the 16-slot
  player by zero-padding (`take(16)` in `world::from_save`). Slot semantics are unchanged, so no remap.
  Recommended: bump `SAVE_VERSION` 7 -> 8 and let `Store::load` accept both with the pad; the current
  loader drops any version mismatch, so bumping without a v7 reader would delete existing characters.
- Wire ids are already u16 (`Cast.skill`, `SkillInfo.id`): no protocol variant change. `send_skills`
  sends at most 6 base + 6 own-class specialist + Jamu = 13 entries (~600-800 bytes, under 1200).
  Never send the other people's specialist tree. Snapshots are unchanged; turrets and zones already
  ride as `KIND_TURRET` / `KIND_ZONE` with `VIEW_FX`.
- Keep `SkillInfo` unchanged. `level`, `rank` and `uses` drive the lock UI; the id band tells the wave.
  Adding `tier`/`req` fields would break the bincode golden test and C# mirror, so defer it.
- `job_status` must count only `class == 0` base skills, or specialist ranks would satisfy the Trial
  of the Craft. `send_skills` must filter `s.class == 0 || s.class == p.class`.
## 2. Basic job wave 2 (Lv27, 9 skills)
All are attack-only and shared by both peoples of the job. Gating for every row: the job's first three
skills are each at **rank 2+** (30 successful casts) and character level is at least 27.
### Blade — 104-106
| Skill | id | Lv | CD | FP | Range | Kind | WD% | Area | Dur/Tick |
|---|---|---|---|---|---|---|---|---|---|
| Reefbreaker Arc | 104 | 27 | 10s | 24 | 4 | ConeDamage | 105 | 5.0 | - |
| Undertow Step | 105 | 27 | 14s | 16 | 10 | DashStrike | 130 | - | - |
| Tidefall Slam | 106 | 27 | 18s | 28 | 6 | GroundZone | 55/tick | 4.0 | 4s / 1s |

Gate: `rank(101) >= 2 && rank(102) >= 2 && rank(103) >= 2 && level >= 27`.
### Bolt — 204-206
| Skill | id | Lv | CD | FP | Range | Kind | WD% | Area | Dur/Tick |
|---|---|---|---|---|---|---|---|---|---|
| Saltwind Shot | 204 | 27 | 10s | 18 | 24 | SingleDamage | 135 + burn 10%/s | - | 3s / 1s |
| Crossfire Lane | 205 | 27 | 14s | 26 | 26 | LineDamage | 100 | - | - |
| Rigging Volley | 206 | 27 | 15s | 24 | 18 | ConeDamage | 90 | 6.0 | - |

Gate: `rank(201) >= 2 && rank(202) >= 2 && rank(203) >= 2 && level >= 27`.
### Weave — 304-306
| Skill | id | Lv | CD | FP | Range | Kind | WD% | Area | Dur/Tick |
|---|---|---|---|---|---|---|---|---|---|
| Tideglass Lance | 304 | 27 | 12s | 24 | 22 | LineDamage | 115 | - | - |
| Cinderwell | 305 | 27 | 16s | 26 | 18 | GroundZone | 45/tick | 5.0 | 6s / 1s |
| Drownmark | 306 | 27 | 14s | 24 | 18 | SingleDamage | 150 | - | - |

Gate: `rank(301) >= 2 && rank(302) >= 2 && rank(303) >= 2 && level >= 27`.

Execute flavour is a high single hit (306) or a long-cooldown dash (105); a conditional execute needs a
new `Kind`, so it is out of scope here.
## 3. Specialist trees (unlock only after the job advance)
Tier 2 needs job tier 2 (Lv30) and class match; tier 3 needs job tier 3 (Lv40). Both also need the
skill's own level. The last column names the installed mechanic the skill reuses.
### 3.1 Lattice Gunner — Atlantean Bolt (class 1) — turret and overclock
| Skill | id | Tier | CD | FP | Range | Kind | WD% | Area | Dur/Tick | Reuses |
|---|---|---|---|---|---|---|---|---|---|---|
| Overclock Lattice | 1007 | I | 30s | 20 | self | SelfBuff | - | - | 8s | `overclock_until`: CDs x0.8, then 3 casts at +50% FP |
| Anchor Turret | 1008 | I | 20s | 25 | 8 | DeployTurret | 60 | 15 | 30s / 2s | one owned turret, replaces on recast |
| Rail Cascade | 1009 | I | 12s | 25 | 30 | LineDamage | 100 | - | - | `line_hit`, up to 4 |
| Overpressure Vent | 1010 | II | 18s | 30 | 12 | ConeDamage | 140 | 6.0 | - | `cone_hit` |
| Arc Net | 1011 | II | 20s | 30 | 20 | GroundZone | 60/tick | 5.0 | 5s / 1s | `fx` ground zone |
| Lattice Lance | 1012 | II | 24s | 35 | 32 | LineDamage | 150 | - | - | `line_hit` |

The turret is a penjaga that chose to stay rather than a spirit forced into a core, and the overclock is
the Lattice's old song turned to the player's tempo. Long sight lines and fixed emplacements express a
people who still trust a machine they can aim, while the Charge penalty keeps the debt visible.
### 3.2 Forgewright — Atlantean Weave (class 2) — repair, wards, binding
| Skill | id | Tier | CD | FP | Range | Kind | WD% | Area | Dur/Tick | Reuses |
|---|---|---|---|---|---|---|---|---|---|---|
| Field Repair | 2007 | I | 15s | 20 | 12 | Repair | 8%/tick | - | 4s / 1s | `repair`, breaks when the caster moves 3 m |
| Wardplate | 2008 | I | 18s | 18 | self | Shield | 25 | - | 5s | `shield` (self) |
| Binding Sigil | 2009 | I | 30s | 25 | 15 | Tether | - | - | 5s | `tether_until`; bosses and +3 levels resist |
| Greater Field Repair | 2010 | II | 20s | 30 | 14 | Repair | 12%/tick | - | 5s / 1s | `repair` |
| Cinder Lattice | 2011 | II | 16s | 28 | 18 | GroundZone | 55/tick | 5.0 | 6s / 1s | `fx` ground zone |
| Tidewall Lattice | 2012 | II | 25s | 30 | self | Shield | 45 | - | 8s | `shield` (self) |

Forgewright is Mahes' conscience in skill form: it mends what the Lattice broke instead of binding more
spirits, and its tether is a negotiated hold rather than a cage. Wards are built from borrowed crystal,
which is why its shielding is strong but its damage stays modest.
### 3.3 Aegis Warden — Atlantean Blade (class 3) — shield, taunt, link
| Skill | id | Tier | CD | FP | Range | Kind | WD% | Area | Dur/Tick | Reuses |
|---|---|---|---|---|---|---|---|---|---|---|
| Crystal Guard | 3007 | I | 12s | 15 | self | Shield | 30 | - | 5s | `shield` |
| Taunt Pulse | 3008 | I | 20s | 10 | self | Taunt | - | 10 | 3s | `taunt`; bosses 1 s |
| Bulwark Link | 3009 | I | 60s | 20 | 12 | Link | 30 (fixed) | - | 8s | `link`, 30% redirect, blocked below 25% HP |
| Bastion Guard | 3010 | II | 20s | 25 | self | Shield | 45 | - | 8s | `shield` |
| Warden's Roar | 3011 | II | 30s | 18 | self | Taunt | - | 14 | 5s | `taunt`; bosses 1 s |
| Aegis Crush | 3012 | II | 15s | 20 | 3 | ConeDamage | 120 | 4.0 | - | `cone_hit` |

The Aegis Warden is the dwarapala that chose to stay: a temple guardian's stone stance rebuilt as a
player's body. Shield, taunt and link answer whether protection can be offered instead of taken, and
Aegis Crush is the one moment the statue hits back.
### 3.4 Emberblade — Garudhar Blade (class 4) — aggressive fire bruiser
| Skill | id | Tier | CD | FP | Range | Kind | WD% | Area | Dur/Tick | Reuses |
|---|---|---|---|---|---|---|---|---|---|---|
| Oathstrike | 4007 | I | 20s | 18 | 8 | DashStrike | 160 | - | - | `DashStrike` move-and-hit |
| Pyre Cleave | 4008 | I | 15s | 25 | 4 | ConeDamage | 110 | 4.5 | - | `cone_hit`, +30% vs burning |
| Ember Brand | 4009 | I | 8s | 12 | 3 | SingleDamage | 125 | - | 3s / 1s | burn via `duration_ms` |
| Ashen Verdict | 4010 | II | 18s | 30 | 3 | SingleDamage | 190 | - | 3s / 1s | burn |
| Firestorm Arc | 4011 | II | 22s | 35 | 4 | ConeDamage | 140 | 5.0 | - | `cone_hit`, +30% vs burning |
| Skyfall Cleave | 4012 | II | 30s | 30 | 12 | DashStrike | 180 | - | - | `DashStrike` |

Emberblade is Wirakan's grief turned outward: an oath sworn on fire, delivered at dash range and paid
for in Heat. The kit is built around the code's existing burn-to-cone bonus, so the correct play is
brand first, then cleave: a debt answered in full rather than in safety.
### 3.5 Windrider — Garudhar Bolt (class 5) — mobility and wind
| Skill | id | Tier | CD | FP | Range | Kind | WD% | Area | Dur/Tick | Reuses |
|---|---|---|---|---|---|---|---|---|---|---|
| Updraft Leap | 5007 | I | 8s | 10 | 12 | DashStrike | 90 | - | - | `DashStrike` |
| Glide | 5008 | I | 25s | 0 | self | SpeedBuff | - | - | 6s | `speed_until` |
| Talon Dive | 5009 | I | 18s | 20 | 20 | SingleDamage | 180 | - | - | `SingleDamage` |
| Long Glide | 5010 | II | 20s | 5 | self | SpeedBuff | - | - | 10s | `speed_until` |
| Wind Shear | 5011 | II | 14s | 25 | 26 | LineDamage | 120 | - | - | `line_hit` |
| Stormfall Dive | 5012 | II | 30s | 30 | 22 | SingleDamage | 220 | - | - | `SingleDamage` |

Windrider is Jayanti's argument on the Gliding Rim: reach the fight from above, strike, and be gone
before the ground answers. Glide and the two dives turn the Bolt job's long range into a positional
weapon, and the low FP cost rewards a player who keeps moving.
### 3.6 Pyre-caller — Garudhar Weave (class 6) — burn and area destruction
| Skill | id | Tier | CD | FP | Range | Kind | WD% | Area | Dur/Tick | Reuses |
|---|---|---|---|---|---|---|---|---|---|---|
| Ember Ward | 6007 | I | 25s | 20 | 10 | GroundZone | 25/tick | 5.0 | 8s / 1s | `fx` ground zone |
| Storm of Cinders | 6008 | I | 40s | 35 | 25 | GroundZone | 70/tick | 5.0 | 3s / 0.5s | `fx` ground zone, 6 ticks |
| Cinder Lance | 6009 | I | 10s | 20 | 20 | LineDamage | 120 | - | - | `line_hit` |
| Pyre Nova | 6010 | II | 30s | 35 | 12 | GroundZone | 80/tick | 6.0 | 5s / 1s | `fx` ground zone |
| Ashfall | 6011 | II | 40s | 40 | 24 | GroundZone | 50/tick | 5.0 | 4s / 0.5s | `fx` ground zone, 8 ticks |
| Cinder Crown | 6012 | II | 20s | 30 | 18 | SingleDamage | 170 | - | 4s / 1s | burn via `duration_ms` |

The Pyre-caller carries a bound flame spirit the way the Garudhar carry a forge: fed, honored, never
treated as a dead machine. Its damage is slow and easy to walk out of, which balances its total output;
the burn on Cinder Crown is the kit's only single-target claim.
## 4. Progression predicates (Rust-ready)
```rust
pub fn slot(id: u16) -> usize { (id % 100) as usize } // 1..=6 base, 7..=12 specialist

impl SkillDef {
    /// Tier 1 is shared by both peoples of the base job; specialist skills are class-locked.
    pub fn class_ok(&self, class: u16) -> bool {
        if self.tier == 1 { self.job == base_job(class) } else { self.class as u16 == class }
    }
    /// All listed base skills must be at req_rank (rank 1 = no requirement).
    pub fn req_ok(&self, uses: &[u32; 16]) -> bool {
        self.req_skill.iter().filter(|&&q| q != 0)
            .all(|&q| rank_for(uses[slot(q)]) >= self.req_rank)
    }
}

pub fn unlocked(p: &Player, d: &SkillDef) -> bool {
    p.level >= d.level
        && p.job_tier >= d.tier
        && d.class_ok(p.class)
        && d.req_ok(&p.skill_uses)
}
```

Cast path: replace `def.job != base_job(pclass) || def.level > plevel` with `!unlocked(p, def)`; keep the
`Kind::Todo` and cooldown checks. Rank/cost still come from `rank_for(skill_uses[slot(def.id)])` and
`rank_cost`; `train_skill` counts only successful, level-fitting casts, so specialist ranks train like
base ranks. Level Up Job tie-in: wave 2 gives 6 skills per job, making `job::step(2).skills_at_rank = 4`
and `step(3).skills_at_rank = 5` reachable (previously capped at 3); keep those minimums.
## 5. Balance notes and test checklist
**Budgets.** Wave 1 is 85-120% WD at 8-25 FP and 1.5-15 s CD. Wave 2 is 90-150% WD at 16-28 FP and
10-18 s CD: higher per cast than wave 1's burst moves, but longer cooldowns, so the upgrade is area and
mobility, not sustained DPS. Tier I specialists are 0-180% WD per hit at 10-60 s CD (utility and zone
skills use their documented values); tier II is 120-220% at 15-75 s CD. Per-hit gains stay under about
1.4x the previous tier; the rest is area, uptime and utility.
No skill costs more than 40 FP (Lv40 pool 256). Zones total 200-420% per target over 25-40 s cooldowns,
so movement is the counterplay. Rank scaling stays +12% effect / +6% cost; defensive values reuse the
code caps (shield 25-45% max HP / 5-8 s, link 30% fixed, taunt 3-5 s, repair 8-12% max HP per second).

**Content tests.**
- Update `each_basic_job_has_three_attack_skills_at_level_one` to 6 base skills (first three Lv1, wave 2
  Lv27, all attack); update `o1_lookups_match_table_order` (104 valid; use 107/307 as unknown) and add
  round-trip checks for all 36 specialist ids.
- Add `specialist_skills_are_class_locked_and_attack_free_at_tier_1`,
  `wave_two_needs_rank_two_in_the_first_three`, and `all_visible_skills_fit_one_skills_message`
  (13 entries <= 1200 at Lv40).
- `level_up_job_needs_every_trial...`: 16-slot literal and 4 skills at 340 uses for the tier-2 trial.

**Ignored tests that become reachable** (set `level`, `job_tier`, and remap ids/slots):

| Test (world.rs) | Line | Class | New id | Setup to add |
|---|---|---|---|---|
| `overclock_buffs_then_bills_charge` | 3879 | 1 | 1007 | `level = 30`, `job_tier = 2` |
| `glide_makes_the_windrider_faster` | 5580 | 5 | 5008 | `level = 30`, `job_tier = 2` |
| `forgewright_turret_shoots_and_is_limited_to_one` | 5634 | 1 | 1008 | rename to Lattice Gunner; `level = 30`, `job_tier = 2`, reset `cooldowns[8]` |
| `field_repair_heals_and_breaks_when_the_engineer_moves` | 5656 | 2 | 2007 | `level = 30`, `job_tier = 2` |
| `spirit_tether_freezes_a_weak_mob_but_not_a_boss` | 5675 | 2 | 2009 | `level = 30`, `job_tier = 2`, reset `cooldowns[9]` |
| `crystal_guard_absorbs_then_breaks` | 5698 | 3 | 3007 | `level = 30`, `job_tier = 2` |
| `taunt_pulse_pulls_mobs_onto_the_caster` | 5711 | 3 | 3008 | `level = 30`, `job_tier = 2` |
| `bulwark_link_shares_an_allys_damage` | 5747 | 3 | 3009 | `level = 30`, `job_tier = 2` |
| `turrets_and_zones_ride_in_snapshots_without_breaking_the_cap` | 5777 | 1 | 1008 | `level = 30`, `job_tier = 2` |

All nine are unignored and passing as of 2026-11-03: the cast gate, 16-slot arrays, `send_skills` filters and the
level-27 wave gate landed together. The client skills panel, lock reasons, specialist title and 45 new glyphs are also
in. The twelve Lv30/Lv40 trial quests are implemented (2026-11-03): `story::TRIALS` ids 3001-3006 and 3101-3106,
gated by class, job tier (2 -> vocation trial, 3 -> mastery trial) and level 30/40; `Step::Cast` lets a trial ask for a
specific skill, and only landed casts count. The Lv30 trials use the base/class kit, the Lv40 trials the tier-3 skills
(1010-1012 and their parallels); advancing a job prints a notice naming the trial master. The Lv40 Aegis trial omits its Bulwark Link step because no friendly ward
entity exists to link with yet. Remaining work is the layered frame/Siege kit and per-job art.
## 6. Open question
**Dwarapala/Siege frames vs class trees.** `specialist-jobs.md` frames Lv30/Lv40 as a race-level
Dwarapala Pilot or Pyre Sapper; this spec makes the six class ids the specialist trees. Decision: class
trees are the permanent kit, and a frame/Siege Kit is a later tier-3 package layered on top (the
"skill package inside branches" choice in `economy-progression.md` section 5). Open: swap the bar or layer? It layers.
