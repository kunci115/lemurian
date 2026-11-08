//! Story content for the vertical slice: NPCs, items, quests, dialogue.
//! Source of truth for plot: docs/story/chapter-01-the-drowning.md. Names follow
//! docs/lore/world-bible-v0.1.md and are inspired by the old kingdoms of the archipelago
//! (Kutai, Tarumanagara, Sriwijaya, Singasari, Majapahit) as respectful, original adaptations.
//! Dialogue text is kept short: one dialogue packet must fit in a single UDP datagram.

use crate::{
    Race, MOB_ARCA_KARAT, MOB_ASH_STRIDER, MOB_CINDER_HARE, MOB_DWADASA, MOB_JURU_UKUR,
    MOB_LAGOON_SKITTER, MOB_MAGMA_BOAR, MOB_PEMBELOT, MOB_REBEL_CLANSMAN, MOB_REBEL_DUELIST,
    MOB_SLAG_COLOSSUS, MOB_SLAG_IMP, MOB_TODAK_BAKAU,
};

// ---------------------------------------------------------------- items

#[derive(Debug, Clone, Copy)]
pub struct ItemDef {
    pub id: u32,
    pub name: &'static str,
    pub desc: &'static str,
    /// Bonuses apply only while the item is equipped.
    pub bonus_max_hp: u32,
    pub bonus_damage: u32,
    pub defense: u32,
    pub quest_item: bool,
    /// Equipment slot kind (see `gear`), or `gear::SLOT_NONE` for quest items.
    pub slot: u8,
    pub level: u32,
    /// Class bit mask: bit (class id - 1).
    pub classes: u8,
    /// Item family (gear::FAMILIES id): drives the visual style and palette.
    pub family: u8,
    /// Weapon type (`gear::WT_*`) for weapons, `gear::WT_NONE` otherwise.
    pub wtype: u8,
    /// Consumable effect when used: hp, fp and energy restored (all 0 for gear and quest items).
    pub use_hp: u32,
    pub use_fp: u32,
    pub use_energy: u32,
    /// What a trader asks for it (0 = not sold in shops).
    pub price: u32,
    /// What a trader pays for it (0 = the default formula, see `sell_price`).
    pub sell: u32,
}

/// A consumable: hp, fp and energy restored.
macro_rules! potion {
    ($id:expr, $name:expr, $desc:expr, $hp:expr, $fp:expr, $en:expr, $price:expr) => {
        ItemDef { id: $id, name: $name, desc: $desc, bonus_max_hp: 0, bonus_damage: 0, defense: 0, quest_item: false, slot: SLOT_NONE, level: 1, classes: MASK_ALL, family: 0, wtype: crate::gear::WT_NONE, use_hp: $hp, use_fp: $fp, use_energy: $en, price: $price, sell: $price / 4 }
    };
}

/// Loot that exists to be sold to a trader.
macro_rules! junk {
    ($id:expr, $name:expr, $desc:expr, $sell:expr) => {
        ItemDef { id: $id, name: $name, desc: $desc, bonus_max_hp: 0, bonus_damage: 0, defense: 0, quest_item: false, slot: SLOT_NONE, level: 1, classes: MASK_ALL, family: 0, wtype: crate::gear::WT_NONE, use_hp: 0, use_fp: 0, use_energy: 0, price: 0, sell: $sell }
    };
}

/// A bag item sold by traders: buying it opens the next bag (it never enters a bag itself).
macro_rules! bag_item {
    ($id:expr, $name:expr, $price:expr) => {
        ItemDef { id: $id, name: $name, desc: "A sturdy satchel with five more rows of pockets. Buying it opens the next bag slot.", bonus_max_hp: 0, bonus_damage: 0, defense: 0, quest_item: false, slot: SLOT_NONE, level: 1, classes: MASK_ALL, family: 0, wtype: crate::gear::WT_NONE, use_hp: 0, use_fp: 0, use_energy: 0, price: $price, sell: 0 }
    };
}

pub const BAG_ITEM_BASE: u32 = 9600; // 9601..=9604 = bags 2..=5
pub const BAG_PRICES: [u32; 4] = [150, 600, 2000, 6000];
pub const POTION_HP_S: u32 = 9501;
pub const POTION_HP_M: u32 = 9502;
pub const POTION_FP_S: u32 = 9511;
pub const POTION_FP_M: u32 = 9512;
pub const TONIC_ENERGY: u32 = 9521;
/// Max stack size of consumables and quest items (gear never stacks).
pub const STACK_MAX: u32 = 99;

/// Refined Vein crystal: the only material attunement consumes.
pub const MUSTIKA_GRAIN: u32 = 9801;

pub const ITEM_RAIL_CARBINE: u32 = 9001;
pub const ITEM_MANDAU: u32 = 9002;
pub const ITEM_CONDUIT_SHARD: u32 = 9101;
pub const ITEM_DEBT_LEDGER: u32 = 9102;
pub const ITEM_CORE_PENDANT: u32 = 9201;
pub const ITEM_TARUMA_VEST: u32 = 9203;
pub const ITEM_SRIWIJAYA_GONG: u32 = 9204;
pub const ITEM_MAJAPAHIT_CAKRA: u32 = 9205;
pub const ITEM_DWADASA_MUSTIKA: u32 = 9206;
pub const ITEM_HONOR_TOKEN: u32 = 9301;
pub const ITEM_SALVAGE_POUCH: u32 = 9302;
pub const ITEM_KALINGA_CLOAK: u32 = 9304;
pub const ITEM_PANDE_GAUNTLET: u32 = 9305;
pub const ITEM_GOWA_SASH: u32 = 9307;
pub const ITEM_BARA_MUSTIKA: u32 = 9308;
pub const ITEM_TRIAL_LATTICE_30: u32 = 9401;
pub const ITEM_TRIAL_FORGEWRIGHT_30: u32 = 9402;
pub const ITEM_TRIAL_AEGIS_30: u32 = 9403;
pub const ITEM_TRIAL_EMBERBLADE_30: u32 = 9404;
pub const ITEM_TRIAL_WINDRIDER_30: u32 = 9405;
pub const ITEM_TRIAL_PYRECALLER_30: u32 = 9406;
pub const ITEM_TRIAL_LATTICE_40: u32 = 9407;
pub const ITEM_TRIAL_FORGEWRIGHT_40: u32 = 9408;
pub const ITEM_TRIAL_AEGIS_40: u32 = 9409;
pub const ITEM_TRIAL_EMBERBLADE_40: u32 = 9410;
pub const ITEM_TRIAL_WINDRIDER_40: u32 = 9411;
pub const ITEM_TRIAL_PYRECALLER_40: u32 = 9412;

use crate::gear::{
    MASK_ALL, MASK_ATLANTEAN, MASK_GARUDHAR, SLOT_AMULET, SLOT_GLOVES, SLOT_LOWER, SLOT_NONE,
    SLOT_RING, SLOT_UPPER, SLOT_WEAPON,
};

/// A quest item that is carried but never worn.
macro_rules! item {
    ($id:expr, $name:expr, $desc:expr, $q:expr) => {
        ItemDef {
            id: $id,
            name: $name,
            desc: $desc,
            bonus_max_hp: 0,
            bonus_damage: 0,
            defense: 0,
            quest_item: $q,
            slot: SLOT_NONE,
            level: 1,
            classes: MASK_ALL,
            family: 0,
            wtype: crate::gear::WT_NONE,
            use_hp: 0,
            use_fp: 0,
            use_energy: 0,
            price: 0,
            sell: 0,
        }
    };
}

/// A quest reward that is worn: hp, damage, defense, slot, level, class mask, family.
macro_rules! gear {
    ($id:expr, $name:expr, $desc:expr, $hp:expr, $dmg:expr, $def:expr, $slot:expr, $lvl:expr, $classes:expr, $fam:expr) => {
        ItemDef {
            id: $id,
            name: $name,
            desc: $desc,
            bonus_max_hp: $hp,
            bonus_damage: $dmg,
            defense: $def,
            quest_item: false,
            slot: $slot,
            level: $lvl,
            classes: $classes,
            family: $fam,
            wtype: crate::gear::WT_NONE,
            use_hp: 0,
            use_fp: 0,
            use_energy: 0,
            price: 0,
            sell: 0,
        }
    };
    ($id:expr, $name:expr, $desc:expr, $hp:expr, $dmg:expr, $def:expr, $slot:expr, $lvl:expr, $classes:expr, $fam:expr, $wt:expr) => {
        ItemDef {
            id: $id,
            name: $name,
            desc: $desc,
            bonus_max_hp: $hp,
            bonus_damage: $dmg,
            defense: $def,
            quest_item: false,
            slot: $slot,
            level: $lvl,
            classes: $classes,
            family: $fam,
            wtype: $wt,
            use_hp: 0,
            use_fp: 0,
            use_energy: 0,
            price: 0,
            sell: 0,
        }
    };
}

