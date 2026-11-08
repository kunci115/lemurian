# Item instances

Status: implemented 2026-11-03 on server, save and client (wire v11; v7 saves dropped from the read window).
Blocks player trading, which is the next step; fixes the duplicate-grade bug on load. The staged work landed in an
offline mirror while the GM quest matrix owned the build tree, then merged; tests named under **Tests** are green.

## The problem

Today a bag entry is `ItemStack { id, count, grade }` (`server/crates/gameserver/src/world.rs`) and `id` is the
*definition* id from `content::gear`/`content::story`. Worn gear is a parallel array of definition ids plus one
grade per slot (`equipment: [u32; EQUIP_SLOTS]`, `equip_grades: [u8; EQUIP_SLOTS]`). Three places already trip on
that:

1. **Save/load loses which copy is which.** `store::SaveData.items` is `Vec<(u32 id, u32 count, u8 grade)>` and
   `equipment` is `Vec<(u32 id, u8 grade)>`. If a character owns two copies of one definition with different grades,
   on load the first matching entry is taken and the two copies effectively share a grade.
2. **The client cannot name a bag piece.** `ClientMsg::Equip { item }` and `ClientMsg::Attune { place, index }`
   address a piece by definition id or by list index. Index is stable only because the client and the server hold the
   same order; any re-sort, split or trade breaks the correspondence. `HudBags` already searches worn pieces with
   `foreach (var it in s.Items) if (it.Id == s.Equipped[i]) … break;`, which picks the first copy, not the worn one.
3. **Trading needs identity.** The roadmap wants a trade window. Moving "one of these two identical swords" requires
   an id that survives the move; definition ids cannot express it, and `ledger` cannot journal which physical piece
   changed hands.

## The model

Give every bag entry an **instance id**: a `u32` unique within the character, never 0.

- Every entry gets a uid when it first enters the bag (starter kit, drop, quest reward, shop purchase, ledger
  mint), stackable or not. A stack keeps its uid while it exists: filling it, splitting it (a split mints a new
  uid) and moving it preserve identity, so `UseItem` and `Sell` can address any slot by uid, not by a position
  that shifts when an earlier stack empties.
- Non-stackables are one-per-entry; that is where identity matters (grades, trade). For stacks the uid is only
  addressing: a trade mints a fresh uid at the receiver for the moved count.
- `uid` is **per character**, allocated from a monotonically increasing counter in the character's
  `Player` struct (`next_uid: u32`). A trade to another character assigns the receiver a fresh uid; the journal line
  names `(giver uid, receiver uid, definition id)` so both halves are auditable without a global id space.
- Worn gear keeps `equipment: [u32; EQUIP_SLOTS]` as definition ids (every combat, look, set and job path keeps
  reading it unchanged) and gains a parallel `equip_uid: [u32; EQUIP_SLOTS]` naming the bag entry that is worn.
  `equip_grades` stays where it is. This is the low-risk shape: identity reaches the save, the wire and the UI,
  while the hot combat paths do not change at all. `equipment` and `equip_uid` move together; an invariant checked
  in tests is `equip_uid[i] == 0 || bag[uid].id == equipment[i]`.

`grade` moves conceptually from the stack to the instance. A stack of one item is still a stack, so the field can
stay where it is; the invariant is "grade belongs to a uid-identified entry".

## Wire changes (`protocol`, mirrored in `Protocol.cs`)

- `ItemInfo` gains `uid: u32` after `id`. Golden-bytes test updates in `server/crates/protocol` and
  `client/Assets/Tests/CodecTests.cs` in the same commit.
