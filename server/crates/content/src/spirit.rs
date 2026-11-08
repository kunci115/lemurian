//! The Penjaga spirit slot: a guardian bound into a mustika, kept beside the eleven worn slots rather than in
//! one. Everything here is a rule table, so the gameserver never invents a number and the client only draws what
//! the server sends. See `docs/design/spirit-slot.md`.

use crate::{story, Race};

/// Bond ("ikatan") caps at 100 and never falls below 0.
pub const BOND_MAX: u8 = 100;
/// Strain ("gelisah") caps at 5; a spirit at 5 sleeps until it rests or is appeased.
pub const STRAIN_MAX: u8 = 5;
/// Bond gained per qualifying kill, and the per-account daily cap.
pub const KILL_BOND: u8 = 2;
pub const DAY_CAP: u16 = 20;
/// Bond restored by the weekly rite.
pub const WEEK_BOND: u8 = 15;
/// Grain spent to bind a fresh vessel, to wake a sleeping one, and for the weekly rite.
pub const BIND_GRAINS: u32 = 2;
pub const REBIND_GRAINS: u32 = 1;
pub const RITE_GRAINS: u32 = 1;
/// Bond lost on death and strain gained.
pub const DEATH_BOND_LOSS: u8 = 5;
/// Ticks out of combat before one strain clears (one minute at 20 Hz), and the out-of-combat window before a
/// spirit action is allowed (five seconds).
pub const REST_TICKS: u64 = 20 * 60;
pub const ACT_OUT_OF_COMBAT_TICKS: u64 = 20 * 5;

/// The rank shown at a given bond: dormant at 0, then Mendengar, Menetap and Bernama at 1, 50 and 100.
/// The rank names are the client's business; the server only sends the number.
pub fn rank(bond: u8) -> u8 {
    if bond == 0 {
        0
    } else if bond < 50 {
        1
    } else if bond < BOND_MAX {
        3
    } else {
        5
    }
}

/// The share of a blow Dwadasa intercedes for, by rank (percent).
pub fn absorb(rank: u8) -> u32 {
    match rank {
        0 => 0,
        1 => 25,
        3 => 35,
        _ => 45,
    }
}

/// Seconds before the ward can answer again, by rank.
pub fn ward_secs(rank: u8) -> u64 {
    match rank {
        0 => 0,
        1 => 60,
        3 => 45,
        _ => 30,
    }
}

/// Every how-many direct hits Bara brands the target, by rank.
pub fn every(rank: u8) -> u8 {
    if rank >= 3 {
        3
    } else {
        4
    }
}

/// Bara's brand burns this share of the blow per second for three seconds, by rank (percent).
pub fn brand_pct(rank: u8) -> u32 {
    if rank >= 5 {
        15
    } else {
        10
    }
}

/// The vessel a people can bind, if any. A character may never bind another people's mustika.
pub fn vessel_for(race: Race) -> Option<u32> {
    match race {
        Race::Atlantean => Some(story::ITEM_DWADASA_MUSTIKA),
        Race::Garudhar => Some(story::ITEM_BARA_MUSTIKA),
    }
}

/// The listening site where a vessel is bound, appeased and released.
pub fn site_for(vessel: u32) -> Option<u16> {
    match vessel {
        story::ITEM_DWADASA_MUSTIKA => Some(story::NODE_WEEPING_CORE),
        story::ITEM_BARA_MUSTIKA => Some(story::NODE_COLD_HEARTH),
        _ => None,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn bond_ranks_caps_and_effect_tables_match_the_design() {
        assert_eq!(rank(0), 0);
        assert_eq!(rank(1), 1);
        assert_eq!(rank(49), 1);
        assert_eq!(rank(50), 3);
        assert_eq!(rank(99), 3);
        assert_eq!(rank(100), 5);
        assert_eq!((absorb(0), absorb(1), absorb(3), absorb(5)), (0, 25, 35, 45));
        assert_eq!((ward_secs(1), ward_secs(3), ward_secs(5)), (60, 45, 30));
        assert_eq!((every(1), every(3), every(5)), (4, 3, 3));
        assert_eq!((brand_pct(1), brand_pct(3), brand_pct(5)), (10, 10, 15));
    }

    #[test]
    fn mustika_is_a_vessel_not_an_amulet() {
        for id in [story::ITEM_DWADASA_MUSTIKA, story::ITEM_BARA_MUSTIKA] {
            let def = story::item(id).expect("the mustika is in the item table");
            assert!(def.quest_item, "a vessel cannot be sold, attuned or dropped");
            assert_eq!(def.slot, crate::gear::SLOT_NONE, "the vessel is not a worn amulet");
            assert_eq!(def.bonus_max_hp + def.bonus_damage + def.defense, 0);
        }
    }

    #[test]
    fn vessel_for_people_and_site_for_vessel_are_total() {
        assert_eq!(vessel_for(Race::Atlantean), Some(story::ITEM_DWADASA_MUSTIKA));
        assert_eq!(vessel_for(Race::Garudhar), Some(story::ITEM_BARA_MUSTIKA));
        for race in [Race::Atlantean, Race::Garudhar] {
            let vessel = vessel_for(race).unwrap();
            assert!(site_for(vessel).is_some(), "every vessel has a listening site");
        }
        assert_eq!(site_for(12345), None);
    }
}