pub const ITEMS: &[ItemDef] = &[
    ItemDef {
        id: MUSTIKA_GRAIN,
        name: "Mustika Grain",
        desc: "A grain of Vein crystal, sung quiet until it holds one remembered note. A Pande teaches it to a piece of gear.",
        bonus_max_hp: 0,
        bonus_damage: 0,
        defense: 0,
        quest_item: false,
        slot: SLOT_NONE,
        level: 1,
        classes: MASK_ALL,
        family: 0,
        wtype: crate::gear::WT_NONE,
        use_hp: 0,
        use_fp: 0,
        use_energy: 0,
        price: 120,
        sell: 30,
    },
    junk!(9701, "Yuyu Shell Shard", "Shards of crystal-dust shell. Traders pay for them.", 4),
    junk!(9702, "Crystal Pincer", "A pincer still glittering with grown crystal.", 14),
    junk!(9703, "Hare Pelt", "A warm, ash-grey pelt.", 5),
    junk!(9704, "Ember Whisker", "A whisker that glows a little in the dark.", 16),
    junk!(9705, "Rusted Rivet", "A rivet from a guard statue's armour.", 6),
    junk!(9706, "Cracked Lattice Plate", "A plate of old Lattice stone, humming faintly.", 20),
    junk!(9707, "Kunang Glow Dust", "Dust from a freed firefly spirit.", 5),
    junk!(9708, "Freed Spark", "A small spark of a released guardian.", 18),
    junk!(9709, "Todak Spine", "A needle-sharp spine from an armoured fish.", 7),
    junk!(9710, "Pearly Scale", "A scale that shines like the inside of a shell.", 22),
    junk!(9711, "Deserter's Badge", "A House Ardhana badge, scratched out.", 8),
    junk!(9712, "Torn Ledger Page", "A page of tallies from the war council.", 24),
    junk!(9713, "Surveyor's Compass", "A brass compass that still points to the Lattice.", 30),
    junk!(9714, "Brass Sextant", "A fine sextant from a House surveyor.", 60),
    junk!(9715, "Twelfth Core Splinter", "A splinter of the twelfth core, quiet at last.", 120),
    junk!(9716, "Strider Feather", "A long tail feather of an ash strider.", 6),
    junk!(9717, "Ash Talon", "A talon hardened by volcanic heat.", 18),
    junk!(9718, "Slag Nugget", "A lump of still-warm slag.", 7),
    junk!(9719, "Imp Ember Heart", "The glowing heart of a slag imp.", 22),
    junk!(9720, "Boar Tusk", "A heavy tusk with a vein of lava glass.", 9),
    junk!(9721, "Magma Hide", "A scorched hide that smells of sulphur.", 28),
    junk!(9722, "Clan Oath-Bead", "A bead from a broken oath cord.", 8),
    junk!(9723, "Hornbill Plume", "A black-and-white plume of the highland war dress.", 24),
    junk!(9724, "Duelist's Sash", "The red sash of Arya Wiradana, given up with honour.", 30),
    junk!(9725, "Colossus Core Chip", "A chip of the colossus's molten core.", 120),
    junk!(9727, "Brine Strider Shell", "A salt-crusted plate shed by a harbour crawler.", 34),
    junk!(9728, "Pearl-Eye Gem", "A cloudy gem from a strider's eye socket.", 90),
    junk!(9729, "Shade Veil", "A scrap of cloth that is only half there.", 42),
    junk!(9730, "Harbour Lantern Glass", "Glass from a lamp that never went out.", 110),
    junk!(9731, "Golem Crate Hinge", "A bronze hinge as long as your forearm.", 130),
    junk!(9732, "Mantis Claw", "A glowing claw tip that will not cool.", 34),
    junk!(9733, "Ember Chitin", "Plates of hardened ember-shell.", 90),
    junk!(9734, "Wolf Ash Pelt", "Grey fur, always warm.", 42),
    junk!(9735, "Cinder Fang", "A fang black as coal and as hot.", 110),
    junk!(9736, "Warden's Anvil Stone", "A chip of the Forge Warden's anvil.", 130),
    bag_item!(9601, "Satchel (Bag 2)", 150),
    bag_item!(9602, "Satchel (Bag 3)", 600),
    bag_item!(9603, "Satchel (Bag 4)", 2000),
    bag_item!(9604, "Satchel (Bag 5)", 6000),
    potion!(POTION_HP_S, "HP Potion (S)", "A dose of jamu in a clay vial. Restores 120 HP.", 120, 0, 0, 12),
    potion!(POTION_HP_M, "HP Potion (M)", "A stronger jamu brewed with ginger and ember-root. Restores 320 HP.", 320, 0, 0, 36),
    potion!(POTION_FP_S, "FP Potion (S)", "A bitter draught that steadies the mind. Restores 40 FP.", 0, 40, 0, 14),
    potion!(POTION_FP_M, "FP Potion (M)", "A clear tonic of crystal water. Restores 90 FP.", 0, 90, 0, 40),
    potion!(TONIC_ENERGY, "Energy Tonic", "Sweet palm sugar and lime. Restores 60 energy so you can keep running.", 0, 0, 60, 10),
    gear!(ITEM_RAIL_CARBINE, "Kutai Rail Carbine", "A short rail gun, its stock carved with the yupa script of the oldest crown.", 0, 4, 0, SLOT_WEAPON, 1, MASK_ATLANTEAN, 1, crate::gear::WT_GUN),
    gear!(ITEM_MANDAU, "Gunung Ember Mandau", "A mountain blade quenched in geothermal steam. Hilt of antler, edge still faintly warm.", 0, 4, 0, SLOT_WEAPON, 1, MASK_GARUDHAR, 0, crate::gear::WT_SWORD),
    item!(ITEM_CONDUIT_SHARD, "Conduit Shard", "A sliver of grown crystal, still warm. It hums a note that is almost a word.", true),
    item!(ITEM_DEBT_LEDGER, "Ardhana Debt Ledger", "A lacquered record of every reactor grown and every spirit bound.", true),
    gear!(ITEM_CORE_PENDANT, "Listening Pendant", "A bronze pendant tuned to a weeping core. It makes you gentle.", 15, 0, 1, SLOT_AMULET, 2, MASK_ATLANTEAN, 1),
    gear!(ITEM_TARUMA_VEST, "Tarumanagara Crystal Vest", "Layered crystal scales in the old river-kingdom style.", 40, 0, 7, SLOT_UPPER, 3, MASK_ATLANTEAN, 1),
    gear!(ITEM_SRIWIJAYA_GONG, "Sriwijaya Whisper Gong", "A palm-sized gong. Struck softly, it answers with a voice from under the sea.", 20, 2, 2, SLOT_AMULET, 5, MASK_ATLANTEAN, 3),
    gear!(ITEM_MAJAPAHIT_CAKRA, "Majapahit Sun Cakra", "A radiant disc of the old maritime empire, taken from the Ardhana archive, worn as a ring.", 30, 4, 3, SLOT_RING, 7, MASK_ATLANTEAN, 5),
    item!(ITEM_DWADASA_MUSTIKA, "Dwadasa Mustika", "A freed penjaga's last gift: a quiet stone. Take it to the Weeping Core and ask it to stay.", true),
    gear!(ITEM_HONOR_TOKEN, "Jayanti's Honor Token", "A basalt disc stamped with a wing. Given for burying the strangers with honor.", 35, 0, 3, SLOT_AMULET, 5, MASK_GARUDHAR, 2),
    gear!(ITEM_SALVAGE_POUCH, "Salvager's Pearl Ring", "Pearls and plate from the wrecks, set in a ring. Practical. Heavier than it looks.", 0, 4, 2, SLOT_RING, 5, MASK_GARUDHAR, 2),
    gear!(ITEM_KALINGA_CLOAK, "Kalinga Ash-Wing Cloak", "A cloak of ash-grey feathers woven in the old Kalinga manner, warm against the wind.", 20, 0, 3, SLOT_UPPER, 2, MASK_GARUDHAR, 0),
    gear!(ITEM_PANDE_GAUNTLET, "Pande Besi Gauntlet", "A forge-smith's gauntlet, still faintly humming with the relit hearth.", 25, 2, 4, SLOT_GLOVES, 4, MASK_GARUDHAR, 2),
    gear!(ITEM_GOWA_SASH, "Gowa Rim-Dueler's Sash", "A red sash in the style of the Gowa duelists: honor, not murder.", 30, 3, 4, SLOT_LOWER, 7, MASK_GARUDHAR, 2),
    item!(ITEM_BARA_MUSTIKA, "Bara Mustika", "A bound flame's gift: an ember that chose the bearer. Take it to the Cold Hearth and give it a name.", true),
    // Trial sigils (Lv30 = 9400 + class, Lv40 = 9406 + class): proof of a vocation and of mastery.
    gear!(ITEM_TRIAL_LATTICE_30, "Long Sight Sigil", "Larasati's mark: a pier-sight cut into pale bronze.", 30, 2, 2, SLOT_AMULET, 30, MASK_ATLANTEAN, 3),
    gear!(ITEM_TRIAL_FORGEWRIGHT_30, "Mended Vessel Sigil", "A cracked core seam, sealed in silver. Mahes' proof that you mend before you bind.", 30, 4, 2, SLOT_AMULET, 30, MASK_ATLANTEAN, 3),
    gear!(ITEM_TRIAL_AEGIS_30, "Threshold Sigil", "A gate-step pressed into stone: the warden's mark of the one who stays.", 36, 0, 4, SLOT_AMULET, 30, MASK_ATLANTEAN, 3),
    gear!(ITEM_TRIAL_EMBERBLADE_30, "Two-Breath Sigil", "Two lines cut in basalt, one straight and one burning. The oath paid twice.", 32, 2, 3, SLOT_AMULET, 30, MASK_GARUDHAR, 3),
    gear!(ITEM_TRIAL_WINDRIDER_30, "Updraft Sigil", "A feather of black glass, light enough to promise a way out.", 28, 6, 2, SLOT_AMULET, 30, MASK_GARUDHAR, 3),
    gear!(ITEM_TRIAL_PYRECALLER_30, "Hearth Sigil", "A coal from the Cold Forge that never asks to be fed.", 30, 4, 2, SLOT_AMULET, 30, MASK_GARUDHAR, 3),
    gear!(ITEM_TRIAL_LATTICE_40, "Anchored Star Sigil", "A turret's range-marks in gold: the penjaga that chose to stay, and the hand that aimed it.", 50, 6, 4, SLOT_AMULET, 40, MASK_ATLANTEAN, 4),
    gear!(ITEM_TRIAL_FORGEWRIGHT_40, "Wardheart Sigil", "A ward kept warm by a borrowed crystal. It remembers every hand it has shielded.", 44, 10, 5, SLOT_AMULET, 40, MASK_ATLANTEAN, 4),
    gear!(ITEM_TRIAL_AEGIS_40, "Shelter Sigil", "A stone link worn smooth: the debt of shelter, offered rather than taken.", 58, 4, 6, SLOT_AMULET, 40, MASK_ATLANTEAN, 4),
    gear!(ITEM_TRIAL_EMBERBLADE_40, "Ash Verdict Sigil", "A verdict burned into ash-glass. The debt answered in full.", 46, 8, 5, SLOT_AMULET, 40, MASK_GARUDHAR, 4),
    gear!(ITEM_TRIAL_WINDRIDER_40, "Long Fall Sigil", "A ring of wind-worn rim stone: reach, strike, leave.", 40, 12, 4, SLOT_AMULET, 40, MASK_GARUDHAR, 4),
    gear!(ITEM_TRIAL_PYRECALLER_40, "Chosen Flame Sigil", "A flame that was fed, not commanded. It burns because it chooses you.", 48, 10, 4, SLOT_AMULET, 40, MASK_GARUDHAR, 4),
];

