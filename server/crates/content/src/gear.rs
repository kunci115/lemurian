//! Equipment: 11 slots, item families named after the old kingdoms (docs/design/attire-research.md).
//! Generated gear is built once at first use; quest rewards live in `story::ITEMS` and share the same fields.

use crate::story::ItemDef;
use crate::Race;
use std::sync::OnceLock;

pub const SLOT_HEAD: u8 = 0;
pub const SLOT_UPPER: u8 = 1;
pub const SLOT_LOWER: u8 = 2;
pub const SLOT_GLOVES: u8 = 3;
pub const SLOT_BOOTS: u8 = 4;
pub const SLOT_WEAPON: u8 = 5;
pub const SLOT_SHIELD: u8 = 6;
/// Item slot kinds that map to two equipment slots each (7 and 8, 9 and 10).
pub const SLOT_RING: u8 = 7;
pub const SLOT_AMULET: u8 = 9;
pub const SLOT_NONE: u8 = 255;

pub const EQUIP_SLOTS: usize = 11;
pub const SLOT_NAMES: [&str; EQUIP_SLOTS] = [
    "Head", "Upper", "Lower", "Gloves", "Boots", "Weapon", "Shield", "Ring", "Ring", "Amulet",
    "Amulet",
];

/// Class bit masks: bit (class id - 1).
pub const MASK_ATLANTEAN: u8 = 0b000_111;
pub const MASK_GARUDHAR: u8 = 0b111_000;
pub const MASK_ALL: u8 = 0b111_111;
/// Only warrior-archetype classes carry a shield: Aegis Warden (3) and Emberblade (4).
pub const MASK_SHIELD: u8 = 0b001_100;

pub fn race_mask(race: Race) -> u8 {
    match race {
        Race::Atlantean => MASK_ATLANTEAN,
        Race::Garudhar => MASK_GARUDHAR,
    }
}

pub fn class_bit(class: u16) -> u8 {
    1u8 << ((class.max(1) - 1).min(7) as u32)
}

/// Which equipment slot an item of `kind` goes into, given the player's current equipment (rings and amulets take a free one).
pub fn target_slot(kind: u8, equipment: &[u32; EQUIP_SLOTS]) -> Option<usize> {
    match kind {
        SLOT_HEAD..=SLOT_SHIELD => Some(kind as usize),
        SLOT_RING | SLOT_AMULET => {
            let a = kind as usize;
            Some(if equipment[a] == 0 {
                a
            } else if equipment[a + 1] == 0 {
                a + 1
            } else {
                a
            })
        }
        _ => None,
    }
}

/// Weapon types. Only a knife is one-handed (and so the only one that allows a shield).
pub const WT_KNIFE: u8 = 0;
pub const WT_SWORD: u8 = 1;
pub const WT_BOW: u8 = 2;
pub const WT_GUN: u8 = 3;
pub const WT_MACE: u8 = 4;
pub const WT_STAFF: u8 = 5;
pub const WT_SPEAR: u8 = 6;
pub const WT_SPECIAL: u8 = 7;
pub const WT_COUNT: usize = 8;
pub const WT_NONE: u8 = 255;
pub const WT_NAMES: [&str; WT_COUNT] = ["Knife", "Sword", "Bow", "Gun", "Mace", "Staff", "Spear", "Special"];
/// Names per people: [Atlantean, Garudhar] x weapon type.
const WEAPON_TYPE_NAMES: [[&str; WT_COUNT]; 2] = [
    [
        "Keris",
        "Pedang",
        "Busur",
        "Cetbang Rail",
        "Gada",
        "Vein Staff",
        "Tombak Lattice",
        "Cakra Lattice",
    ],
    [
        "Badik",
        "Mandau",
        "Busur",
        "Lela",
        "Gada",
        "Ember Staff",
        "Tombak Api",
        "Kipas Api",
    ],
];
/// Base damage by weapon type (before the band multiplier): knives are quick and light, maces and specials hit hardest.
const WEAPON_DMG: [u32; WT_COUNT] = [4, 6, 6, 6, 7, 4, 6, 7];

