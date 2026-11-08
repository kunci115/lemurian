//! Zones of the vertical slice: Kemuning Reach (Atlantean) and Ash Peak Reach (Garudhar), levels 1-10.
//! Coordinates are meters, origin = the zone's hub, valid range +-100.
//! All numbers are placeholders for tuning (see docs/story/slice-design.md).

use crate::*;

#[derive(Debug, Clone, Copy)]
pub struct Landmark {
    pub name: &'static str,
    pub x: f32,
    pub y: f32,
    pub radius: f32,
}

#[derive(Debug, Clone, Copy)]
pub struct MobDef {
    pub id: u16,
    pub name: &'static str,
    pub level: u32,
    pub hp: u32,
    pub damage: u32,
    /// Attack reach in meters; large values are ranged attackers.
    pub range: f32,
    pub attack_ms: u32,
    pub speed: f32,
    pub aggro: f32,
    pub xp: u32,
    pub respawn_secs: u32,
    pub boss: bool,
    /// Duel opponents never kill: the player's HP is floored at 1 while they fight.
    pub duel: bool,
    /// HP percentages at which a boss enters phase 1 and phase 2.
    pub phases: (u32, u32),
    /// Present on open-world pit bosses: HP scales with active participants and the boss regenerates.
    pub pit: Option<PitDef>,
}

/// Open-world pit boss tuning (docs/design/world-structure.md §5). Every rate is content so a bot run can retune
/// without touching the encounter code.
#[derive(Debug, Clone, Copy)]
pub struct PitDef {
    /// HP added per active participant; `MobDef.hp` stays the base.
    pub hp_per_player: u32,
    /// Safety cap, not a design cap (keeps the u32 arithmetic sane in benchmarks).
    pub max_participants: u32,
    /// Below this many active players the boss uses the harsh regeneration rate.
    pub min_group: u32,
    /// Basis points of max HP regenerated per second at or above `min_group` (50 = 0.5%/s).
    pub regen_bp: u16,
    /// Basis points per second below `min_group` (300 = 3%/s).
    pub under_manned_regen_bp: u16,
    /// Boss leash and maximum hit distance from its named spawn.
    pub arena_radius: f32,
    /// A player counts toward scaling for this many seconds after their last hit.
    pub active_secs: u32,
    /// Minimum damage share in basis points to qualify for loot (50 = 0.5%).
    pub min_share_bp: u16,
    /// Rare gear pieces allocated from the damage-ranked pool.
    pub rare_slots: u8,
    /// Extra rare pieces for the top hit counts.
    pub bonus_slots: u8,
    /// Guaranteed rare after this many qualifying kills without one.
    pub bad_luck_kills: u8,
}

macro_rules! mob {
    ($id:expr, $name:expr, $lvl:expr, $hp:expr, $dmg:expr, $range:expr, $atk:expr, $spd:expr, $aggro:expr, $xp:expr, $resp:expr, $boss:expr) => {
        MobDef {
            id: $id,
            name: $name,
            level: $lvl,
            hp: $hp,
            damage: $dmg,
            range: $range,
            attack_ms: $atk,
            speed: $spd,
            aggro: $aggro,
            xp: $xp,
            respawn_secs: $resp,
            boss: $boss,
            duel: false,
            phases: (60, 30),
            pit: None,
        }
    };
}