/// What a trader pays for one of this item: the explicit `sell`, else a quarter of the asking price, else a level-based
/// value for gear and quest rewards (quest items are never bought).
pub fn sell_price(def: &ItemDef) -> u32 {
    if def.quest_item {
        0
    } else if def.sell > 0 {
        def.sell
    } else if def.price > 0 {
        (def.price / 4).max(1)
    } else if def.slot != crate::gear::SLOT_NONE {
        5 + def.level * 8
    } else {
        0
    }
}

/// Max items in one bag slot for this item.
pub fn stack_max(def: &ItemDef) -> u32 {
    if def.slot == crate::gear::SLOT_NONE { STACK_MAX } else { 1 }
}

pub fn item(id: u32) -> Option<&'static ItemDef> {
    ITEMS
        .iter()
        .find(|i| i.id == id)
        .or_else(|| crate::gear::all().iter().find(|i| i.id == id))
}

// ---------------------------------------------------------------- NPCs

pub const NPC_ADHISTI: u16 = 1;
pub const NPC_MAHES: u16 = 2;
pub const NPC_WIRASANA: u16 = 3;
pub const NPC_ANGGASENA: u16 = 4;
pub const NPC_LINTANG: u16 = 5;
pub const NPC_HARSA: u16 = 6;
pub const NPC_BHASWARA: u16 = 7;
pub const NPC_WIRAKAN: u16 = 8;
pub const NPC_SUTAKA: u16 = 9;
pub const NPC_JAYANTI: u16 = 10;
/// Traders (apothecary, armourer and general store in one): one in each starter village.
pub const NPC_SARIMAH: u16 = 11;
pub const NPC_RANGGA: u16 = 12;
/// Job masters: where the Level Up Job trials are checked and a character advances.
pub const NPC_WIRAGUNA: u16 = 13;
pub const NPC_TARINI: u16 = 14;
/// Traders of the two outposts.
pub const NPC_KEMALA: u16 = 15;
pub const NPC_BASKARA: u16 = 16;
/// Specialist trial masters: they offer the Lv30/Lv40 trials for their class only.
pub const NPC_WREDA: u16 = 19;
pub const NPC_KARUNA: u16 = 20;
pub const NPC_LARASATI: u16 = 17;
pub const NPC_SENA: u16 = 18;

#[derive(Debug, Clone, Copy)]
pub struct NpcDef {
    pub id: u16,
    pub name: &'static str,
    pub title: &'static str,
    pub x: f32,
    pub y: f32,
    /// First entry whose flag the player has wins; `""` is the default.
    pub talk: &'static [(&'static str, &'static [&'static str])],
}

