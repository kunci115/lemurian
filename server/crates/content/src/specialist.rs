//! Specialist jobs (level 30 and 40). Designed in docs/design/specialist-jobs.md.
//! Not playable in the slice (levels 1-10): this table lets the client show what is coming
//! and keeps the server's class model ready for pets, mounts and deployables.

use crate::Race;

pub const SPECIALIST_LEVEL_1: u32 = 30;
pub const SPECIALIST_LEVEL_2: u32 = 40;

#[derive(Debug, Clone, Copy)]
pub struct SpecialistDef {
    pub race: Race,
    pub path: &'static str,
    pub lv30: &'static str,
    pub lv40: &'static str,
    pub kit: &'static str,
    pub blurb: &'static str,
}

pub const SPECIALISTS: &[SpecialistDef] = &[
    SpecialistDef {
        race: Race::Atlantean,
        path: "Dwarapala",
        lv30: "Dwarapala Pilot",
        lv40: "Dwarapala Colossus",
        kit: "Guardian-statue mech frames",
        blurb:
            "Pilot a mech built around a penjaga that chose to stay. Frontline and Beacon guard.",
    },
    SpecialistDef {
        race: Race::Garudhar,
        path: "Siege",
        lv30: "Pyre Sapper",
        lv40: "Mountain Breaker",
        kit: "Siege Kit: Lahar Ram, Geni Ballista, Obor Tower",
        blurb: "Carry a kit powered by a bound flame spirit. The fastest way to break a Beacon.",
    },
];

/// Specialist path available to a race at level 30/40, if designed yet.
pub fn for_race(race: Race) -> Option<&'static SpecialistDef> {
    SPECIALISTS.iter().find(|s| s.race == race)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn specialist_levels_follow_rf_rhythm() {
        assert_eq!((SPECIALIST_LEVEL_1, SPECIALIST_LEVEL_2), (30, 40));
        assert!(for_race(Race::Atlantean).is_some() && for_race(Race::Garudhar).is_some());
    }
}
