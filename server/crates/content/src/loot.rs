//! Monster drops: what each kind can leave behind. Every kind has junk to sell (common and rare), a chance of a potion,
//! of a little kepeng and (via `gear::drop_for`) of gear, so no monster drops only one thing.

pub struct JunkDrop {
    pub item: u32,
    /// Chance in percent per kill.
    pub pct: u32,
}

pub fn junk(mob_kind: u16) -> &'static [JunkDrop] {
    match mob_kind {
        1 => &[JunkDrop { item: 9701, pct: 40 }, JunkDrop { item: 9702, pct: 8 }],
        2 => &[JunkDrop { item: 9703, pct: 40 }, JunkDrop { item: 9704, pct: 8 }],
        3 => &[JunkDrop { item: 9705, pct: 40 }, JunkDrop { item: 9706, pct: 8 }],
        4 => &[JunkDrop { item: 9707, pct: 40 }, JunkDrop { item: 9708, pct: 8 }],
        5 => &[JunkDrop { item: 9709, pct: 40 }, JunkDrop { item: 9710, pct: 8 }],
        6 => &[JunkDrop { item: 9711, pct: 40 }, JunkDrop { item: 9712, pct: 8 }],
        7 => &[JunkDrop { item: 9713, pct: 100 }, JunkDrop { item: 9714, pct: 40 }],
        8 => &[JunkDrop { item: 9715, pct: 100 }],
        9 => &[JunkDrop { item: 9716, pct: 40 }, JunkDrop { item: 9717, pct: 8 }],
        10 => &[JunkDrop { item: 9718, pct: 40 }, JunkDrop { item: 9719, pct: 8 }],
        11 => &[JunkDrop { item: 9720, pct: 40 }, JunkDrop { item: 9721, pct: 8 }],
        12 => &[JunkDrop { item: 9722, pct: 40 }, JunkDrop { item: 9723, pct: 8 }],
        13 => &[JunkDrop { item: 9724, pct: 100 }],
        14 => &[JunkDrop { item: 9725, pct: 100 }],
        15 => &[JunkDrop { item: 9727, pct: 40 }, JunkDrop { item: 9728, pct: 8 }],
        16 => &[JunkDrop { item: 9729, pct: 40 }, JunkDrop { item: 9730, pct: 8 }],
        17 => &[JunkDrop { item: 9731, pct: 100 }],
        18 => &[JunkDrop { item: 9732, pct: 40 }, JunkDrop { item: 9733, pct: 8 }],
        19 => &[JunkDrop { item: 9734, pct: 40 }, JunkDrop { item: 9735, pct: 8 }],
        20 => &[JunkDrop { item: 9736, pct: 100 }],
        _ => &[],
    }
}

/// Kepeng a kill may drop: 25 percent of normal kills, always for elites and bosses (bosses ten times as much).
pub fn kepeng(level: u32, roll: u32, elite: bool, boss: bool) -> u32 {
    if !elite && !boss && roll >= 25 {
        return 0;
    }
    let base = level.max(1) * 3 + roll % (level.max(1) * 2 + 3);
    base * if boss { 10 } else if elite { 3 } else { 1 }
}

/// Potion dropped by a kill, if any: a roll of 0..=4 gives an HP potion, 5..=8 an FP potion; small up to level 6, medium above.
pub fn potion(level: u32, roll: u32) -> Option<u32> {
    let medium = level > 6;
    match roll {
        0..=4 => Some(if medium { crate::story::POTION_HP_M } else { crate::story::POTION_HP_S }),
        5..=8 => Some(if medium { crate::story::POTION_FP_M } else { crate::story::POTION_FP_S }),
        _ => None,
    }
}
