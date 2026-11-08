# Lemurian - Design Brief v0.1

Facts below come from early research notes; items marked (OPEN) need user decision. All names/numbers are placeholders and the design is original.

## 1. Core loop
Mine Auric ore -> process (fee, risk) -> upgrade gear / sell -> fund race treasury via tax -> fight faction war for mining rights -> winner mines center -> repeat.

## 2. War structure (user-defined)
Each of 3 races has the same command structure:

| Role | Job in war | Notes |
|---|---|---|
| **Race Leader** | Elected weekly. Sees all 3 chip HPs, issues orders, proposes votes, shouts to race, limited sanctions | Top candidates plus the incumbent stand; vote weighted by level/rank |
| **Strike Team** | Offense. Hits enemy chip / regulation equipment, Chip Breaker role | Elite squad, small cap |
| **Defense Team** | Protect own chip, guardians, mine entry | |
| **Support Team** | Heal/buff/repair, resource logistics, scouting, rez points | |

Rules to decide (OPEN):
- Team size caps (suggest Strike 20, Defense 30, Support 20 for 100-player slice).
- Who picks team members: leader appoints captains, captains recruit; or open applications ranked by contribution.
- Team perks: command channel, map ping, bonus contribution points for role-specific actions.
- Note: the "Strike Team" is a Lemurian original system.

## 3. Keep / Drop / Redesign

### Keep
- 4 races (Lemurian, Atlantean, Garudhar, Nagari), permanent war, race-bound currencies. Vertical slice ships 2 (Atlantean + Garudhar).
- Scheduled Tide War (Chip War analog): one control beacon per race (4 in full game, 2 in slice), last-hit Chip Breaker, central guardian boss decides mining rights.
- Winner: mining rights + race buff. Losers: no mining + debuff.
- Contribution points + 8 ranks, relative to population.
- Weekly leader election, 1 vote per character, weighted by level/rank.
- Race treasury via NPC tax; tax and currency rates inversely linked across races.
- Ore colors -> processing with probabilistic outputs -> talic-style upgrade items.
- Instanced party dungeon (Battle Dungeon) as PvE side content.

### Drop
- Passive/AFK mining as main income (primary bot/RMT driver).
- Unbounded exchange-rate floating with no fee.
- Any third-party names, art, lore or class names (IP risk).

### Redesign
- **Catch-up:** winning race snowballs (more mine income -> more tax). Add losing-side comeback: rubber-band buff, shared tax floor.
- **Mining:** active mining only, per-account yield cap, presence check, ore bound to character until processed.
- **Gear upgrade:** failure never deletes item, only resets/loses upgrade materials. (Destroy-on-failure caused rage and RMT pressure.)
- **Cash shop:** cosmetics + convenience only, no stat gems. Items bound.
- **RMT:** no official RMT. Trade log graph from day one, report tool, transparent ban waves.
- **Siege/guild war:** design from scratch later (M5).

## 4. Economy (draft)
- Currencies: 3 race currencies + 1 cross-race "gold" via banker with conversion fee and daily cap.
- Faucets: quests, mob drops, active mining, war rewards.
- Sinks: processing fee, repair, potion, tax, upgrade materials, conversion fee.
- Rule: every faucet paired with scaling sink. Track in telemetry from M2.

## 5. Open gaps in research (use own numbers)
Upgrade rates, max upgrade level, set items, auction fees, vouchers, level cap timeline, stat system, the other peoples' full class trees, race buff values, kill penalties.

## 6. Open decisions
1. Engine/server: Unity + C# (.NET) server? Recommended, not yet confirmed.
2. Setting: original sci-fi/fantasy or new?
3. Team sizes and appointment rules (section 2).
4. DECIDED: 4 races in full game; slice = Atlantean + Garudhar (2-way war). 4-way balance, alliances and pact limits specified in world bible section 4.
