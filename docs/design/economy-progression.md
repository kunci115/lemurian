# Economy, bag, stats, skills and jobs (scheme v0.1, owner brief Nov 1)

Status: design only. Nothing here is built yet except the starter armor kit, weapon types and mastery (see weapons.md). Every number is a starting point for balance tests. Names marked (proposal) are open.

## 0. What exists today (so the plan fits)
- Level cap 10 (`XP_TO_LEVEL` has 10 entries), 3 skills per class (18 total), one class resource bar (`RESOURCE_MAX` 100), a free heal "Jamu" (45 s cooldown), a flat inventory of 40 items, equipment slots, weapon mastery, drops of gear only, a `ledger` crate (mint/burn/trade journal, in memory), Postgres saves. No currency, no shops, no consumables, no stamina.
- The cap of 50 needs content that does not exist: mobs, zones and quests above level 10 (section 9).

## 1. Starter pack (once per new character)
Granted by the server when a character is first created (the save row does not exist yet), never on later logins, so it cannot be farmed: first-set armor and weapon (done), plus in the bag: 10 HP Potion (small), 10 FP Potion (small), 30 Kepeng, and a Bag-of-Beginnings note item that explains the controls. Registering an account does not add anything by itself; the pack belongs to the character.

## 2. Bags (owner brief, final)
- The bar has **five bag buttons**, each opens and closes its own bag window. A bag = 25 slots in a 5 x 5 grid. Every new character owns **only bag 1**; bags 2 to 5 are **bought from NPCs** (the locked buttons show a padlock and the price in the tooltip). Maximum 5 x 25 = 125 slots.
- `I` toggles bag 1 (and a second press closes every open bag). Right-click uses or equips, drag moves items between bags, drag onto the vendor sells.
- Bag prices (proposal): bag 2 = 150 kepeng, bag 3 = 600, bag 4 = 2,000, bag 5 = 6,000, sold by the General trader of the first village (bag 2) and of later towns (bags 3 to 5, so they follow the level ladder).
- Stacks: consumables and loot stack to 99 per slot, gear does not stack. 25 slots at the start is tight on purpose: it makes selling loot a real loop and gives the bag purchases value.
- Server: the number of owned bags (1..5) is saved with the character; the item list becomes (id, count) per slot, `slot index = bag * 25 + cell`. Buying a bag is a `Buy` of a bag item (burns kepeng, raises `bags`); auto-pickup fills bags in order and refuses when every owned bag is full ("Your bags are full"), never deleting a drop. Saves migrate from the current flat list (extra items beyond the owned slots stay in bag 1 overflow until sorted, never deleted).
- A bank NPC later.

## 3. HP, FP and Energy
- **HP**: as now (base + per level + gear).
- **FP** (force points, the mana): one universal pool for every skill, 100 at level 1, +4 per level (Lv50 = 296), regenerates 1.5 per second out of combat and 0.6 in combat. It replaces the per-class charge, heat, etc. bars: those are only the old name and number for the same job (a Gunner's "charge", a Pyre-caller's "heat") and cost the player a second thing to watch. With FP every skill simply costs FP, the bar is blue for everybody, and the job's flavour lives in the skills and effects. Decided with the owner (the screen shows HP, FP, Energy top-left).
- **Energy** (stamina): 100. Walking is free. Running costs 12 per second and moves 1.55x faster; at 0 you are forced to walk until 25 is regenerated. Regeneration 10 per second standing, 4 per second walking. Server-owned: the server computes speed from energy, a client cannot run without it.
- **Potions** (consumables, by tier, each with a short shared cooldown of 4 s per kind so potions cannot be chained): HP Potion S/M/L/XL heals 120 / 320 / 700 / 1500 (flat, tuned per level band); FP Potion S/M/L/XL restores 40 / 90 / 180 / 320; Energy Tonic restores 60 energy (a cheap way to keep running). Jamu stays as the free, slow heal.
- **HUD (owner brief)**: the status block is in the **top-left corner** and shows three bars: HP (red), FP (blue), Energy (green-yellow), plus the level and the job name. Over a character's head in the world (yours and other players') **only HP** is shown. Clicking another player or a monster shows **only HP** in the target frame (you cannot read an enemy's or a stranger's FP or energy). `Shift` runs; the hotbar holds skills and potions.

