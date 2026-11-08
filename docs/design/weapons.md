# Weapons (brainstorm, v0.1)

Owner brief: knife (1 hand, may carry a shield), sword (2H), bow (2H), gun (2H), mace (2H), staff (2H, for force/caster classes), plus one special 2H weapon per people. Shield only with a knife.
Look rule: every set follows the armor tiers (new set every 5 levels; early weapons are plain, later ones are advanced tech). Names and designs come from our lore.

## 1. Weapon types

| Type | Hands | Range | Rhythm | Role | Nusantara model |
|---|---|---|---|---|---|
| Knife | 1 (+shield) | 2 m | fastest | defense, counters, parry; only type that allows a shield | keris, badik, kerambit |
| Sword | 2 | 2.5 m | medium | steady melee damage, cleave | pedang, klewang, mandau (Garudhar) |
| Bow | 2 | 14 m | slow, charge | long-range crit, kiting | busur and panah (Dayak, Bugis) |
| Gun | 2 | 12 m | medium | reliable ranged, tech scaling | lela, istinggar, cetbang (Majapahit cannon) as rail guns |
| Mace | 2 | 2.2 m | slow, heavy | stun and knock-back, armor break | gada |
| Staff | 2 | 10 m (spell) | skill-led | boosts skills, mana, heals; the force weapon | tongkat with crystal or hornbill head |
| Special | 2 | per people | unique | one signature mechanic (below) | see section 3 |

Rule of thumb: the weapon sets the basic attack (range, speed, damage curve); the class sets the skills. A class can equip only the types in its list.

## 2. Shield rule
- Shield slot is valid only while a knife is equipped.
- Equipping a 2H weapon while wearing a shield moves the shield back to the inventory (server decides, client shows the notice).
- Shield stats scale with the same 5-level tiers. Early shields are plain (talawang board, round buckler); later ones are energy shields (glowing rim, alloy face).
- Knife + shield is the dedicated tank kit (Aegis Warden line); the Emberblade can also run it.

## 3. Special weapons per people (2H) - candidates
Atlantean (the Forged, crystal tech):
1. **Cakra Lattice**: two bladed discs tethered to the wrists by Lattice light, thrown and recalled. Mid-range, hits twice on the way back. Pairs with the Majapahit sun-cakra motif. (recommended)
2. **Dwarapala Maul**: a mech-pilot's gauntlet-maul powered by a core; very slow, huge shockwave. Ties to the Dwarapala specialist job.
3. **Tombak Vein**: a lance that drains the Vein crystal for lightning on thrust.

Garudhar (the Highborn, pyre and wind):
1. **Kipas Api**: a pair of steel war fans (one in each hand) that fan flame; wide cone, wind knock-back, fast. (recommended)
2. **Pyre Glaive**: curved polearm, forge-heat afterburn on hit.
3. **Sumpit Bara**: blowpipe firing ember darts (Dayak blowpipe, ranged, damage over time).

Lemurian (later): **Kecapi Resonant**: a plucked zither played as a weapon; chords heal allies or shatter enemies. Nagari (later): **Sirip Naga**: a pair of coral fang-blades that poison.

## 4. Who can use what (slice classes)
| Class | Types |
|---|---|
| Rail Gunner (1) | gun, knife |
| Forgewright (2) | mace, gun, knife |
| Aegis Warden (3) | knife + shield, sword, mace |
| Emberblade (4) | sword, knife + shield, Garudhar special |
| Windrider (5) | bow, knife, Garudhar special |
| Pyre-caller (6) | staff, knife |
Atlantean special (Cakra Lattice): Gunner and Forgewright. Garudhar special (Kipas Api): Emberblade and Windrider.

## 5. What it takes (implementation plan)
Server: add `weapon_type` to gear items (protocol: append to `ItemInfo`, append-only), class proficiency table in `content`, equip validation (type allowed for class, shield only with knife, 2H clears shield), basic attack range and speed by type. Client: two-hand holding poses per type (gun: left hand on the fore-grip; bow: left arm out, right draws; staff and mace: both hands on the shaft; sword: two-hand diagonal), weapon meshes per type per tier (MeshKit), new icons. Tests for every rule above.

## 6. Open choices for the owner
- Confirm or change the special weapons (recommended: Cakra Lattice, Kipas Api).
- Should the Rail Gunner keep a knife as a back-up, or be gun only?
- Should shields also be allowed with the staff for a support-tank? (default: no, per owner rule)