/// Basic attack by weapon type: (range in metres, cooldown in ticks at 20 Hz, damage percent of weapon damage).
/// Knives are quick and short, maces slow and heavy, bows and guns reach far, staffs are light (their strength is in skills).
const BASIC_ATTACK: [(f32, u64, u32); WT_COUNT] = [
    (3.0, 10, 55),   // knife
    (3.5, 16, 95),   // sword
    (14.0, 24, 110), // bow
    (12.0, 16, 90),  // gun
    (3.2, 30, 150),  // mace
    (10.0, 20, 70),  // staff
    (5.0, 14, 100),  // spear: long reach, quick thrusts
    (6.0, 14, 85),   // special
];

/// Basic attack numbers for the weapon in hand; bare-handed (or a non-weapon) keeps the old 8 m, 1 s, 80 %.
pub fn basic_attack(wtype: u8) -> (f32, u64, u32) {
    BASIC_ATTACK
        .get(wtype as usize)
        .copied()
        .unwrap_or((8.0, 20, 80))
}

/// The weapon type a job starts with (the job fights best with it): Rail Gunner gun, Forgewright mace, Aegis Warden knife (with shield),
/// Emberblade sword, Windrider bow, Pyre-caller staff.
pub fn starter_weapon_type(class: u16) -> u8 {
    match class {
        1 => WT_GUN,
        2 => WT_MACE,
        3 => WT_KNIFE,
        4 => WT_SWORD,
        5 => WT_BOW,
        _ => WT_STAFF,
    }
}

pub fn two_handed(wtype: u8) -> bool {
    // The knife and the sword are carried in one hand; everything else (bow, gun, mace, staff, spear,
    // special) takes both hands. The client's `WeaponProfile` mirrors this split.
    wtype != WT_KNIFE && wtype != WT_SWORD && wtype != WT_NONE
}

/// Weapon types (look-byte low three bits, 0..7).
/// Weapon mastery: points come from kills made with a weapon of that type; the level is floor(sqrt(points / 10)).
pub fn mastery_level(points: u32) -> u32 {
    ((points / 10) as f32).sqrt().floor() as u32
}

/// Mastery level needed for a weapon of item level `item_level`: sets change every five levels,
/// the first set (levels 1-5) is open to everybody.
pub fn mastery_required(item_level: u32) -> u32 {
    if item_level <= 5 {
        0
    } else if item_level <= 10 {
        3
    } else {
        7
    }
}

/// Item id of the weapon of `wtype` in a family (indices 8.. of the family block).
pub fn weapon_id(family: u8, wtype: u8) -> u32 {
    item_id(family, 8 + wtype as usize)
}

