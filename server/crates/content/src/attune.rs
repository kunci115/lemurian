//! Attunement: the equipment upgrade rules (design in `docs/design/equipment-upgrades.md`).
//!
//! A Pande Mustika teaches a worn or bagged piece one more remembered note. The grain and the kepeng are burned
//! first, then one server-side roll decides whether the note holds. Nothing here is a client rule: the tables are
//! sent to the client so it can show the next chance, but the server is the only one that rolls.

/// The seven upgrades a piece can learn. `effects::Grade` already maps these onto sheen layers.
pub const MAX: u8 = crate::effects::UPGRADE_MAX;

/// Chance (percent) that the attempt reaching each grade holds: index = the grade the attempt reaches.
pub const CHANCES: [u8; 8] = [0, 100, 100, 100, 100, 60, 40, 25];

/// Chance (percent) that the attempt reaching `next` grade holds. Grades 1-4 never fail.
pub fn chance(next: u8) -> u8 {
    CHANCES.get(next as usize).copied().unwrap_or(0)
}

/// Grains needed, before the tier surcharge: index = the grade the attempt reaches.
pub const GRAINS: [u8; 8] = [0, 1, 1, 2, 2, 3, 4, 6];

/// Base fee in kepeng, before the tier scaling: index = the grade the attempt reaches.
pub const FEES: [u32; 8] = [0, 40, 80, 140, 220, 380, 650, 1100];

/// Percent of the piece's own base hp / damage / defence added at each grade. Index = the grade held.
pub const PCT: [u8; 8] = [0, 4, 8, 12, 16, 20, 25, 30];

/// Grains an attempt costs: the table plus one per three set tiers.
pub fn grains(next: u8, tier: u8) -> u32 {
    GRAINS[next.min(MAX) as usize] as u32 + tier as u32 / 3
}

/// Kepeng an attempt costs: the base fee scaled by 25 percent per set tier, rounded up.
pub fn fee(next: u8, tier: u8) -> u32 {
    let base = FEES[next.min(MAX) as usize] as u64;
    (base * (100 + 25 * tier as u64)).div_ceil(100) as u32
}

/// Percent bonus of a piece held at `grade`.
pub fn pct(grade: u8) -> u32 {
    PCT[grade.min(MAX) as usize] as u32
}

/// A stat after attunement: the piece's own base value plus its grade percentage, rounded up.
pub fn scaled(base: u32, grade: u8) -> u32 {
    if base == 0 || grade == 0 {
        return base;
    }
    (base as u64 * (100 + pct(grade) as u64)).div_ceil(100) as u32
}

/// How far a failed attempt at `grade` drops a piece: only a failed +7 forgets one grade (to +5).
pub fn after_failure(grade: u8) -> u8 {
    if grade >= 7 {
        5
    } else {
        grade
    }
}

/// The grade a successful attempt reaches. Refuses past the cap.
pub fn next_grade(grade: u8) -> Option<u8> {
    (grade < MAX).then_some(grade + 1)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn chances_and_the_cap_follow_the_design_table() {
        assert_eq!((chance(1), chance(4), chance(5), chance(6), chance(7)), (100, 100, 60, 40, 25));
        assert_eq!(chance(8), 0);
        assert_eq!(next_grade(0), Some(1));
        assert_eq!(next_grade(6), Some(7));
        assert_eq!(next_grade(7), None);
        assert_eq!(MAX, 7);
    }

    #[test]
    fn costs_rise_with_grade_and_tier() {
        assert_eq!((grains(1, 0), fee(1, 0)), (1, 40));
        assert_eq!((grains(7, 0), fee(7, 0)), (6, 1100));
        // tier 9: fee * (100 + 225) / 100, grains + 3
        assert_eq!(fee(7, 9), 3575);
        assert_eq!(grains(7, 9), 9);
        assert_eq!(fee(3, 1), 175); // 140 * 125 / 100
        assert_eq!(fee(1, 1), 50); // 40 * 125 / 100
        for next in 0..=MAX {
            assert!(fee(next, 9) >= fee(next, 0));
            assert!(grains(next, 9) >= grains(next, 0));
        }
    }

    #[test]
    fn stats_round_up_and_only_a_failed_seven_downgrades() {
        assert_eq!(scaled(6, 4), 7); // 6.24 -> 7
        assert_eq!(scaled(22, 7), 29); // 28.6 -> 29
        assert_eq!(scaled(114, 4), 133); // 132.24 -> 133
        assert_eq!(scaled(0, 7), 0);
        assert_eq!(scaled(79, 0), 79);
        assert_eq!(after_failure(6), 6);
        assert_eq!(after_failure(7), 5);
        assert_eq!(after_failure(0), 0);
    }
}
