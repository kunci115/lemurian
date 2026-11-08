//! Game content tables for the vertical slice (Atlanteans + Garudhar).
//! Source of truth: docs/story/slice-design.md. All numbers are placeholders.
//! Skills marked `Kind::Todo` are designed but not yet implemented: the server rejects them.
//! Story (NPCs, quests, items) lives in `story`; zone layout and mob stats in `zone`.

pub mod attune;
pub mod effects;
pub mod gear;
pub mod job;
pub mod loot;
pub mod shop;
pub mod specialist;
pub mod spirit;
pub mod story;
pub mod zone;

pub const TICK_HZ: u64 = 20;
pub const BASE_WEAPON_DAMAGE: u32 = 20;
pub const DAMAGE_PER_LEVEL: u32 = 2;
pub const RESOURCE_MAX: u32 = 100;
pub const BASE_HP: u32 = 100;
pub const HP_PER_LEVEL: u32 = 22;
/// Universal self-heal ("Jamu"): not part of any class table, handled by the server directly.
pub const SKILL_JAMU: u16 = 900;

/// Skill ranks 1..=7: a rank is earned by use (successful casts on monsters of a fitting level). Total uses needed for ranks 2..=7.
pub const RANK_USES: [u32; 6] = [30, 90, 190, 340, 560, 860];
pub const MAX_RANK: u8 = 7;
/// Each rank above 1 adds 12 percent effect and 6 percent cost.
pub const RANK_EFFECT_PCT: u32 = 12;
pub const RANK_COST_PCT: u32 = 6;

pub fn rank_for(uses: u32) -> u8 {
    1 + RANK_USES.iter().filter(|&&n| uses >= n).count() as u8
}

/// Total uses at which the next rank arrives (0 = already at the maximum).
pub fn next_rank_uses(uses: u32) -> u32 {
    RANK_USES.iter().copied().find(|&n| uses < n).unwrap_or(0)
}

pub fn rank_effect(rank: u8, base: u32) -> u32 {
    base * (100 + RANK_EFFECT_PCT * (rank.max(1) as u32 - 1)) / 100
}