pub struct Family {
    pub id: u8,
    pub name: &'static str,
    pub race: Race,
    /// Level band: a new set every five levels, 0 = Lv 1-5 ... 9 = Lv 46-50.
    pub tier: u8,
    pub level: u32,
    /// head, upper, lower, gloves, boots, shield, ring, amulet, weapon
    pub names: [&'static str; 9],
    pub flavor: &'static str,
}

/// Ten sets per people, one every five levels up to the cap (owner rule: Lv 46-50 is carbon with lit seams).
/// Garudhar families are even ids, Atlantean odd, so `id / 2` is the tier and `id & 1` the people.
pub const FAMILIES: [Family; 20] = [
    Family {
        id: 0, name: "Kutai", race: Race::Garudhar, tier: 0, level: 1,
        names: ["Kutai Rattan Helm", "Kutai Bark-Cloth Jerkin", "Kutai Bark Skirt", "Kutai Rattan Bracers", "Kutai Bark Sandals", "Kutai Talawang Shield", "Kutai Hornbill Ring", "Kutai Bead Amulet", "Kutai War-Arms"],
        flavor: "Rattan, bark cloth and hornbill feathers, as the river peoples of the Mahakam wear them.",
    },
    Family {
        id: 1, name: "Tarumanagara", race: Race::Atlantean, tier: 0, level: 1,
        names: ["Tarumanagara Iket Cap", "Tarumanagara Linen Vest", "Tarumanagara Lancingan Trousers", "Tarumanagara Cord Wraps", "Tarumanagara River Sandals", "Tarumanagara Round Buckler", "Padatala Footprint Ring", "Ciaruteun Amulet", "Tarumanagara War-Arms"],
        flavor: "Undyed linen and indigo with bronze trim: the plain dress of a river kingdom's levy.",
    },
    Family {
        id: 2, name: "Singasari", race: Race::Garudhar, tier: 1, level: 6,
        names: ["Singasari Scale Helm", "Singasari Siping-siping Jerkin", "Singasari Warrior Kain", "Singasari Shell-Stud Gauntlets", "Singasari Hide Boots", "Singasari Buckler", "Singasari Lotus Ring", "Dwarapala Amulet", "Singasari War-Arms"],
        flavor: "A short scale jacket studded with shell discs, as the warriors on the east Javanese temple reliefs wear it.",
    },
    Family {
        id: 3, name: "Sriwijaya", race: Race::Atlantean, tier: 1, level: 6,
        names: ["Sriwijaya Gilded Helm", "Sriwijaya Brass Scale Jerkin", "Sriwijaya Songket Kilt", "Sriwijaya Gold-Thread Bracers", "Sriwijaya Sailor Boots", "Sriwijaya Brass Shield", "Sriwijaya Naga Ring", "Sriwijaya Gong Amulet", "Sriwijaya War-Arms"],
        flavor: "Brass scale and gold thread from the sea kingdom that taxed every strait.",
    },
    Family {
        id: 4, name: "Gowa", race: Race::Garudhar, tier: 2, level: 11,
        names: ["Gowa Mail Coif", "Gowa Baju Rantai", "Gowa Silk Sarong", "Gowa Chain Gauntlets", "Gowa Iron Boots", "Gowa Iron Targe", "Gowa Sulapa Ring", "Gowa Phinisi Amulet", "Gowa War-Arms"],
        flavor: "Copper-lead chain mail and crimson silk, the dress of the Makassar sea-lords.",
    },
    Family {
        id: 5, name: "Majapahit", race: Race::Atlantean, tier: 2, level: 11,
        names: ["Majapahit Gilded Crown-Helm", "Majapahit Golden Kawaca", "Majapahit Gula-Kelapa Kilt", "Majapahit Golden Bracers", "Majapahit Gilt Greaves", "Majapahit Surya Shield", "Surya Majapahit Ring", "Majapahit Padaka Medallion", "Majapahit War-Arms"],
        flavor: "Gold-plated plates and a red-and-white sash: the dress of the empire at its height.",
    },
    Family {
        id: 6, name: "Kahuripan", race: Race::Garudhar, tier: 3, level: 16,
        names: ["Kahuripan Winged Coif", "Kahuripan Lamellar Vest", "Kahuripan Warrior Kain", "Kahuripan Iron Bracers", "Kahuripan Forge Boots", "Kahuripan Ember Buckler", "Kahuripan Watu Ring", "Kahuripan Agni Amulet", "Kahuripan War-Arms"],
        flavor: "Iron lamellar over fire-hardened leather, forged in the volcanic smithies of the eastern highlands.",
    },
    Family {
        id: 7, name: "Dharmasraya", race: Race::Atlantean, tier: 3, level: 16,
        names: ["Dharmasraya Gilded Coif", "Dharmasraya Bronze Cuirass", "Dharmasraya Silk Kain", "Dharmasraya Lattice Bracers", "Dharmasraya River Boots", "Dharmasraya Naga Buckler", "Dharmasraya Lotus Ring", "Dharmasraya Melayu Amulet", "Dharmasraya War-Arms"],
        flavor: "Gilt bronze and river silk from the Melayu heartland, where trade built the first crystal forges.",
    },
    Family {
        id: 8, name: "Kediri", race: Race::Garudhar, tier: 4, level: 21,
        names: ["Kediri Feathered Helm", "Kediri Tempered Cuirass", "Kediri Sash of Ashes", "Kediri Hammered Gauntlets", "Kediri Ember Greaves", "Kediri Crested Targe", "Kediri Volcanic Ring", "Kediri Dwarapala Amulet", "Kediri War-Arms"],
        flavor: "Blackened steel and feather crests, the gear of Kediri's duel-oath warriors.",
    },
    Family {
        id: 9, name: "Sunda", race: Race::Atlantean, tier: 4, level: 21,
        names: ["Sunda Kabuyutan Helm", "Sunda Rattan-Steel Cuirass", "Sunda Batik Kain", "Sunda Bronze Gauntlets", "Sunda Highland Boots", "Sunda Kujang Targe", "Sunda Sri Ring", "Sunda Kabuyutan Amulet", "Sunda War-Arms"],
        flavor: "Rattan-reinforced steel under a batik wrap, the war gear of the Sunda highlands.",
    },
    Family {
        id: 10, name: "Pagaruyung", race: Race::Garudhar, tier: 5, level: 26,
        names: ["Pagaruyung Horned Helm", "Pagaruyung Scale Cuirass", "Pagaruyung Gold-Sash Kain", "Pagaruyung Bronze Gauntlets", "Pagaruyung Highland Boots", "Pagaruyung Tower Targe", "Pagaruyung Gadang Ring", "Pagaruyung Tanduk Amulet", "Pagaruyung War-Arms"],
        flavor: "Bronze scales and horned helms from the Minangkabau highlands, where the forge is a family inheritance.",
    },
    Family {
        id: 11, name: "Demak", race: Race::Atlantean, tier: 5, level: 26,
        names: ["Demak Sailor's Helm", "Demak Riveted Cuirass", "Demak Indigo Kain", "Demak Brass Gauntlets", "Demak Deck Boots", "Demak Lela Shield", "Demak Cakra Ring", "Demak Bedug Amulet", "Demak War-Arms"],
        flavor: "Riveted plate and indigo sailcloth from the north-coast shipyards.",
    },
    Family {
        id: 12, name: "Ternate", race: Race::Garudhar, tier: 6, level: 31,
        names: ["Ternate Spice-Lord Helm", "Ternate Volcanic Breastplate", "Ternate Clove-Silk Kain", "Ternate Basalt Gauntlets", "Ternate Ember Sabatons", "Ternate Coral-Ember Shield", "Ternate Volcano Ring", "Ternate Kora-Kora Amulet", "Ternate War-Arms"],
        flavor: "Basalt plate and clove-red silk from the spice islands, worn by lords who sailed into the smoke.",
    },
    Family {
        id: 13, name: "Banten", race: Race::Atlantean, tier: 6, level: 31,
        names: ["Banten Pepper-Lord Helm", "Banten Brass Breastplate", "Banten Songket Kain", "Banten Bronze Gauntlets", "Banten Harbour Greaves", "Banten Cannon Targe", "Banten Strait Ring", "Banten Meriam Amulet", "Banten War-Arms"],
        flavor: "Brass plate paid for in pepper, worn by the harbour lords of the western strait.",
    },
    Family {
        id: 14, name: "Bone", race: Race::Garudhar, tier: 7, level: 36,
        names: ["Bone War Coif", "Bone Horn Lamellar", "Bone Silk Sarong", "Bone Iron Gauntlets", "Bone War Boots", "Bone Shark-Targe", "Bone Arung Ring", "Bone Lopi Amulet", "Bone War-Arms"],
        flavor: "Layered horn lamellar and shark-hide bindings, the war dress of the Bone clan.",
    },
    Family {
        id: 15, name: "Aceh", race: Race::Atlantean, tier: 7, level: 36,
        names: ["Aceh Rencong Helm", "Aceh Gilt Cuirass", "Aceh Silk Kain", "Aceh Damascened Gauntlets", "Aceh Sea Boots", "Aceh Rencong Targe", "Aceh Serambi Ring", "Aceh Seulawah Amulet", "Aceh War-Arms"],
        flavor: "Gilt plate and damascened steel from the northern sea gate.",
    },
    Family {
        id: 16, name: "Buleleng", race: Race::Garudhar, tier: 8, level: 41,
        names: ["Buleleng Poleng Helm", "Buleleng Checked Cuirass", "Buleleng Kamben Kain", "Buleleng Black-Steel Gauntlets", "Buleleng Temple Boots", "Buleleng Barong Targe", "Buleleng Padma Ring", "Buleleng Taksu Amulet", "Buleleng War-Arms"],
        flavor: "Black-and-white poleng steel over a red kamben, blessed in the island temples before war.",
    },
    Family {
        id: 17, name: "Malaka", race: Race::Atlantean, tier: 8, level: 41,
        names: ["Malaka Admiral's Helm", "Malaka Gilt Breastplate", "Malaka Songket Kain", "Malaka Lattice Gauntlets", "Malaka Straits Greaves", "Malaka Admiral's Shield", "Malaka Naga Ring", "Malaka Straits Amulet", "Malaka War-Arms"],
        flavor: "Gilt plate and songket from the strait that taxed the world.",
    },
    Family {
        id: 18, name: "Auric Ember", race: Race::Garudhar, tier: 9, level: 46,
        names: ["Auric Ember Crown", "Auric Ember Carapace", "Auric Ember Kain", "Auric Ember Talons", "Auric Ember Striders", "Auric Ember Aegis", "Auric Ember Core-Ring", "Auric Ember Vein-Amulet", "Auric Ember War-Arms"],
        flavor: "Vein-crystal grown through black carbon: the highland forge's answer to the deep machines, its seams awake in the dark.",
    },
    Family {
        id: 19, name: "Auric Tide", race: Race::Atlantean, tier: 9, level: 46,
        names: ["Auric Tide Crown", "Auric Tide Carapace", "Auric Tide Kain", "Auric Tide Talons", "Auric Tide Striders", "Auric Tide Aegis", "Auric Tide Core-Ring", "Auric Tide Vein-Amulet", "Auric Tide War-Arms"],
        flavor: "Vein-crystal shell grown over deep-sea alloy: the Atlantean answer to the drowned machines, cold seams lit by the tide.",
    },
];

/// Tier of a family id (both peoples interleave: even Garudhar, odd Atlantean), 0..9.
pub fn family_tier(family: u8) -> u32 {
    (family as u32) / 2
}

/// What wearing `pieces` of one kingdom set pays (docs/design/equipment.md: 2, 3 and 5 pieces).
/// Returns (max HP %, damage %, defence %); the percentages apply to the pieces' own totals.
pub fn set_bonus(pieces: usize) -> (u8, u8, u8) {
    match pieces {
        0 | 1 => (0, 0, 0),
        2 => (5, 0, 0),
        3 | 4 => (5, 5, 0),
        _ => (8, 8, 8),
    }
}

/// The family of a people at a tier, if that set exists.
pub fn family_at(race: Race, tier: u32) -> Option<&'static Family> {
    FAMILIES.iter().find(|f| f.race == race && f.tier as u32 == tier)
}