pub const MOBS: &[MobDef] = &[
    // Atlantean zone
    mob!(
        MOB_LAGOON_SKITTER,
        "Crystal Yuyu",
        1,
        60,
        4,
        1.8,
        1400,
        3.0,
        8.0,
        14,
        18,
        false
    ),
    mob!(
        MOB_ARCA_KARAT,
        "Rusted Arca",
        4,
        190,
        11,
        2.6,
        1800,
        2.4,
        9.0,
        34,
        28,
        false
    ),
    mob!(
        MOB_KUNANG_KISI,
        "Lattice Kunang",
        5,
        120,
        9,
        12.0,
        1700,
        3.2,
        14.0,
        32,
        26,
        false
    ),
    mob!(
        MOB_TODAK_BAKAU,
        "Mangrove Todak",
        7,
        260,
        17,
        2.2,
        1500,
        4.4,
        10.0,
        56,
        30,
        false
    ),
    mob!(
        MOB_PEMBELOT,
        "Ardhana Deserter",
        9,
        340,
        20,
        13.0,
        1900,
        3.0,
        8.0,
        78,
        30,
        false
    ),
    mob!(
        MOB_JURU_UKUR,
        "Surveyor Sarwana",
        10,
        750,
        26,
        3.0,
        1700,
        3.4,
        6.0,
        400,
        120,
        false
    ),
    MobDef {
        id: MOB_DWADASA,
        name: "Dwadasa, the Twelfth Core",
        level: 10,
        hp: 18_000,
        damage: 16,
        range: 8.0,
        attack_ms: 2000,
        speed: 2.6,
        aggro: 20.0,
        xp: 1200,
        respawn_secs: 300,
        boss: true,
        duel: false,
        phases: (60, 30),
        pit: Some(PitDef {
            // 900, not the 1_800 first guessed: sustained kit DPS is bounded by FP regen (2/s in combat)
            // and a level-10 skill costs 8-25, so a geared level-10 player sustains ~20 DPS, not 35.
            // Measured: 50 geared level-10 bots kill the 63_000 HP spawn in ~50 s (the 45 s floor has margin).
            hp_per_player: 900,
            max_participants: 1024,
            min_group: 20,
            regen_bp: 50,
            under_manned_regen_bp: 300,
            arena_radius: 60.0,
            active_secs: 20,
            min_share_bp: 50,
            rare_slots: 4,
            bonus_slots: 2,
            bad_luck_kills: 5,
        }),
    },
    // Garudhar zone
    mob!(
        MOB_CINDER_HARE,
        "Cinder Hare",
        1,
        55,
        4,
        1.8,
        1400,
        3.4,
        7.0,
        14,
        18,
        false
    ),
    mob!(
        MOB_ASH_STRIDER,
        "Ash Strider",
        4,
        170,
        10,
        2.4,
        1500,
        4.6,
        11.0,
        30,
        26,
        false
    ),
    mob!(
        MOB_SLAG_IMP,
        "Slag Imp",
        5,
        115,
        9,
        12.0,
        1700,
        3.0,
        14.0,
        30,
        26,
        false
    ),
    mob!(
        MOB_MAGMA_BOAR,
        "Magma Boar",
        7,
        280,
        17,
        2.2,
        1600,
        4.4,
        10.0,
        55,
        30,
        false
    ),
    mob!(
        MOB_REBEL_CLANSMAN,
        "Rebel Clansman",
        9,
        330,
        19,
        2.6,
        1700,
        3.6,
        14.0,
        75,
        30,
        false
    ),
    MobDef {
        id: MOB_REBEL_DUELIST,
        name: "Arya Wiradana, Rebel Duelist",
        level: 9,
        hp: 600,
        damage: 22,
        range: 2.8,
        attack_ms: 1500,
        speed: 3.8,
        aggro: 0.0,
        xp: 250,
        respawn_secs: 60,
        boss: false,
        duel: true,
        phases: (60, 30),
        pit: None,
    },
    MobDef {
        id: MOB_SLAG_COLOSSUS,
        name: "Slag Colossus",
        level: 10,
        hp: 22_000,
        damage: 17,
        range: 3.6,
        attack_ms: 2100,
        speed: 2.3,
        aggro: 20.0,
        xp: 1300,
        respawn_secs: 300,
        boss: true,
        duel: false,
        phases: (65, 30),
        pit: Some(PitDef {
            // Same FP-bound calibration as Dwadasa, a notch higher for the older character level.
            hp_per_player: 900,
            max_participants: 1024,
            min_group: 20,
            regen_bp: 50,
            under_manned_regen_bp: 300,
            arena_radius: 70.0,
            active_secs: 20,
            min_share_bp: 50,
            rare_slots: 5,
            bonus_slots: 2,
            bad_luck_kills: 5,
        }),
    },
    // Pos Gapura (Atlantean outpost, levels 10-20)
    mob!(MOB_BRINE_STRIDER, "Brine Strider", 11, 520, 24, 2.2, 1500, 3.4, 9.0, 62, 22, false),
    mob!(MOB_HARBOUR_SHADE, "Harbour Shade", 14, 760, 34, 8.0, 2100, 2.8, 12.0, 88, 26, false),
    mob!(MOB_CARGO_GOLEM, "Cargo Golem", 17, 3600, 70, 2.6, 2200, 2.4, 10.0, 320, 90, false),
    // Pos Bara (Garudhar outpost, levels 10-20)
    mob!(MOB_EMBER_MANTIS, "Ember Mantis", 11, 540, 25, 2.2, 1400, 3.6, 9.0, 62, 22, false),
    mob!(MOB_CINDER_WOLF, "Cinder Wolf", 14, 740, 33, 2.0, 1300, 4.4, 12.0, 88, 26, false),
    mob!(MOB_FORGE_WARDEN, "Forge Warden", 17, 3700, 72, 2.6, 2200, 2.4, 10.0, 320, 90, false),
];

