# Player trading

Status: implemented 2026-11-03 on the server, the wire and the client (protocol + `world` + `ledger` + `HudTrade.cs`).
Depends on item instances (`docs/design/item-instances.md`): every bag entry has a per-character uid, so a trade
moves *pieces*, not definitions, and two identical swords keep their own grades.

## What a trade is

A direct, two-player exchange. Both stand still, put pieces and kepeng on the table, and lock their side; when both
sides are locked the server swaps everything in one step or refuses the whole trade. Nothing is removed from a bag
until the commit, so cancelling, walking away or dying costs nothing.

Conventions taken from the reference era:

1. Request → accept. The target gets a window; nothing opens until they accept.
2. Two mirrored panes show your offer and theirs, plus a kepeng field.
3. Each side locks; any change after a lock clears **both** locks, so nobody can change the deal under a locked hand.
4. Atomic server-side commit. There is no client-side swap to desync.
5. The window closes on distance, death, logout or timeout.
6. Every committed trade is journaled: both character ids, both instance uids per piece, the definition, kepeng and a
   trade id.

Deliberate differences from the reference games:

- **8 slots a side** (our window is a 4x2 grid; RO's 10 does not fit the HUD family and carries no benefit).
- **One lock, not a second confirmation dialog.** Locking both sides commits; a change clears the locks. The extra
  "are you sure" pass adds a click without adding safety once changes already clear the lock.
- **No combat trading block.** We do not model a combat flag for this; death and distance are the real guards.
- **Bound pieces:** worn gear and quest items cannot be offered (worn must be taken off first). There is no separate
  bound flag yet; the spirit vessel is a quest item and is refused by that rule.

## Wire (`protocol`, mirrored in `Protocol.cs`)

`ClientMsg` (appended after `MoveItem`, so tags start at 20):

| variant | fields | meaning |
|---|---|---|
| `TradeInvite` | `seq, target: u32` | ask player `target` to trade |
| `TradeAccept` | `seq, from: u32` | accept `from`'s request |
| `TradeOffer` | `seq, uid: u32` | put that bag entry on your side |
| `TradeWithdraw` | `seq, uid: u32` | take it back |
| `TradeKepeng` | `seq, amount: u64` | set your kepeng (server clamps to balance) |
| `TradeLock` | `seq, on: bool` | lock/unlock your side |
| `TradeCancel` | `seq` | close the trade or decline a request |

`ServerMsg` (appended after `SpiritAura`, tags 31, 32, 33):

- `TradeInvite { from, name }`
- `TradeState { with, with_name, mine: Vec<TradeLine>, theirs: Vec<TradeLine>, mine_kepeng, theirs_kepeng, mine_ok, theirs_ok }`
  sent to both sides after every change, with each side's view mirrored.
- `TradeClosed { result, text }` — 0 cancelled, 1 completed, 2 refused (`text` says why).

`TradeLine { uid, id, count, grade }` names one offered entry on its owner's terms; the receiver gets a fresh uid at
commit, which the server tells it through the usual fresh `Inventory`.

## Server rules (`world.rs`)

- Open: both alive, both out of another trade, within `TRADE_LEAVE_RANGE` (6 m); the request itself needs
  `TRADE_RANGE` (3 m) and expires after 20 s.
- Offer: the uid must name a live bag entry, not a worn one, and not a quest item; at most `TRADE_SLOTS` (8).
- Any offer, withdraw or kepeng change clears both locks. A lock alone changes nothing.
- Commit re-validates everything: both alive, still within 6 m, every uid still present and unworn, kepeng still
  affordable, and the receiver's bag fits the incoming pieces after its own outgoing ones leave (`fits_after`).
  Failure closes the trade with result 2 and moves nothing; a merely stale offer clears the locks instead.
- The swap removes each offered entry and pushes it into the receiver with the same definition, count and grade,
  under a fresh uid from the receiver's counter. Kepeng moves between wallets directly (no mint/burn, so the
  `kepeng_minted - kepeng_burned == wallets` invariant holds) with one debit and one credit journal line.
- `ledger::Entry::Pass { item, from, from_uid, to, to_uid, trade_id }` records each moved piece. `Ledger::pass`
  appends it; `MemLedger` counts it in the bounded journal and sends it to the JSONL sink like every other line.
- Close/expire: cancel packets, walking past 6 m, death, disconnect, or a 3 minute ceiling (`TRADE_TICKS`).

## Tests

`world::tests::a_trade_swaps_the_named_duplicates_and_journals_both_halves` (duplicates, grades, kepeng, both
journal halves), `a_change_after_a_lock_clears_it_and_commits_nothing`, `walking_away_or_dying_closes_the_window_and_moves_nothing`,
`worn_and_quest_pieces_cannot_be_offered`; `ledger::tests::a_trade_hands_over_lines_that_name_both_sides_uids`;
protocol goldens for every new variant in both directions.

## Client (built)

- Target a nearby player and request a trade; an invitation banner with Accept/Decline.
- A trade window from the same HUD family as the bag: 4x2 offer grid per side, kepeng field, lock button, state text
  (waiting / locked / both locked), and the other side's name.
- Offer drag-and-drop reuses the bag's drag source and sends `TradeOffer`/`TradeWithdraw`.
- The window closes on `TradeClosed`, and shows `text` in the message log.

Built in `client/Assets/Scripts/Game/HudTrade.cs`; `GameState` mirrors the last `TradeState`, `GameBootstrap`
sends intent and logs the close. The kepeng field keeps the keyboard while focused (`TradeTyping`), so WASD and
Enter do not reach movement or chat; Enter or a click elsewhere settles the number. `LEMURIAN_TRADE=<name>`
fabricates a table for HUD captures.