## 4. Skills 1-30 (basic skills with ranks)
- Each basic job has 6 skills unlocked at levels 1, 5, 10, 15, 20, 25 (today 3 per class: Lv1, 4, 8 become 1, 5, 10; three more per class are added).
- **Ranks**: every skill has 7 ranks. Rank 1 on unlock. Rank up needs successful uses on monsters whose level is within -5 and +3 of the character: 30 uses for rank 2, 60 for 3, 100 for 4, 150 for 5, 220 for 6, 300 for 7 (hits on a target, healing a hurt ally, buffing when an enemy is near; empty casts and farming grey monsters give nothing). Each rank adds about +12 percent effect and about +6 percent FP cost, so a trained skill is stronger, not free.
- A character level never limits the rank, only the unlock; "grey" targets (5+ levels below) give no skill training and low XP, so players move up.
- Server: per-character `skill_rank[skill]` and `skill_progress[skill]` saved with the character; the `Skills` message carries the rank; golden tests for the use-counting rules.

## 5. Level Up Job: job 2 at level 30, job 3 at level 40, cap 50
"Level Up Job" is the name of the system (owner choice): a character does not only gain XP, it also trains the way it fights, and the job advances when the training and the story trials are done.

**What trains while you fight.** Every kill with a weapon gives XP and also two kinds of training (both server-side, saved): (a) **weapon mastery** of the weapon type in hand (built already: knife, sword, bow, gun, mace, staff, spear, special) and (b) **skill ranks** of the skills used (section 4). Training counts only on monsters of a fitting level (not grey).

**The first weapon decides the road.** At level 1 a job can use any weapon of its list. By level 30 the weapon type with the most mastery is the character's **combat style**, and the style decides which branch of job 2 is offered. Example: a Windrider who trained spears reaches the Spear branch, one who trained the bow reaches the Bow branch. You cannot reach a branch with a weapon you never trained.

**Trials for Level Up Job 2 (level 30)** at the job master, a quest chain of three trials (each trial is also a story beat; the exact scenes are written per job):
1. **Trial of the Hand**: weapon mastery of the chosen style at least **6** (10 for a branch needing a rarer weapon).
2. **Trial of the Craft**: at least **4 skills at rank 5** or higher (the basic skills you trained most), so the character has really used its job.
3. **Trial of the Road**: a story quest from the job master (kill list plus a short instance fight), ending with the choice of branch among the branches your style allows.

**Level Up Job 3 (level 40)**: the same three trials with higher minimums: mastery **12**, **5 skills at rank 6**, and a harder story quest (a duel against a named rival of the same job).

Because each level already hands out quests, the job trials are placed in the normal quest line (a job quest arrives at levels 28, 29 and 30, then 38, 39 and 40), not as a separate menu, so they feel like story, not a checklist. A "Job" tab in the character window shows the minimums and your progress (for example "Sword mastery 4 / 6", "Skills at rank 5: 2 / 4").

**Respec**: changing the branch later is a costly quest (decided with the owner: possible, not free).

**Job names (not final).** The earlier table of named branches was not right. The scheme now is: the job keeps its name for life and each advancement is a **rank of the same craft**, shown as "<Job> II" and "<Job> III" with the style as a subtitle, for example "Lattice Gunner II - Rail (gun)" and "Lattice Gunner III - Rail (gun)", "Windrider II - Spear". The inventive names (what the people call such a master) are written per job when the job trials are written, in our own setting and from the kingdoms, never real sacred figures. Structure per job: one branch per weapon type the job can use at level 1 (so a job with three weapon types has three branches), which is richer than the fixed two I proposed before.

| Basic job | Weapon types it can train | Branches at 30 |
|---|---|---|
| Lattice Gunner | gun, knife | Gun, Knife |
| Forgewright | mace, gun, knife | Mace, Gun, Knife |
| Aegis Warden | knife (with shield), sword, mace, spear | Shield, Sword, Mace, Spear |
| Emberblade | sword, knife (with shield), spear, special | Sword, Shield, Spear, Special |
| Windrider | bow, knife, spear | Bow, Knife, Spear |
| Pyre-caller | staff, knife | Staff, Knife |

(The earlier specialist roles, mech pilot, bound-flame summoner and siege kit, become skill packages inside these branches, for example the Forgewright Mace branch is the Dwarapala pilot line and the Gunner Gun branch has the cetbang siege skills.)

## 6. Currency: Kepeng
- Name: **kepeng** (Majapahit-era coin). Held as a 64-bit integer in the character save, shown in the bag panel.
- All changes go through the existing `ledger` crate (mint for monster drops and quest rewards, burn for shop purchases and repairs), so every coin has a journal line. A server restart must not lose or duplicate coin; trade and duplicate tests as in the ledger crate.
- Sources: selling loot and gear to NPCs (main), a few kepeng from some monsters, quest rewards. Sinks: potions, gear from shops, skill-rank training fees later, bags 2 to 5, respec, mounts.
- Sell value is lower than buy value (sell = 25 percent of the NPC price for gear, fixed table for loot) so no buy-and-sell loops exist.