/// Order of `Family::names`, mapped to item slot kinds.
const KINDS: [u8; 9] = [
    SLOT_HEAD,
    SLOT_UPPER,
    SLOT_LOWER,
    SLOT_GLOVES,
    SLOT_BOOTS,
    SLOT_SHIELD,
    SLOT_RING,
    SLOT_AMULET,
    SLOT_WEAPON,
];
/// Base (hp, damage, defense) per kind at tier 0.
const BASE: [(u32, u32, u32); 9] = [
    (10, 0, 3),
    (22, 0, 6),
    (14, 0, 4),
    (4, 1, 2),
    (8, 0, 2),
    (12, 0, 8),
    (4, 1, 0),
    (10, 1, 1),
    (0, 5, 0),
];
/// Stat multiplier per tier: a steady step every five levels (tier 9 is the cap, Lv 46-50).
const TIER_MULT: [f32; 10] = [1.0, 2.2, 3.6, 5.2, 7.0, 9.0, 11.2, 13.6, 16.2, 19.0];
/// Asking price of each kind at tier 0 (armor head..boots, weapon is by type, shield, ring, amulet), in kepeng.
const BASE_PRICE: [u32; 9] = [40, 70, 50, 30, 30, 60, 35, 45, 80];
const PRICE_MULT: [u32; 10] = [1, 4, 12, 24, 40, 60, 86, 118, 156, 200];