pub fn mob_def(id: u16) -> Option<&'static MobDef> {
    MOBS.iter().find(|m| m.id == id)
}

/// A cluster of identical mobs scattered deterministically around a centre.
#[derive(Debug, Clone, Copy)]
pub struct Cluster {
    pub kind: u16,
    pub x: f32,
    pub y: f32,
    pub radius: f32,
    pub count: u32,
}

/// A gate to another zone: walk into the ring and stay for one second.
#[derive(Debug, Clone, Copy)]
pub struct Portal {
    pub name: &'static str,
    pub x: f32,
    pub y: f32,
    pub radius: f32,
    /// Target zone id and where the character appears there (outside the return portal's ring).
    pub to: u8,
    pub to_x: f32,
    pub to_y: f32,
    /// Soft gate: below this level the portal refuses with a message (the owner wants level ranges to be advice, towers are the only hard walls).
    pub min_level: u32,
}

#[derive(Debug, Clone, Copy)]
pub struct ZoneDef {
    pub id: u8,
    pub name: &'static str,
    pub race: Race,
    pub spawn: (f32, f32),
    /// First line of the message log when a character enters the zone.
    pub intro: &'static str,
    pub landmarks: &'static [Landmark],
    pub clusters: &'static [Cluster],
    /// Single named spawns: elites and bosses.
    pub named: &'static [(u16, f32, f32)],
    pub npcs: &'static [u16],
    pub nodes: &'static [u16],
    /// Phase-2 adds of the zone's boss (dormant until the boss reaches phase 1).
    pub boss_add_kind: u16,
    pub boss_add_slots: usize,
    /// Mobs summoned by a forge channel (quest "The Cold Forge"): dormant until the node is used.
    pub wave_kind: u16,
    pub wave_slots: usize,
    pub wave_at: (f32, f32),
    /// During the boss's lava pulse, standing inside one of these circles is safe: (x, y, radius).
    pub safe_platforms: &'static [(f32, f32, f32)],
    /// Gates to other zones (the client draws each as a gate at its position, named by a landmark that starts with "Portal").
    pub portals: &'static [Portal],
}