- `ClientMsg::Equip { item }` carries a uid.
- `ClientMsg::Unequip { slot }` already addresses a slot; unchanged.
- `ClientMsg::Attune { npc, place, index }` becomes uid-addressed: `Attune { npc, uid }`. The uid alone finds the
  piece whether it is worn or in the bag (a worn piece's slot is found by scanning `equipment`), so `place` and
  `index` both go.
- `ClientMsg::UseItem` becomes `{ uid }` and `Sell` becomes `{ npc, uid, count }`: an index shifts when an earlier
  stack empties. `MoveItem { from, to }` may keep positions because it swaps whole stacks and the uid travels
  inside the stack.
- Bag ordering messages, if any, move uids rather than indexes. (Today order is client-side display only, so this
  is a rename, not a new message.)
- `ServerMsg::Inventory` and `ServerMsg::Grades` carry uid where they carry a piece.

No protocol version negotiation exists; this is a breaking change, acceptable while the only clients are ours and
the bot.

## Server changes

- `ItemStack` gains `uid: u32`. Every `items.push` site allocates one; the list is small and the allocation is
  `self.next_uid += 1`. Construction sites (`world.rs`): starter kit `692`, `693`; save restore `775`; dev kit
  near `660-690`; `add_item_why` `1833`; plus one test helper.
- All lookups that mean "the piece the player means" (`equip`, `unequip`, `attune`, `sell`, `use`, spirit vessel
  binding, gear comparison helpers) resolve uid → index once, then reuse the index.
- `equipment` keeps definition ids; `equip_uid` is the identity beside it. The look cache, set bonuses and mastery
  paths are untouched. The bag copy takes the grade back on unequip through `equip_uid`, never through "first entry
  with this definition".
- The server keeps its existing index/definition entry points (`equip(def, auto)`, `use_item(index)`,
  `sell(index, count)`, `attune(place, index)`) for auto-equip and tests; the wire handlers gain uid wrappers
  (`equip_uid`, `use_item_uid`, `sell_uid`, `attune_uid`) that resolve the uid to an index once and then call the
  same core. New code must use the wrappers.
- Save format bumps `SAVE_VERSION` from 10 to 11:
  `items: Vec<(u32 def, u32 count, u8 grade, u32 uid)>`, `equipment: Vec<(u32 def, u32 uid, u8 grade)>`, plus
  `next_uid: u32`. A version-10 save assigns uids in list order and pairs each worn definition with the first
  unclaimed bag entry of that definition. The store keeps a four-version read window, now 8, 9, 10, 11: the
  version-11 arm was added and version 7 dropped when the window moved. Every older layout is read by assigning
  uids in list order (`next_uid` starts at 1), which is exactly the migration: every old piece becomes a distinct
  instance, so two identical swords stop sharing a grade. `store::SaveV8/9` remain and `SaveV10` was added;
- Drop/quest/shop paths mint with a uid in the same function that mints the ledger entry, so a rollback of one
  implies the other.
- `botclient` probe prints `uid` beside each piece so a restart comparison can prove grades stayed on their pieces.

## Client changes

- `ItemInfo` gains `Uid`; `GameState.Items` stays a list (display order), and worn slots hold uids.
- `HudBags` resolves a worn slot by uid; the "is this bag piece worn" test compares uids, not definition ids.
- Tooltips compare definitions (unchanged) but the attunement strip, drag and drop and `EquipItem` send uids.
- `GradeSheen`, `SetBonus` and icon code read the definition that a uid resolves to.

## Tests

Server (`gameserver` and `store`):

1. Two copies of one definition with different grades survive save → load with the grades still on the right uids.
2. Equipping one copy moves exactly that uid into the slot; the other stays in the bag.
3. Attuning a worn piece raises only the worn uid's grade; the bag copy stays +0.
4. Selling one copy removes that uid and leaves the other untouched.
5. A version-10 save loads with distinct uids and `next_uid` above every assigned uid.
6. Ledger journal for a sale names the uid; replaying the same sale request is idempotent by uid, not by definition.

Client (`client/Assets/Tests`):

7. Codec golden bytes for `ItemInfo` with a uid.
8. A worn slot resolves to the correct duplicate after a reorder.

Landed as: `store::tests::duplicate_definitions_keep_their_own_grade_through_a_save`,
`store::tests::version_ten_saves_load_with_distinct_uids_and_a_paired_worn_slot`,
`world::tests::equipping_a_duplicate_moves_only_that_uid`,
`world::tests::attuning_a_worn_duplicate_raises_only_its_uid`,
`world::tests::selling_one_duplicate_leaves_the_other_untouched_and_a_replay_sells_nothing`,
`world::tests::duplicate_grades_survive_save_and_restore_on_the_same_uids`,
`Lemurian.Tests.UidTests` (client, EditMode). The old definition-id entry points (`equip`, `use_item`, `sell`,
`attune(place, index)`) stay for auto-equip and tests; the wire handlers are `equip_uid`, `use_item_uid`,
`sell_uid`, `attune_uid`.

## Migration and sequencing

1. Protocol + `ItemStack.uid` + server resolution by uid (no behaviour change for single-copy characters).
2. Save v11 and the version-10 reader.
3. Client `Uid` plumbing and `HudBags` uid comparisons.
4. Delete the definition-id compatibility helpers only after the bot line still passes end to end
   (`tools/questrun.sh`) and a restart probe shows grades on the right pieces.
5. Trade window last: it needs every step above and is where the identity finally pays.

## Touch points (mapped 2026-11-03)

- `ItemStack` construction: 9 production sites (starter kit x3, save restore, dev kit x4, `add_item_why`) plus one
  test helper (`world.rs:5226`).
- `world.rs` identity lookups that break on duplicates (verified 2026-11-03): `equip` at `2130` resolves the
  incoming copy and the outgoing piece by definition id (`2192`, `2204`, `2210`); `unequip` at `2243` writes the
  bag grade back by definition id (`2256`, `2266`); `sell` at `2021` refuses a worn piece with
  `equipment.contains(&id)` (`2034`); `attune` at `2666` resolves a bag copy by list index (`2688`) and writes
  after grain is burned (`2762`); `use_item` at `1857` addresses by list index. Each becomes "resolve uid once,
  then reuse the index".
- Wire: `Equip {item}`, `UseItem {slot}`, `Sell {npc,slot,count}`, `Attune {npc,place,index}`; `Equipment {slots}` and
  `Grades {bag}` need the worn uid / per-entry correspondence. Goldens: 8 server tests, 7 client `CodecTests`.
- Client worn→bag lookups by definition id (verified 2026-11-03): `GameState.ItemAt` (`GameState.cs:187`),
  `FirstWornGear` (`:201`), `HudBags` drag source (`:56-57`), action rows (`:92`, `:98`, `:243`, `:260`),
  attune target (`:303`), `WornGear` (`:429`), tooltip `WornAt` (`:458`), `Hud.IsWorn` (`Hud.cs:778`, used at
  `Hud.cs:825`, `HudBags.cs:92`, `:243`, `:455`), `Hud.WornAt` (`Hud.cs:785`, `:869`), knife test reading the
  weapon slot (`Hud.cs:920-922`). These are exactly the places where two identical swords currently confuse the UI.
- Store: `SAVE_VERSION` 10, three historical layouts (`SaveV7/8/9`) each need uid synthesis; the current layout
  becomes the version-10 read arm.
- `botclient` has no item arms; only `probe` prints and sends `Equip`/`Attune`, so it updates last.

## Risks

- The change touches nearly every item path; the class of bug to fear is "resolve uid, then keep using the old
  index" after a list mutation. The helper that resolves uid → index must be the only way in.
- Goldens in two languages; keep the byte layout written down next to the encode function (existing convention:
  enum tag u32, String/Vec length u64, u16/u8 raw).
- Do not make `uid` global: it would leak into the ledger and save formats for no player-visible gain, and a trade
  can mint a fresh uid at the receiver at no cost.
