# Party

Status: implemented 2026-11-03 on the server, the wire and the client (protocol + `world` + `HudParty.cs`);
server suite 234 (gameserver 154), Unity EditMode 70. Verified end to end with two real clients on one machine.
Depends on nothing but the live world: a party is session state, not a saved character property.

## What a party is

A small, temporary group of up to four characters in one zone. The leader invites; the target accepts or declines.
Members share kill credit for quests and a share of the monster's XP while they fight near each other; loot and
weapon mastery stay with whoever struck the blow. A party disbands itself when the last member leaves.

Conventions taken from the reference era:

1. Invite → accept. Nothing forms until the target answers; the request expires.
2. The inviter is the leader. There is one leader at a time and no vote to change them.
3. A roster shows every member's name, level and HP, so a support can see who needs the heal.
4. Party credit needs proximity. Standing at the other end of the zone does not earn another's kills.
5. Leaving is immediate and costs nothing; the leader leaving hands the party to the next member in join order.

Deliberate differences from the reference games:

- **Four members, not a raid.** The slice is played 1-4; a raid frame is a later problem with a different UI.
- **No party chat channel.** The zone chat is one line a second and the roster is short; a second channel waits until
  there is something worth whispering that the whole zone should not read.
- **Quest credit is shared, item drops are not.** One kill dropping four copies would turn a party into a loot hose;
  the shared XP and quest count is what makes grouping worth it at this scale.
- **No party XP bonus.** The slice's levels are paced for solo play; a bonus would make parties mandatory.

## Rules

- Cap 4. Inviting into a full party is refused with a notice.
- An invite needs the target in this zone, not in a party, and not dead. It expires after 20 s (`PARTY_INVITE_TICKS`).
- A player in a party who accepts another invite is refused: leave first.
- Shared credit goes to members within `PARTY_SHARE_RANGE` (40 m) of the kill, including the killer.
- XP is the same amount to each member in range (not split): the pace of the line is tuned per character, and
  splitting it would make two players level slower than one.
- Loot (`roll_drop`), weapon mastery and the road-kill count stay with the killer.
- Leader leaves → the earliest remaining member becomes leader. Last member leaves → the party is removed.
- Disconnect, idle eviction, death-to-portal transfer and reconnect all leave the party the same way as `/leave`
  (a reconnect forms a fresh party; the roster is not restored).
- Party state is never saved and never touches the ledger.

## Wire (`protocol`, mirrored in `Protocol.cs`)

`ClientMsg` (appended after `TradeCancel`, so tags start at 27):

| variant | fields | meaning |
|---|---|---|
| `PartyInvite` | `seq, target: u32` | ask player `target` to join |
| `PartyAccept` | `seq, from: u32` | accept `from`'s invitation |
| `PartyLeave` | `seq` | leave the party (also the "decline" answer) |

`ServerMsg` (appended after `TradeClosed`, so tags start at 34):

| variant | fields | meaning |
|---|---|---|
| `PartyInvite` | `from: u32, name: String` | you are invited; answer with `PartyAccept` or `PartyLeave` |
| `PartyState` | `leader: u32, members: Vec<PartyMember>` | the roster, sent to every member on change and once a second for HP |

`PartyMember` is `id: u32, name: String, hp: u16, max_hp: u16, level: u8, class: u8`. An empty `members` list means
you are not in a party (the client closes the roster).

## Client

`HudParty.cs` draws the roster in the right column under the minimap: one row per member with name, level and an HP
bar; the leader carries a diamond mark and "3 / 4" counts the seats. An incoming invitation opens a banner with
Accept and Decline; it sits below the trade banner so the two never cover each other.

Keys: **P** (or the Party button on a selected player's frame) invites the target; **Y** accepts a pending party
invitation while one is on the table (otherwise Y still opens the auto-potion sheet); **N** declines; **Backspace**
leaves. The roster's x and Esc also leave/decline. All are listed in the help overlay (F1).
