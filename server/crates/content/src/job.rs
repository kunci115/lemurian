//! Level Up Job (docs/design/economy-progression.md section 5): job 2 at level 30, job 3 at level 40.
//! The weapon type a character trained most becomes its combat style and decides the branch. Three trials per step:
//! the Trial of the Hand (weapon mastery of the style), the Trial of the Craft (ranked skills) and the Trial of the Road (kills of fitting monsters).

use crate::gear::*;

/// Weapon types a basic job may train, and so the branches it can advance into (design table).
pub fn branches(class: u16) -> &'static [u8] {
    match class {
        1 => &[WT_GUN, WT_KNIFE],
        2 => &[WT_MACE, WT_GUN, WT_KNIFE],
        3 => &[WT_KNIFE, WT_SWORD, WT_MACE, WT_SPEAR],
        4 => &[WT_SWORD, WT_KNIFE, WT_SPEAR, WT_SPECIAL],
        5 => &[WT_BOW, WT_KNIFE, WT_SPEAR],
        _ => &[WT_STAFF, WT_KNIFE],
    }
}

pub struct Step {
    pub tier: u8,
    pub level: u32,
    pub mastery: u32,
    pub skills_at_rank: usize,
    pub rank: u8,
    pub kills: u32,
}

/// Requirements to reach `tier` (2 or 3). `skills_at_rank` is capped by how many skills the job has so far.
pub fn step(tier: u8) -> Option<Step> {
    match tier {
        2 => Some(Step { tier: 2, level: 30, mastery: 6, skills_at_rank: 4, rank: 5, kills: 60 }),
        3 => Some(Step { tier: 3, level: 40, mastery: 12, skills_at_rank: 5, rank: 6, kills: 120 }),
        _ => None,
    }
}

pub fn job_name(class: u16) -> &'static str {
    match class {
        1 => "Lattice Gunner",
        2 => "Forgewright",
        3 => "Aegis Warden",
        4 => "Emberblade",
        5 => "Windrider",
        _ => "Pyre-caller",
    }
}

pub fn style_label(wt: u8) -> &'static str {
    match wt {
        WT_KNIFE => "Knife",
        WT_SWORD => "Sword",
        WT_BOW => "Bow",
        WT_GUN => "Gun",
        WT_MACE => "Mace",
        WT_STAFF => "Staff",
        WT_SPEAR => "Spear",
        _ => "Special",
    }
}

pub fn title(class: u16, tier: u8, branch: u8) -> String {
    // Tier 1 is the shared base job every people starts with; the specialist name is earned at level 30.
    if tier <= 1 {
        return crate::job_name(crate::base_job(class)).to_string();
    }
    let numeral = if tier == 2 { " II" } else { " III" };
    if branch != WT_NONE {
        format!("{}{} - {}", job_name(class), numeral, style_label(branch))
    } else {
        format!("{}{}", job_name(class), numeral)
    }
}

/// The branch a character is offered: the allowed weapon type with the most mastery points (the first listed wins ties).
pub fn best_branch(class: u16, mastery: &[u32; WT_COUNT]) -> u8 {
    let mut best = branches(class)[0];
    for &wt in branches(class) {
        if mastery[wt as usize] > mastery[best as usize] {
            best = wt;
        }
    }
    best
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_job_has_branches_and_the_best_trained_style_wins() {
        for c in 1..=6u16 {
            assert!(branches(c).len() >= 2 && branches(c).iter().all(|&w| (w as usize) < WT_COUNT), "class {c}");
        }
        let mut m = [0u32; WT_COUNT];
        assert_eq!(best_branch(3, &m), WT_KNIFE, "no training: the first style");
        m[WT_SPEAR as usize] = 500;
        m[WT_SWORD as usize] = 100;
        assert_eq!(best_branch(3, &m), WT_SPEAR);
        m[WT_BOW as usize] = 9_999;
        assert_eq!(best_branch(3, &m), WT_SPEAR, "a weapon the job cannot use never counts");
        assert_eq!(title(5, 2, WT_BOW), "Windrider II - Bow");
        assert_eq!(title(1, 1, WT_NONE), "Bolt", "tier 1 is the shared base job");
        assert_eq!(title(3, 1, WT_NONE), "Blade");
        assert_eq!(title(6, 1, WT_NONE), "Weave");
        assert!(step(1).is_none() && step(2).unwrap().level == 30 && step(3).unwrap().level == 40);
    }
}