pub const KEMUNING: ZoneDef = ZoneDef {
    id: 0,
    name: "Kemuning Reach",
    race: Race::Atlantean,
    spawn: (1.0, 2.0),
    intro: "You wake on the steps of the Drowned Gate. The lights are still on.",
    landmarks: &[
        Landmark {
            name: "Gapura Hesperidha (Drowned Gate)",
            x: 0.0,
            y: 0.0,
            radius: 16.0,
        },
        Landmark {
            name: "Balai Reaktor Ardhana (Reactor Hall)",
            x: 60.0,
            y: 32.0,
            radius: 16.0,
        },
        Landmark {
            name: "Kebun Kaca (Glass Orchard)",
            x: -45.0,
            y: 55.0,
            radius: 18.0,
        },
        Landmark {
            name: "Dermaga Bisik (Whisper Pier)",
            x: 70.0,
            y: -55.0,
            radius: 16.0,
        },
        Landmark {
            name: "Cincin Tak Selesai (Unfinished Ring)",
            x: -62.0,
            y: -68.0,
            radius: 22.0,
        },
    ],
    clusters: &[
        Cluster {
            kind: MOB_LAGOON_SKITTER,
            x: 6.0,
            y: -16.0,
            radius: 9.0,
            count: 9,
        }, // shoals south of the Gate
        Cluster {
            kind: MOB_ARCA_KARAT,
            x: 30.0,
            y: 16.0,
            radius: 12.0,
            count: 6,
        },
        // A metre of clearance from the Weeping Core was all the old (62,62) ring had; the node is channelled for
        // ten seconds at a time, so the camp moved two metres out to keep a real margin.
        Cluster {
            kind: MOB_ARCA_KARAT,
            x: 64.0,
            y: 64.0,
            radius: 10.0,
            count: 5,
        },
        Cluster {
            kind: MOB_KUNANG_KISI,
            x: -45.0,
            y: 55.0,
            radius: 14.0,
            count: 8,
        }, // Glass Orchard
        Cluster {
            kind: MOB_TODAK_BAKAU,
            x: 62.0,
            y: -42.0,
            radius: 12.0,
            count: 7,
        }, // pier shallows
        // Six, not ten: with aggro 8 a rim pull takes two (sometimes three) deserters, which a level 9 body can
        // clear with one Jamu. Ten inside a 9 m circle was a party pull, and the quest's ledger man stood in the
        // middle of it, so the whole line was gated on a camp nobody could solo at the level it opened.
        Cluster {
            kind: MOB_PEMBELOT,
            x: -55.0,
            y: -28.0,
            radius: 9.0,
            count: 6,
        }, // deserters' camp
    ],
    // Sarwana keeps the ledger at the camp's path mouth, outside the deserters' 8 m aggro: the walk to him is
    // the reward for the first step, not another wade through the tents.
    named: &[(MOB_JURU_UKUR, -37.0, -23.0), (MOB_DWADASA, -62.0, -68.0)],
    npcs: &[
        story::NPC_ADHISTI,
        story::NPC_SARIMAH,
        story::NPC_WIRAGUNA,
        story::NPC_MAHES,
        story::NPC_WIRASANA,
        story::NPC_ANGGASENA,
        story::NPC_LINTANG,
        story::NPC_HARSA,
        story::NPC_LARASATI,
        story::NPC_SENA,
        story::NPC_WREDA,
    ],
    nodes: &[
        story::NODE_WEEPING_CORE,
        story::NODE_FRACTURED_CONDUIT,
        story::NODE_GATE_KEYSTONE,
    ],
    boss_add_kind: MOB_KUNANG_KISI,
    boss_add_slots: 3,
    wave_kind: 0,
    wave_slots: 0,
    wave_at: (0.0, 0.0),
    // Dwadasa's ring-burn needs shelter too: four stones just outside the 60 m arena, same pattern as the
    // Colossus platforms. Without them the pulse would be an unavoidable 45% hit.
    safe_platforms: &[
        (-82.0, -72.0, 4.5),
        (-42.0, -72.0, 4.5),
        (-62.0, -92.0, 4.5),
        (-62.0, -48.0, 4.5),
    ],
    portals: &[Portal {
        name: "Portal: Pos Gapura (Lv 10 and up)",
        x: 18.0,
        y: 12.0,
        radius: 2.4,
        to: 2,
        to_x: 0.0,
        to_y: -8.0,
        min_level: 8,
    }],
};

