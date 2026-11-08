# Race looks (from our own lore)

The bar for how finished a character should look (face, hair, layered armor, posture) is set by us. Race designs come from `docs/lore/world-bible-v0.1.md` section 3. Owner rule: race designs must be our own, never copied from another game.

| Race | Source description | Body and face | Signature marks | Color story |
|---|---|---|---|---|
| Atlantean (the Forged) | tanned and bronze, gilt crystal implants, sleek armor | ordinary human build, composed noble bearing | thin gold-crystal implants at temple/collar/hands, cyan Lattice glow in the veins of the hands | bronze skin, gold, deep teal cloth |
| Garudhar (the Highborn) | stronger build, feather-like mane or wing-crests, ember-lit eyes | broad shoulders, heavier frame, strong jaw | hair worn as a feathered mane or crest (hornbill black/white/red), ember-orange eyes, soot-dark skin tone variants, iron wrist and arm bands | warm brown skin, red-black-white feathers, ember orange |
| Lemurian (the Resonant) | pale blue-silver skin, crests, bioluminescent markings, long slender frame | tall slender, calm face, large soft eyes | head crests (fin-like, not elf ears), glowing marks along cheeks/arms that pulse when they sing, shell and pearl ornaments | pale blue-silver, sea-glass green, pearl white |
| Nagari (the Deepwarden) | serpentine deep-sea people, bioluminescent organs, living coral armor | humanoid with scaled forearms/neck, slit-pupil eyes | scale patches, coral growths, venom-green glow | deep green-teal, coral pink |

## Consequences for the game
- The procedural "forge-born iron" Garudhar body contradicts the lore and is retired. Garudhar are human-built highlanders with crests and ember eyes.
- Elf-style long ears are not used for Lemurians: crests and glow marks instead.
- Pipeline for each race: model in VRoid Studio (colors, hair, eyes, accessories), export VRM to `client/Assets/StreamingAssets/Characters/<Race>_<Gender>.vrm`, load through `VrmBody`.
- Specialist job flavor (Dwarapala mech pilot, Gema-caller, Pyre Sapper) stays in `docs/design/specialist-jobs.md`; those role ideas are written in our own setting.

## Technology level (owner correction, Nov 1)
Both peoples are highly advanced. Primitive dress is only the Lv 1-5 starter kit. From Lv 6 the armor is alloy plate with glowing conduits (Atlantean: pearl/gold alloy, cyan Lattice light; Garudhar: volcanic black alloy, ember seams, forged heat fins). A new set every 5 levels.