pub const NPCS: &[NpcDef] = &[
    NpcDef {
        id: NPC_KEMALA,
        name: "Nyai Kemala",
        title: "Trader of Pos Gapura",
        x: 6.0,
        y: 2.0,
        talk: &[("", &["Long road from the Gate? Sit, buy, and tell the sea I said hello."])],
    },
    NpcDef {
        id: NPC_BASKARA,
        name: "Pande Baskara",
        title: "Trader of Pos Bara",
        x: 6.0,
        y: 2.0,
        talk: &[("", &["The post is quiet only when the forges are fed. Buy, then hunt."])],
    },
    NpcDef {
        id: NPC_LARASATI,
        name: "Juru Bidik Larasati",
        title: "Master of the Long Sight",
        x: 76.0,
        y: -48.0,
        talk: &[("", &[
            "A shot is a promise about where you will still be standing when the answer comes.",
            "The pier taught me that. It can teach you, if your hands are steady.",
        ])],
    },
    NpcDef {
        id: NPC_SENA,
        name: "Ki Sena Wali Gapura",
        title: "Warden of the Threshold",
        x: -5.0,
        y: -3.0,
        talk: &[("", &[
            "The dwarapala were stone that chose to stay. I am what is left of that choice.",
            "Stand where the Gate can see you, and I will judge what you are willing to hold.",
        ])],
    },
    NpcDef {
        id: NPC_WIRAGUNA,
        name: "Ki Wiraguna",
        title: "Job Master of the Houses",
        x: -8.0,
        y: 8.0,
        talk: &[("", &["A craft is not learned, it is worn smooth. Show me what your hands have done."])],
    },
    NpcDef {
        id: NPC_TARINI,
        name: "Ibu Tarini",
        title: "Job Master of the Ash Rim",
        x: 12.0,
        y: 4.0,
        talk: &[("", &["The mountain tests everyone once. Come back when you have been tested by something harder than me."])],
    },
    NpcDef {
        id: NPC_SARIMAH,
        name: "Nyai Sarimah",
        title: "Trader of the Drowned Gate",
        x: 5.0,
        y: 6.0,
        talk: &[("", &["Potions, plate and pockets. Everything the sea has not taken yet."])],
    },
    NpcDef {
        id: NPC_RANGGA,
        name: "Pande Rangga",
        title: "Trader of the Ash Rim",
        x: 8.0,
        y: 7.0,
        talk: &[("", &["Iron for the fighting, jamu for the hurting. Pay in kepeng, I do not bargain."])],
    },
    NpcDef {
        id: NPC_ADHISTI,
        name: "Dyah Adhisti",
        title: "Keeper of the Drowned Gate",
        x: -3.0,
        y: 5.0,
        talk: &[("", &[
            "The Gate still stands because the penjaga in its keystone refuses to let go.",
            "Lights on in a drowned city. Some people find that beautiful. I find it patient.",
        ])],
    },
    NpcDef {
        id: NPC_MAHES,
        name: "Mahes",
        title: "Reactor-wright of House Ardhana",
        x: 58.0,
        y: 30.0,
        talk: &[
            ("unfinished_ring_done", &[
                "You brought the twelfth home. I have listened to that scream for forty years. Last night I slept.",
                "Keep the mustika. Whatever comes with the war, you carry a spirit that was freed, not bound.",
            ]),
            ("", &[
                "My House calls me the conscience of the war council. Conscience is what people call you when they will not do what you say.",
            ]),
        ],
    },
    NpcDef {
        id: NPC_WIRASANA,
        name: "Empu Wirasana",
        title: "Orchardist of the Glass Orchard",
        x: -44.0,
        y: 52.0,
        talk: &[("", &[
            "Crystal grows like fruit if you ask first. My grandfather taught me to hum before I cut. The young ones just cut.",
            "Mind the wisps. They are what is left of spirits the Lattice tore loose. They are frightened, not wicked.",
        ])],
    },
    NpcDef {
        id: NPC_ANGGASENA,
        name: "Nakhoda Anggasena",
        title: "Harbormaster of Whisper Pier",
        x: 68.0,
        y: -52.0,
        talk: &[
            ("echo_heard", &[
                "You heard it, then. The sailors who hear it go quiet and tie their lines twice.",
                "Ayu-Laras sank a long way west of here. Yet on still nights the hulls ring with a woman's tone.",
            ]),
            ("", &[
                "Listen at the end of the pier when the tide is slack. Some say the sea keeps a choir.",
            ]),
        ],
    },
    NpcDef {
        id: NPC_LINTANG,
        name: "Lintang",
        title: "Drifter",
        x: 72.0,
        y: -56.0,
        talk: &[
            ("echo_heard", &[
                "You hear her too. Seruni. I broke a shaft, you know. Only a splinter. I sold it for rice.",
                "Nobody tells you that a thing you sold can start a war. Nobody tells you a lot of things.",
            ]),
            ("", &[
                "I mend nets. I do not sail west anymore. Do not ask me why.",
            ]),
        ],
    },
    NpcDef {
        id: NPC_HARSA,
        name: "Juru Arsip Harsa",
        title: "Archivist of House Sarwa",
        x: -22.0,
        y: -18.0,
        talk: &[("", &[
            "Records are the only honest thing a House owns. Which is why Houses burn them.",
        ])],
    },
    NpcDef {
        id: NPC_BHASWARA,
        name: "Rakai Bhaswara",
        title: "Oath-Keeper of the Stone",
        x: 4.0,
        y: 6.0,
        talk: &[("", &[
            "The Stone does not forget. It does not forgive, either. It only remembers, and that is harder to live beside.",
            "Every Garudhar child puts a palm on the basalt and swears something. Most swear small. The ones who swear big, the mountain keeps.",
        ])],
    },
    NpcDef {
        id: NPC_WIRAKAN,
        name: "Wirakan",
        title: "Warchief of the Ash Peak Clans",
        x: -48.0,
        y: 48.0,
        talk: &[
            ("gliding_rim_done", &[
                "You put the Colossus down. Good. The mountain is quiet; I do not trust the quiet.",
                "The Straits are crowded with other people's ships, all fighting over a splinter of the Veins. We will be there. We were always going to be.",
            ]),
            ("", &[
                "A warchief is a mountain that learned to speak. Do not mistake the speaking for the stone.",
            ]),
        ],
    },
    NpcDef {
        id: NPC_SUTAKA,
        name: "Pande Sutaka",
        title: "Keeper of the Cold Forge",
        x: 51.0,
        y: 38.0,
        talk: &[
            ("forge_relit", &[
                "Hear it? The hearth is purring. A bound flame is not a servant if you feed it and speak to it first.",
                "We do not trust dead machines, you know. A thing with no spirit has no honor. This forge has plenty.",
            ]),
            ("", &[
                "Forged iron remembers the hammer. Forged iron without fire only remembers cold.",
            ]),
        ],
    },
    NpcDef {
        id: NPC_WREDA,
        name: "Pande Wreda",
        title: "Vein-smith of Kemuning Reach",
        x: -6.0,
        y: 3.0,
        talk: &[
            ("", &[
                "Bring me a grain and a piece that has learned nothing yet. I will teach it one note. Whether the note holds is the Vein's business, not mine.",
                "A grain burned for nothing is a small forgetting. Do it often enough and the deep Veins will notice. They always notice.",
            ]),
        ],
    },
    NpcDef {
        id: NPC_KARUNA,
        name: "Pande Karuna",
        title: "Vein-smith of Ash Peak Reach",
        x: -6.0,
        y: 3.0,
        talk: &[
            ("", &[
                "The forge here makes the shape. What I do is later: I teach the shape to remember a note it was never given.",
                "Four notes are safe. Past that you are asking the crystal to agree with you. Sometimes it does.",
            ]),
        ],
    },
    NpcDef {
        id: NPC_JAYANTI,
        name: "Jayanti",
        title: "Glider, Messenger of the Strand",
        x: 66.0,
        y: -54.0,
        talk: &[
            ("strand_buried", &[
                "You buried them. I come here at dusk and the graves are still there. That is the whole of what I can offer anyone.",
                "Wirakan is not a cruel man. He is an afraid one. In our people the two look the same from far away.",
            ]),
            ("strand_salvaged", &[
                "You took the salvage. Do not apologise to me. The sea took more from them than you did. But I will remember the choice.",
                "Pearl and plate. It will feed a clan through winter. That is also a way to honor them, if you let it be.",
            ]),
            ("", &[
                "I flew messages to Hesperidha the year before it sank. I saw the lights go out. I have not been warm since.",
            ]),
        ],
    },
];

pub fn npc(id: u16) -> Option<&'static NpcDef> {
    NPCS.iter().find(|n| n.id == id)
}

pub const NPC_BASE: u32 = 3_000_000; // entity id = NPC_BASE + npc.id
pub const NODE_BASE: u32 = 4_000_000; // entity id = NODE_BASE + node.id

#[derive(Debug, Clone, Copy)]
pub struct NodeDef {
    pub id: u16,
    pub name: &'static str,
    pub x: f32,
    pub y: f32,
}

pub const NODE_WEEPING_CORE: u16 = 1;
pub const NODE_COLD_HEARTH: u16 = 2;
pub const NODE_FRACTURED_CONDUIT: u16 = 3;
pub const NODE_GATE_KEYSTONE: u16 = 4;
pub const NODE_CRATER_VENT: u16 = 5;

/// Listening nodes. Coordinates must be *clear of the client's solid scenery*: the old Weeping Core (62,34) and
/// Fractured Conduit (56,28) sat inside the Reactor Hall's candi tiers, so the crystals were invisible and a player
/// could only reach them by walking through walls. They now stand in the hall's front courtyard (60,43 / 52,43).
pub const NODES: &[NodeDef] = &[
    NodeDef {
        id: NODE_WEEPING_CORE,
        name: "Weeping Core",
        x: 60.0,
        y: 43.0,
    },
    NodeDef {
        id: NODE_COLD_HEARTH,
        name: "Cold Hearth",
        x: 54.0,
        y: 42.0,
    },
    NodeDef {
        id: NODE_FRACTURED_CONDUIT,
        name: "Fractured Conduit",
        x: 52.0,
        y: 43.0,
    },
    NodeDef {
        id: NODE_GATE_KEYSTONE,
        name: "Gate Keystone",
        x: 0.0,
        y: 8.0,
    },
    NodeDef {
        id: NODE_CRATER_VENT,
        name: "Little Crater Vent",
        x: 58.0,
        y: 36.0,
    },
];

// ---------------------------------------------------------------- quests

#[derive(Debug, Clone, Copy, PartialEq)]
pub enum Step {
    Kill {
        mob: u16,
        count: u32,
    },
    /// Drop chance is rolled per kill by the server, per player. Items are character-bound.
    Collect {
        mob: u16,
        item: u32,
        chance_pct: u32,
        count: u32,
    },
    /// Hold position next to a node for `secs`; movement or damage interrupts.
    Channel {
        node: u16,
        secs: u32,
    },
    Reach {
        x: f32,
        y: f32,
        radius: f32,
    },
    /// Touch the waypoints in order; all must be reached within `secs` of the first or progress resets.
    Run {
        points: &'static [(f32, f32, f32)],
        secs: u32,
    },
    /// Cast a named skill `count` times; the trial masters use this to check the hand, not just the kill.
    Cast {
        skill: u16,
        count: u32,
    },
}

impl Step {
    pub fn goal(&self) -> u32 {
        match *self {
            Step::Kill { count, .. } | Step::Collect { count, .. } => count,
            Step::Channel { .. } | Step::Reach { .. } => 1,
            Step::Cast { count, .. } => count,
            Step::Run { points, .. } => points.len() as u32,
        }
    }
}

#[derive(Debug, Clone, Copy)]
pub struct StepDef {
    pub step: Step,
    /// Shown in the quest log, e.g. "Defeat Crystal Yuyu".
    pub text: &'static str,
    /// Story beat shown as an "echo" notice when the step completes ("" for none).
    pub done: &'static str,
}

#[derive(Debug, Clone, Copy)]
pub struct QuestDef {
    pub id: u16,
    pub race: Race,
    pub order: u8, // 1..=6 within the race's starter line
    pub name: &'static str,
    pub level: u32,
    pub giver: u16,
    pub turn_in: u16,
    pub steps: &'static [StepDef],
    pub offer: &'static [&'static str],
    pub progress: &'static [&'static str],
    pub complete: &'static [&'static str],
    pub reward_item: u32,
    pub xp: u32,
    pub flag: &'static str,
    /// If non-empty, turn-in is a choice: the chosen item replaces `reward_item`.
    pub choices: &'static [Choice],
}