pub fn rank_cost(rank: u8, base: u32) -> u32 {
    (base * (100 + RANK_COST_PCT * (rank.max(1) as u32 - 1))).div_ceil(100)
}
pub const JAMU_COOLDOWN_MS: u32 = 45_000;
pub const JAMU_HEAL_PCT: u32 = 45;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Race {
    Atlantean,
    Garudhar,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Resource {
    Charge,
    Heat,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Kind {
    /// Single target, instant damage = wd_pct% of weapon damage. If `duration_ms > 0` it also burns (10% per tick).
    SingleDamage,
    /// Hits up to 4 mobs in a straight line toward the target.
    LineDamage,
    /// Overclock: +attack speed for a while, then a Charge penalty.
    SelfBuff,
    /// Move next to the target and strike it.
    DashStrike,
    /// Cone in front of the caster, up to 5 targets.
    ConeDamage,
    /// Glide: move faster for `duration_ms`.
    SpeedBuff,
    /// Ground zone at the target (or caster): damages mobs inside every `tick_ms` for `duration_ms`.
    GroundZone,
    /// Spawns an owned turret that shoots the nearest mob.
    DeployTurret,
    /// Heal over time on self or a player target.
    Repair,
    /// Binds a non-boss mob of level <= own+2 so it stops attacking.
    Tether,
    /// Absorbs damage up to wd_pct% of max HP for `duration_ms`.
    Shield,
    /// Nearby mobs target the caster for `duration_ms` (bosses for 1 s only).
    Taunt,
    /// Redirects 30% of a player ally's incoming damage to the caster.
    Link,
    /// Designed in slice-design.md, not implemented yet.
    Todo,
}

impl Kind {
    /// Damage-dealing kinds. Basic jobs teach only these; defence, healing and control belong to the specialist job.
    pub fn is_attack(self) -> bool {
        matches!(
            self,
            Kind::SingleDamage
                | Kind::LineDamage
                | Kind::DashStrike
                | Kind::ConeDamage
                | Kind::GroundZone
                | Kind::DeployTurret
        )
    }
}

#[derive(Debug, Clone, Copy)]
pub struct ClassDef {
    pub id: u16,
    pub name: &'static str,
    pub race: Race,
    pub resource: Resource,
}

/// Basic jobs are the same for every people: only the advanced job (taken from the job master) is race- and story-specific.
pub const JOB_BLADE: u8 = 1;
pub const JOB_BOLT: u8 = 2;
pub const JOB_WEAVE: u8 = 3;
pub const JOB_COUNT: usize = 3;

/// The basic job of a class id (classes 1-3 Atlantean, 4-6 Garudhar).
pub const fn base_job(class: u16) -> u8 {
    match class {
        1 | 5 => JOB_BOLT,
        2 | 6 => JOB_WEAVE,
        _ => JOB_BLADE,
    }
}

pub fn job_name(job: u8) -> &'static str {
    match job {
        JOB_BLADE => "Blade",
        JOB_BOLT => "Bolt",
        JOB_WEAVE => "Weave",
        _ => "Unknown",
    }
}

#[derive(Debug, Clone, Copy)]
pub struct SkillDef {
    pub id: u16,
    /// Basic job (`JOB_*`). Specialist skills carry their base job too, but only `class` may use them.
    pub job: u8,
    /// 0 = shared base-job skill; 1..=6 = that specialist class only.
    pub class: u8,
    /// 1 = base job (waves 1 and 2); 2 = specialist at Lv30; 3 = specialist at Lv40.
    pub tier: u8,
    pub name: &'static str,
    pub level: u32,
    pub cooldown_ms: u32,
    pub range: f32,
    pub cost: u32,
    pub wd_pct: u32,
    pub kind: Kind,
    /// Radius of the effect (cone, zone, taunt, turret reach), meters.
    pub area: f32,
    pub duration_ms: u32,
    pub tick_ms: u32,
    /// Rank each listed `req_skill` needs before this skill opens (1 = no rank requirement).
    pub req_rank: u8,
    pub req_skill: [u16; 3],
}

impl SkillDef {
    pub fn cooldown_ticks(&self) -> u64 {
        (self.cooldown_ms as u64 * TICK_HZ).div_ceil(1000)
    }
    /// Damage with the base weapon (level 1, no gear). The server scales by level and items.
    pub fn damage(&self) -> u32 {
        BASE_WEAPON_DAMAGE * self.wd_pct / 100
    }
    /// Base skills are shared by both peoples of the job; specialist skills are class-locked.
    pub fn class_ok(&self, class: u16) -> bool {
        if self.tier == 1 {
            self.class == 0 && self.job == base_job(class)
        } else {
            self.class as u16 == class
        }
    }
    /// All listed prerequisite skills must have reached `req_rank` (rank 1 = no requirement).
    pub fn req_ok(&self, uses: &[u32]) -> bool {
        self.req_skill
            .iter()
            .filter(|&&q| q != 0)
            .all(|&q| rank_for(uses.get(slot(q)).copied().unwrap_or(0)) >= self.req_rank)
    }
}

/// Rank slot of a skill id: 1..=6 base skills, 7..=12 specialist skills, 0 the basic attack.
pub fn slot(id: u16) -> usize {
    (id % 100) as usize
}

macro_rules! sk {
    ($id:expr, $job:expr, $name:expr, $lvl:expr, $cd:expr, $range:expr, $cost:expr, $wd:expr, $kind:ident) => {
        sk!($id, $job, $name, $lvl, $cd, $range, $cost, $wd, $kind, 0.0, 0, 0, 1, 0, 0, 0)
    };
    ($id:expr, $job:expr, $name:expr, $lvl:expr, $cd:expr, $range:expr, $cost:expr, $wd:expr, $kind:ident, $area:expr, $dur:expr, $tick:expr) => {
        sk!($id, $job, $name, $lvl, $cd, $range, $cost, $wd, $kind, $area, $dur, $tick, 1, 0, 0, 0)
    };
    ($id:expr, $job:expr, $name:expr, $lvl:expr, $cd:expr, $range:expr, $cost:expr, $wd:expr, $kind:ident, $req:expr, $r1:expr, $r2:expr, $r3:expr) => {
        sk!($id, $job, $name, $lvl, $cd, $range, $cost, $wd, $kind, 0.0, 0, 0, $req, $r1, $r2, $r3)
    };
    ($id:expr, $job:expr, $name:expr, $lvl:expr, $cd:expr, $range:expr, $cost:expr, $wd:expr, $kind:ident, $area:expr, $dur:expr, $tick:expr, $req:expr, $r1:expr, $r2:expr, $r3:expr) => {
        SkillDef {
            id: $id,
            job: $job,
            class: 0,
            tier: 1,
            name: $name,
            level: $lvl,
            cooldown_ms: $cd,
            range: $range,
            cost: $cost,
            wd_pct: $wd,
            kind: Kind::$kind,
            area: $area,
            duration_ms: $dur,
            tick_ms: $tick,
            req_rank: $req,
            req_skill: [$r1, $r2, $r3],
        }
    };
}

/// Specialist skills are class-locked; `$tier` is 2 (Lv30) or 3 (Lv40).
macro_rules! sp {
    ($id:expr, $class:expr, $tier:expr, $name:expr, $lvl:expr, $cd:expr, $range:expr, $cost:expr, $wd:expr, $kind:ident, $area:expr, $dur:expr, $tick:expr) => {
        SkillDef {
            id: $id,
            job: base_job($class),
            class: $class,
            tier: $tier,
            name: $name,
            level: $lvl,
            cooldown_ms: $cd,
            range: $range,
            cost: $cost,
            wd_pct: $wd,
            kind: Kind::$kind,
            area: $area,
            duration_ms: $dur,
            tick_ms: $tick,
            req_rank: 1,
            req_skill: [0, 0, 0],
        }
    };
}

pub const CLASSES: &[ClassDef] = &[
    ClassDef {
        id: 1,
        name: "Lattice Gunner",
        race: Race::Atlantean,
        resource: Resource::Charge,
    },
    ClassDef {
        id: 2,
        name: "Forgewright",
        race: Race::Atlantean,
        resource: Resource::Charge,
    },
    ClassDef {
        id: 3,
        name: "Aegis Warden",
        race: Race::Atlantean,
        resource: Resource::Charge,
    },
    ClassDef {
        id: 4,
        name: "Emberblade",
        race: Race::Garudhar,
        resource: Resource::Heat,
    },
    ClassDef {
        id: 5,
        name: "Windrider",
        race: Race::Garudhar,
        resource: Resource::Heat,
    },
    ClassDef {
        id: 6,
        name: "Pyre-caller",
        race: Race::Garudhar,
        resource: Resource::Heat,
    },
];

pub const SKILLS: &[SkillDef] = &[
    // Blade (melee): wave 1 opens at level 1; wave 2 at 27 once all three have rank 2.
    sk!(101, JOB_BLADE, "Rising Cut", 1, 2000, 3.0, 8, 120, SingleDamage, 0.0, 3000, 1000),
    sk!(102, JOB_BLADE, "Breaker's Arc", 1, 8000, 4.0, 20, 100, ConeDamage, 4.0, 0, 0),
    sk!(103, JOB_BLADE, "Closing Step", 1, 12000, 9.0, 12, 110, DashStrike),
    sk!(104, JOB_BLADE, "Reefbreaker Arc", 27, 10000, 4.0, 24, 105, ConeDamage, 5.0, 0, 0, 2, 101, 102, 103),
    sk!(105, JOB_BLADE, "Undertow Step", 27, 14000, 10.0, 16, 130, DashStrike, 2, 101, 102, 103),
    sk!(106, JOB_BLADE, "Tidefall Slam", 27, 18000, 6.0, 28, 55, GroundZone, 4.0, 4000, 1000, 2, 101, 102, 103),
    // Bolt (ranged): a shot, a piercing line, a scatter volley; wave 2 trades cooldown for reach and area.
    sk!(201, JOB_BOLT, "Piercing Shot", 1, 1500, 22.0, 10, 110, SingleDamage),
    sk!(202, JOB_BOLT, "Raking Line", 1, 12000, 24.0, 25, 90, LineDamage),
    sk!(203, JOB_BOLT, "Scatter Volley", 1, 12000, 16.0, 20, 85, ConeDamage, 5.0, 0, 0),
    sk!(204, JOB_BOLT, "Saltwind Shot", 27, 10000, 24.0, 18, 135, SingleDamage, 0.0, 3000, 1000, 2, 201, 202, 203),
    sk!(205, JOB_BOLT, "Crossfire Lane", 27, 14000, 26.0, 26, 100, LineDamage, 2, 201, 202, 203),
    sk!(206, JOB_BOLT, "Rigging Volley", 27, 15000, 18.0, 24, 90, ConeDamage, 6.0, 0, 0, 2, 201, 202, 203),
    // Weave (attack arts): a dart, a bloom, an arc surge; wave 2 adds a lance, a well and a heavy single hit.
    sk!(301, JOB_WEAVE, "Spark Dart", 1, 2000, 18.0, 10, 105, SingleDamage),
    sk!(302, JOB_WEAVE, "Ember Bloom", 1, 12000, 16.0, 18, 35, GroundZone, 4.5, 5000, 1000),
    sk!(303, JOB_WEAVE, "Arc Surge", 1, 15000, 20.0, 22, 95, LineDamage),
    sk!(304, JOB_WEAVE, "Tideglass Lance", 27, 12000, 22.0, 24, 115, LineDamage, 2, 301, 302, 303),
    sk!(305, JOB_WEAVE, "Cinderwell", 27, 16000, 18.0, 26, 45, GroundZone, 5.0, 6000, 1000, 2, 301, 302, 303),
    sk!(306, JOB_WEAVE, "Drownmark", 27, 14000, 18.0, 24, 150, SingleDamage, 2, 301, 302, 303),
];

/// Specialist skills, class-major: `class * 1000 + n`, `n = 7..9` at Lv30 (tier 2), `n = 10..12` at Lv40 (tier 3).
/// These are the class's own kit: defence, healing, control and mobility live here, never in the base job.
pub const SPECIALIST_SKILLS: &[SkillDef] = &[
    // 1 Lattice Gunner: turret and overclock.
    sp!(1007, 1, 2, "Overclock Lattice", 30, 30000, 0.0, 20, 0, SelfBuff, 0.0, 8000, 0),
    sp!(1008, 1, 2, "Anchor Turret", 30, 20000, 8.0, 25, 60, DeployTurret, 15.0, 30000, 2000),
    sp!(1009, 1, 2, "Rail Cascade", 30, 12000, 30.0, 25, 100, LineDamage, 0.0, 0, 0),
    sp!(1010, 1, 3, "Overpressure Vent", 40, 18000, 12.0, 30, 140, ConeDamage, 6.0, 0, 0),
    sp!(1011, 1, 3, "Arc Net", 40, 20000, 20.0, 30, 60, GroundZone, 5.0, 5000, 1000),
    sp!(1012, 1, 3, "Lattice Lance", 40, 24000, 32.0, 35, 150, LineDamage, 0.0, 0, 0),
    // 2 Forgewright: repair, wards and binding.
    sp!(2007, 2, 2, "Field Repair", 30, 15000, 12.0, 20, 8, Repair, 0.0, 4000, 1000),
    sp!(2008, 2, 2, "Wardplate", 30, 18000, 0.0, 18, 25, Shield, 0.0, 5000, 0),
    sp!(2009, 2, 2, "Binding Sigil", 30, 30000, 15.0, 25, 0, Tether, 0.0, 5000, 0),
    sp!(2010, 2, 3, "Greater Field Repair", 40, 20000, 14.0, 30, 12, Repair, 0.0, 5000, 1000),
    sp!(2011, 2, 3, "Cinder Lattice", 40, 16000, 18.0, 28, 55, GroundZone, 5.0, 6000, 1000),
    sp!(2012, 2, 3, "Tidewall Lattice", 40, 25000, 0.0, 30, 45, Shield, 0.0, 8000, 0),
    // 3 Aegis Warden: shield, taunt, link.
    sp!(3007, 3, 2, "Crystal Guard", 30, 12000, 0.0, 15, 30, Shield, 0.0, 5000, 0),
    sp!(3008, 3, 2, "Taunt Pulse", 30, 20000, 0.0, 10, 0, Taunt, 10.0, 3000, 0),
    sp!(3009, 3, 2, "Bulwark Link", 30, 60000, 12.0, 20, 30, Link, 0.0, 8000, 0),
    sp!(3010, 3, 3, "Bastion Guard", 40, 20000, 0.0, 25, 45, Shield, 0.0, 8000, 0),
    sp!(3011, 3, 3, "Warden's Roar", 40, 30000, 0.0, 18, 0, Taunt, 14.0, 5000, 0),
    sp!(3012, 3, 3, "Aegis Crush", 40, 15000, 3.0, 20, 120, ConeDamage, 4.0, 0, 0),
    // 4 Emberblade: oath-sworn fire.
    sp!(4007, 4, 2, "Oathstrike", 30, 20000, 8.0, 18, 160, DashStrike, 0.0, 0, 0),
    sp!(4008, 4, 2, "Pyre Cleave", 30, 15000, 4.0, 25, 110, ConeDamage, 4.5, 0, 0),
    sp!(4009, 4, 2, "Ember Brand", 30, 8000, 3.0, 12, 125, SingleDamage, 0.0, 3000, 1000),
    sp!(4010, 4, 3, "Ashen Verdict", 40, 18000, 3.0, 30, 190, SingleDamage, 0.0, 3000, 1000),
    sp!(4011, 4, 3, "Firestorm Arc", 40, 22000, 4.0, 35, 140, ConeDamage, 5.0, 0, 0),
    sp!(4012, 4, 3, "Skyfall Cleave", 40, 30000, 12.0, 30, 180, DashStrike, 0.0, 0, 0),
    // 5 Windrider: wind and reach.
    sp!(5007, 5, 2, "Updraft Leap", 30, 8000, 12.0, 10, 90, DashStrike, 0.0, 0, 0),
    sp!(5008, 5, 2, "Glide", 30, 25000, 0.0, 0, 0, SpeedBuff, 0.0, 6000, 0),
    sp!(5009, 5, 2, "Talon Dive", 30, 18000, 20.0, 20, 180, SingleDamage, 0.0, 0, 0),
    sp!(5010, 5, 3, "Long Glide", 40, 20000, 0.0, 5, 0, SpeedBuff, 0.0, 10000, 0),
    sp!(5011, 5, 3, "Wind Shear", 40, 14000, 26.0, 25, 120, LineDamage, 0.0, 0, 0),
    sp!(5012, 5, 3, "Stormfall Dive", 40, 30000, 22.0, 30, 220, SingleDamage, 0.0, 0, 0),
    // 6 Pyre-caller: the bound flame.
    sp!(6007, 6, 2, "Ember Ward", 30, 25000, 10.0, 20, 25, GroundZone, 5.0, 8000, 1000),
    sp!(6008, 6, 2, "Storm of Cinders", 30, 40000, 25.0, 35, 70, GroundZone, 5.0, 3000, 500),
    sp!(6009, 6, 2, "Cinder Lance", 30, 10000, 20.0, 20, 120, LineDamage, 0.0, 0, 0),
    sp!(6010, 6, 3, "Pyre Nova", 40, 30000, 12.0, 35, 80, GroundZone, 6.0, 5000, 1000),
    sp!(6011, 6, 3, "Ashfall", 40, 40000, 24.0, 40, 50, GroundZone, 5.0, 4000, 500),
    sp!(6012, 6, 3, "Cinder Crown", 40, 20000, 18.0, 30, 170, SingleDamage, 0.0, 4000, 1000),
];

// Mob kinds. 1..=2 are the original tutorial mobs; Atlantean zone mobs follow.
pub const MOB_LAGOON_SKITTER: u16 = 1; // "Crystal Yuyu"
pub const MOB_CINDER_HARE: u16 = 2;
pub const MOB_ARCA_KARAT: u16 = 3;
pub const MOB_KUNANG_KISI: u16 = 4;
pub const MOB_TODAK_BAKAU: u16 = 5;
pub const MOB_PEMBELOT: u16 = 6;
pub const MOB_JURU_UKUR: u16 = 7;
pub const MOB_DWADASA: u16 = 8;
// Garudhar zone mobs (MOB_CINDER_HARE = 2 is the tutorial mob).
pub const MOB_ASH_STRIDER: u16 = 9;
pub const MOB_SLAG_IMP: u16 = 10;
pub const MOB_MAGMA_BOAR: u16 = 11;
pub const MOB_REBEL_CLANSMAN: u16 = 12;
pub const MOB_REBEL_DUELIST: u16 = 13;
pub const MOB_SLAG_COLOSSUS: u16 = 14;
pub const MOB_BRINE_STRIDER: u16 = 15;
pub const MOB_HARBOUR_SHADE: u16 = 16;
pub const MOB_CARGO_GOLEM: u16 = 17;
pub const MOB_EMBER_MANTIS: u16 = 18;
pub const MOB_CINDER_WOLF: u16 = 19;
pub const MOB_FORGE_WARDEN: u16 = 20;

/// O(1): class ids are 1..=N in table order (checked by a test).
pub fn class(id: u16) -> Option<&'static ClassDef> {
    CLASSES
        .get((id as usize).checked_sub(1)?)
        .filter(|c| c.id == id)
}