pub fn item_id(family: u8, kind_index: usize) -> u32 {
    10_000 + family as u32 * 100 + kind_index as u32
}

fn leak(s: String) -> &'static str {
    Box::leak(s.into_boxed_str())
}

/// All generated gear items.
pub fn all() -> &'static [ItemDef] {
    static ALL: OnceLock<Vec<ItemDef>> = OnceLock::new();
    ALL.get_or_init(|| {
        let mut out = Vec::new();
        for f in &FAMILIES {
            let mult = TIER_MULT[f.tier as usize];
            for (k, &kind) in KINDS.iter().enumerate() {
                if kind == SLOT_WEAPON {
                    continue;
                }
                let (hp, dmg, def) = BASE[k];
                let classes = race_mask(f.race);
                out.push(ItemDef {
                    id: item_id(f.id, k),
                    name: f.names[k],
                    desc: leak(format!("{} Level {}.", f.flavor, f.level)),
                    bonus_max_hp: (hp as f32 * mult).round() as u32,
                    bonus_damage: (dmg as f32 * mult).round() as u32,
                    defense: (def as f32 * mult).round() as u32,
                    quest_item: false,
                    slot: kind,
                    level: f.level,
                    classes,
                    family: f.id,
                    wtype: WT_NONE,
                    use_hp: 0,
                    use_fp: 0,
                    use_energy: 0,
                    price: BASE_PRICE[k] * PRICE_MULT[f.tier as usize],
                    sell: 0,
                });
            }
            let people = if f.race == Race::Atlantean { 0 } else { 1 };
            for wt in 0..WT_COUNT as u8 {
                let tname = WEAPON_TYPE_NAMES[people][wt as usize];
                out.push(ItemDef {
                    id: weapon_id(f.id, wt),
                    name: leak(format!("{} {}", f.name, tname)),
                    desc: leak(format!(
                        "A {} of the {} set. Level {}; needs weapon mastery {}.",
                        WT_NAMES[wt as usize].to_lowercase(),
                        f.name,
                        f.level,
                        mastery_required(f.level)
                    )),
                    bonus_max_hp: if wt == WT_STAFF {
                        (6.0 * mult).round() as u32
                    } else {
                        0
                    },
                    bonus_damage: (WEAPON_DMG[wt as usize] as f32 * mult).round() as u32,
                    defense: 0,
                    quest_item: false,
                    slot: SLOT_WEAPON,
                    level: f.level,
                    classes: race_mask(f.race),
                    family: f.id,
                    wtype: wt,
                    use_hp: 0,
                    use_fp: 0,
                    use_energy: 0,
                    price: BASE_PRICE[8] * PRICE_MULT[f.tier as usize],
                    sell: 0,
                });
            }
        }
        out
    })
}