pub const ASH_PEAK: ZoneDef = ZoneDef {
    id: 1,
    name: "Ash Peak Reach",
    race: Race::Garudhar,
    spawn: (2.0, 3.0),
    intro: "You wake beside the Oath Stone. The basalt is still warm from the last oath.",
    landmarks: &[
        Landmark {
            name: "Batu Sumpah (Oath Stone)",
            x: 0.0,
            y: 0.0,
            radius: 16.0,
        },
        Landmark {
            name: "Puncak Wirakan (Wirakan's Aerie)",
            x: -50.0,
            y: 50.0,
            radius: 18.0,
        },
        Landmark {
            name: "Tungku Beku (Cold Forge)",
            x: 55.0,
            y: 40.0,
            radius: 16.0,
        },
        Landmark {
            name: "Pantai Pengungsi (Refugee Strand)",
            x: 68.0,
            y: -58.0,
            radius: 18.0,
        },
        Landmark {
            name: "Bibir Kawah (Gliding Rim)",
            x: -60.0,
            y: -66.0,
            radius: 24.0,
        },
    ],
    clusters: &[
        Cluster {
            kind: MOB_CINDER_HARE,
            x: 8.0,
            y: -14.0,
            radius: 9.0,
            count: 9,
        },
        Cluster {
            kind: MOB_ASH_STRIDER,
            x: -28.0,
            y: 12.0,
            radius: 12.0,
            count: 6,
        },
        Cluster {
            kind: MOB_ASH_STRIDER,
            x: 30.0,
            y: -10.0,
            radius: 10.0,
            count: 4,
        },
        // Six imps, pulled back from the Cold Forge courtyard: at (45,30) r10 the camp's aggro reach (14) covered
        // the Cold Hearth and the Little Crater Vent, and their 12 m reach shot anyone channelling or talking to
        // Pande Sutaka. A channel is taken by any blow, and the imps respawn in 26 s, so the forge quest was
        // un-channelable solo. The camp now sits ~20 m clear of both nodes and the keeper's fire.
        Cluster {
            kind: MOB_SLAG_IMP,
            x: 36.0,
            y: 22.0,
            radius: 7.0,
            count: 6,
        },
        Cluster {
            kind: MOB_MAGMA_BOAR,
            x: 58.0,
            y: -30.0,
            radius: 12.0,
            count: 6,
        },
        // The clansmen were camped at (-52,-32), 19 m from the duel ground at (-46,-50): their reach (10 + 14)
        // covered it, so the "duel away from his clansmen" was fought inside six blades and the first headless
        // run of quest 2005 was cut down mid-duel. A first move to (-52,-16) cleared the Rim but sat on the only
        // walking line from the Aerie to it, so the bot met all eight every approach. The camp now stands west of
        // that line, ~69 m from the duel ground and ~34 m from the path.
        Cluster {
            kind: MOB_REBEL_CLANSMAN,
            x: -80.0,
            y: 5.0,
            radius: 10.0,
            count: 8,
        },
    ],
    named: &[
        (MOB_REBEL_DUELIST, -46.0, -50.0),
        (MOB_SLAG_COLOSSUS, -60.0, -72.0),
    ],
    npcs: &[
        story::NPC_RANGGA,
        story::NPC_TARINI,
        story::NPC_BHASWARA,
        story::NPC_WIRAKAN,
        story::NPC_SUTAKA,
        story::NPC_JAYANTI,
        story::NPC_KARUNA,
    ],
    nodes: &[story::NODE_COLD_HEARTH, story::NODE_CRATER_VENT],
    boss_add_kind: MOB_SLAG_IMP,
    boss_add_slots: 3,
    wave_kind: MOB_SLAG_IMP,
    wave_slots: 4,
    wave_at: (56.0, 36.0),
    safe_platforms: &[
        (-80.0, -72.0, 4.5),
        (-40.0, -72.0, 4.5),
        (-60.0, -92.0, 4.5),
        (-60.0, -52.0, 4.5),
    ],
    portals: &[Portal {
        name: "Portal: Pos Bara (Lv 10 and up)",
        x: 18.0,
        y: 12.0,
        radius: 2.4,
        to: 3,
        to_x: 0.0,
        to_y: -8.0,
        min_level: 8,
    }],
};

