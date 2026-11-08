//! Item codes and look/effect tables:
//! the look of a piece is data keyed by a typed item code, level thresholds and upgrade grade, never baked into the mesh.

use crate::gear;

/// Type byte of an item code (high byte of `item_code`). Armor slots keep their slot number so a code tells the slot.
pub const TYPE_ARMOR: u8 = 0xA0; // + slot (head 0 .. boots 4, shield 6, ring 7, amulet 9)
pub const TYPE_WEAPON: u8 = 0x40; // + weapon type
pub const TYPE_CONSUMABLE: u8 = 0x70;
pub const TYPE_BAG: u8 = 0x78;
pub const TYPE_JUNK: u8 = 0x80;
pub const TYPE_QUEST: u8 = 0x90;

/// Typed code: `type << 24 | id` (id up to 24 bits). Stable keys for effect, icon, store and loot tables.
pub fn item_code(kind: u8, id: u32) -> u32 {
    ((kind as u32) << 24) | (id & 0x00ff_ffff)
}

pub fn code_type(code: u32) -> u8 {
    (code >> 24) as u8
}

pub fn code_id(code: u32) -> u32 {
    code & 0x00ff_ffff
}

/// Code for an armor piece in `slot` or a weapon of `wtype` (use `item_code` directly for the other kinds).
pub fn gear_code(slot: u8, wtype: u8, id: u32) -> u32 {
    if slot == gear::SLOT_WEAPON { item_code(TYPE_WEAPON + wtype, id) } else { item_code(TYPE_ARMOR + slot, id) }
}

/// A new set every five levels: 0 = Lv 1-5 ... 9 = Lv 46-50.
pub fn set_tier(level: u32) -> u32 {
    (level.max(1) - 1) / 5
}

/// What the garment is made of at a level: cloth and bark at the start, alloy plate with conduits from Lv 6, carbon fibre with lit seams at Lv 46+.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Material {
    Cloth,
    Alloy,
    Carbon,
}

pub fn material_for(level: u32) -> Material {
    match set_tier(level) {
        0 => Material::Cloth,
        1..=8 => Material::Alloy,
        _ => Material::Carbon,
    }
}

/// Levels at which a weapon's glow changes, per weapon type (the five-level sets).
pub const GLOW_LEVELS: [[u32; 4]; gear::WT_COUNT] = [
    [6, 16, 31, 46], // knife
    [6, 16, 31, 46], // sword
    [6, 16, 31, 46], // bow
    [11, 21, 36, 46], // gun
    [11, 21, 36, 46], // mace
    [6, 16, 31, 46], // staff
    [11, 21, 36, 46], // spear
    [6, 16, 31, 46], // special
];

/// 0 = plain, 1-4 = glow stages for that weapon type at that level.
pub fn glow_stage(wtype: u8, level: u32) -> u8 {
    let Some(row) = GLOW_LEVELS.get(wtype as usize) else { return 0 };
    row.iter().filter(|&&l| level >= l).count() as u8
}

/// Upgrade grade of a piece (A-D sheen layers). 0-1 none, 2-3 D, 4-5 C, 6 B, 7 A.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Grade {
    None,
    D,
    C,
    B,
    A,
}

pub const UPGRADE_MAX: u8 = 7;

pub fn grade_for(upgrade: u8) -> Grade {
    match upgrade.min(UPGRADE_MAX) {
        0 | 1 => Grade::None,
        2 | 3 => Grade::D,
        4 | 5 => Grade::C,
        6 => Grade::B,
        _ => Grade::A,
    }
}

/// Parameters of one grade's sheen layer: an environment-mapped layer that scrolls and flickers.
#[derive(Clone, Copy, Debug)]
pub struct Sheen {
    pub env: bool,
    pub scroll: f32,
    pub flicker_period: f32,
    pub strength: f32,
}

