# Equipment System (paper doll)

Status: implemented (2026-11-02/03) except drag-and-drop. The worn 11 slots drive every stat and the look; upgrades
and grades are in `docs/design/equipment-upgrades.md`; the Penjaga spirit slot, kept beside the eleven and never
worn, is in `docs/design/spirit-slot.md`; the client equipment sheet, inventory and tooltips read the server's
`Equipment`/`Grades`. This file stays as the slot/rule reference.

## Slots (11)
| Slot | Count | Notes |
|---|---|---|
| Head | 1 | helmet, crown, headdress |
| Upper | 1 | body armor ("baju") |
| Lower | 1 | pants / skirt ("celana") |
| Gloves | 1 | |
| Boots | 1 | ("sepatu") |
| Weapon | 1 | main hand; class-specific type (rail carbine, mandau, staff...) |
| Shield | 1 | **only warrior-archetype classes** (Aegis Warden, Emberblade). Ranged/caster classes cannot equip one |
| Ring | 2 | ("cincin") |
| Amulet | 2 | ("amulet") |

Twelfth, unworn slot: the Penjaga / fire-bond spirit, bound into the mustika rewards; see `docs/design/spirit-slot.md`.
Its bond also feeds the per-job spirit kits in `specialist-jobs.md`.

## Rules
- An item has: slot, level requirement, allowed classes (or "any"), stats (max HP, damage, defense, resource), and a look (mesh/tint id) shown on the character.
- Bonuses come only from **equipped** items, not from items merely carried: `Player::worn()` walks `equipment` and
  `equip_grades`, so a piece in the bag adds nothing.
- Equip and unequip are server-validated intents (`Equip`, `Unequip`); the server owns the equipment state and tells
  the client with `Equipment` plus recomputed stats in `SelfState`.
- Set bonuses (2/3/5 pieces of the same kingdom set) are implemented: they apply after upgraded stats are summed.
  Item families use the Indonesian-kingdom themes: Kutai, Tarumanagara, Sriwijaya, Singasari, Majapahit, Gowa.
- Upgrade gems and the Auric-Vein economy attach to equipment later.

## Visual plan
The character is built from modular parts so each equipped item is visible: helmet, torso, pelvis, gloves, boots, weapon, shield, shoulder pieces. Each slot has a few looks per race (Atlantean bronze-and-crystal, Garudhar ash-and-ember) and a tint per item tier.
