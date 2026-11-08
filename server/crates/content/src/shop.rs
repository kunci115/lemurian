//! Trader stock. Both starter villages have one trader that is apothecary, armourer and general store at once.
//! Stock: potions and tonics, bags 2 to 5, and the first (Lv 1-5) set of the trader's people: armor, a shield and one weapon of each type.
//! Higher sets are not sold: they drop from monsters. A trader pays 25 percent of the asking price (see `story::sell_price`).

use crate::gear;
use crate::Race;
use crate::story;

pub struct Entry {
    pub item: u32,
    pub price: u32,
}

pub fn is_job_master(npc: u16) -> bool {
    npc == story::NPC_WIRAGUNA || npc == story::NPC_TARINI
}

pub fn is_trader(npc: u16) -> bool {
    matches!(npc, story::NPC_SARIMAH | story::NPC_RANGGA | story::NPC_KEMALA | story::NPC_BASKARA)
}

/// The two Vein-smiths who perform attunement. They keep a stock of Mustika Grain and open the shop with it.
pub fn is_pande(npc: u16) -> bool {
    matches!(npc, story::NPC_WREDA | story::NPC_KARUNA)
}

fn people(npc: u16) -> Race {
    if npc == story::NPC_RANGGA || npc == story::NPC_BASKARA {
        Race::Garudhar
    } else {
        Race::Atlantean
    }
}

pub fn stock(npc: u16) -> Vec<Entry> {
    if is_pande(npc) {
        return story::item(story::MUSTIKA_GRAIN)
            .map(|d| vec![Entry { item: d.id, price: d.price }])
            .unwrap_or_default();
    }
    if !is_trader(npc) {
        return Vec::new();
    }
    let mut out = Vec::new();
    for id in [story::POTION_HP_S, story::POTION_HP_M, story::POTION_FP_S, story::POTION_FP_M, story::TONIC_ENERGY] {
        if let Some(d) = story::item(id) {
            out.push(Entry { item: id, price: d.price });
        }
    }
    for (i, price) in story::BAG_PRICES.iter().enumerate() {
        out.push(Entry { item: story::BAG_ITEM_BASE + 1 + i as u32, price: *price });
    }
    if let Some(fam) = gear::FAMILIES.iter().find(|f| f.race == people(npc) && f.tier == 0) {
        // head, upper, lower, gloves, boots, shield
        for k in [0usize, 1, 2, 3, 4, 5] {
            let id = gear::item_id(fam.id, k);
            if let Some(d) = story::item(id) {
                out.push(Entry { item: id, price: d.price });
            }
        }
        for wt in 0..gear::WT_SPECIAL {
            let id = gear::weapon_id(fam.id, wt);
            if let Some(d) = story::item(id) {
                out.push(Entry { item: id, price: d.price });
            }
        }
    }
    out
}

pub fn price_of(npc: u16, item: u32) -> Option<u32> {
    stock(npc).into_iter().find(|e| e.item == item).map(|e| e.price)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn both_pandes_sell_one_mustika_grain_and_open_no_other_stock() {
        for npc in [story::NPC_WREDA, story::NPC_KARUNA] {
            assert!(is_pande(npc), "both Vein-smiths attune");
            assert!(!is_trader(npc), "a Pande is not a general trader");
            let stock = stock(npc);
            assert_eq!(stock.len(), 1, "the Pande's shelf holds one thing");
            assert_eq!(stock[0].item, story::MUSTIKA_GRAIN);
            assert_eq!(stock[0].price, 120);
            assert_eq!(price_of(npc, story::MUSTIKA_GRAIN), Some(120));
        }
    }

    #[test]
    fn a_pande_sits_in_each_starter_outpost() {
        let reach = crate::zone::KEMUNING.npcs;
        let peak = crate::zone::ASH_PEAK.npcs;
        assert!(reach.contains(&story::NPC_WREDA), "Atlantean Pande in Kemuning Reach");
        assert!(peak.contains(&story::NPC_KARUNA), "Garudhar Pande in Ash Peak Reach");
        assert!(story::npc(story::NPC_WREDA).is_some() && story::npc(story::NPC_KARUNA).is_some());
    }
}
