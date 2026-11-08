# Attire Research: Authentic Nusantara War Dress

Purpose: ground the equipment visuals and item names in what the old kingdoms actually wore, so Lemurian gear reads as Indonesian and not generic fantasy.
Each claim is marked **[S]** (found in a source, linked) or **[K]** (general knowledge, not verified in this pass: treat as plausible, check before leaning on it).

## What the sources say
- **Kawaca** [S: [Wikipedia: Kawaca](https://en.wikipedia.org/wiki/Kawaca)]: Old Javanese war attire from Sanskrit *kawaca*. Described as a metal breastplate for high-ranking soldiers, a long tube-like piece of cast copper, or possibly jacket-shaped; royals in the Kakawin Ramayana wear gold-plated armor. A Singhasari statue shows armor of assembled plates. Royals also wore the *padaka* (collar, medallion or breastplate) and the *karambalangan* (girdle or plastron). Borobudur shows a sleeveless cuirass closed in front.
- **Siping-siping** [S: [Wikipedia: Siping-siping](https://en.wikipedia.org/wiki/Siping-siping)]: a short sleeveless jacket of scale-shaped plates (brass in some texts; also buffalo hide studded with small shell discs). Proven warriors wore jackets decorated with shell discs. **Golden versions** appear for the Majapahit party in the *Kidung Sunda*; Sundanese elite troops at the 1357 Bubat wore it; Panataran temple reliefs show scale-armored warriors. A horn variant imitates pangolin scales.
- **Baju rantai** (chain mail) [S: [Wikipedia: Baju Rantai](https://en.wikipedia.org/wiki/Baju_Rantai), plus a Unhas museum paper]: *waju rante* in the Kidung Panji Wijayakrama-Rangga Lawe; a copper-lead alloy chain garment; used by soldiers and nobles of the Bone and Gowa kingdoms in South Sulawesi.
- **Levy troops** [S]: most Javanese forces were temporarily conscripted commoners led by the warrior and noble castes, so ordinary soldiers are often shown plain and unarmored. Our tier 0 gear (cloth, no plate) is therefore historically right.
- **Dayak** [S: Singapore Roots collection and Dorotheum entries]: rattan-woven war helmets with hornbill feathers at the back and sometimes a red-wrapped rim; the **talawang** shield is long, slightly curved wood covering the warrior from head to knee, with hornbill imagery; **mandau** is a straight-edged war blade with hilt of antler, bone or hardwood, decorated with fur, feathers and talismans; beads and feathers mark rank.
- **Keris** [S: Pitt Rivers Museum and dealer catalogues]: wavy blade (*luk*; 3, 7, 9, 11, 13 seen), pattern-welded *pamor* (named patterns such as *beras wutah*, *ujung gunung*), carved hilt (*ukiran*; Garuda or crouching "jawa demam" figures), wooden sheath (*warangka*) with a ring collar (*mendak*), often wound with cane.
- **Shield and helmet names** [S, names only]: *katapu*, *paseki*, *takula tofao* helmets; *salawaku*, *cakalele*, *kliau*, *peurise* shields; a small round brass Acehnese shield with star-shaped knobs.
- **Sundanese guards** [S]: fine trousers (*lancingan*) in the Kidung Sunda.
- **Headcloths** [S, existence only]: turbaned (*bersorban*) figures appear on Singasari and Majapahit temple reliefs; "hatted figures" in East Javanese reliefs include warriors, commoners and nobles.

## General knowledge to treat as plausible [K]
- Majapahit's banner *Gula Kelapa*: red over white; eight-rayed **Surya Majapahit** sun emblem.
- Sundanese *iket* headcloth and the *kujang* blade (Tarumanagara/Sunda region). Purnavarman's footprints on the Ciaruteun inscription (Tarumanagara). Kutai's *yupa* inscriptions.
- *Songket* gold-thread cloth of the Palembang (Sriwijaya) tradition; Bugis silk sarong *lipa sabbe*; *phinisi* boats; *badik* knife of Bugis/Makassar.
- Singasari's *dwarapala* guardian statues. Balinese black-and-white *poleng* check cloth.

## Design decisions (what the game uses)
Six item families, three level bands per race. Colors are chosen from the sources above (gold, copper, brass, buffalo-hide brown, shell white, red wrap, hornbill black and white).

| Band | Levels | Atlantean (tech, gilded) | Garudhar (nature, ember) |
|---|---|---|---|
| 0, levy | 1-3 | **Tarumanagara**: undyed cloth, iket headcloth, lancingan trousers, cord wraps, river sandals, round buckler. Bronze and crystal trim only. | **Kutai**: bark-cloth and rattan, hornbill-feather rattan helm, red-wrapped rim, talawang shield, beads. |
| 1, scale | 4-7 | **Sriwijaya**: brass scale jerkin with gold thread, songket kilt, gilded helm, naval boots, round brass shield. | **Singasari**: siping-siping scale jerkin with shell discs, scale helm, buckler, dwarapala amulet. |
| 2, noble | 8-10 | **Majapahit**: golden siping-siping and kawaca breastplate, red-and-white (gula kelapa) sash, gilded crown-helm, Surya Majapahit shield, padaka medallion. | **Gowa**: copper-lead chain mail (baju rantai), mail coif, iron targe, silk sarong, phinisi amulet. |

Weapons by class keep their cultural form: keris-bladed rail carbine for Gunners (wavy luk blade under the barrel), mandau (Emberblade), kujang-like crescent blade (Windrider), staff with hornbill carving (Pyre-caller), wrench-mallet (Forgewright), mace and talawang (Aegis Warden).

## Mesh rules (for the procedural kit)
- Armor is built from lathe (surface of revolution), rounded-box and tapered-limb meshes with smooth normals, not raw primitives.
- Scale armor uses a repeating overlapping scale pattern (instanced small curved plates), chain mail uses a fine tiled normal pattern via texture, kawaca is a smooth tube plate with a gold rim.
- Every family has its own palette: Kutai (rattan tan, bark brown, hornbill black/white, red wrap); Tarumanagara (undyed linen, indigo, bronze); Sriwijaya (brass, gold thread, deep blue); Singasari (hide brown, shell white, stone grey); Gowa (steel grey, copper, silk crimson); Majapahit (gold, red, white).

Sources: [Kawaca](https://en.wikipedia.org/wiki/Kawaca), [Siping-siping](https://en.wikipedia.org/wiki/Siping-siping), [Baju Rantai](https://en.wikipedia.org/wiki/Baju_Rantai), [Pitt Rivers keris records](https://odp-test.prm.ox.ac.uk/item/prm-object-124006/wavy-bladed-damascened-keris-1-with-carved-wooden-hilt-of-jawa-demam-type-also-called-garuda-with-wooden-sheath-2-chape-missing-lm-6-3-2007), [Singapore Roots collection](https://www.roots.gov.sg/collection-landing/listing/1074012).