pub fn sheen(grade: Grade) -> Option<Sheen> {
    match grade {
        Grade::None => None,
        Grade::D => Some(Sheen { env: false, scroll: 0.0, flicker_period: 3.0, strength: 0.25 }),
        Grade::C => Some(Sheen { env: true, scroll: 0.2, flicker_period: 3.0, strength: 0.4 }),
        Grade::B => Some(Sheen { env: true, scroll: 0.5, flicker_period: 2.5, strength: 0.6 }),
        Grade::A => Some(Sheen { env: true, scroll: 1.0, flicker_period: 2.0, strength: 0.85 }),
    }
}

/// One entry of the effect table: what the client attaches. Index 0 = none.
#[derive(Clone, Copy, Debug)]
pub struct EffectDef {
    pub index: u16,
    pub name: &'static str,
    pub kind: EffectKind,
}

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum EffectKind {
    SeamGlow,
    Aura,
    WeaponTrail,
    Sheen,
}

/// Effect index of a piece: set tier picks the seam/aura family, the upgrade grade adds the sheen. Index = tier * 8 + grade * 1 + 1 (0 = none).
pub fn effect_index(level: u32, upgrade: u8) -> u16 {
    let tier = set_tier(level) as u16;
    let grade = grade_for(upgrade) as u16;
    if tier == 0 && grade == 0 { 0 } else { 1 + tier * 5 + grade }
}

pub fn effect(index: u16) -> Option<EffectDef> {
    if index == 0 || index as u32 > 1 + 10 * 5 {
        return None;
    }
    let i = index - 1;
    let (tier, grade) = (i / 5, i % 5);
    let kind = if grade > 0 { EffectKind::Sheen } else if tier >= 9 { EffectKind::Aura } else { EffectKind::SeamGlow };
    Some(EffectDef { index, name: "set effect", kind })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn codes_round_trip_and_carry_the_kind() {
        let c = gear_code(gear::SLOT_WEAPON, gear::WT_MACE, 4242);
        assert_eq!((code_type(c), code_id(c)), (TYPE_WEAPON + gear::WT_MACE, 4242));
        let a = gear_code(gear::SLOT_UPPER, 0, 7);
        assert_eq!(code_type(a), TYPE_ARMOR + gear::SLOT_UPPER);
    }

    #[test]
    fn a_new_set_every_five_levels_ending_in_carbon() {
        assert_eq!((set_tier(1), set_tier(5), set_tier(6), set_tier(50)), (0, 0, 1, 9));
        assert_eq!(material_for(5), Material::Cloth);
        assert_eq!(material_for(6), Material::Alloy);
        assert_eq!(material_for(45), Material::Alloy);
        assert_eq!(material_for(46), Material::Carbon);
        assert_eq!(material_for(50), Material::Carbon);
    }

    #[test]
    fn weapon_glow_steps_up_with_level() {
        assert_eq!(glow_stage(gear::WT_SWORD, 1), 0);
        assert_eq!(glow_stage(gear::WT_SWORD, 6), 1);
        assert_eq!(glow_stage(gear::WT_SWORD, 31), 3);
        assert_eq!(glow_stage(gear::WT_SWORD, 50), 4);
        assert_eq!(glow_stage(gear::WT_MACE, 10), 0);
        assert_eq!(glow_stage(255, 50), 0);
    }

    #[test]
    fn grades_follow_upgrades_and_sheen_grows() {
        assert_eq!(grade_for(0), Grade::None);
        assert_eq!(grade_for(3), Grade::D);
        assert_eq!(grade_for(7), Grade::A);
        assert_eq!(grade_for(200), Grade::A);
        assert!(sheen(Grade::None).is_none());
        assert!(sheen(Grade::A).unwrap().strength > sheen(Grade::D).unwrap().strength);
    }

    #[test]
    fn effect_indices_stay_in_the_table() {
        assert_eq!(effect_index(1, 0), 0);
        assert!(effect(0).is_none());
        for level in [1, 5, 6, 25, 50] {
            for up in 0..=UPGRADE_MAX {
                let i = effect_index(level, up);
                if i != 0 {
                    assert!(effect(i).is_some(), "level {level} upgrade {up} -> {i}");
                }
            }
        }
        assert_eq!(effect(effect_index(50, 0)).unwrap().kind, EffectKind::Aura);
        assert_eq!(effect(effect_index(20, 7)).unwrap().kind, EffectKind::Sheen);
    }
}