/// A permanent per-character moral choice made at turn-in. Neither choice is penalised.
#[derive(Debug, Clone, Copy)]
pub struct Choice {
    pub label: &'static str,
    pub item: u32,
    pub flag: &'static str,
    pub echo: &'static str,
}

/// Quest flags are `&'static str`; a saved character stores them as text and gets the static strings back here.
pub fn intern_flag(name: &str) -> Option<&'static str> {
    for q in QUESTS.iter().chain(TRIALS) {
        if q.flag == name {
            return Some(q.flag);
        }
        if let Some(c) = q.choices.iter().find(|c| c.flag == name) {
            return Some(c.flag);
        }
    }
    None
}

pub const QUESTS: &[QuestDef] = &[
    // ---------------- Atlantean line: "The Lattice We Built"
    QuestDef {
        id: 1001, race: Race::Atlantean, order: 1, name: "Rising Water", level: 1,
        giver: NPC_ADHISTI, turn_in: NPC_ADHISTI,
        steps: &[StepDef { step: Step::Kill { mob: MOB_LAGOON_SKITTER, count: 5 }, text: "Drive off Crystal Yuyu around the Drowned Gate", done: "" }],
        offer: &[
            "You woke on the steps, yes? Everyone does. The water came up in the night and the city did not have the courtesy to go dark.",
            "Crystal Yuyu, the little crabs, have been gnawing the Gate's conduits for the dust. Five of them, if you would. You will need the practice.",
        ],
        progress: &["The Yuyu are on the shoals south of the Gate. Mind their claws: small things bite hardest when they are afraid."],
        complete: &[
            "Good. The humming in the keystone steadied while you worked. It likes company.",
            "Take this carbine. It is older than the Gate and has outlived better owners. Then go east to the Reactor Hall and find Mahes.",
        ],
        reward_item: ITEM_RAIL_CARBINE, xp: 100, flag: "rising_water_done", choices: &[],
    },
    QuestDef {
        id: 1002, race: Race::Atlantean, order: 2, name: "The Weeping Core", level: 2,
        giver: NPC_MAHES, turn_in: NPC_MAHES,
        steps: &[StepDef { step: Step::Channel { node: NODE_WEEPING_CORE, secs: 10 }, text: "Listen at the Weeping Core in the Reactor Hall", done: "Ten breaths. Beneath the hum of the reactor, one voice, weeping." }],
        offer: &[
            "Adhisti sent you. She sends me everyone who can still be shocked.",
            "Every grown core has a penjaga bound inside it. Press your hand to the casing and stand still for ten breaths. Do not move, do not flinch. Then tell me what you heard.",
        ],
        progress: &["The core is in the hall behind me. Stand beside it, hold still, and let it speak. If something strikes you, you will lose the thread. Begin again."],
        complete: &[
            "Weeping. Yes. You did not run. Good.",
            "We bound them so our cities would hum. They have been humming for ten thousand years because they cannot stop. Take the pendant. It softens the sound.",
        ],
        reward_item: ITEM_CORE_PENDANT, xp: 160, flag: "penjaga_lore", choices: &[],
    },
    QuestDef {
        id: 1003, race: Race::Atlantean, order: 3, name: "Twelve Cores", level: 4,
        giver: NPC_MAHES, turn_in: NPC_MAHES,
        steps: &[StepDef { step: Step::Collect { mob: MOB_ARCA_KARAT, item: ITEM_CONDUIT_SHARD, chance_pct: 25, count: 3 }, text: "Collect Conduit Shards from Rusted Arca", done: "" }],
        offer: &[
            "I freed eleven penjaga, once. I need three conduit shards to free a twelfth, and the only ones left are inside the Rusted Arca, old guard statues whose spirits went sour.",
            "They will not want to be opened. Be firm, not cruel. Bring me three shards.",
        ],
        progress: &["Rusted Arca walk the terraces west of the Hall. One in four carries a shard. Be patient, patience is most of this work."],
        complete: &[
            "Three shards. Warm still. I will spend a month tuning them.",
            "You have the build of a person who could wear this vest. It is Tarumanagara work: scale on scale, like the river-kingdom's old harbor chains.",
        ],
        reward_item: ITEM_TARUMA_VEST, xp: 380, flag: "twelve_cores_done", choices: &[],
    },
    QuestDef {
        id: 1004, race: Race::Atlantean, order: 4, name: "Whisper Pier", level: 6,
        giver: NPC_ANGGASENA, turn_in: NPC_ANGGASENA,
        steps: &[StepDef { step: Step::Reach { x: 78.0, y: -60.0, radius: 6.0 }, text: "Walk to the end of Whisper Pier and listen", done: "Under the hull, a woman's voice: one long falling tone. It is not a word. It is a warning." }],
        offer: &[
            "Sailors will not moor at the last post of this pier after dusk. They say the hulls sing there.",
            "I think a sensible person should hear it once and decide for themselves. Walk to the far end. Say nothing. Come back.",
        ],
        progress: &["The far end of the pier, past the last post. Stand still for a moment."],
        complete: &[
            "Went white, did you? They all do. That is the songkeeper of Ayu-Laras, drowned three generations before my grandmother was born, still telling us to stop.",
            "Keep the gong. Strike it softly and it answers. Do not strike it in a temper.",
        ],
        reward_item: ITEM_SRIWIJAYA_GONG, xp: 560, flag: "echo_heard", choices: &[],
    },
    QuestDef {
        id: 1005, race: Race::Atlantean, order: 5, name: "House Debts", level: 8,
        giver: NPC_HARSA, turn_in: NPC_HARSA,
        steps: &[
            StepDef { step: Step::Kill { mob: MOB_PEMBELOT, count: 8 }, text: "Defeat Ardhana Deserters at their camp", done: "" },
            StepDef { step: Step::Collect { mob: MOB_JURU_UKUR, item: ITEM_DEBT_LEDGER, chance_pct: 100, count: 1 }, text: "Take the Debt Ledger from Surveyor Sarwana", done: "On the last leaf, in a young man's hand: 'I will make it right when it is finished.'" },
        ],
        offer: &[
            "House Ardhana's official history says the Lattice was a good idea blamed for a natural disaster. The deserters took the proof with them when they walked.",
            "Clear the camp, eight of them, and take the ledger from their surveyor. I want the truth read aloud at least once before someone burns it.",
        ],
        progress: &["The camp lies west of the Gate. The surveyor Sarwana keeps the ledger on his person. He will not give it up."],
        complete: &[
            "Page after page of reactors grown, spirits bound, signatures in the margin. And on the last leaf, in a young man's hand: 'I will make it right when it is finished.'",
            "Kavian Ardhana wrote that. The cause of all this, a boy who kept promising. Take the cakra; the archive no longer has use for a sun.",
        ],
        reward_item: ITEM_MAJAPAHIT_CAKRA, xp: 900, flag: "canon_ledger_found", choices: &[],
    },
    QuestDef {
        id: 1006, race: Race::Atlantean, order: 6, name: "The Unfinished Ring", level: 10,
        giver: NPC_MAHES, turn_in: NPC_MAHES,
        steps: &[StepDef { step: Step::Kill { mob: MOB_DWADASA, count: 1 }, text: "Defeat Dwadasa at the Unfinished Ring", done: "The scream stops. For the first time in forty years the western ring is quiet." }],
        offer: &[
            "The twelfth core is still in the western ring. It has screamed since the night I tried to let it go. Forty years I have told myself it was only a sound.",
            "Go to the Unfinished Ring. Quiet it. Do not hate it; it is the last thing we bound that remembers being free.",
        ],
        progress: &["The Ring lies far in the southwest, past the deserters' camp. It wakes in three stages. Bring friends if you can; the third stage burns."],
        complete: &[
            "It is quiet. I can hear the sea, which I had forgotten the sound of.",
            "Take the mustika. A penjaga that chooses to stay is not a prisoner. Remember that when the Houses ask what we owe the spirits.",
        ],
        reward_item: ITEM_DWADASA_MUSTIKA, xp: 1600, flag: "unfinished_ring_done", choices: &[],
    },
    // ---------------- Garudhar line: "The Sea Took Them"
    QuestDef {
        id: 2001, race: Race::Garudhar, order: 1, name: "Oath of the Stone", level: 1,
        giver: NPC_BHASWARA, turn_in: NPC_BHASWARA,
        steps: &[StepDef { step: Step::Kill { mob: MOB_CINDER_HARE, count: 6 }, text: "Hunt Cinder Hares on the slopes below the Oath Stone", done: "" }],
        offer: &[
            "Every Garudhar swears at the Stone before first blood. The Stone remembers oaths, and it remembers the ones who break them.",
            "Swear with deeds. Cinder Hares have grown thick on the terraces and gnaw the roots that hold our hillside. Six of them. Take the slope back.",
        ],
        progress: &["The hares graze on the ash slopes south of the Stone. They are quick and they bite when cornered. Be quicker."],
        complete: &[
            "The basalt is warm under my hand. It does not warm for everyone. You have sworn, and you have kept it.",
            "Take this mandau, quenched in the steam of the first forge. Then climb to Wirakan's Aerie to the northwest. The warchief asks for new hands.",
        ],
        reward_item: ITEM_MANDAU, xp: 100, flag: "oath_taken", choices: &[],
    },
    QuestDef {
        id: 2002, race: Race::Garudhar, order: 2, name: "Ash on the Wind", level: 2,
        giver: NPC_WIRAKAN, turn_in: NPC_WIRAKAN,
        steps: &[StepDef {
            step: Step::Run { points: &[(20.0, 75.0, 5.0), (75.0, 45.0, 5.0), (30.0, 5.0, 5.0)], secs: 120 },
            text: "Run the ridge: touch the three wind-banners within two minutes", done: "",
        }],
        offer: &[
            "The mountain shakes and I cannot tell whether it is anger or warning. My riders are all on the borders. You have good legs.",
            "Run the ridge. Touch the three wind-banners before the ash settles: two minutes. Fail and begin again. There is no shame in ash, only in staying down.",
        ],
        progress: &["Three banners: northeast ridge, the eastern shelf, the foot of the Stone. All within two minutes of the first. Go."],
        complete: &[
            "You read the wind like one born to it. The ash comes from the east, from the Straits where the ships pass.",
            "Hear me. I do not turn people away out of cruelty. Take the cloak. Then see Pande Sutaka at the Cold Forge: the heat is failing.",
        ],
        reward_item: ITEM_KALINGA_CLOAK, xp: 160, flag: "ash_wind_done", choices: &[],
    },
    QuestDef {
        id: 2003, race: Race::Garudhar, order: 3, name: "The Cold Forge", level: 4,
        giver: NPC_SUTAKA, turn_in: NPC_SUTAKA,
        steps: &[
            StepDef { step: Step::Channel { node: NODE_COLD_HEARTH, secs: 5 }, text: "Stand at the Cold Hearth and call the flame spirit awake", done: "Slag boils over the hearth lip. Something hungry is climbing out of it." },
            StepDef { step: Step::Kill { mob: MOB_SLAG_IMP, count: 4 }, text: "Defeat the Slag Imps rising from the hearth", done: "" },
        ],
        offer: &[
            "Our forges run on the Veins' heat. The Veins have gone quiet and the Cold Forge went cold with them. A cold forge is a funeral.",
            "Stand at the hearth for five breaths and ask the flame spirit to wake. What is hungry comes out of the slag first. Be ready for it.",
        ],
        progress: &["The hearth is the stone bowl behind me. Five breaths, no moving. When it wakes, the imps come. Clear them."],
        complete: &[
            "It burns! Hear that? That is a bound flame choosing to stay warm. Sit by it after a fight and your wounds will close.",
            "Take the gauntlet; the hearth lent it its heat. Then go east to the Strand. Jayanti has been asking after someone with a steady heart.",
        ],
        reward_item: ITEM_PANDE_GAUNTLET, xp: 380, flag: "forge_relit", choices: &[],
    },
    QuestDef {
        id: 2004, race: Race::Garudhar, order: 4, name: "Refugee Strand", level: 6,
        giver: NPC_JAYANTI, turn_in: NPC_JAYANTI,
        steps: &[StepDef { step: Step::Reach { x: 68.0, y: -58.0, radius: 7.0 }, text: "Walk the Refugee Strand and see what the sea left", done: "Wrecked hulls with Hesperidha's gilt still on them. Small shoes. Graves nobody dug." }],
        offer: &[
            "The ships came to our shore in the dark. Atlantean refugees, children among them. Wirakan closed the borders. I argued; I was overruled. Some of them did not reach another shore.",
            "The Strand still holds what the sea gave back. Walk it. Then come to me and tell me what you will do about it.",
        ],
        progress: &["The Strand lies southeast, past the boar-grounds. Walk to where the wrecks are thickest. Take your time."],
        complete: &[
            "You walked it. Then you know. The ones who drowned cannot be helped, only honored or used.",
            "Two things can be done with a shore like that. Choose, and know I will not think less of you either way.",
        ],
        reward_item: ITEM_HONOR_TOKEN, xp: 560, flag: "strand_choice",
        choices: &[
            Choice { label: "Bury the dead", item: ITEM_HONOR_TOKEN, flag: "strand_buried", echo: "You dig until your hands bleed. The wind stills for a moment, as if it had been waiting." },
            Choice { label: "Take the salvage", item: ITEM_SALVAGE_POUCH, flag: "strand_salvaged", echo: "You fill the pouch with pearl and plate. The sea does not mind. Somewhere a child's shoe lies where you left it." },
        ],
    },
    QuestDef {
        id: 2005, race: Race::Garudhar, order: 5, name: "Duel at the Rim", level: 8,
        giver: NPC_WIRAKAN, turn_in: NPC_WIRAKAN,
        steps: &[StepDef { step: Step::Kill { mob: MOB_REBEL_DUELIST, count: 1 }, text: "Win the honor duel against Arya Wiradana at the Rim", done: "He yields, bleeding and furious, and lowers his blade. The Rim holds no grudges." }],
        offer: &[
            "Arya Wiradana of the rebel clans has claimed the right to speak before my council, and he will answer only to a blade. A duel is honor, not murder: nobody dies on the Rim.",
            "Beat him and his voice is heard, and so is yours. Lose, and you will still be welcome at my fire. Go to the western edge of the crater.",
        ],
        progress: &["He waits at the crater's western edge, away from his clansmen. Strike first or let him: either is clean. You cannot die in a duel; you can only lose."],
        complete: &[
            "He yields? He is proud, that one. His clan says you fought clean. In our people that is worth more than the win.",
            "Wear the sash. It is Gowa work, red as the first honor. And keep your breath: the Colossus woke at dawn.",
        ],
        reward_item: ITEM_GOWA_SASH, xp: 900, flag: "rim_duel_done", choices: &[],
    },
    QuestDef {
        id: 2006, race: Race::Garudhar, order: 6, name: "The Gliding Rim", level: 10,
        giver: NPC_WIRAKAN, turn_in: NPC_WIRAKAN,
        steps: &[StepDef { step: Step::Kill { mob: MOB_SLAG_COLOSSUS, count: 1 }, text: "Defeat the Slag Colossus in the crater", done: "The Colossus cools and cracks. Under the slag, a single ember refuses to go out." }],
        offer: &[
            "The First Spark has woken the thing under the crater: a Slag Colossus. Every twenty breaths it hurls fire across the whole Rim. Only the four stone platforms are safe.",
            "Go. Bring friends if you can. Put it down and the road to the Ash Peak Straits opens, and the sea-peoples will learn that the mountain answers.",
        ],
        progress: &["The Rim lies far southwest. Watch for the warning: when the Colossus roars, run for a platform. Stand on the stone, not the slag."],
        complete: &[
            "It is quiet. I do not trust the quiet, but I will take it. The ember in its chest is a flame that was never asked. Keep it kindly.",
            "The Straits are crowded with other people's ships, all fighting over a splinter of the Veins. We will be there. Take the mustika. You carry a fire that chose you.",
        ],
        reward_item: ITEM_BARA_MUSTIKA, xp: 1600, flag: "gliding_rim_done", choices: &[],
    },
];