/// A piece of gear dropped by a mob of `mob_level` for a player of `race`. `roll` is any random number.
pub fn drop_for(race: Race, mob_level: u32, roll: u32) -> Option<u32> {
    // A new set every five levels: 1-5, 6-10, ... 46-50.
    let tier = ((mob_level.max(1) - 1) / 5).min(9);
    let fam = family_at(race, tier)?;
    let k = (roll % 9) as usize;
    if KINDS[k] == SLOT_WEAPON {
        return Some(weapon_id(fam.id, ((roll / 9) % WT_COUNT as u32) as u8));
    }
    Some(item_id(fam.id, k))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn set_bonus_steps_at_two_three_and_five_pieces() {
        assert_eq!(set_bonus(0), (0, 0, 0));
        assert_eq!(set_bonus(1), (0, 0, 0));
        assert_eq!(set_bonus(2), (5, 0, 0));
        assert_eq!(set_bonus(3), (5, 5, 0));
        assert_eq!(set_bonus(4), (5, 5, 0));
        assert_eq!(set_bonus(5), (8, 8, 8));
        assert_eq!(set_bonus(7), (8, 8, 8), "a full kit is still the five-piece step");
    }

    #[test]
    fn ids_unique_and_every_family_fills_every_kind() {
        let items = all();
        assert_eq!(items.len(), FAMILIES.len() * (8 + WT_COUNT));
        for (i, a) in items.iter().enumerate() {
            assert!(
                items.iter().skip(i + 1).all(|b| b.id != a.id),
                "dup id {}",
                a.id
            );
        }
    }

    #[test]
    fn shields_exist_for_both_peoples_and_stats_scale_by_tier() {
        for it in all().iter().filter(|i| i.slot == SLOT_SHIELD) {
            assert!(it.classes != 0, "{}", it.name);
        }
        let low = all().iter().find(|i| i.id == item_id(1, 1)).unwrap();
        let high = all().iter().find(|i| i.id == item_id(19, 1)).unwrap();
        assert!(high.bonus_max_hp > low.bonus_max_hp * 10 && high.defense > low.defense * 10);
        assert!(high.level > low.level);
    }

    #[test]
    fn ten_sets_per_people_one_every_five_levels() {
        for race in [Race::Atlantean, Race::Garudhar] {
            for tier in 0..10u32 {
                let f = family_at(race, tier).unwrap_or_else(|| panic!("{race:?} tier {tier}"));
                assert_eq!(f.tier as u32, tier);
                assert_eq!(f.level, tier * 5 + 1);
                assert_eq!(f.id as u32 / 2, tier, "family ids interleave by people");
                assert_eq!((f.id as u32 % 2 == 1), race == Race::Atlantean);
            }
        }
        // stats and prices never go backwards along the ladder
        for k in [1usize, 5] {
            for race in [Race::Atlantean, Race::Garudhar] {
                let mut prev = (0u32, 0u32);
                for tier in 0..10u32 {
                    let id = item_id(family_at(race, tier).unwrap().id, k);
                    let d = all().iter().find(|i| i.id == id).unwrap();
                    assert!(d.bonus_max_hp + d.defense >= prev.0 + prev.1, "{race:?} tier {tier}");
                    prev = (d.bonus_max_hp, d.defense);
                }
            }
        }
    }

    #[test]
    fn rings_and_amulets_fill_the_free_slot_first() {
        let mut eq = [0u32; EQUIP_SLOTS];
        assert_eq!(target_slot(SLOT_RING, &eq), Some(7));
        eq[7] = 1;
        assert_eq!(target_slot(SLOT_RING, &eq), Some(8));
        eq[8] = 2;
        assert_eq!(
            target_slot(SLOT_RING, &eq),
            Some(7),
            "both full: replace the first"
        );
        assert_eq!(target_slot(SLOT_AMULET, &eq), Some(9));
        assert_eq!(target_slot(SLOT_NONE, &eq), None);
    }

    #[test]
    fn drops_match_race_and_level_band() {
        let fam = |id: u32| all().iter().find(|i| i.id == id).unwrap().family;
        for k in 0..9u32 {
            assert_eq!(fam(drop_for(Race::Atlantean, 2, k).unwrap()), 1);
            assert_eq!(fam(drop_for(Race::Atlantean, 5, k).unwrap()), 1, "level 5 still wears the first set");
            assert_eq!(fam(drop_for(Race::Atlantean, 6, k).unwrap()), 3);
            assert_eq!(fam(drop_for(Race::Garudhar, 10, k).unwrap()), 2);
            assert_eq!(fam(drop_for(Race::Garudhar, 12, k).unwrap()), 4);
            assert_eq!(fam(drop_for(Race::Atlantean, 46, k).unwrap()), 19);
            assert_eq!(fam(drop_for(Race::Atlantean, 50, k).unwrap()), 19);
            assert_eq!(fam(drop_for(Race::Garudhar, 50, k).unwrap()), 18);
        }
    }

    #[test]
    fn mastery_math_and_weapon_table() {
        assert_eq!(mastery_level(0), 0);
        assert_eq!(mastery_level(40), 2);
        assert_eq!(mastery_level(90), 3);
        assert_eq!(mastery_level(490), 7);
        assert_eq!(
            (
                mastery_required(5),
                mastery_required(6),
                mastery_required(10),
                mastery_required(11)
            ),
            (0, 3, 3, 7)
        );
        for f in &FAMILIES {
            for wt in 0..WT_COUNT as u8 {
                let it = all().iter().find(|i| i.id == weapon_id(f.id, wt)).unwrap();
                assert_eq!((it.wtype, it.slot, it.family), (wt, SLOT_WEAPON, f.id));
            }
        }
        assert!(
            !two_handed(WT_KNIFE)
                && !two_handed(WT_SWORD)
                && two_handed(WT_SPECIAL)
                && !two_handed(WT_NONE)
        );
    }

    #[test]
    fn basic_attack_table_orders_reach_and_speed() {
        let (kr, kc, _) = basic_attack(WT_KNIFE);
        let (br, bc, _) = basic_attack(WT_BOW);
        let (_, mc, md) = basic_attack(WT_MACE);
        assert!(kr < br && kc < bc && mc > bc && md > basic_attack(WT_SWORD).2);
        assert_eq!(basic_attack(WT_NONE), (8.0, 20, 80));
    }

    #[test]
    fn spear_reaches_past_sword_and_special_moves_to_index_seven() {
        assert!(basic_attack(WT_SPEAR).0 > basic_attack(WT_SWORD).0 && basic_attack(WT_SPEAR).0 < basic_attack(WT_BOW).0);
        assert_eq!((WT_SPEAR, WT_SPECIAL, WT_COUNT), (6, 7, 8));
        assert!(two_handed(WT_SPEAR));
        let it = all().iter().find(|i| i.id == weapon_id(1, WT_SPEAR)).unwrap();
        assert_eq!(it.name, "Tarumanagara Tombak Lattice");
    }

    #[test]
    fn class_bits_cover_all_six_classes() {
        let mut m = 0u8;
        for c in 1..=6u16 {
            m |= class_bit(c);
        }
        assert_eq!(m, MASK_ALL);
        assert!(
            race_mask(Race::Atlantean) & class_bit(3) != 0
                && race_mask(Race::Garudhar) & class_bit(3) == 0
        );
    }
}