## 7. Loot and drops
Each monster has a drop table of rolls (all server side, seeded per kill):
- **Trash loot** (70 percent): items that exist only to be sold (crab shell, glass dust, ember scale, feather, cracked crystal). Each monster family has two or three, with a sell price from about 2 x monster level up to 6 x for a rare variant.
- **Materials** (10 percent): kept for crafting later (not built); sell price low.
- **Consumables** (6 percent): HP and FP potions of the band's tier.
- **Low-tier gear** (5 percent of normal monsters, 100 percent of elites and bosses): armor and weapons of the **first set** (Lv 1-5) and, higher, the matching band set; shown as `Worn`, `Common`, `Fine` quality (changes the stats +0, +10, +20 percent), sells at 25 percent of the buy price, can be equipped if usable.
- **Kepeng** (rare, small purses).
Variety rule: every monster kind has at least four possible drops, at least one that is useful (potion, gear) and at least one that is junk to sell.

## 8. NPC shops
- **Apothecary** (potions: HP, FP, Energy; the band tier unlocks with the area's level; first village sells S and M).
- **Armourer** (cheap first-set armor and basic weapons of every type the people can use; buy price rises with item level, roughly `level^2 x 6 + 20` kepeng; Lv6+ sets are not sold, only dropped or crafted later).
- **General trader**: buys any loot, buy-back list of the last 8 sales (so a mis-click can be undone), sells bags 2 to 5 (see section 2).
- Protocol (append-only variants): client `Buy{seq,npc,item,count}`, `Sell{seq,slot,count}`, `UseItem{seq,slot}`, `Run{seq,on}`; server `Shop{npc, entries[]}`, `Wallet{kepeng}`, `Bag{slots[]}`, `Vitals{hp, fp, energy}` (plus golden tests and C# mirror). Every request is checked: range to the NPC, kepeng, free slot, stack size, level gates.

## 9. Content needed to reach level 50 (the big part)
Today's slice covers levels 1-10 in two starter zones. Each further zone needs about 8 mob kinds, 6 quests, 1 elite, 1 boss, shops. Proposed ladder (names are proposals, each people has a start; later zones are shared):

| Levels | Zone idea | Notes |
|---|---|---|
| 1-10 | Kemuning Reach / Ash Peak Reach (built) | starter villages, first shops |
| 10-20 | Sriwijaya Straits: sunken harbour towns | second shops, bag upgrade, job 1 skills 10-20 |
| 20-30 | Singasari Highland ruins and temple roads | job master for level 30 |
| 30-40 | Majapahit Drowned Capital | job 3 quest at 40 |
| 40-50 | The Lattice Deep and the Dreaming Vein edge | final story arc, level 50 cap |
XP: `xp_to_next = 100 x level^1.55`; normal monster XP about `10 + 4 x level`, elites 5x, bosses 20x; level 50 needs about 3 million in total (about 70 hours with a casual pace, to be tuned).

## 10. Build order (each step is tested and committed)
1. **Bag and vitals**: five bag buttons with one owned bag of 25 slots (the others locked until bought in step 2), stacks, `UseItem`, HP/FP potions, FP as the universal pool, Energy and running, starter pack at creation, HUD bars and the grid bag panel (`I`). Server tests: stack rules, potion cooldown, energy rules, starter pack granted once, save migration.
2. **Currency and shops**: kepeng in saves and ledger, loot tables with junk and low-tier gear, Apothecary/Armourer/General trader NPCs in both villages, Buy/Sell/buy-back, sell values. Tests: coin conservation, no negative balance, range and slot checks, sell < buy.
3. **Skill ranks and 6 basic skills per class** (levels to 30 mapped on existing content with temporary scaled mobs).
4. **Levels to 50 and job 2/job 3** (job masters, branch skills; weapon table update).
5. Zones and quests for 10-50 (a long content track, in the order above).

## 11. Decisions
Decided (owner, Nov 1): FP replaces the class bars, HUD as in section 3, bag layout and prices as in section 2 (changeable later), job 2/3 changeable through a costly quest, job advancement gated by weapon mastery and skill ranks plus quests ("Level Up Job"), currency name kepeng.
Open: the final job names per advancement (section 5), the exact mastery and rank minimums after balance tests, and whether energy comes in the first build step (recommended yes).