/// The Lv30 ("Trial of the Vocation") and Lv40 ("Trial of Mastery") trials, one pair per specialist
/// class. They live outside `QUESTS` so the starter line stays a clean race chain; each is gated by
/// class and job tier. The class master gives and takes in the same trial.
pub const TRIALS: &[QuestDef] = &[
    // ---------------------------------------------------------------- class 1: Lattice Gunner
    QuestDef {
        id: 3001, race: Race::Atlantean, order: 0, name: "The Far Eye", level: 31,
        giver: NPC_LARASATI, turn_in: NPC_LARASATI,
        steps: &[
            StepDef { step: Step::Reach { x: 78.0, y: -60.0, radius: 6.0 }, text: "Stand at the old gunner's mark at the pier head", done: "The pier narrows to a single line of sight: the whole shoal, and no way out but forward." },
            StepDef { step: Step::Cast { skill: 202, count: 2 }, text: "Cut two Raking Lines down the shoal", done: "" },
            StepDef { step: Step::Kill { mob: MOB_TODAK_BAKAU, count: 6 }, text: "Drive the Mangrove Todak off the shoal", done: "" },
        ],
        offer: &[
            "A gunner is not a person who kills. A gunner is a person who decides where the line stands.",
            "Stand where I stood. Cut two lines down the shoal, then answer what comes for the mark.",
        ],
        progress: &["The Todak are in the shallows below the pier. Do not step back from the mark."],
        complete: &[
            "You held the line. That is the whole of it, and it is rarer than a good shot.",
            "Take this sigil. When you are ready to learn the turret, come back and I will test your tempo."],
        reward_item: ITEM_TRIAL_LATTICE_30, xp: 4000, flag: "trial_1_30", choices: &[],
    },
    QuestDef {
        id: 3101, race: Race::Atlantean, order: 0, name: "The Anchor and the Anthem", level: 41,
        giver: NPC_LARASATI, turn_in: NPC_LARASATI,
        steps: &[
            StepDef { step: Step::Cast { skill: 1010, count: 1 }, text: "Vent the overpressure into the shoal", done: "" },
            StepDef { step: Step::Cast { skill: 1011, count: 1 }, text: "Net the pier with an Arc Net", done: "The net settles like a patient animal. It will not move, and neither will you." },
            StepDef { step: Step::Kill { mob: MOB_TODAK_BAKAU, count: 8 }, text: "Hold the mark while the net fires", done: "" },
            StepDef { step: Step::Cast { skill: 1012, count: 2 }, text: "Fire two Lattice Lances", done: "" },
        ],
        offer: &[
            "Tempo, emplacement, line. You have the first; now prove you can give up the third for the second.",
            "Vent, net, lance. Do not leave the mark until the shoal is quiet.",
        ],
        progress: &["The turret's credit is yours. Let it work while you keep the line alive."],
        complete: &[
            "You gave up the runner's freedom and kept the promise instead. That is the Lattice's oldest song.",
            "The anchored star is yours. Aim it well; it will outlive us both."],
        reward_item: ITEM_TRIAL_LATTICE_40, xp: 8000, flag: "trial_1_40", choices: &[],
    },
    // ---------------------------------------------------------------- class 2: Forgewright
    QuestDef {
        id: 3002, race: Race::Atlantean, order: 0, name: "The Cracked Vessel", level: 31,
        giver: NPC_MAHES, turn_in: NPC_MAHES,
        steps: &[
            StepDef { step: Step::Cast { skill: 302, count: 1 }, text: "Bloom the ember over the Arca at the fracture", done: "" },
            StepDef { step: Step::Kill { mob: MOB_ARCA_KARAT, count: 4 }, text: "Open four Rusted Arca", done: "" },
            StepDef { step: Step::Channel { node: NODE_FRACTURED_CONDUIT, secs: 8 }, text: "Hold the Fractured Conduit still for eight breaths", done: "The fracture stops screaming. Somewhere below, a spirit exhales." },
        ],
        offer: &[
            "I freed eleven penjaga. The twelfth I broke, and I have spent forty years learning what that means.",
            "Before I lend you a ward, mend something with your own hands. Then stand still and listen to what is left.",
        ],
        progress: &["The Arca carry the fracture's pain. Open them, then hold the conduit without flinching."],
        complete: &[
            "You did not command it to be quiet. You stayed until it was. That is the difference.",
            "Take the vessel sigil. Come back when you can ward a whole line, not only yourself."],
        reward_item: ITEM_TRIAL_FORGEWRIGHT_30, xp: 4000, flag: "trial_2_30", choices: &[],
    },
    QuestDef {
        id: 3102, race: Race::Atlantean, order: 0, name: "The Ward That Remembers", level: 41,
        giver: NPC_MAHES, turn_in: NPC_MAHES,
        steps: &[
            StepDef { step: Step::Cast { skill: 2010, count: 2 }, text: "Greater field-repair twice without moving", done: "" },
            StepDef { step: Step::Cast { skill: 2012, count: 1 }, text: "Raise a Tidewall Lattice", done: "" },
            StepDef { step: Step::Cast { skill: 2011, count: 1 }, text: "Light a Cinder Lattice on the terrace", done: "The ward and the fire share the ground because you chose the seam between them." },
            StepDef { step: Step::Kill { mob: MOB_ARCA_KARAT, count: 6 }, text: "Put six Rusted Arca to rest", done: "" },
        ],
        offer: &[
            "A ward is a promise that someone else will still be standing. A lattice is that promise made into ground.",
            "Mend, wall, light the seam, then finish what the fire could not save.",
        ],
        progress: &["The Arca walk the terraces west of the Hall. Mend before you set the fire."],
        complete: &[
            "You held six lives that were not yours, and you did not cage the seventh.",
            "The wardheart is yours. Wear it when the line breaks, not before."],
        reward_item: ITEM_TRIAL_FORGEWRIGHT_40, xp: 8000, flag: "trial_2_40", choices: &[],
    },
    // ---------------------------------------------------------------- class 3: Aegis Warden
    QuestDef {
        id: 3003, race: Race::Atlantean, order: 0, name: "The Threshold Stance", level: 31,
        giver: NPC_SENA, turn_in: NPC_SENA,
        steps: &[
            StepDef { step: Step::Channel { node: NODE_GATE_KEYSTONE, secs: 10 }, text: "Hold the Gate Keystone for ten breaths", done: "The stone remembers a stance it was carved into. Your knees remember it too." },
            StepDef { step: Step::Cast { skill: 102, count: 2 }, text: "Meet the rush with two Breaker's Arcs", done: "" },
            StepDef { step: Step::Kill { mob: MOB_LAGOON_SKITTER, count: 6 }, text: "Clear the steps", done: "" },
        ],
        offer: &[
            "The dwarapala were not built to guard the Gate. They were built able to leave it, and they stayed.",
            "Stand at the keystone until it knows your weight. Then meet what comes without giving up the step."],
        progress: &["The Yuyu come up the steps in waves. The arc is for the second wave, not the first."],
        complete: &[
            "You did not retreat to fight. You fought from where you stood. That is the stance.",
            "Take the threshold sigil. Return when you can shelter another person, not only a step."],
        reward_item: ITEM_TRIAL_AEGIS_30, xp: 4000, flag: "trial_3_30", choices: &[],
    },
    QuestDef {
        id: 3103, race: Race::Atlantean, order: 0, name: "The Debt of Shelter", level: 41,
        giver: NPC_SENA, turn_in: NPC_SENA,
        steps: &[
            StepDef { step: Step::Cast { skill: 3010, count: 1 }, text: "Raise Bastion Guard", done: "" },
            StepDef { step: Step::Cast { skill: 3011, count: 2 }, text: "Call the shoal onto you with Warden's Roar", done: "" },
            StepDef { step: Step::Cast { skill: 3012, count: 2 }, text: "Answer with two Aegis Crushes", done: "" },
            StepDef { step: Step::Kill { mob: MOB_LAGOON_SKITTER, count: 8 }, text: "Hold the steps until they are quiet", done: "Eight bodies on the stone. None of them got past the step." },
        ],
        offer: &[
            "Shelter is a debt. The question is never whether you will pay it, only who you will let collect.",
            "Guard, roar twice, crush what answers, and hold the steps. I will be watching from the gate.",
        ],
        progress: &["A warden who fights alone is a wall with no city behind it. Hold anyway."],
        complete: &[
            "You made yourself the loudest thing on the stair and kept every blow. The debt is paid.",
            "The shelter sigil is yours. One day you will link with another, and it will mean more."],
        reward_item: ITEM_TRIAL_AEGIS_40, xp: 8000, flag: "trial_3_40", choices: &[],
    },
    // ---------------------------------------------------------------- class 4: Emberblade
    QuestDef {
        id: 3004, race: Race::Garudhar, order: 0, name: "Two Breaths, One Oath", level: 31,
        giver: NPC_BHASWARA, turn_in: NPC_BHASWARA,
        steps: &[
            StepDef { step: Step::Cast { skill: 101, count: 3 }, text: "Open three Rising Cuts", done: "" },
            StepDef { step: Step::Cast { skill: 102, count: 2 }, text: "Answer with two Breaker's Arcs", done: "" },
            StepDef { step: Step::Kill { mob: MOB_ASH_STRIDER, count: 6 }, text: "Hunt the Ash Strider", done: "" },
        ],
        offer: &[
            "A burn is a debt. A cleave is the payment. Most people flinch at the second breath and call it mercy.",
            "Open with the cut, answer with the arc, and do not stop until the ash settles.",
        ],
        progress: &["The Striders run the slopes below the Stone. Burn first; the arc is the answer, not the greeting."],
        complete: &[
            "Two breaths and one oath. You did not flinch.",
            "Take the two-breath sigil. Come back when the brand is in your hand and the cleave is a habit."],
        reward_item: ITEM_TRIAL_EMBERBLADE_30, xp: 4000, flag: "trial_4_30", choices: &[],
    },
    QuestDef {
        id: 3104, race: Race::Garudhar, order: 0, name: "The Verdict in Ash", level: 41,
        giver: NPC_BHASWARA, turn_in: NPC_BHASWARA,
        steps: &[
            StepDef { step: Step::Cast { skill: 4010, count: 1 }, text: "Open with an Ashen Verdict", done: "" },
            StepDef { step: Step::Cast { skill: 4011, count: 2 }, text: "Sweep the boulder line with Firestorm Arcs", done: "" },
            StepDef { step: Step::Cast { skill: 4012, count: 2 }, text: "Close with two Skyfall Cleaves", done: "The second fall lands on burning ground. The debt is paid in full." },
            StepDef { step: Step::Kill { mob: MOB_MAGMA_BOAR, count: 8 }, text: "Break the Magma Boar", done: "" },
        ],
        offer: &[
            "The code is not mercy and it is not fury. It is a debt that arrives on time.",
            "Verdict, firestorm, skyfall. Then finish what the fire could not.",
        ],
        progress: &["Brand first. A cleave on unmarked ground is only a swing."],
        complete: &[
            "You arrived on time and paid in full. Wirakan would have called that wasteful; I call it the code.",
            "The ash verdict is yours. There is no second oath after this one."],
        reward_item: ITEM_TRIAL_EMBERBLADE_40, xp: 8000, flag: "trial_4_40", choices: &[],
    },
    // ---------------------------------------------------------------- class 5: Windrider
    QuestDef {
        id: 3005, race: Race::Garudhar, order: 0, name: "The Updraft", level: 31,
        giver: NPC_JAYANTI, turn_in: NPC_JAYANTI,
        steps: &[
            StepDef { step: Step::Run { points: &[(-80.0, -72.0, 4.5), (-40.0, -72.0, 4.5), (-60.0, -92.0, 4.5), (-60.0, -52.0, 4.5)], secs: 90 }, text: "Run the four safe platforms of the Gliding Rim inside ninety seconds", done: "Wind on all four sides, and the rim still holds you." },
            StepDef { step: Step::Cast { skill: 201, count: 2 }, text: "Land two Piercing Shots at range", done: "" },
            StepDef { step: Step::Kill { mob: MOB_REBEL_CLANSMAN, count: 6 }, text: "Strike the Rebel Clansmen and leave", done: "" },
        ],
        offer: &[
            "I flew messages to Hesperidha the year before it sank. Reach and return; the kill was never the message.",
            "Run the rim in ninety seconds. Then strike from where they cannot follow."],
        progress: &["Keep moving. The platform ring resets if the wind changes and you are late."],
        complete: &[
            "You arrived, you struck, you left. A Windrider is measured by the distance they can still give you.",
            "Take the updraft sigil. Return when you can fall and make it a weapon."],
        reward_item: ITEM_TRIAL_WINDRIDER_30, xp: 4000, flag: "trial_5_30", choices: &[],
    },
    QuestDef {
        id: 3105, race: Race::Garudhar, order: 0, name: "The Long Fall", level: 41,
        giver: NPC_JAYANTI, turn_in: NPC_JAYANTI,
        steps: &[
            StepDef { step: Step::Cast { skill: 5010, count: 2 }, text: "Take two Long Glides", done: "" },
            StepDef { step: Step::Cast { skill: 5011, count: 2 }, text: "Cut the line with two Wind Shears", done: "" },
            StepDef { step: Step::Cast { skill: 5012, count: 2 }, text: "Stormfall twice", done: "Glide, shear, fall. The fall is the shortest path you own." },
            StepDef { step: Step::Kill { mob: MOB_REBEL_CLANSMAN, count: 8 }, text: "Leave eight clansmen on the ground", done: "" },
        ],
        offer: &[
            "Anyone can fall. A Windrider decides where the fall ends.",
            "Glide, shear, fall. Then prove the ground still cannot hold you."],
        progress: &["The clansmen hold the rim. Strike from above and be gone before their line forms."],
        complete: &[
            "You used the whole sky and returned without it costing you. That is mastery, not flight.",
            "The long fall sigil is yours. Wear it when the war makes the air crowded."],
        reward_item: ITEM_TRIAL_WINDRIDER_40, xp: 8000, flag: "trial_5_40", choices: &[],
    },
    // ---------------------------------------------------------------- class 6: Pyre-caller
    QuestDef {
        id: 3006, race: Race::Garudhar, order: 0, name: "The Hearth's Appetite", level: 31,
        giver: NPC_SUTAKA, turn_in: NPC_SUTAKA,
        steps: &[
            StepDef { step: Step::Channel { node: NODE_CRATER_VENT, secs: 6 }, text: "Wake the Little Crater Vent", done: "The vent breathes once, slow and hot, and waits for your answer." },
            StepDef { step: Step::Cast { skill: 302, count: 1 }, text: "Bloom an ember in the vent's mouth", done: "" },
            StepDef { step: Step::Cast { skill: 303, count: 1 }, text: "Lance the line it draws", done: "" },
            StepDef { step: Step::Kill { mob: MOB_SLAG_IMP, count: 8 }, text: "Feed the hearth's appetite", done: "" },
        ],
        offer: &[
            "I speak to my flame before I ask it for anything. It is not a command. It is a feeding.",
            "Wake the vent, set the ground, and lance what the fire drives out of it."],
        progress: &["The imps come from the vent itself. Let the ground do the first half of the work."],
        complete: &[
            "You fed it before you used it. It will remember that longer than the kills.",
            "Take the hearth sigil. Return when you can give a storm its own ground to stand on."],
        reward_item: ITEM_TRIAL_PYRECALLER_30, xp: 4000, flag: "trial_6_30", choices: &[],
    },
    QuestDef {
        id: 3106, race: Race::Garudhar, order: 0, name: "The Fire That Chooses", level: 41,
        giver: NPC_SUTAKA, turn_in: NPC_SUTAKA,
        steps: &[
            StepDef { step: Step::Cast { skill: 6010, count: 1 }, text: "Open the vent with a Pyre Nova", done: "" },
            StepDef { step: Step::Cast { skill: 6011, count: 2 }, text: "Let two Ashfalls answer it", done: "" },
            StepDef { step: Step::Cast { skill: 6012, count: 2 }, text: "Crown the survivors", done: "" },
            StepDef { step: Step::Kill { mob: MOB_SLAG_IMP, count: 10 }, text: "Leave nothing moving in the vent's shadow", done: "The ground is still warm. Nothing in it is breathing." },
        ],
        offer: &[
            "A bound flame obeys. A chosen flame decides. I will not teach the first to someone who wants the second for free.",
            "Nova, ashfall, crown. Feed it before you ask."],
        progress: &["The nova is not shelter. It is the edge of the ground you are willing to give the fire."],
        complete: &[
            "It chose you and you did not make it beg. That is the whole discipline.",
            "The chosen flame sigil is yours. Whatever the war asks of it next, it will answer because it wants to."],
        reward_item: ITEM_TRIAL_PYRECALLER_40, xp: 8000, flag: "trial_6_40", choices: &[],
    },
];