pub const POS_GAPURA: ZoneDef = ZoneDef {
    id: 2,
    name: "Pos Gapura",
    race: Race::Atlantean,
    spawn: (0.0, -8.0),
    intro: "The harbour post smells of tar and hot crystal. A trader waves you in.",
    landmarks: &[
        Landmark { name: "Pos Gapura (Harbour Post)", x: 0.0, y: 0.0, radius: 16.0 },
    ],
    clusters: &[
        Cluster { kind: MOB_BRINE_STRIDER, x: 40.0, y: 30.0, radius: 14.0, count: 10 },
        Cluster { kind: MOB_HARBOUR_SHADE, x: -45.0, y: 35.0, radius: 14.0, count: 9 },
        Cluster { kind: MOB_BRINE_STRIDER, x: 50.0, y: -40.0, radius: 12.0, count: 8 },
    ],
    named: &[(MOB_CARGO_GOLEM, -55.0, -45.0)],
    npcs: &[story::NPC_KEMALA],
    nodes: &[],
    boss_add_kind: 0,
    boss_add_slots: 0,
    wave_kind: 0,
    wave_slots: 0,
    wave_at: (0.0, 0.0),
    safe_platforms: &[],
    portals: &[Portal {
        name: "Portal: Kemuning Reach",
        x: 0.0,
        y: -14.0,
        radius: 2.4,
        to: 0,
        to_x: 14.0,
        to_y: 10.0,
        min_level: 1,
    }],
};

pub const POS_BARA: ZoneDef = ZoneDef {
    id: 3,
    name: "Pos Bara",
    race: Race::Garudhar,
    spawn: (0.0, -8.0),
    intro: "The ember post hums with forge-fires. A smith nods you through the gate.",
    landmarks: &[
        Landmark { name: "Pos Bara (Ember Post)", x: 0.0, y: 0.0, radius: 16.0 },
    ],
    clusters: &[
        Cluster { kind: MOB_EMBER_MANTIS, x: 40.0, y: 30.0, radius: 14.0, count: 10 },
        Cluster { kind: MOB_CINDER_WOLF, x: -45.0, y: 35.0, radius: 14.0, count: 9 },
        Cluster { kind: MOB_EMBER_MANTIS, x: 50.0, y: -40.0, radius: 12.0, count: 8 },
    ],
    named: &[(MOB_FORGE_WARDEN, -55.0, -45.0)],
    npcs: &[story::NPC_BASKARA],
    nodes: &[],
    boss_add_kind: 0,
    boss_add_slots: 0,
    wave_kind: 0,
    wave_slots: 0,
    wave_at: (0.0, 0.0),
    safe_platforms: &[],
    portals: &[Portal {
        name: "Portal: Ash Peak Reach",
        x: 0.0,
        y: -14.0,
        radius: 2.4,
        to: 1,
        to_x: 14.0,
        to_y: 10.0,
        min_level: 1,
    }],
};

pub const ZONES: &[ZoneDef] = &[KEMUNING, ASH_PEAK, POS_GAPURA, POS_BARA];

/// Distance from a point to a portal (used by tests and the server).
pub fn dist_to(x: f32, y: f32, p: &Portal) -> f32 {
    ((x - p.x).powi(2) + (y - p.y).powi(2)).sqrt()
}