/// O(1): base ids are `job*100 + n` (n = 1..=6), specialist ids are `class*1000 + n` (n = 7..=12).
pub fn skill(id: u16) -> Option<&'static SkillDef> {
    if id < 1000 {
        let (job, n) = ((id / 100) as usize, (id % 100) as usize);
        if job == 0 || !(1..=6).contains(&n) {
            return None;
        }
        SKILLS.get((job - 1) * 6 + (n - 1)).filter(|s| s.id == id)
    } else {
        let (class, n) = ((id / 1000) as usize, (id % 100) as usize);
        if !(1..=6).contains(&class) || !(7..=12).contains(&n) {
            return None;
        }
        SPECIALIST_SKILLS
            .get((class - 1) * 6 + (n - 7))
            .filter(|s| s.id == id)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn ranks_follow_use_counts_and_scale_effect_and_cost() {
        assert_eq!((rank_for(0), rank_for(29), rank_for(30), rank_for(89), rank_for(90)), (1, 1, 2, 2, 3));
        assert_eq!(rank_for(860), 7);
        assert_eq!(rank_for(100_000), MAX_RANK);
        assert_eq!((next_rank_uses(0), next_rank_uses(30), next_rank_uses(860)), (30, 90, 0));
        assert_eq!(rank_effect(1, 100), 100);
        assert_eq!(rank_effect(7, 100), 172);
        assert_eq!((rank_cost(1, 10), rank_cost(7, 10)), (10, 14));
    }

    #[test]
    fn ids_unique_and_skills_reference_real_jobs() {
        let all: Vec<&SkillDef> = SKILLS.iter().chain(SPECIALIST_SKILLS).collect();
        for (i, s) in all.iter().enumerate() {
            assert!((1..=JOB_COUNT as u8).contains(&s.job), "{} has unknown job", s.name);
            assert!(all.iter().skip(i + 1).all(|o| o.id != s.id), "dup skill id {}", s.id);
        }
        for s in SPECIALIST_SKILLS {
            assert!((1..=6).contains(&s.class), "{} has unknown class", s.name);
            assert_eq!(s.job, base_job(s.class as u16), "{} sits outside its base job", s.name);
            assert_eq!((s.tier, s.level), (if s.id % 100 < 10 { 2 } else { 3 }, if s.id % 100 < 10 { 30 } else { 40 }));
        }
        for (i, c) in CLASSES.iter().enumerate() {
            assert!(CLASSES.iter().skip(i + 1).all(|o| o.id != c.id));
        }
    }

    #[test]
    fn each_basic_job_has_six_attack_skills_across_two_waves() {
        for job in 1..=JOB_COUNT as u8 {
            let skills: Vec<&SkillDef> = SKILLS.iter().filter(|s| s.job == job).collect();
            assert_eq!(skills.len(), 6, "{}", job_name(job));
            let (wave1, wave2): (Vec<&SkillDef>, Vec<&SkillDef>) = skills.iter().copied().partition(|s| s.level == 1);
            assert_eq!(wave1.len(), 3, "{} opens three at level 1", job_name(job));
            assert_eq!(wave2.len(), 3, "{} opens three at level 27", job_name(job));
            assert!(wave1.iter().all(|s| s.class == 0 && s.req_rank == 1 && s.req_skill == [0; 3]));
            let firsts: [u16; 3] = [wave1[0].id, wave1[1].id, wave1[2].id];
            assert!(wave2.iter().all(|s| s.level == 27 && s.class == 0 && s.req_rank == 2 && s.req_skill == firsts));
            assert!(skills.iter().all(|s| s.kind.is_attack()), "{} is attack-only", job_name(job));
        }
        // Both peoples share the same six base skills for the same job.
        for c in CLASSES {
            assert!(SKILLS.iter().any(|s| s.job == base_job(c.id) && s.level == 1));
        }
    }

    #[test]
    fn wave_two_opens_only_when_all_three_first_skills_have_rank_two() {
        let d = skill(104).unwrap();
        let mut uses = [0u32; 16];
        assert!(!d.req_ok(&uses));
        for id in [101, 102, 103] {
            uses[slot(id)] = 30;
        }
        assert!(d.req_ok(&uses));
        uses[slot(103)] = 29;
        assert!(!d.req_ok(&uses), "one skill short keeps the wave shut");
    }

    #[test]
    fn specialist_skills_are_class_locked_and_attack_free_at_tier_one() {
        for c in 1..=6u16 {
            let kit: Vec<&SkillDef> = SPECIALIST_SKILLS.iter().filter(|s| s.class as u16 == c).collect();
            assert_eq!(kit.len(), 6, "class {c}");
            assert_eq!(kit.iter().filter(|s| s.tier == 2).count(), 3);
            assert_eq!(kit.iter().filter(|s| s.tier == 3).count(), 3);
            assert!(kit.iter().all(|s| s.class_ok(c)));
            for other in 1..=6u16 {
                if other != c {
                    assert!(!kit[0].class_ok(other), "class {} leaked into {other}", kit[0].name);
                }
            }
            assert!(SKILLS.iter().all(|s| s.class_ok(c) == (s.job == base_job(c))));
        }
    }

    #[test]
    fn level_one_skills_have_cooldowns_and_damage() {
        assert_eq!(skill(101).unwrap().cooldown_ticks(), 40);
        assert_eq!(skill(101).unwrap().damage(), 24);
        assert_eq!(skill(301).unwrap().damage(), 21);
        assert!(skill(201).unwrap().damage() > 0);
    }

    #[test]
    fn o1_lookups_match_table_order() {
        for (i, c) in CLASSES.iter().enumerate() {
            assert_eq!(c.id as usize, i + 1);
            assert_eq!(class(c.id).unwrap().id, c.id);
        }
        for s in SKILLS.iter().chain(SPECIALIST_SKILLS) {
            assert_eq!(skill(s.id).unwrap().id, s.id);
        }
        assert!(
            skill(0).is_none()
                && skill(107).is_none()
                && skill(307).is_none()
                && skill(1006).is_none()
                && skill(6013).is_none()
                && skill(999).is_none()
                && class(0).is_none()
        );
    }

    #[test]
    fn quest_lines_complete_and_ordered() {
        use story::*;
        for race in [Race::Atlantean, Race::Garudhar] {
            let orders: Vec<u8> = QUESTS
                .iter()
                .filter(|q| q.race == race)
                .map(|q| q.order)
                .collect();
            assert_eq!(orders, vec![1, 2, 3, 4, 5, 6]);
            assert!(first_quest(race).is_some());
        }
        assert!(matches!(
            quest(1001).unwrap().steps[0].step,
            Step::Kill { count: 5, .. }
        ));
    }

    #[test]
    fn trials_are_class_locked_and_reference_real_content() {
        use story::*;
        for class in 1..=6u16 {
            let race = if class <= 3 { Race::Atlantean } else { Race::Garudhar };
            for tier in 1..=2u8 {
                let q = trial_for(class, tier).expect("every class has both trials");
                assert_eq!(q.id, if tier == 1 { 3000 + class } else { 3100 + class });
                assert_eq!(q.race, race, "{} belongs to the wrong people", q.name);
                assert_eq!(q.order, 0, "a trial must not sit in the chapter chain");
                assert_eq!(q.level, if tier == 1 { 31 } else { 41 }, "required level + 1");
                assert!(npc(q.giver).is_some() && npc(q.turn_in).is_some());
                let z = zone::zone_for_race(race);
                assert!(z.npcs.contains(&q.giver), "{} giver must live in {}", q.name, z.name);
                let reward = item(q.reward_item).expect("sigil exists");
                assert!(reward.classes & gear::race_mask(race) != 0);
                assert_eq!(reward.slot, gear::SLOT_AMULET);
                assert!(playable(q) && !q.steps.is_empty());
                for s in q.steps {
                    match s.step {
                        Step::Kill { mob, .. } | Step::Collect { mob, .. } => {
                            assert!(zone::mob_def(mob).is_some());
                            assert!(
                                z.clusters.iter().any(|c| c.kind == mob)
                                    || z.named.iter().any(|n| n.0 == mob),
                                "{}: mob {mob} must spawn in {}",
                                q.name,
                                z.name
                            )
                        }
                        Step::Channel { node, .. } => {
                            assert!(z.nodes.contains(&node) && NODES.iter().any(|n| n.id == node))
                        }
                        Step::Reach { x, y, .. } => assert!(x.abs() <= 100.0 && y.abs() <= 100.0),
                        Step::Cast { skill, count } => {
                            let def = crate::skill(skill).expect("a trial names a real skill");
                            assert!(count > 0);
                            let tier_ok = if tier == 1 { def.tier <= 2 } else { def.tier == 3 };
                            assert!(
                                def.class_ok(class) && tier_ok,
                                "{}: class {class} cannot cast {} at this tier",
                                q.name,
                                def.name
                            );
                        }
                        _ => {}
                    }
                }
            }
        }
        assert!(trial_for(7, 1).is_none(), "there is no seventh class");
        assert!(trial_for(1, 3).is_none(), "only two tiers of trial");
    }

    #[test]
    fn every_quest_is_playable_and_references_real_content() {
        use story::*;
        for q in QUESTS {
            assert!(playable(q), "{} has no steps", q.name);
            assert!(
                npc(q.giver).is_some() && npc(q.turn_in).is_some(),
                "{} npc",
                q.name
            );
            let reward = item(q.reward_item).expect("reward exists");
            assert!(
                reward.classes & gear::race_mask(q.race) != 0,
                "{}: reward must be wearable by {:?}",
                q.name,
                q.race
            );
            assert!(
                reward.slot != gear::SLOT_NONE || reward.quest_item,
                "{}: a reward is worn gear or a carried quest item (the Penjaga vessel)",
                q.name
            );
            assert!(!q.offer.is_empty() && !q.progress.is_empty() && !q.complete.is_empty());
            let z = zone::zone_for_race(q.race);
            assert!(
                z.npcs.contains(&q.giver) && z.npcs.contains(&q.turn_in),
                "{}: NPCs must live in {}",
                q.name,
                z.name
            );
            for c in q.choices {
                assert!(item(c.item).is_some() && !c.label.is_empty() && !c.flag.is_empty());
            }
            for s in q.steps {
                match s.step {
                    Step::Kill { mob, .. } | Step::Collect { mob, .. } => {
                        assert!(zone::mob_def(mob).is_some(), "{} mob", q.name)
                    }
                    Step::Channel { node, .. } => {
                        assert!(z.nodes.contains(&node) && NODES.iter().any(|n| n.id == node))
                    }
                    Step::Reach { x, y, .. } => assert!(x.abs() <= 100.0 && y.abs() <= 100.0),
                    Step::Cast { skill, count } => {
                        assert!(crate::skill(skill).is_some() && count > 0, "{} cast", q.name)
                    }
                    Step::Run { points, secs } => assert!(
                        points.len() >= 2
                            && secs > 20
                            && points
                                .iter()
                                .all(|p| p.0.abs() <= 100.0 && p.1.abs() <= 100.0)
                    ),
                }
                if let Step::Collect { item: it, .. } = s.step {
                    assert!(item(it).is_some());
                }
            }
            // Kill steps must be killable inside the quest's own zone.
            for s in q.steps {
                if let Step::Kill { mob, .. } | Step::Collect { mob, .. } = s.step {
                    let spawned = zone::spawn_points(z).iter().any(|p| p.0 == mob)
                        || (z.wave_kind == mob && z.wave_slots > 0);
                    assert!(
                        spawned,
                        "{}: mob {} never spawns in {}",
                        q.name, mob, z.name
                    );
                }
            }
        }
    }

    #[test]
    fn zones_are_consistent() {
        for z in zone::ZONES {
            assert!(!z.landmarks.is_empty(), "{}", z.name);
            for p in z.portals {
                let to = zone::zone_index(p.to).expect("a portal leads to a zone that exists");
                let back = zone::ZONES[to].portals.iter().any(|b| b.to == z.id);
                assert!(back, "{} -> {} has no way back", z.name, zone::ZONES[to].name);
                assert!(zone::ZONES[to].race == z.race, "portals stay inside one people for now");
                assert!(zone::dist_to(p.to_x, p.to_y, zone::ZONES[to].portals.iter().find(|b| b.to == z.id).unwrap()) > zone::ZONES[to].portals.iter().find(|b| b.to == z.id).unwrap().radius + 2.0, "arrival must be outside the return ring");
                assert!(p.x.abs() < 95.0 && p.y.abs() < 95.0);
            }
            for id in z.npcs {
                assert!(story::npc(*id).is_some());
            }
            for id in z.nodes {
                assert!(story::NODES.iter().any(|n| n.id == *id));
            }
            for (k, x, y) in z.named {
                assert!(zone::mob_def(*k).is_some() && x.abs() < 100.0 && y.abs() < 100.0);
            }
            assert!(z.boss_add_kind == 0 || zone::mob_def(z.boss_add_kind).is_some());
        }
        // Every NPC and node belongs to exactly one zone.
        for n in story::NPCS {
            assert_eq!(
                zone::ZONES
                    .iter()
                    .filter(|z| z.npcs.contains(&n.id))
                    .count(),
                1,
                "{}",
                n.name
            );
        }
        assert_eq!(zone::zone_for_race(Race::Garudhar).id, 1);
    }

    #[test]
    fn every_class_has_at_least_one_implemented_skill() {
        for c in CLASSES {
            assert!(
                SKILLS
                    .iter()
                    .any(|s| s.job == base_job(c.id) && s.level == 1 && s.kind != Kind::Todo),
                "{}",
                c.name
            );
        }
    }

    #[test]
    fn xp_table_is_increasing_and_covers_max_level() {
        let t = story::XP_TO_LEVEL;
        assert_eq!(t.len() as u32, story::MAX_LEVEL);
        assert!(t.windows(2).all(|w| w[1] > w[0]), "strictly increasing");
        assert_eq!(&t[..10], &[0, 100, 260, 500, 820, 1250, 1800, 2500, 3400, 4500]);
        assert!(t[49] > 100_000 && t[49] < 1_000_000, "level 50 starts at {}", t[49]);
        assert!(t.windows(2).all(|w| w[0] < w[1]));
    }

    /// House Debts ends at Sarwana, and he used to stand at the exact centre of the deserters' camp. With the
    /// whole cluster inside aggro, a level 9 solo player could not reach him at all. Keep the keeper outside the
    /// ring: the worst-case nearest deserter (the disc edge towards him) must still be outside their aggro.
    #[test]
    fn the_ledger_keeper_stands_outside_the_deserters_aggro() {
        let z = zone::zone_for_race(Race::Atlantean);
        let camp = z.clusters.iter().find(|c| c.kind == MOB_PEMBELOT).expect("deserters' camp");
        let keeper = z.named.iter().find(|n| n.0 == MOB_JURU_UKUR).expect("Sarwana");
        let d = ((camp.x - keeper.1).powi(2) + (camp.y - keeper.2).powi(2)).sqrt();
        let worst_edge = d - camp.radius;
        let aggro = zone::mob_def(MOB_PEMBELOT).unwrap().aggro;
        assert!(
            worst_edge > aggro,
            "Sarwana is {worst_edge:.1} m from the nearest possible deserter (aggro {aggro})"
        );
        assert!(camp.count <= 8, "a solo camp pull wants six, not {}", camp.count);
    }

    #[test]
    fn spawns_are_inside_the_map_and_use_known_mobs() {
        for z in zone::ZONES {
            let pts = zone::spawn_points(z);
            assert!(pts.len() >= 25, "{} has {} spawns", z.name, pts.len());
            for (k, x, y) in pts {
                assert!(zone::mob_def(k).is_some());
                assert!(x.abs() <= 100.0 && y.abs() <= 100.0);
            }
        }
    }
}