## 7. Owner decisions (Nov 1) and what is built
- Anyone can wield any weapon at low level. Higher sets need weapon MASTERY in that type, trained only by kills made with that type in hand (points = mob level, x3 for elites and bosses; level = floor(sqrt(points / 10))). The first set (Lv 1-5) is open to all; Lv 6-10 needs mastery 3; Lv 11+ needs mastery 7. Specialising in one weapon therefore keeps the other types untrained.
- Skills stay tied to the basic job (class); the weapon changes the basic attack and the gear bonuses.
- Shield only with a knife; a two-handed weapon puts the shield back in the pack; unequipping the knife also drops the shield.
- Built: server (`weapon_type`, mastery, rules, protocol `Mastery` message and `ItemInfo.wtype`, 65 gameserver tests), client mastery bars in the equipment panel (C), seven weapon models per people and tier (`WeaponKit.cs`), two-handed arm pose, stance toggle (button under the camera box or key X: relaxed hides weapon and shield, combat draws them; casting or attacking draws automatically), palm-anchored grips with finger curl on VRM hands.
- Basic attack by type (`gear::basic_attack`): knife 3 m / 0.5 s / 55 %, sword 3.5 m / 0.8 s / 95 %, bow 14 m / 1.2 s / 110 %, gun 12 m / 0.8 s / 90 %, mace 3.2 m / 1.5 s / 150 %, staff 10 m / 1 s / 70 %, special 6 m / 0.7 s / 85 %; bare-handed keeps 8 m / 1 s / 80 %. Tested (reach differs by weapon).
- Two-handed grips: every two-handed weapon has a `Grip2` anchor and the left arm is solved with a two-bone IK toward it (`ActorAnim.LateUpdate`, VRM bodies only), left fingers curl too.
- Stance is shared: `ClientMsg::Stance{seq, relaxed}` (variant 10) sets `Player.relaxed`; the server puts it in bit 3 of the weapon look byte (type in bits 0-2), so other players see weapons put away without a snapshot format change; the client keeps the body when only that bit changes. Tested (67 gameserver tests, 21 Unity tests).
- Not built yet: weapon icons, hand-orientation matching on the second grip, real mastery persistence (mastery resets on relog).

## 8. Two-handed holds, stance and effects (Nov 1)
- Two-handed weapons (sword, bow, gun, mace, staff) and the knife are mounted on a `WeaponRig` in front of the chest (VRM bodies); both arms are solved by two-bone IK onto the weapon's grips (bow: left hand on the grip, right hand on the string). Knife + shield: the shield hangs in front of the chest and the left hand holds its grip.
- Fighting stance (kuda-kuda): while a rig weapon is drawn the legs open (front foot forward, back foot back), knees bend and the hips drop; weaker while moving. Owner direction: wide low stance, shield held large in front of the chest, glowing weapon, rune ring on the ground.
- Effects: sword and mace blade trails, muzzle flash and a bolt for guns (bigger for the launcher), arrow bolt for bows, shockwave ring for maces, a flare at the staff stone; ground rune ring under the feet; blade/stone aura on sets 2 and up; Surya-sun head on staffs of set 2 and up; heavy launcher (cetbang) gun for the top sets.
- Reference ideas not built: spear (owner showed a spear pose; ask whether to add "tombak" as a 7th type), weapon-specific hit sounds.

## 9. Spear added (Nov 1, owner approved)
- Seventh type, "Tombak" (spear): index 6, Special moves to 7 (`WT_COUNT` = 8). Atlantean "Tombak Lattice", Garudhar "Tombak Api". Basic attack 5 m / 0.7 s / 100 % (reach between sword and bow). Two-handed; mastery rules as the other types.
- Weapon look byte encoding (changed when the ten-set ladder arrived): bits 4-7 = set tier + 1 (1..=10), weapon type in bits 0-2, bit 3 = relaxed stance. Ten sets per people need four bits, so the family id is no longer sent; the client rebuilds it as `tier * 2 + people` (`Character.Fam`). Armor slots use the same high nibble; their low nibble is free for the upgrade grade later.
- Spear model: long shaft, leaf head, red tassel (rumbai), aura on sets 2 and up; thrust animation with blade trail and a short bolt at the tip. Class proficiency table from section 4 still to be updated (which jobs may use spears: suggestion Emberblade, Aegis Warden, Windrider).