/// Index in `ZONES` of the zone with this id.
pub fn zone_index(id: u8) -> Option<usize> {
    ZONES.iter().position(|z| z.id == id)
}

pub fn zone_for_race(race: Race) -> &'static ZoneDef {
    ZONES.iter().find(|z| z.race == race).unwrap_or(&ZONES[0])
}

pub fn zone_index_for_race(race: Race) -> usize {
    ZONES.iter().position(|z| z.race == race).unwrap_or(0)
}

/// All spawn points of a zone in a stable order. Mob entity id = MOB_BASE + 1 + index.
pub fn spawn_points(zone: &ZoneDef) -> Vec<(u16, f32, f32)> {
    let mut out = Vec::new();
    let mut s: u64 = 0x1234_5678_9abc_def0 ^ (zone.id as u64).wrapping_mul(0x9E37_79B9_7F4A_7C15);
    let mut next = move || {
        s ^= s << 13;
        s ^= s >> 7;
        s ^= s << 17;
        (s >> 11) as f32 / (1u64 << 53) as f32
    };
    for c in zone.clusters {
        for _ in 0..c.count {
            let a = next() * std::f32::consts::TAU;
            let r = c.radius * next().sqrt();
            out.push((
                c.kind,
                (c.x + a.cos() * r).clamp(-95.0, 95.0),
                (c.y + a.sin() * r).clamp(-95.0, 95.0),
            ));
        }
    }
    out.extend_from_slice(zone.named);
    out
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Damage takes a channel (only movement used to be checked, but `hurt_player` clears it too), so a listening
    /// node has to stand outside every camp's aggro reach. The old Slag Imp ring at (45,30) covered both the Cold
    /// Hearth and the Little Crater Vent; the imps hit from 12 m and respawned in 26 s, which made the forge quest
    /// impossible to finish alone. Two metres of margin, not one centimetre, is the point of the test.
    #[test]
    fn quest_nodes_stand_clear_of_every_camps_aggro() {
        for z in ZONES {
            for &id in z.nodes {
                let node = story::NODES.iter().find(|n| n.id == id).expect("node id exists");
                for c in z.clusters {
                    let def = mob_def(c.kind).expect("cluster kind exists");
                    let reach = c.radius + def.aggro;
                    let d = (node.x - c.x).hypot(node.y - c.y);
                    assert!(
                        d - reach >= 2.0,
                        "{}: {} at ({:.1},{:.1}) is {:.1} m from {}'s camp at ({:.1},{:.1}) \
                         (radius {:.1} + aggro {:.1}), margin under 2 m",
                        z.name,
                        node.name,
                        node.x,
                        node.y,
                        d - reach,
                        def.name,
                        c.x,
                        c.y,
                        c.radius,
                        def.aggro
                    );
                }
            }
        }
    }

    /// A duel is meant to be its own fight. The Rebel Duelist stood inside the clansmen's reach (19 m from a camp
    /// of reach 24), so the honor duel was a brawl with six extra blades. A camp boss like Sarwana may sit among
    /// his own people on purpose — that fight is the camp — but a duel opponent never may.
    #[test]
    fn duel_grounds_stand_clear_of_every_camps_aggro() {
        for z in ZONES {
            for &(kind, x, y) in z.named {
                let named = mob_def(kind).expect("named kind exists");
                if !named.duel {
                    continue;
                }
                for c in z.clusters {
                    let def = mob_def(c.kind).expect("cluster kind exists");
                    let reach = c.radius + def.aggro;
                    let d = (x - c.x).hypot(y - c.y);
                    assert!(
                        d - reach >= 2.0,
                        "{}: {} at ({:.1},{:.1}) is {:.1} m from {}'s camp at ({:.1},{:.1}), margin under 2 m",
                        z.name,
                        named.name,
                        x,
                        y,
                        d - reach,
                        def.name,
                        c.x,
                        c.y
                    );
                }
            }
        }
    }
}