pub fn quest(id: u16) -> Option<&'static QuestDef> {
    QUESTS.iter().chain(TRIALS).find(|q| q.id == id)
}

/// The trial a class can take at this job tier (1 -> Lv30 vocation, 2 -> Lv40 mastery).
pub fn trial_for(class: u16, tier: u8) -> Option<&'static QuestDef> {
    let id = match tier {
        1 => 3000 + class,
        2 => 3100 + class,
        _ => return None,
    };
    TRIALS.iter().find(|q| q.id == id)
}

pub fn first_quest(race: Race) -> Option<&'static QuestDef> {
    QUESTS.iter().find(|q| q.race == race && q.order == 1)
}

/// The quest after `q` in its race's line, if any.
pub fn next_quest(q: &QuestDef) -> Option<&'static QuestDef> {
    if q.order == 0 {
        return None; // trials are standalone: no chapter follows them
    }
    QUESTS
        .iter()
        .find(|n| n.race == q.race && n.order == q.order + 1)
}

/// A quest is playable once it has at least one step (Garudhar chapters 2-6 are placeholders).
pub fn playable(q: &QuestDef) -> bool {
    !q.steps.is_empty()
}

/// Highest character level (owner brief: level 50 for now).
pub const MAX_LEVEL: u32 = 50;

const fn isqrt(n: u64) -> u64 {
    let mut x = 0u64;
    while (x + 1) * (x + 1) <= n {
        x += 1;
    }
    x
}

/// Total XP at which each level starts. Levels 1 to 10 keep the hand-tuned starter curve; from there each step grows with
/// `1100 * (l / 9)^1.5`, so level 50 needs about 330 thousand XP in total (tune with play tests).
pub const XP_TO_LEVEL: [u32; MAX_LEVEL as usize] = build_xp();

const fn build_xp() -> [u32; MAX_LEVEL as usize] {
    let start = [0u32, 100, 260, 500, 820, 1250, 1800, 2500, 3400, 4500];
    let mut t = [0u32; MAX_LEVEL as usize];
    let mut i = 0;
    while i < 10 {
        t[i] = start[i];
        i += 1;
    }
    let mut l = 10u64; // the step from level l to l + 1
    while l < MAX_LEVEL as u64 {
        let step = 1100 * l * isqrt(l * 10_000) / (27 * 100);
        t[l as usize] = t[l as usize - 1] + step as u32;
        l += 1;
    }
    t
}
